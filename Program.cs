using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.ServiceProcess;
using System.Windows.Forms;

[assembly: AssemblyTitle("JosqueDPI")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.7.2")]
[assembly: AssemblyProduct("JosqueDPI")]
[assembly: AssemblyCompany("Josquexecute")]
[assembly: AssemblyVersion(JosqueProxy.Version + ".0")]
[assembly: AssemblyFileVersion(JosqueProxy.Version + ".0")]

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
        if (args.Length == 1 && Setup.Installed && (args[0] == "--route-service" || args[0] == "--web-service"))
        {
            ServiceBase.Run(args[0] == "--route-service" ? (ServiceBase)new RouteService() : new WebService());
            return 0;
        }
        if (args.Length == 1 && args[0] == "--service")
        {
            ServiceBase.Run(new EngineService());
            return 0;
        }
        try
        {
            if (args.Length >= 1 && args[0] == "--manage") return Setup.Manage(args);
            if (args.Length == 3 && args[0] == "--lookup")
                return AppDiscovery.WriteResults(args[1], args[2]);
            Locale.Initialize();
            if (args.Length == 2 && (args[0] == "--app" || args[0] == "--chromium"))
                return StartApp(args);
            if (args.Length == 3 && args[2] == "--standard" && (args[0] == "--app" || args[0] == "--chromium"))
                return new AppProxy().Run(args[1], args[0] == "--chromium", "");
            if (args.Length == 0) return Setup.Installed ? Dashboard.Run() : Setup.Run();
            if (args.Length == 1 && args[0] == "--tray" && Setup.Installed) return Dashboard.Run(true);
            if (args.Length == 1 && (args[0] == "--uninstall" || args[0] == "--rollback") && Setup.Installed)
            {
                bool rollback = args[0] == "--rollback", completed = false;
                try
                {
                    completed = Setup.ExecuteElevated(rollback ? "-Action Rollback" : "-Action Uninstall");
                if (completed && (!rollback || FileVersionInfo.GetVersionInfo(WindowsHost.Exe).FileMajorPart < 4))
                    PanelStartup.Set(false);
                    return completed ? 0 : 1;
                }
                finally { if ((rollback || !completed) && File.Exists(WindowsHost.Exe)) Setup.OpenPanel(); }
            }
            return 2;
        }
        catch (Exception e)
        {
            if (e is System.ComponentModel.Win32Exception && ((System.ComponentModel.Win32Exception)e).NativeErrorCode == 1223) return 3;
            MessageBox.Show(Locale.T(e.Message), "JosqueDPI", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
