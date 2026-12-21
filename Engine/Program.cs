using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.ServiceProcess;
using System.Windows.Forms;

[assembly: AssemblyTitle("JosqueDPI")]
[assembly: AssemblyProduct("JosqueDPI")]
[assembly: AssemblyCompany("Josquexecute")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

sealed class EngineService : ServiceBase
{
    public EngineService() { ServiceName = "JosqueDPI"; AutoLog = false; }
    protected override void OnStart(string[] args)
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "JosqueDPI");
        Settings settings = Settings.Parse(File.ReadAllText(Path.Combine(dir, "settings.json")));
        if (!settings.Active) throw new InvalidOperationException("Yönlendirme kapalı.");
        JosqueProxy.Start(settings, Path.Combine(dir, "Engine", "service.log"), null);
    }
    protected override void OnStop() { JosqueProxy.Stop(); }
}

static class Program
{
    static int StartApp(string[] args)
    {
        var path = AppProxy.CheckPath(args[1]);
        bool elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        if (!elevated) return new AppProxy().Run(path, args[0] == "--chromium", "");
        string self = Application.ExecutablePath;
        string command = "\"" + self + "\" " + args[0] + " \"" + path + "\" --standard";
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "runas.exe"),
            "/trustlevel:0x20000 \"" + command.Replace("\"", "\\\"") + "\"");
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.WorkingDirectory = Environment.SystemDirectory;
        using (var run = Process.Start(info))
        {
            run.WaitForExit();
            if (run.ExitCode != 0) throw new InvalidOperationException("Windows sınırlı kullanıcı oturumunu başlatamadı. Uygulama açılmadı.");
        }
        return 0;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--service")
        {
            ServiceBase.Run(new EngineService());
            return 0;
        }
        try
        {
            if (args.Length == 2 && (args[0] == "--app" || args[0] == "--chromium"))
                return StartApp(args);
            if (args.Length == 3 && args[2] == "--standard" && (args[0] == "--app" || args[0] == "--chromium"))
                return new AppProxy().Run(args[1], args[0] == "--chromium", "");
            bool uninstall = args.Length == 1 && args[0] == "--uninstall";
            if (args.Length > 0 && !uninstall) return 2;
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var info = new ProcessStartInfo(ps, "-NoLogo -NoProfile -STA -File \"" +
                Path.Combine(folder, uninstall ? "Manage.ps1" : "JosqueDPI.ps1") + "\"" +
                (uninstall ? " -Action Uninstall -ConfirmRemoval" : ""));
            info.WorkingDirectory = Environment.SystemDirectory;
            info.WindowStyle = ProcessWindowStyle.Hidden;
            info.UseShellExecute = uninstall;
            info.CreateNoWindow = true;
            if (uninstall) info.Verb = "runas";
            Process.Start(info);
            return 0;
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, "JosqueDPI", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
