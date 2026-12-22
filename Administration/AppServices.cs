using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.ServiceProcess;
using System.Threading;
using Microsoft.Win32;

// The system service only handles address translation. TLS and DNS stay in the Local Service process.
internal static class AppServices
{
    internal const string Router = "JosqueDPIApps", Worker = "JosqueDPIWeb";
    internal const int Reload = 150;
    const string Key = @"SYSTEM\CurrentControlSet\Services\" + Router;
    static string Command(string name) { return "\"" + WindowsHost.Exe + "\" " + (name == Router ? "--route-service" : "--web-service"); }
    static string Account(string name) { return name == Router ? "LocalSystem" : @"NT AUTHORITY\LocalService"; }
    static ManagementObject Service(string name) { return WindowsHost.CheckedService(name, Command(name), Account(name)); }
    internal static int Pid(string name) { using (var svc = Service(name)) return svc == null ? 0 : Convert.ToInt32(svc["ProcessId"]); }
    internal static bool OwnProcess(int pid) { return pid > 0 && (pid == Pid(Router) || pid == Pid(Worker)); }

    static bool Running(string name)
    {
        using (var ctl = new ServiceController(name))
            return ctl.Status == ServiceControllerStatus.Running;
    }

    internal static bool Ready(AppRules rules)
    {
        if (rules == null || rules.Entries.Length == 0) return false;
        try
        {
            using (var key = Registry.LocalMachine.OpenSubKey(Key))
                return key != null && (string)key.GetValue("Applied") == AppRules.Digest(rules) && Running(Router) && Running(Worker);
        }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    internal static void Applied(AppRules rules)
    {
        using (var key = Registry.LocalMachine.OpenSubKey(Key, true))
        {
            key.DeleteValue("Handshake", false);
            key.SetValue("Applied", AppRules.Digest(rules));
        }
    }

    internal static void Publish(string state)
    {
        using (var key = Registry.LocalMachine.OpenSubKey(Key, true))
            if ((string)key.GetValue("Handshake") != state) key.SetValue("Handshake", state);
    }

    internal static string[] Handshakes(AppRules rules)
    {
        using (var key = Registry.LocalMachine.OpenSubKey(Key))
        {
            if (key == null || (string)key.GetValue("Applied") != AppRules.Digest(rules)) return new string[0];
            return ((string)key.GetValue("Handshake", "")).Split(',');
        }
    }

    static void Register(string name)
    {
        using (var existing = Service(name)) if (existing != null) return;
        WindowsHost.RegisterService(name, name == Router ? "JosqueDPI · WinDivert" : "JosqueDPI · HTTPS", Command(name), Account(name));
        if (name == Router) WindowsHost.SetRecovery(name);
    }

    static void Auto(bool active)
    {
        using (var svc = Service(Router))
        {
            if (svc == null) return;
            using (var args = svc.GetMethodParameters("ChangeStartMode"))
            {
                args["StartMode"] = active ? "Automatic" : "Manual";
                using (var result = svc.InvokeMethod("ChangeStartMode", args, null)) WindowsHost.EnsureResult(result);
            }
        }
    }

    internal static void Stop(string name)
    {
        using (var svc = Service(name))
        using (var ctl = new ServiceController(name))
        {
            if (svc == null || ctl.Status == ServiceControllerStatus.Stopped) return;
            Process current = null;
            try
            {
                int pid = Convert.ToInt32(svc["ProcessId"]);
                try { if (pid > 0) current = Process.GetProcessById(pid); }
                catch (ArgumentException) { }
                if (ctl.Status != ServiceControllerStatus.StopPending) ctl.Stop();
                ctl.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(18));
                if (current != null && !current.WaitForExit(4000)) throw new IOException("WinDivert durdurulamadı.");
            }
            finally { if (current != null) current.Dispose(); }
        }
    }

    internal static void StopAll()
    {
        Stop(Router);
        Stop(Worker);
    }

    static void Remove()
    {
        // Check both registrations before stopping or deleting either one.
        Pid(Router);
        Pid(Worker);
        StopAll();
        foreach (var name in new[] { Router, Worker })
            using (var svc = Service(name))
                if (svc != null)
                    using (var result = svc.InvokeMethod("Delete", null, null)) WindowsHost.EnsureResult(result);
        DivertDriver.RemoveFiles();
        TorBundle.RemoveFiles();
    }

    static void Activate(AppRules rules)
    {
        if (rules == null)
        {
            Remove();
            AppRules.Write(null);
            return;
        }
        if (rules.Entries.Length == 0)
        {
            StopAll();
            Auto(false);
            AppRules.Write(rules);
            return;
        }
        DivertDriver.Prepare();
        if (rules.HasTor) TorBundle.Prepare();
        FastStore.Prepare(rules);
        Register(Worker);
        Register(Router);
        AppRules.Write(rules);
        Auto(true);
        Applied(null);
        using (var ctl = new ServiceController(Router))
        {
            if (ctl.Status == ServiceControllerStatus.Running) ctl.ExecuteCommand(Reload);
            else
            {
                try
                {
                    ctl.Start();
                    ctl.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(18));
                }
                catch (System.ServiceProcess.TimeoutException e) { throw StartupError(e); }
                catch (InvalidOperationException e) { throw StartupError(e); }
            }
        }
        if (!SpinWait.SpinUntil(() => Ready(rules), TimeSpan.FromSeconds(rules.FastApps.Length == 0 ? 4 : 15)))
            throw new IOException("Uygulama yönlendirmesi hazır değil.");
        using (var ctl = new ServiceController(Worker)) ctl.ExecuteCommand(Reload);
    }

    static IOException StartupError(Exception cause)
    {
        return new IOException(Locale.Pick(
            "Uygulama hizmeti başlatılamadı. Bir oyun açıksa oyunu kapatıp tekrar deneyin. Güvenlik yazılımını açık bırakın. ",
            "App routing could not start. If a game is running, close the game and try again. Leave security software on. ") +
            cause.GetBaseException().Message, cause);
    }

    internal static void ChangeRules(string expected, AppRules next, string import = null)
    {
        InstallFiles.RequireProtected(WindowsHost.DirectoryPath);
        InstallFiles.RequireProtected(WindowsHost.Data);
        var saved = AppRules.Read();
        Pid(Router);
        Pid(Worker);
        if (!String.Equals(AppRules.Digest(saved), expected, StringComparison.Ordinal))
            throw new InvalidOperationException("Ayarlar değişti. Paneli yeniden açın.");
        if (saved != null && next != null && saved.Account != next.Account)
            throw new InvalidOperationException("Otomatik yönlendirme başka bir kullanıcıya ait.");
        try
        {
            FastStore.Import(saved, next, import);
            Activate(next);
        }
        catch (Exception error)
        {
            try { Activate(saved); FastStore.Retain(saved); }
            catch (Exception recovery) { throw new IOException(error.Message + " " + recovery.Message, error); }
            throw;
        }
        FastStore.Retain(next);
    }

    internal static void Restore(AppRules rules) { Activate(rules); }

    internal static int StartWeb(string table)
    {
        Stop(Worker);
        using (var ctl = new ServiceController(Worker))
        {
            if (Pid(Worker) != 0) throw new IOException();
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port;
            try { port = ((IPEndPoint)probe.LocalEndpoint).Port; }
            finally { probe.Stop(); }
            ctl.Start(new string[] { table, port.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            ctl.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(12));
            int pid = Pid(Worker);
            if (pid <= 0 || SocketOwner.Find(new IPEndPoint(IPAddress.Loopback, port), null) != pid ||
                (Socket.OSSupportsIPv6 && SocketOwner.Find(new IPEndPoint(IPAddress.IPv6Loopback, port), null) != pid))
                throw new IOException("HTTPS yardımcısı dinleme doğrulamasından geçemedi.");
            return port;
        }
    }

    internal static bool WebRunning { get { return Running(Worker); } }
}

internal sealed class WebService : ServiceBase
{
    RouteTable table;
    readonly CountryExits exits = new CountryExits();
    internal WebService() { ServiceName = AppServices.Worker; AutoLog = false; }

    protected override void OnStart(string[] args)
    {
        int port;
        if (args.Length != 2 || !Int32.TryParse(args[1], out port)) throw new InvalidDataException();
        table = new RouteTable(args[0]);
        try { JosqueProxy.StartAutomatic(port, table, exits.Connect); }
        catch { table.Dispose(); throw; }
    }

    protected override void OnCustomCommand(int command)
    {
        if (command != AppServices.Reload) return;
        try { exits.Retain(AppRules.Read()); }
        catch (Exception) { exits.Retain(null); }
    }

    protected override void OnStop()
    {
        JosqueProxy.Stop();
        exits.Dispose();
        table.Dispose();
    }
}

internal sealed class RouteService : ServiceBase
{
    readonly object gate = new object();
    volatile AppRules rules;
    PacketRouter router;
    PacketRouter.FastRouter fast;
    RouteTable table;
    Timer health;

    internal RouteService() { ServiceName = AppServices.Router; AutoLog = false; }

    void LoadRules()
    {
        var next = AppRules.Read();
        if (next == null || next.Entries.Length == 0) throw new InvalidDataException();
        bool same = rules != null && rules.Account == next.Account && next.ActiveFast.SequenceEqual(rules.ActiveFast) &&
            next.Guarded.SequenceEqual(rules.Guarded);
        if (!same || (fast != null && fast.Failed))
        {
            var replacement = next.ActiveFast.Length == 0 && next.Guarded.Length == 0 ? null : new PacketRouter.FastRouter(next);
            if (fast != null) fast.Dispose();
            fast = replacement;
        }
        rules = next;
    }

    protected override void OnStart(string[] args)
    {
        lock (gate)
        {
            try
            {
                DivertDriver.Load();
                LoadRules();
                table = new RouteTable();
                int port = AppServices.StartWeb(table.Name);
                router = new PacketRouter(table, port, pid => rules.Route(pid));
                AppServices.Applied(rules);
                health = new Timer(Verify, null, 200, 2000);
            }
            catch { Shutdown(); throw; }
        }
    }

    void Verify(object state)
    {
        if (!Monitor.TryEnter(gate)) return;
        try
        {
            if (router == null) return;
            try
            {
                if (!router.Failed && AppServices.WebRunning)
                {
                    if (fast != null)
                    {
                        if (fast.Failed) { AppServices.Applied(null); LoadRules(); AppServices.Applied(rules); }
                        // A tunnel or a status write must not remove the active packet filter.
                        try
                        {
                            fast.Check();
                            AppServices.Publish(String.Join(",", rules.ActiveFast.Select(fast.Status)));
                        }
                        catch (Exception)
                        {
                            try { AppServices.Publish(""); } catch (Exception) { }
                        }
                    }
                    return;
                }
            }
            catch (Exception) { }
            // Closing the handle restores normal network access. SCM can then restart the pair.
            try { Shutdown(); } finally { Environment.Exit(1); }
        }
        finally { Monitor.Exit(gate); }
    }

    protected override void OnCustomCommand(int command)
    {
        if (command != AppServices.Reload) return;
        lock (gate)
        {
            if (router == null) return;
            try { LoadRules(); AppServices.Applied(rules); }
            catch (Exception) { AppServices.Applied(null); }
        }
    }

    void Shutdown()
    {
        if (health != null) health.Dispose();
        try
        {
            if (fast != null) { fast.Dispose(); fast = null; }
            if (router == null) return;
            router.Dispose();
            DivertDriver.StopIfIdle();
        }
        finally
        {
            router = null;
            AppServices.Stop(AppServices.Worker);
            if (table != null) table.Dispose();
        }
    }

    protected override void OnStop() { lock (gate) Shutdown(); }
}
