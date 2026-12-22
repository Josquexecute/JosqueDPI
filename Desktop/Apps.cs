using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

sealed partial class Dashboard
{
    sealed class SavedApp
    {
        public string Path { get; set; }
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
        [ScriptIgnore]
        public string Label { get { return AppChoice.LabelFor(Path); } }
        System.Windows.Media.ImageSource icon;
        [ScriptIgnore]
        public System.Windows.Media.ImageSource Icon { get { return icon ?? (icon = AppChoice.IconFor(Path)); } }
        [ScriptIgnore]
        public string StartLabel { get { return Locale.Pick(Label + " başlat", "Start " + Label); } }
        [ScriptIgnore]
        public string ManageLabel { get { return Locale.Pick(Label + " yönet ve ülke seç", "Manage and choose country for " + Label); } }
        [ScriptIgnore]
        public bool Automatic { get; set; }
        [ScriptIgnore]
        public bool Configured { get; set; }
        [ScriptIgnore]
        public int Flags { get; set; }
        [ScriptIgnore]
        public bool Paused { get { return (Flags & AppRules.Paused) != 0; } }
        [ScriptIgnore]
        public bool Guarded { get { return (Flags & AppRules.Shield) != 0; } }
        [ScriptIgnore]
        public string Status { get; set; }
        [ScriptIgnore]
        public bool Warning { get { return Configured && !Paused && (!Automatic || (Country == AppRules.Fast && !Verified(Status))); } }
        [ScriptIgnore]
        public string ConnectLabel { get { return Automatic && Country != 0 ? Locale.Pick("Duraklat", "Pause") : Locale.Pick("Bağlan", "Connect"); } }
        [ScriptIgnore]
        public string ConnectName { get { return ConnectLabel + " · " + Label; } }
        [ScriptIgnore]
        public int Country { get; set; }
        [ScriptIgnore]
        public string LaunchHint { get {
            if (Paused) return Locale.Pick("Duraklatıldı · Kendi IP adresiniz", "Paused · Your own IP");
            if (!Configured) return Locale.Pick("Bağlan ile ücretsiz Tor kullanın", "Connect using free Tor");
            if (!Automatic) return Locale.Pick("Hizmet hazır değil · Koruma yok", "Service unavailable · No protection");
            if (Country == 0) return Locale.Pick("Normal · Kendi IP adresiniz", "Normal · Your own IP");
            if (Country == AppRules.Fast) return DescribeFast(Status);
            return Locale.Pick("Gizli · ", "Private · ") + TorName(Country) +
                (Guarded ? Locale.Pick(" · Ek koruma açık", " · Extra protection on") : Locale.Pick(" · Yalnızca HTTPS", " · HTTPS only"));
        } }
        public bool Chromium { get; set; }
    }

    SavedApp[] apps = new SavedApp[0];
    SavedApp CurrentApp { get { return ui.AppList.SelectedItem as SavedApp; } }
    AppChoice[] programs;
    int programRequest;

    void InitializeApps()
    {
        ui.CountryList.ItemsSource = CountryNames;
        ui.Guard.Click += delegate { UpdateMode(); };
        ui.CheckAppIP.Click += delegate { CheckAppIP(); };
        WatchStatus();
        ui.ModeList.ItemsSource = Locale.English ? new[] { "Normal", "Fast", "Private" } : new[] { "Normal", "Hızlı", "Gizli" };
        ui.GetProfile.Click += delegate {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://protonvpn.com/support/wireguard-configurations") { UseShellExecute = true }); }
            catch (Exception e) { Problem(e.Message); }
        };
        ui.EnableForCountry.Click += async delegate { await ToggleAutomatic(true); };
        ui.ModeList.SelectionChanged += delegate { UpdateMode(); };
        ui.CountryList.SelectionChanged += delegate { UpdateMode(); };
        ui.ApplyCountry.Click += async delegate { await SaveCountry(); };
        window.AllowDrop = true;
        window.PreviewDragOver += delegate(object sender, DragEventArgs e) {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop, false)) return;
            e.Effects = CanDrop() && (e.AllowedEffects & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        window.PreviewDrop += async delegate(object sender, DragEventArgs e) {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop, false)) return;
            e.Handled = true;
            if (!CanDrop()) return;
            try
            {
                var paths = e.Data.GetData(DataFormats.FileDrop, false) as string[];
                if (paths == null || paths.Length != 1) throw new ArgumentException("Her seferinde bir uygulama seçin.");
                await SelectFile(paths[0]);
            }
            catch (Exception error) { Problem(error.Message); }
        };
        ui.AppList.SelectionChanged += delegate { UpdateAppSelection(); };
        ui.Scan.Click += delegate { UpdatePrograms(); };
        ui.AppSearch.TextChanged += delegate { ShowPrograms(); };
        ui.Processes.AddHandler(Button.ClickEvent, new RoutedEventHandler(async delegate(object sender, RoutedEventArgs e) {
            var row = e.OriginalSource as Button;
            if (row == null || !(row.DataContext is AppChoice)) return;
            var path = ((AppChoice)row.DataContext).Path;
            try
            {
                if ((string)row.Tag == "ChooseAddresses") EditSite(path: AppProxy.CheckPath(path));
                else if ((string)row.Tag == "SaveApp") await SelectFile(path);
            }
            catch (Exception error) { Problem(error.Message); }
        }));
        ui.HomeApps.AddHandler(Button.ClickEvent, new RoutedEventHandler(async delegate(object sender, RoutedEventArgs e) {
            var button = e.OriginalSource as Button;
            if (button == null || !(button.DataContext is SavedApp)) return;
            var app = (SavedApp)button.DataContext;
            if ((string)button.Tag == "ConnectApp") await ConnectApp(app);
            else if ((string)button.Tag == "LaunchApp") LaunchApp(app);
            else if ((string)button.Tag == "ManageApp")
            {
                ui.AppsTab.IsChecked = true;
                ui.AppList.SelectedItem = app;
                ui.AppList.ScrollIntoView(app);
            }
        }));
        ui.ChooseExe.Click += delegate { ChooseFile(); };
        ui.AddApp.Click += delegate { ChooseFile(); };
        ui.MakeGlobal.Click += delegate {
            try { if (CurrentApp != null) EditSite(path: AppProxy.CheckPath(CurrentApp.Path)); }
            catch (Exception e) { Problem(e.Message); }
        };
        ui.Chromium.Click += delegate {
            var item = CurrentApp;
            if (item == null) return;
            bool previous = item.Chromium;
            item.Chromium = ui.Chromium.IsChecked == true;
            try { SaveApps(apps, item); }
            catch (Exception e) { item.Chromium = previous; UpdateAppSelection(); Problem(e.Message); }
        };
        ui.ForgetApp.Click += async delegate {
            if (CurrentApp == null) return;
            if (CurrentApp.Country == AppRules.Fast && !confirm(Locale.Pick(
                "Bu uygulama ve JosqueDPI’daki WireGuard profil kopyası kaldırılsın mı?",
                "Remove this app and its imported WireGuard profile from JosqueDPI?"))) return;
            try
            {
                if (!await SaveSelection(apps.Where(a => a != CurrentApp).ToArray(), null)) return;
                Feedback("Listeden çıkarıldı. Uygulama dosyası korundu.");
            }
            catch (Exception e) { Problem(e.Message); }
        };
        ui.Launch.Click += delegate { if (CurrentApp != null) LaunchApp(CurrentApp); };
        ui.AutoApps.Click += async delegate { await ToggleAutomatic(ui.AutoApps.IsChecked == true); };
        ui.RetryAuto.Click += async delegate { await ToggleAutomatic(true); };
        if (File.Exists(appFile))
        {
            try
            {
                var loaded = new JavaScriptSerializer().Deserialize<SavedApp[]>(File.ReadAllText(appFile));
                if (loaded == null || loaded.Any(a => a == null || String.IsNullOrWhiteSpace(a.Path)))
                    throw new FormatException();
                apps = loaded;
            }
            catch (Exception)
            {
                ui.AddApp.IsEnabled = false;
                Feedback("Uygulama listesi okunamadı. Mevcut dosyanın üzerine yazılmadı.");
            }
        }
        ui.AppList.ItemsSource = apps;
        UpdateAppSelection();
        RefreshAutomatic();
    }

    void LaunchApp(SavedApp app)
    {
        try
        {
            if (app.Country != 0)
            {
                Feedback(Locale.Pick("Ülke seçiliyken uygulamayı kendi simgesinden açın.", "Open the app normally when a country is selected."));
                return;
            }
            string path = AppProxy.CheckPath(app.Path);
            if (app.Chromium && AppDiscovery.RunningIds(path).Count > 0)
            {
                Feedback(app.Label + Locale.Pick(" açık. Tamamen kapatıp tekrar Başlat’a basın.", " is open. Quit it completely, then select Start again."));
                return;
            }
            string option = app.Chromium ? "--chromium" : "--app";
            using (Process.Start(new ProcessStartInfo(Exe, option + " \"" + path + "\"") {
                WorkingDirectory = Root, UseShellExecute = false
            })) { }
            Feedback("Başlatma isteği gönderildi. Kullanılan proxy desteği uygulamaya bağlıdır.");
        }
        catch (Exception e) { Problem(e.Message); }
    }

    void UpdateAppSelection()
    {
        var item = CurrentApp;
        ui.Launch.IsEnabled = ui.ForgetApp.IsEnabled = ui.Chromium.IsEnabled = ui.MakeGlobal.IsEnabled = item != null;
        ui.Chromium.IsChecked = item != null && item.Chromium;
        ui.ExePath.Text = item == null ? "" : item.Path;
        ShowCountry();
        ui.EmptyApps.Visibility = apps.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void SaveApps(SavedApp[] next, SavedApp selected)
    {
        var dir = Path.GetDirectoryName(appFile);
        Directory.CreateDirectory(dir);
        string temp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(next), Utf8);
            if (File.Exists(appFile)) AtomicFile.Replace(temp, appFile, Path.Combine(dir, "apps.previous.json"));
            else File.Move(temp, appFile);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        ui.AppList.ItemsSource = apps = next;
        ui.AppList.SelectedItem = selected;
        UpdateAppSelection();
    }

    async void ChooseFile()
    {
        var dialog = new OpenFileDialog { Filter = Locale.Pick("Uygulama veya kısayol", "Application or shortcut") + " (*.exe, *.lnk)|*.exe;*.lnk",
            DereferenceLinks = false, Title = Locale.T("Güvendiğiniz uygulamayı seçin") };
        try
        {
            if (dialog.ShowDialog(window) != true) return;
            await SelectFile(dialog.FileName);
        }
        catch (Exception e) { Problem(e.Message); }
    }

    bool CanDrop()
    {
        return !busy && (ui.Home.IsVisible || ui.Sites.IsVisible || ui.Apps.IsVisible);
    }

    async Task SelectFile(string input)
    {
        string path = ResolveApplication(input);
        if (String.Equals(path, Exe, StringComparison.OrdinalIgnoreCase) || String.Equals(path, WindowsHost.Exe, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("JosqueDPI yerine başka bir uygulama seçin.");
        if (ui.Editor.IsVisible) { EditSite(path: path); return; }
        if (!ui.AddApp.IsEnabled) throw new IOException("Uygulama listesi okunamadı. Mevcut dosyanın üzerine yazılmadı.");
        var item = apps.FirstOrDefault(a => String.Equals(path, a.Path, StringComparison.OrdinalIgnoreCase));
        if (item == null)
        {
            item = new SavedApp {
                Path = path,
                Chromium = Regex.IsMatch(Path.GetFileName(path), @"^(chrome|msedge|brave|vivaldi|opera|discord|code)\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            };
            if (!await SaveSelection(apps.Concat(new[] { item }).ToArray(), item)) return;
        }
        else ui.AppList.SelectedItem = item;
        if (ui.Apps.IsVisible) ui.AppList.ScrollIntoView(item);
        else
        {
            if (ui.Picker.IsVisible) ResetEditor();
            ui.HomeTab.IsChecked = true;
            ui.HomeApps.UpdateLayout();
            var row = ui.HomeApps.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement;
            if (row != null) row.BringIntoView();
        }
        Feedback(item.Label + (item.Automatic ?
            Locale.Pick(" hazır. Kendi simgesinden açabilirsiniz.", " is ready. Open it normally.") :
            Locale.Pick(" kaydedildi. Kendi simgesinden açmak için otomatik yönlendirmeyi açın.", " saved. Enable automatic routing to open it from its icon.")));
    }

    internal static string ResolveApplication(string input)
    {
        if (String.Equals(Path.GetExtension(input), ".lnk", StringComparison.OrdinalIgnoreCase))
        {
            if (!Regex.IsMatch(input, @"^[A-Za-z]:\\") || input.IndexOf(':', 2) >= 0 ||
                new DriveInfo(input.Substring(0, 3)).DriveType == DriveType.Network || !File.Exists(input) ||
                (File.GetAttributes(input) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Bu bilgisayardaki bir uygulamayı veya kısayolu seçin.");
            // Never execute the link or inherit arguments supplied by it.
            input = WindowsHost.ShortcutTarget(input);
        }
        return AppProxy.CheckPath(input);
    }

    void ClearPrograms()
    {
        programRequest++;
        programs = null;
        ui.Processes.ItemsSource = null;
        ui.Scan.IsEnabled = true;
        ui.NoApps.Visibility = Visibility.Collapsed;
    }

    async void UpdatePrograms()
    {
        ShowCatalog();
        int request = ++programRequest;
        var paths = apps.Select(a => a.Path).ToArray();
        ui.Scan.IsEnabled = false;
        try
        {
            var result = await Task.Run(() => AppDiscovery.Choices(paths, Exe));
            if (closed || request != programRequest) return;
            programs = result;
            ShowPrograms();
        }
        catch (Exception e) { if (request == programRequest) Problem(e.Message); }
        finally { if (request == programRequest) ui.Scan.IsEnabled = true; }
    }

    void ShowPrograms()
    {
        if (programs == null) return;
        string query = ui.AppSearch.Text.Trim();
        var choices = programs.Where(p => query.Length == 0 ? p.Rank < 2 :
            Path.GetFileName(p.Path).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        ui.Processes.ItemsSource = choices;
        ui.NoApps.Visibility = choices.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ui.PickerScroll.ScrollToTop();
    }
}
