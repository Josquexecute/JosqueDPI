using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

internal sealed class Setup
{
    internal readonly Window Window;
    internal readonly View Ui;
    internal static readonly string Self = typeof(Setup).Assembly.Location;
    internal static bool Installed { get { return String.Equals(Self, WindowsHost.Exe, StringComparison.OrdinalIgnoreCase); } }
    bool busy, switchLanguage;
    readonly bool update;

    internal Setup(bool update)
    {
        this.update = update;
        Window = Locale.Window();
        Ui = new View(Window);
        Window.Title = Locale.Pick("JosqueDPI kurulumu", "JosqueDPI setup");
        Window.Icon = new System.Windows.Media.DrawingImage(((System.Windows.Media.DrawingBrush)Window.FindResource("Mark")).Drawing);
        var area = SystemParameters.WorkArea;
        Window.MinWidth = Math.Min(540, area.Width);
        Window.MinHeight = Math.Min(470, area.Height);
        Window.Width = Math.Min(744, area.Width);
        Window.Height = Math.Min(732, area.Height);
        Ui.Shell.Visibility = Visibility.Collapsed;
        Ui.SetupView.Visibility = Visibility.Visible;
        Ui.TermsText.Text = Encoding.UTF8.GetString(Locale.Resource(Locale.Pick("KULLANIM-KOSULLARI.txt", "TERMS.en.txt"))).TrimStart('\uFEFF');
        Ui.SetupPath.Text = (update ? Locale.Pick("Güncelleme tercihlerinizi korur.", "The update keeps your preferences.") :
            Locale.Pick("Discord hazır gelir. Diğer uygulamaları daha sonra ekleyebilirsiniz.", "Discord is included. You can add other apps later.")) +
            Environment.NewLine + WindowsHost.DirectoryPath;
        if (update)
        {
            Ui.InstallNow.Content = Locale.Pick("Güncelle", "Update");
            Ui.SetupAuto.Visibility = Ui.SetupAdvanced.Visibility = Visibility.Collapsed;
        }
        Ui.SetupVersion.Text = JosqueProxy.Version;
        Ui.SetupLanguage.Content = Locale.Pick("English", "Türkçe");
        Ui.SetupLanguage.Click += delegate {
            Locale.English = !Locale.English;
            switchLanguage = true;
            Window.Close();
        };
        Ui.CancelSetup.Click += delegate { Window.Close(); };
        Ui.InstallNow.Click += delegate { Install(); };
        Window.Closing += delegate(object sender, CancelEventArgs e) { e.Cancel = busy; };
    }

    internal static int Run()
    {
        CheckPlatform();
        bool update = File.Exists(WindowsHost.Exe);
        bool useHosts = false, start = true;
        bool tray = true;
        if (update)
        {
            try
            {
                tray = PanelStartup.Enabled || (FileVersionInfo.GetVersionInfo(WindowsHost.Exe).FileMajorPart < 4 &&
                    Settings.Parse(File.ReadAllText(Path.Combine(WindowsHost.Data, "settings.json"))).Active);
            }
            catch (Exception) { tray = false; }
        }
        while (true)
        {
            var setup = new Setup(update);
            setup.Ui.SetupAuto.IsChecked = start;
            setup.Ui.SetupTray.IsChecked = tray;
            setup.Ui.SetupHosts.IsChecked = useHosts;
            setup.Window.ShowDialog();
            if (!setup.switchLanguage) return 0;
            useHosts = setup.Ui.SetupHosts.IsChecked == true;
            start = setup.Ui.SetupAuto.IsChecked == true;
            tray = setup.Ui.SetupTray.IsChecked == true;
        }
    }

    static void CheckPlatform()
    {
        if (Environment.OSVersion.Version.Build < 17763 || Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
            throw new PlatformNotSupportedException(Locale.Pick("Windows 10 1809 veya daha yeni bir sürüm gerekiyor.", "Windows 10 version 1809 or later is required."));
    }

    async void Install()
    {
        if (busy || Ui.Agree.IsChecked != true) return;
        busy = true;
        Window.Cursor = Cursors.Wait;
        Ui.SetupView.IsEnabled = false;
        Ui.SetupHint.Text = Locale.Pick("Kurulum kontrol ediliyor…", "Checking installation…");
        bool complete = false;
        try
        {
            string options = "-Action Install -AcceptTerms";
            if (!update && Ui.SetupHosts.IsChecked == true) options += " -UseHosts";
            if (!update && Ui.SetupAuto.IsChecked != true) options += " -StartPaused";
            complete = await Task.Run(() => ExecuteElevated(options));
        }
        catch (Win32Exception e) { if (e.NativeErrorCode != 1223) Alert(e); }
        catch (Exception e) { Alert(e); }
        finally
        {
            busy = false;
            Window.Cursor = null;
            Ui.SetupView.IsEnabled = true;
            Ui.SetupHint.Text = Locale.Pick("Kurulum için yönetici izni gerekir.", "Administrator permission is required.");
        }
        if (!complete) return;
        try { PanelStartup.Set(Ui.SetupTray.IsChecked == true); }
        catch (Exception e) { Alert(e); }
        try { Locale.Choose(Locale.English); }
        catch (Exception e) { Alert(e); }
        try { OpenPanel(); }
        catch (Exception e) { Alert(e); }
        Window.Close();
    }

    internal static void OpenPanel()
    {
        using (Process.Start(new ProcessStartInfo(WindowsHost.Exe) {
            WorkingDirectory = WindowsHost.DirectoryPath, UseShellExecute = false
        })) { }
    }

    static void Alert(Exception e)
    {
        MessageBox.Show(Locale.T(e.Message), "JosqueDPI", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    internal static Process Elevate(string options)
    {
        string args = "--manage " + Locale.Pick("tr ", "en ") + options;
        if (args.Length > 32000) throw new InvalidOperationException("Profil listesi çok uzun. Daha az alan adı kullanın.");
        var process = Process.Start(new ProcessStartInfo(Self, args) {
            WorkingDirectory = Environment.SystemDirectory, UseShellExecute = true, Verb = "runas"
        });
        if (process == null) throw new InvalidOperationException(Locale.Pick(
            "Windows yönetici işlemini başlatamadı. Kurucuyu yeniden açın.",
            "Windows could not start the administrator process. Reopen the installer."));
        return process;
    }

    internal static bool ExecuteElevated(string options)
    {
        using (var process = Elevate(options))
        {
            process.WaitForExit();
            return process.ExitCode == 0;
        }
    }

    internal static int Manage(string[] args)
    {
        CheckPlatform();
        if (args.Length < 4 || (args[1] != "tr" && args[1] != "en") || args[2] != "-Action") return 2;
        Locale.English = args[1] == "en";
        if (args[3] == "AutoApps")
        {
            if (!Installed || args.Length < 9 || args.Length > 11 || args[4] != "-Expected" || args[6] != "-Applications" || args[8] != "-AcceptDriver" ||
                !new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) return 2;
            var next = args[7] == "off" ? null : AppRules.Parse(Convert.FromBase64String(args[7]));
            if (args.Length == 10 && args[9] != "-AcceptTor") return 2;
            if (args.Length == 11 && args[9] != "-AcceptFast") return 2;
            if (next != null && next.Countries != null && args.Length != 10)
            {
                var saved = AppRules.Read();
                if (next.NeedsConsent(saved)) return 2;
            }
            Deployment.Exclusive(() => AppServices.ChangeRules(args[5], next, args.Length == 11 ? args[10] : null));
            return 0;
        }
        Change change;
        if (!Enum.TryParse(args[3], out change) || args[3] != change.ToString() || !Enum.IsDefined(typeof(Change), change)) return 2;
        if (change != Change.Install && !Installed) return 2;
        var admin = new WindowsPrincipal(WindowsIdentity.GetCurrent());
        if (!admin.IsInRole(WindowsBuiltInRole.Administrator)) throw new UnauthorizedAccessException("Bu işlem yönetici izni gerektirir.");
        string expected = null, encoded = null;
        if (change == Change.Apply)
        {
            if ((args.Length != 8 && (args.Length != 9 || args[8] != "-UseHosts")) || args[4] != "-Expected" ||
                args[5].Length != 64 || args[6] != "-Configuration") return 2;
            expected = args[5];
            encoded = args[7];
        }
        else if (change == Change.Install)
        {
            if (args.Length < 5 || args[4] != "-AcceptTerms" || args.Skip(5).Any(a => a != "-StartPaused" && a != "-UseHosts")) return 2;
        }
        else if (change == Change.Uninstall || change == Change.Rollback)
        {
            string question = change == Change.Uninstall ?
                Locale.Pick("JosqueDPI ve kendi yönlendirme kuralları kaldırılsın mı? Yedekleriniz korunur.", "Remove JosqueDPI and its routing rules? Your backups will be kept.") :
                Locale.Pick("Önceki sürüme dönülsün mü? Tercihleriniz korunur. Açık bağlantılar kısa süre kesilebilir.", "Restore the previous version? Preferences will be kept. Active connections may be interrupted.");
            if (MessageBox.Show(question, "JosqueDPI", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return 3;
        }
        else if (args.Length != 4) return 2;
        var files = new InstallFiles(WindowsHost.DirectoryPath, WindowsHost.Data, Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts"), Self);
        var deployment = new Deployment(files, new WindowsHost());
        deployment.Execute(change, args.Contains("-AcceptTerms"), args.Contains("-UseHosts"), args.Contains("-StartPaused"), encoded, expected);
        return 0;
    }
}
