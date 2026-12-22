using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

internal static class Maintenance
{
    sealed class SocksTest : MemoryStream
    {
        internal readonly MemoryStream Output = new MemoryStream();
        internal SocksTest(byte[] reply) : base(reply) { }
        public override void Write(byte[] buffer, int offset, int count) { Output.Write(buffer, offset, count); }
        protected override void Dispose(bool disposing) { if (disposing) Output.Dispose(); base.Dispose(disposing); }
    }
    sealed class SystemFixture : ISystemHost
    {
        internal DnsRule Owned;
        internal DnsRule Foreign = new DnsRule { Name = "VPN", Zones = new[] { ".office.internal" }, Servers = new[] { "192.0.2.1" } };
        internal DnsRule Effective;
        internal string Fail, FailDuringRecovery;
        internal string Registration;
        internal int Stops;
        public bool InUse { get; set; }
        public bool Running { get; private set; }
        public bool Exists { get; private set; }
        void Step(string name)
        {
            if (Fail != name) return;
            Fail = FailDuringRecovery;
            FailDuringRecovery = null;
            throw new IOException("fault-" + name);
        }
        public void CheckInstall(bool existing, Change change) { Step("busy"); }
        public void CheckPorts() { Step("ports"); }
        public void CreateService() { Step("create"); Exists = true; }
        public void DeleteService() { Step("delete"); Exists = false; }
        public void RunService(bool active)
        {
            if (!Exists) throw new InvalidOperationException("service missing");
            Step(active ? "start" : "stop");
            if (!active && Running) Stops++;
            Running = active;
        }
        public void Register(string version) { Registration = version; Step("register"); }
        public DnsRule[] Rules(bool effective)
        {
            return new[] { Foreign, Owned, effective ? Effective : null }.Where(r => r != null).ToArray();
        }
        public void SetRule(DnsRule expected, string[] zones)
        {
            Check(expected == Owned, "touching foreign DNS");
            Owned = zones == null ? null : new DnsRule { Name = "owned", Zones = zones, Owned = true, Servers = new[] { JosqueRoutes.Address } };
            Step("dns");
        }
        public void Verify(Settings cfg)
        {
            Step("verify");
            Check(Exists && cfg.Active == Running && (Running ? Owned != null && Owned.Matches(cfg.Namespaces()) : Owned == null), "service and rules");
        }
    }

    static int total;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL " + name);
        total++;
    }
    static void Reject(Action action, string reason)
    {
        try { action(); }
        catch (Exception e) { Check(e.Message.Contains(reason), reason + ": " + e.Message); return; }
        throw new Exception("Accepted " + reason);
    }
    static void Run()
    {
        var entries = AppRules.ForUser(new[] { @"C:\Test\Brave.exe", @"C:\Test\Other.exe" });
        var old = entries.ToBytes();
        Check(!Encoding.UTF8.GetString(old).Contains("Countries") && entries.Country(@"C:\Test\Other.exe")==0,
            "existing automatic list stays local");
        entries.SetCountry(@"C:\TEST\brave.exe", 1);
        var parsed = AppRules.Parse(entries.ToBytes());
        Check(parsed.NeedsConsent(null) && parsed.NeedsConsent(AppRules.Parse(old)) && !parsed.NeedsConsent(entries),
            "separate consent required to enable Tor");
        Check(parsed.Country(@"C:\Test\Brave.exe")==1 && parsed.Country(@"C:\Test\Other.exe")==0 &&
            parsed.Country(@"C:\Test\not-saved.exe")==-1, "select by path");
        entries.SetCountry(@"C:\Test\Brave.exe", 0);
        Check(old.SequenceEqual(entries.ToBytes()), "restore exact legacy rules");
        foreach (string invalid in new[] { "", "00", "01a", "77", "1", "8x" })
        {
            entries.Countries = invalid;
            try { AppRules.Parse(entries.ToBytes()); throw new Exception("Invalid country accepted"); }
            catch (InvalidDataException) { Check(true, "invalid country rejected"); }
        }
        Check(CountryExits.Arguments(1, 65520, @"C:\Test App").Contains("--ExitNodes {nl}"), "country selection");
        byte[] name = Encoding.ASCII.GetBytes("example.com");
        var reply = new byte[] {5,0,5,0,0,1,127,0,0,1,1,187};
        using (var wire = new SocksTest(reply))
        {
            CountryExits.Handshake(wire, "example.com");
            Check(wire.Output.ToArray().SequenceEqual(new byte[]{5,1,0,5,1,0,3,11}.Concat(name).Concat(new byte[]{1,187})),
                "remote DNS and HTTPS port");
        }
        foreach (byte[] failure in new[] { new byte[]{5,255}, new byte[]{5,0,5,5}, reply.Take(9).ToArray() })
        {
            try { using(var wire = new SocksTest(failure)) CountryExits.Handshake(wire,"example.com"); throw new Exception("Invalid exit"); }
            catch (IOException) { Check(true, "broken SOCKS response fails closed"); }
        }
        string panel = "\"" + WindowsHost.Exe + "\"";
        string proxy = panel + " --chromium \"C:\\Örnek Program\\brave.exe\" --standard";
        Check(WindowsHost.KeepManualProxy(Change.Install, proxy) &&
              WindowsHost.KeepManualProxy(Change.Install, panel + " --app \"D:\\my app.EXE\""), "manual proxy survives update");
        Check(!WindowsHost.KeepManualProxy(Change.Install, panel) &&
              !WindowsHost.KeepManualProxy(Change.Install, proxy + " --manage") &&
              !WindowsHost.KeepManualProxy(Change.Install, panel + " --lookup") &&
              !WindowsHost.KeepManualProxy(Change.Uninstall, proxy) &&
              !WindowsHost.KeepManualProxy(Change.Rollback, proxy), "other install locks preserved");
        string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", ".local", "maintenance-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string source = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, InstallFiles.App);
        var files = new InstallFiles(Path.Combine(folder, "Program"), Path.Combine(folder, "Data"), Path.Combine(folder, "hosts"), source);
        var host = new SystemFixture();
        var deployment = new Deployment(files, host);
        Action<Change> change = op => deployment.Execute(op, true, false, false, null, null);
        var original = Encoding.UTF8.GetBytes("127.0.0.1 localhost\r\n# ağ testi\n192.0.2.4 secure.example.org");
        File.WriteAllBytes(files.Hosts, original);
        Reject(() => deployment.Execute(Change.Install, false, false, false, null, null), "onaylayın");
        host.Effective = new DnsRule { Zones = new[] { ".discord.com" }, Servers = new[] { "192.0.2.45" } };
        Reject(() => change(Change.Install), "çakışıyor");
        Check(!Directory.Exists(files.Data), "preflight writes");
        host.Effective = null;
        foreach (string stage in new[] { "ports", "create", "start", "dns", "verify", "register" })
        {
            host.Fail = stage;
            Reject(() => change(Change.Install), "fault-" + stage);
            Check(!host.Exists && !host.Running && host.Registration == null && !Directory.Exists(files.Root) &&
                !File.Exists(files.SettingsFile) && host.Owned == null, "first install recovery " + stage);
        }
        change(Change.Install);
        byte[] saved = File.ReadAllBytes(files.SettingsFile);
        var config = Settings.Parse(Encoding.UTF8.GetString(saved));
        Check(config.Active && config.Discord && !config.Roblox.HasValue && !config.Hosts && config.Sites.Length == 0, "fresh profile");
        Console.WriteLine("PASS  Fresh install, consent, VPN policy and six install failure points");
        string exe = Path.Combine(files.Root, InstallFiles.App);
        string version = InstallFiles.VersionIn(files.Root);
        var oldExe = File.ReadAllBytes(exe);
        using (var reader = File.OpenRead(exe))
        using (var release = new System.Threading.Timer(_ => reader.Close(), null, 15, System.Threading.Timeout.Infinite))
            files.Write(exe, oldExe);
        Check(File.ReadAllBytes(exe).SequenceEqual(oldExe), "short-lived installer read lock");
        config.Roblox = true;
        config.Hosts = true;
        string expected = InstallFiles.Hash(saved);
        int stops = host.Stops;
        Action<bool> apply = allow => deployment.Execute(Change.Apply, false, allow, false, Convert.ToBase64String(Encoding.UTF8.GetBytes(config.ToJson())), expected);
        Reject(() => apply(false), "ayrıca onay");
        Reject(() => deployment.Execute(Change.Apply, false, true, false, "", "stale"), "başka bir pencerede");
        host.Foreign.Zones = new[] { "www.roblox.com" };
        Reject(() => apply(true), "çakışıyor");
        Check(host.Stops == stops, "preflight disrupted service");
        host.Foreign.Zones = new[] { ".office.internal" };
        foreach (string stage in new[] { "stop", "start", "dns", "verify" })
        {
            host.Fail = stage;
            Reject(() => apply(true), "fault-" + stage);
            Check(host.Running && host.Registration == version && File.ReadAllBytes(files.SettingsFile).SequenceEqual(saved)
                && File.ReadAllBytes(files.Hosts).SequenceEqual(original) && !host.Owned.Zones.Contains("roblox.com"), "apply recovery " + stage);
        }
        apply(true);
        Check(host.Owned.Zones.Contains("roblox.com") && File.ReadAllText(files.Hosts).Contains("roblox.com"), "custom hosts permission");
        saved = File.ReadAllBytes(files.SettingsFile);
        host.Owned = null;
        change(Change.Repair);
        Check(host.Owned != null && host.Running, "repaired rule");
        var owned = host.Owned;
        host.Owned = new DnsRule { Owned = true, Zones = owned.Zones, Servers = new[] { "192.0.2.9" } };
        Reject(() => change(Change.Repair), "dışarıdan");
        host.Owned = owned;
        Console.WriteLine("PASS  Stale settings, hosts consent, dropped DNS rule repair, foreign rule guard and apply recovery");

        host.InUse = true;
        stops = host.Stops;
        change(Change.Install);
        Check(host.Stops == stops && File.ReadAllBytes(files.SettingsFile).SequenceEqual(saved), "uninterrupted update");
        host.InUse = false;
        string copy = files.SaveCopy();
        files.SelectPrevious(copy);
        byte[] doc = File.ReadAllBytes(Path.Combine(copy, "LICENSE"));
        File.AppendAllText(Path.Combine(copy, "LICENSE"), "tamper");
        Reject(() => change(Change.Rollback), "doğrulanamadı");
        Check(host.Stops == stops, "invalid backup interrupted live connections");
        File.WriteAllBytes(Path.Combine(copy, "LICENSE"), doc);
        File.AppendAllText(Path.Combine(files.Root, "LICENSE"), "newer");
        host.Fail = "register";
        Reject(() => change(Change.Rollback), "fault-register");
        Check(File.Exists(files.Pointer) && File.ReadAllText(Path.Combine(files.Root, "LICENSE")).EndsWith("newer"), "rollback of failed restore");
        change(Change.Rollback);
        Check(!File.Exists(files.Pointer) && File.ReadAllBytes(Path.Combine(files.Root, "LICENSE")).SequenceEqual(doc), "restore documents");
        Check(File.ReadAllBytes(exe).SequenceEqual(oldExe) && File.ReadAllBytes(files.SettingsFile).SequenceEqual(saved), "restore app and preserve settings");
        foreach (string stage in new[] { "dns", "register", "delete" })
        {
            host.Fail = stage;
            Reject(() => change(Change.Uninstall), "fault-" + stage);
            Check(host.Exists && host.Running && host.Registration == version && File.ReadAllBytes(files.SettingsFile).SequenceEqual(saved) &&
                File.ReadAllBytes(exe).SequenceEqual(oldExe) && File.ReadAllText(files.Hosts).Contains("roblox.com"), "uninstall recovery " + stage);
        }
        host.Fail = "delete";
        host.FailDuringRecovery = "register";
        Reject(() => change(Change.Uninstall), "Geri alma tamamlanamadı");
        Check(host.Exists && host.Running && host.Owned != null && host.Owned.Matches(config.Namespaces()) &&
            File.ReadAllBytes(files.SettingsFile).SequenceEqual(saved), "registration error must not block network recovery");
        change(Change.Uninstall);
        Check(!host.Exists && host.Owned == null && !Directory.Exists(files.Root) && !File.Exists(files.SettingsFile) &&
            File.ReadAllBytes(files.Hosts).SequenceEqual(original) && host.Foreign.Zones[0] == ".office.internal", "uninstall");
        host.Foreign = null;
        change(Change.Install);
        Check(host.Running && host.Owned.Matches(Settings.NewInstallation(true, false).Namespaces()), "first DNS rule on a clean machine");
        change(Change.Uninstall);
        Check(!host.Exists && host.Rules(false).Length == 0, "empty DNS rules after uninstall");
        deployment.Execute(Change.Install, true, false, true, null, null);
        Check(host.Exists && !host.Running && host.Owned == null, "paused installation");
        change(Change.Uninstall);
        Console.WriteLine("PASS  In-use update, backup integrity, rollback, uninstall recovery and paused installation");
    }

    [STAThread]
    public static int Main()
    {
        try { Run(); Console.WriteLine("PASS  " + total + " maintenance checks (isolated Windows state)"); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
