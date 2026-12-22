using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;

sealed partial class Dashboard
{
    static readonly string Exe = typeof(Dashboard).Assembly.Location;
    static readonly string Root = Path.GetDirectoryName(Exe);
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    readonly string dataDir, appFile;
    readonly Window window;
    readonly View ui;
    readonly Func<string, Task<bool>> manage;
    readonly Func<string, bool> confirm;
    Settings config;
    string expected;
    bool dirty, loading, busy, exiting, closed, reload;
    Forms.NotifyIcon tray;

    public static int Run(bool trayOnly = false)
    {
        string name = @"Local\JosqueDPI.Show." + WindowsIdentity.GetCurrent().User.Value;
        bool first;
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out first))
        {
            if (!first) { if (!trayOnly) signal.Set(); return 0; }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Dashboard panel = null;
            Action open = null;
            open = delegate {
                panel = new Dashboard(WindowsHost.Data, Path.Combine(Locale.Local, "apps.json"));
                app.MainWindow = panel.window;
                panel.window.Closed += delegate {
                    if (panel.reload) app.Dispatcher.BeginInvoke(open);
                    else app.Shutdown();
                };
                panel.StartTray();
                if (!trayOnly) panel.window.Show();
                trayOnly = false;
                app.Dispatcher.BeginInvoke(new Action(panel.BeginAutomaticUpdates));
            };
            open();
            app.SessionEnding += delegate { panel.exiting = true; };
            var restore = ThreadPool.RegisterWaitForSingleObject(signal, delegate {
                if (!app.Dispatcher.HasShutdownStarted)
                    app.Dispatcher.BeginInvoke(new Action(panel.Restore));
            }, null, Timeout.Infinite, false);
            try { return app.Run(); }
            finally { restore.Unregister(null); panel.StopTray(); }
        }
    }

    internal Dashboard(string dataDir, string appFile, Func<string, Task<bool>> manage = null, Func<string, bool> confirm = null)
    {
        this.dataDir = dataDir;
        this.appFile = appFile;
        this.manage = manage ?? InvokeManager;
        this.confirm = confirm ?? (message => MessageBox.Show(window, Locale.T(message), "JosqueDPI", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);
        window = Locale.Window();
        ui = new View(window);
        var area = SystemParameters.WorkArea;
        window.MinWidth = Math.Min(area.Width, window.MinWidth);
        window.MinHeight = Math.Min(area.Height, window.MinHeight);
        window.Width = Math.Min(area.Width, window.Width);
        window.Height = Math.Min(area.Height, window.Height);
        window.Icon = new DrawingImage(((DrawingBrush)window.FindResource("Mark")).Drawing);
        window.Closing += Closing;
        window.Closed += delegate { closed = true; StopUpdates(); CancelDiscovery(); StopTray(); };
        window.Activated += delegate {
            UpdateState();
            if (!busy && !(ui.Apps.IsVisible && ui.ApplyCountry.IsEnabled)) RefreshAutomatic();
        };
        ui.Version.Text = Locale.Pick("Sürüm ", "Version ") + JosqueProxy.Version;
        ui.Method.ItemsSource = new[] { Locale.T("Otomatik") }.Concat(JosqueProxy.Strategies).ToArray();
        ui.Method.SelectionChanged += delegate { SetDirty(); };
        foreach (var box in new[] { ui.Discord, ui.Roblox, ui.UseHosts })
            box.Click += delegate { SetDirty(); };
        foreach (RadioButton tab in ui.Nav.Children)
            tab.Checked += delegate { ShowPage(tab.Name.Substring(0, tab.Name.Length - 3)); };
        ui.Apply.Click += delegate { Apply(false); };
        ui.Discard.Click += delegate {
            try { ReadSettings(); Feedback("Değişiklikler geri alındı."); }
            catch (Exception e) { Problem(e.Message); }
        };
        ui.Power.Click += delegate { Apply(true); };
        ui.Repair.Click += delegate { RepairAndCheck(); };
        ui.FixAndCheck.Click += delegate { RepairAndCheck(); };
        ui.CheckHome.Click += delegate { ui.HomeTab.IsChecked = true; };
        ui.ShowLog.Click += delegate { ui.LogTab.IsChecked = true; };
        ui.BackSettings.Click += delegate { ui.SettingsTab.IsChecked = true; };
        ui.Language.Content = Locale.Pick("English", "Türkçe");
        try { ui.StartTray.IsChecked = PanelStartup.Enabled; }
        catch (Exception e) { ui.StartTray.IsEnabled = false; ui.StartTray.ToolTip = e.Message; }
        ui.StartTray.Click += delegate {
            try { PanelStartup.Set(ui.StartTray.IsChecked == true); }
            catch (Exception e) { ui.StartTray.IsChecked = ui.StartTray.IsChecked != true; Problem(e.Message); }
        };
        ui.Language.Click += delegate {
            if (busy || !CanExit()) return;
            try
            {
                Locale.Choose(!Locale.English);
                exiting = reload = true;
                window.Close();
            }
            catch (Exception e) { Problem(e.Message); }
        };
        ui.Remove.Click += delegate { StartMaintenance("--uninstall"); };
        ui.Terms.Click += delegate { OpenText(Locale.Pick("KULLANIM-KOSULLARI.txt", "TERMS.en.txt")); };
        ui.License.Click += delegate { OpenText("LICENSE"); };
        ui.RefreshLog.Click += delegate { UpdateLog(); };
        ui.OnlyErrors.Click += delegate { UpdateLog(); };
        ui.GoTest.Click += delegate { ui.TestTab.IsChecked = true; StartChecks(); };
        ui.Check.Click += delegate { StartChecks(); };
        ui.ComparePaths.Click += delegate { StartChecks(true); };
        ui.SaveReport.Click += delegate { SaveReport(); };
        InitializeSites();
        ReadSettings();
        ShowPage("Home");
        InitializeApps();
        InitializeUpdates();
    }

    void StartTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Locale.Pick("JosqueDPI'yi aç", "Open JosqueDPI"), null, delegate { Restore(); });
        menu.Items.Add(Locale.Pick("Panelden çık", "Exit panel"), null, delegate {
            if (busy) { Restore(); return; }
            if (dirty || EditorChanged()) Restore();
            if (CanExit()) { exiting = true; window.Close(); }
        }).ToolTipText = Locale.Pick("Ağ hizmeti çalışmaya devam eder.", "The network service keeps running.");
        tray = new Forms.NotifyIcon {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Exe), Text = "JosqueDPI", ContextMenuStrip = menu
        };
        tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Left) Restore(); };
        tray.BalloonTipClicked += delegate { Restore(); ui.SettingsTab.IsChecked = true; };
        tray.Visible = true;
    }

    void StopTray()
    {
        if (tray == null) return;
        tray.Visible = false;
        tray.ContextMenuStrip.Dispose();
        tray.Icon.Dispose();
        tray.Dispose();
        tray = null;
    }

    void Restore()
    {
        if (closed || exiting) return;
        if (!window.IsVisible) window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    bool CanExit()
    {
        return (!dirty && !EditorChanged()) || confirm("Kaydedilmemiş değişikliklerden vazgeçmek istiyor musunuz?");
    }

    void StartMaintenance(string action)
    {
        if (busy || !CanExit()) return;
        try
        {
            using (Process.Start(new ProcessStartInfo(Exe, action) { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory })) { }
            exiting = true;
            window.Close();
        }
        catch (Exception e) { Problem(e.Message); }
    }

    void Closing(object sender, CancelEventArgs e)
    {
        if (exiting) return;
        if (tray != null && tray.Visible) { e.Cancel = true; window.Hide(); }
        else e.Cancel = busy || !CanExit();
    }

    void Problem(string message)
    {
        if (!closed) MessageBox.Show(window, Locale.T(message), "JosqueDPI", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    void Feedback(string message) { ui.Feedback.Text = Locale.T(message); }

    static bool Animate { get { return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast && !SystemParameters.IsRemoteSession; } }

    void ShowPage(string name)
    {
        foreach (FrameworkElement page in ui.Pages.Children)
        {
            bool selected = page.Name == name;
            page.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            if (selected && window.IsVisible && Animate)
            {
                var offset = new TranslateTransform();
                page.RenderTransform = offset;
                offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(145)) {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
                });
            }
        }
        ui.EntryBar.Visibility = ui.Sites.Visibility;
        ui.StatusBar.Visibility = name == "Sites" ? Visibility.Collapsed : Visibility.Visible;
        ui.PageScroll.ScrollToTop();
        if (!dirty) Feedback(name == "Home" ? "X düğmesi paneli bildirim alanına küçültür." :
            name == "Apps" ? "Listeden çıkarma işlemi diskteki dosyayı korur." :
            name == "Log" ? "Günlükler bu bilgisayarda tutulur." :
            name == "Test" ? "Yalnızca etkin profiller kontrol edilir." : "Sistem ayarlarını uygulamak için yönetici izni gerekir.");
        if (name == "Log") UpdateLog();
        if (name == "Sites" && ui.Picker.Visibility == Visibility.Visible) UpdatePrograms();
        if (name == "Home") UpdateState();
    }

    void OpenText(string filename)
    {
        try { using (Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + Path.Combine(Root, filename) + "\"")) { } }
        catch (Exception e) { Problem(e.Message); }
    }

    async Task<bool> InvokeManager(string args)
    {
        if (busy) return false;
        busy = true;
        window.IsEnabled = false;
        window.Cursor = Cursors.Wait;
        try
        {
            return await Task.Run(() => Setup.ExecuteElevated(args));
        }
        catch (Win32Exception e) { if (e.NativeErrorCode != 1223) throw; return false; }
        finally { busy = false; window.Cursor = null; window.IsEnabled = true; }
    }

    void SetDirty()
    {
        if (loading) return;
        dirty = true;
        ui.Apply.Visibility = Visibility.Visible;
        ResetChecks();
        UpdateActions();
        Feedback("Değişiklikler henüz uygulanmadı.");
    }

    static Brush ColorBrush(string value)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(value);
        brush.Freeze();
        return brush;
    }

    void UpdateState()
    {
        if (config == null) return;
        bool running = false, auto = false;
        try
        {
            using (var service = new ServiceController("JosqueDPI"))
            {
                running = service.Status == ServiceControllerStatus.Running;
                auto = service.StartType == ServiceStartMode.Automatic;
            }
        }
        catch (InvalidOperationException) { }
        catch (Win32Exception) { }
        bool active = config.Active && running;
        ui.TitleState.Text = ui.SideStatus.Text = Locale.T(active ? "Site kuralları açık" : config.Active ? "Hizmet durmuş" : "Site kuralları kapalı");
        ui.CurrentStart.Text = Locale.T(auto ? "Otomatik" : "Kapalı");
        ui.CurrentDns.Text = Locale.T(active ? "HTTPS üzerinden" : "Sistem ayarı");
        string method = config.Mode;
        if (method == "auto")
        {
            method = Locale.T("Otomatik");
            string learned = Path.Combine(dataDir, @"Engine\strategy.txt");
            try
            {
                if (File.Exists(learned))
                {
                    string name = Regex.Replace(File.ReadAllText(learned).Trim(), @"^v\d+:", "");
                    if (JosqueProxy.Strategies.Contains(name)) method += " · " + name;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        ui.CurrentMode.Text = method;
        ui.Power.Content = Locale.T(config.Active ? "Durdur" : "Başlat");
        ui.StateDot.Fill = ColorBrush(active ? "#225448" : "#493820");
        ui.StateIcon.Stroke = ui.SideStatus.Foreground = ColorBrush(active ? "#6CEAC3" : "#FFD185");
        ui.StateIcon.Data = Geometry.Parse(active ? "M2,11 L8,17 23,2" : "M5,2 V20 M19,2 V20");
        ui.DetailState.Text = Locale.T(active ? "Bilgisayar genelinde seçtiğiniz adresler için geçerli." :
            config.Active ? "Bağlantıyı kontrol edip onarabilirsiniz." : config.Namespaces().Length == 0 ?
            "Bilgisayar genelinde etkin bir adres yok." : "Yeniden bağlanmak için Başlat’a basın.");
        UpdateActions();
    }

    void UpdateActions()
    {
        bool ready = config.Active && !dirty;
        ui.Power.IsEnabled = !dirty && (config.Active || config.Namespaces().Length > 0);
        ui.ComparePaths.IsEnabled = ui.Check.IsEnabled = ui.GoTest.IsEnabled = ui.Repair.IsEnabled = ready && !checking;
        if (!ready)
        {
            ui.QuickHint.Text = ui.NextStep.Text = Locale.T(dirty ? "Önce değişiklikleri uygulayın veya vazgeçin." :
                config.Namespaces().Length == 0 ? "Bir uygulama seçin ve değişiklikleri uygulayın." : "Kontrol için önce yönlendirmeyi başlatın.");
            ui.Result.Text = Locale.T(dirty ? "Değişiklikler bekliyor" : "Yönlendirme kapalı");
        }
    }

    void ReadSettings()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(dataDir, "settings.json"));
        config = Settings.Parse(Utf8.GetString(bytes).TrimStart('\uFEFF'));
        expected = InstallFiles.Hash(bytes);
        loading = true;
        try
        {
            ui.Discord.IsChecked = config.Discord;
            ui.RobloxRow.Visibility = config.Roblox.HasValue ? Visibility.Visible : Visibility.Collapsed;
            ui.Roblox.IsChecked = config.Roblox == true;
            ui.UseHosts.IsChecked = config.Hosts;
            ui.Method.SelectedItem = config.Mode == "auto" ? Locale.T("Otomatik") : config.Mode;
            ui.SiteRows.ItemsSource = config.Sites.Select(s => new SiteProfile { Name = s.Name, Domains = s.Domains, Enabled = s.Enabled }).ToArray();
            dirty = false;
            ui.Apply.Visibility = Visibility.Collapsed;
            ResetChecks();
            UpdateState();
        }
        finally { loading = false; }
    }

    async void Apply(bool toggle)
    {
        try { await SaveConfiguration(toggle ? !config.Active : config.Active, Profiles); }
        catch (Exception e) { Problem(e.Message); }
    }

    SiteProfile[] Profiles { get { return (SiteProfile[])ui.SiteRows.ItemsSource; } }

    async Task<bool> SaveConfiguration(bool active, SiteProfile[] sites, bool changeRoblox = false, bool? roblox = null)
    {
        var next = new Settings {
            Discord = ui.Discord.IsChecked == true,
            Roblox = changeRoblox ? roblox : config.Roblox.HasValue ? ui.Roblox.IsChecked : null,
            Active = active, Sites = sites, Hosts = ui.UseHosts.IsChecked == true,
            Mode = ui.Method.SelectedIndex == 0 ? "auto" : (string)ui.Method.SelectedItem
        };
        if (config.Active && next.Active && next.Namespaces().Length == 0) next.Active = false;
        string json = Settings.Parse(next.ToJson()).ToJson();
        string options = "-Action Apply -Expected " + expected + " -Configuration " + Convert.ToBase64String(Utf8.GetBytes(json));
        if (next.Hosts && !config.Hosts)
        {
            if (!confirm("Etkinleştirme sırasında hosts yedeklensin ve seçili adresler eklensin mi?")) return false;
            options += " -UseHosts";
        }
        if (!await manage(options)) return false;
        ReadSettings();
        Feedback(config.Active ? "Ayarlar uygulandı. Açık uygulamaları yeniden başlatmanız gerekebilir." : PausedMessage);
        return true;
    }

    string PausedMessage { get { return config.Namespaces().Length == 0 ? "Bir uygulama seçin ve değişiklikleri uygulayın." :
        "Kaydedildi. Yönlendirme kapalı. Açmak için Başlat düğmesine basın."; } }
}
