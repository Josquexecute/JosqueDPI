using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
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
    bool dirty, loading, busy, exiting, closed;
    Forms.NotifyIcon tray;

    public static int Run()
    {
        string name = @"Local\JosqueDPI.Show." + WindowsIdentity.GetCurrent().User.Value;
        bool first;
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out first))
        {
            if (!first) { signal.Set(); return 0; }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var panel = new Dashboard(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "JosqueDPI"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JosqueDPI", "apps.json"));
            app.SessionEnding += delegate { panel.exiting = true; };
            panel.StartTray();
            var restore = ThreadPool.RegisterWaitForSingleObject(signal, delegate {
                if (!app.Dispatcher.HasShutdownStarted)
                    app.Dispatcher.BeginInvoke(new Action(panel.Restore));
            }, null, Timeout.Infinite, false);
            try { return app.Run(panel.window); }
            finally { restore.Unregister(null); panel.StopTray(); }
        }
    }

    internal Dashboard(string dataDir, string appFile, Func<string, Task<bool>> manage = null, Func<string, bool> confirm = null)
    {
        this.dataDir = dataDir;
        this.appFile = appFile;
        this.manage = manage ?? InvokeManager;
        this.confirm = confirm ?? (message => MessageBox.Show(window, message, "JosqueDPI", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);
        using (var stream = typeof(Dashboard).Assembly.GetManifestResourceStream("Dashboard.xaml"))
            window = (Window)XamlReader.Load(stream);
        ui = new View(window);
        var area = SystemParameters.WorkArea;
        window.MinWidth = Math.Min(area.Width, window.MinWidth);
        window.MinHeight = Math.Min(area.Height, window.MinHeight);
        window.Width = Math.Min(area.Width, window.Width);
        window.Height = Math.Min(area.Height, window.Height);
        window.Icon = new DrawingImage(((DrawingBrush)window.FindResource("Mark")).Drawing);
        window.Closing += Closing;
        window.Closed += delegate { closed = true; CancelDiscovery(); StopTray(); };
        window.Activated += delegate { UpdateState(); };
        ui.Version.Text = "Sürüm " + JosqueProxy.Version;
        ui.Method.ItemsSource = new[] { "Otomatik" }.Concat(JosqueProxy.Strategies).ToArray();
        ui.Method.SelectionChanged += delegate { SetDirty(); };
        foreach (var box in new[] { ui.Discord, ui.Roblox, ui.UseHosts })
            box.Click += delegate { SetDirty(); };
        foreach (RadioButton tab in ui.Nav.Children)
            tab.Checked += delegate { ShowPage(tab.Name.Substring(0, tab.Name.Length - 3)); };
        ui.Apply.Click += delegate { Apply(false); };
        ui.Power.Click += delegate { Apply(true); };
        ui.Repair.Click += async delegate {
            if (dirty && !this.confirm("Kaydedilmemiş ayarlardan vazgeçip kayıtlı ayarları yeniden uygulamak istiyor musunuz?")) return;
            try { if (await this.manage("-Action Repair")) { ReadSettings(); Feedback("Kayıtlı yönlendirme ayarları yeniden uygulandı."); } }
            catch (Exception e) { Problem(e.Message); }
        };
        ui.Remove.Click += delegate {
            if (!CanExit()) return;
            try
            {
                using (StartManager("-Action Uninstall -ConfirmRemoval")) { }
                exiting = true;
                window.Close();
            }
            catch (Win32Exception e) { if (e.NativeErrorCode != 1223) Problem(e.Message); }
        };
        ui.Terms.Click += delegate { OpenText("KULLANIM-KOSULLARI.txt"); };
        ui.License.Click += delegate { OpenText("LICENSE"); };
        ui.RefreshLog.Click += delegate { UpdateLog(); };
        ui.OnlyErrors.Click += delegate { UpdateLog(); };
        ui.GoTest.Click += delegate { ui.TestTab.IsChecked = true; StartChecks(); };
        ui.Check.Click += delegate { StartChecks(); };
        ui.SaveReport.Click += delegate { SaveReport(); };
        InitializeSites();
        ReadSettings();
        ShowPage("Home");
        InitializeApps();
    }

    void StartTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("JosqueDPI'yi aç", null, delegate { Restore(); });
        menu.Items.Add("Panelden çık", null, delegate {
            if (busy) { Restore(); return; }
            if (dirty || EditorChanged()) Restore();
            if (CanExit()) { exiting = true; window.Close(); }
        }).ToolTipText = "Ağ hizmeti çalışmaya devam eder.";
        tray = new Forms.NotifyIcon {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Exe), Text = "JosqueDPI", ContextMenuStrip = menu
        };
        tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Left) Restore(); };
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

    void Closing(object sender, CancelEventArgs e)
    {
        if (exiting) return;
        if (tray != null && tray.Visible) { e.Cancel = true; window.Hide(); }
        else e.Cancel = busy || !CanExit();
    }

    void Problem(string message)
    {
        if (!closed) MessageBox.Show(window, message, "JosqueDPI", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    void Feedback(string message) { ui.Feedback.Text = message; }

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
        if (!dirty) Feedback(name == "Home" ? "Yalnızca bir program için Tek uygulama bölümünü kullanın." :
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

    internal static Process StartManager(string options)
    {
        string args = "-NoProfile -STA -File \"" + Path.Combine(Root, "Manage.ps1") + "\" -Interactive " + options;
        if (args.Length > 32000) throw new InvalidOperationException("Profil listesi çok uzun. Daha az alan adı kullanın.");
        return Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), args) {
            WorkingDirectory = Environment.SystemDirectory, WindowStyle = ProcessWindowStyle.Hidden, UseShellExecute = true, Verb = "runas"
        });
    }

    async Task<bool> InvokeManager(string args)
    {
        if (busy) return false;
        busy = true;
        window.IsEnabled = false;
        window.Cursor = Cursors.Wait;
        try
        {
            return await Task.Run(() => {
                using (var process = StartManager(args)) { process.WaitForExit(); return process.ExitCode == 0; }
            });
        }
        catch (Win32Exception e) { if (e.NativeErrorCode != 1223) throw; return false; }
        finally { busy = false; window.Cursor = null; window.IsEnabled = true; }
    }

    void SetDirty()
    {
        if (loading) return;
        dirty = true;
        ui.Apply.Visibility = Visibility.Visible;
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
        ui.TitleState.Text = ui.SideStatus.Text = active ? "Yönlendirme açık" : config.Active ? "Hizmet durmuş" : "Yönlendirme kapalı";
        ui.CurrentStart.Text = auto ? "Otomatik" : "Kapalı";
        ui.CurrentDns.Text = active ? "HTTPS üzerinden" : "Sistem ayarı";
        string method = config.Mode;
        if (method == "auto")
        {
            method = "Otomatik";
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
        ui.Power.Content = config.Active ? "Durdur" : "Başlat";
        ui.StateDot.Fill = ColorBrush(active ? "#225448" : "#493820");
        ui.StateIcon.Stroke = ui.SideStatus.Foreground = ColorBrush(active ? "#6CEAC3" : "#FFD185");
        ui.StateIcon.Data = Geometry.Parse(active ? "M2,11 L8,17 23,2" : "M5,2 V20 M19,2 V20");
        ui.DetailState.Text = active ? "X düğmesi paneli bildirim alanına küçültür." :
            config.Active ? "Ayarlar bölümünden onarın veya yönlendirmeyi durdurun." : "Bilgisayar genelinde JosqueDPI yönlendirmesi kapalı.";
    }

    void ReadSettings()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(dataDir, "settings.json"));
        config = Settings.Parse(Utf8.GetString(bytes).TrimStart('\uFEFF'));
        using (var sha = SHA256.Create()) expected = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        loading = true;
        try
        {
            ui.Discord.IsChecked = config.Discord;
            ui.RobloxRow.Visibility = config.Roblox.HasValue ? Visibility.Visible : Visibility.Collapsed;
            ui.Roblox.IsChecked = config.Roblox == true;
            ui.UseHosts.IsChecked = config.Hosts;
            ui.Method.SelectedItem = config.Mode == "auto" ? "Otomatik" : config.Mode;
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

    async Task<bool> SaveConfiguration(bool active, SiteProfile[] sites)
    {
        var next = new Settings {
            Discord = ui.Discord.IsChecked == true,
            Roblox = config.Roblox.HasValue ? ui.Roblox.IsChecked : null,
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
        Feedback(config.Active ? "Ayarlar uygulandı. Açık uygulamaları yeniden başlatmanız gerekebilir." :
            "Kaydedildi. Yönlendirme kapalı. Açmak için Başlat düğmesine basın.");
        return true;
    }
}
