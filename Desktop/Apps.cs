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
        public bool Chromium { get; set; }
    }

    SavedApp[] apps = new SavedApp[0];
    SavedApp CurrentApp { get { return ui.AppList.SelectedItem as SavedApp; } }
    AppChoice[] programs;
    int programRequest;

    void InitializeApps()
    {
        window.AllowDrop = true;
        window.PreviewDragOver += delegate(object sender, DragEventArgs e) {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop, false)) return;
            e.Effects = CanDrop() && (e.AllowedEffects & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        window.PreviewDrop += delegate(object sender, DragEventArgs e) {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop, false)) return;
            e.Handled = true;
            if (!CanDrop()) return;
            try
            {
                var paths = e.Data.GetData(DataFormats.FileDrop, false) as string[];
                if (paths == null || paths.Length != 1) throw new ArgumentException("Her seferinde bir uygulama seçin.");
                SelectFile(paths[0], ui.Apps.Visibility != Visibility.Visible);
            }
            catch (Exception error) { Problem(error.Message); }
        };
        ui.AppList.SelectionChanged += delegate { UpdateAppSelection(); };
        ui.Scan.Click += delegate { UpdatePrograms(); };
        ui.AppSearch.TextChanged += delegate { ShowPrograms(); };
        ui.Processes.AddHandler(Button.ClickEvent, new RoutedEventHandler(delegate(object sender, RoutedEventArgs e) {
            var row = e.OriginalSource as Button;
            if (row != null && row.DataContext is AppChoice) EditSite(path: ((AppChoice)row.DataContext).Path);
        }));
        ui.ChooseExe.Click += delegate { ChooseFile(true); };
        ui.AddApp.Click += delegate { ChooseFile(false); };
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
        ui.ForgetApp.Click += delegate {
            if (CurrentApp == null) return;
            try
            {
                SaveApps(apps.Where(a => a != CurrentApp).ToArray(), null);
                Feedback("Listeden çıkarıldı. Uygulama dosyası korundu.");
            }
            catch (Exception e) { Problem(e.Message); }
        };
        ui.Launch.Click += delegate {
            if (CurrentApp == null) return;
            try
            {
                string option = CurrentApp.Chromium ? "--chromium" : "--app";
                string path = AppProxy.CheckPath(CurrentApp.Path);
                using (Process.Start(new ProcessStartInfo(Exe, option + " \"" + path + "\"") {
                    WorkingDirectory = Root, UseShellExecute = false
                })) { }
                Feedback("Başlatma isteği gönderildi. Kullanılan proxy desteği uygulamaya bağlıdır.");
            }
            catch (Exception e) { Problem(e.Message); }
        };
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
    }

    void UpdateAppSelection()
    {
        var item = CurrentApp;
        ui.Launch.IsEnabled = ui.ForgetApp.IsEnabled = ui.Chromium.IsEnabled = ui.MakeGlobal.IsEnabled = item != null;
        ui.Chromium.IsChecked = item != null && item.Chromium;
        ui.ExePath.Text = item == null ? "" : item.Path;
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

    void ChooseFile(bool global)
    {
        var dialog = new OpenFileDialog { Filter = Locale.Pick("Uygulama veya kısayol", "Application or shortcut") + " (*.exe, *.lnk)|*.exe;*.lnk",
            DereferenceLinks = false, Title = Locale.T("Güvendiğiniz uygulamayı seçin") };
        try
        {
            if (dialog.ShowDialog(window) != true) return;
            SelectFile(dialog.FileName, global);
        }
        catch (Exception e) { Problem(e.Message); }
    }

    bool CanDrop()
    {
        return !busy && (ui.Home.IsVisible || ui.Sites.IsVisible || ui.Apps.IsVisible);
    }

    void SelectFile(string input, bool global)
    {
        string path = ResolveApplication(input);
        if (String.Equals(path, Exe, StringComparison.OrdinalIgnoreCase) || String.Equals(path, WindowsHost.Exe, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("JosqueDPI yerine başka bir uygulama seçin.");
        if (global) { EditSite(path: path); return; }
        if (!ui.AddApp.IsEnabled) throw new IOException("Uygulama listesi okunamadı. Mevcut dosyanın üzerine yazılmadı.");
        if (apps.Any(a => String.Equals(path, a.Path, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Bu dosya zaten listede.");
        var item = new SavedApp {
            Path = path,
            Chromium = Regex.IsMatch(Path.GetFileName(path), @"^(chrome|msedge|brave|vivaldi|opera|discord|code)\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
        };
        SaveApps(apps.Concat(new[] { item }).ToArray(), item);
        Feedback("Uygulama eklendi. Hazır olduğunuzda Başlat düğmesini kullanın.");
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
