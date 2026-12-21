using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;
using Microsoft.Win32;

internal interface ISystemHost
{
    bool Exists { get; }
    bool Running { get; }
    bool InUse { get; }
    void CheckPorts();
    void CheckInstall(bool existing, Change change);
    void CreateService();
    void DeleteService();
    void RunService(bool active);
    void Register(string version);
    DnsRule[] Rules(bool effective);
    void SetRule(DnsRule expected, string[] zones);
    void Verify(Settings settings);
}

internal sealed class WindowsHost : ISystemHost
{
    const string Name = "JosqueDPI", User = @"NT AUTHORITY\LocalService";
    const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\JosqueDPI";
    internal static readonly string DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Name);
    internal static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Name);
    internal static readonly string Exe = Path.Combine(DirectoryPath, "JosqueDPI.exe");
    static readonly string Command = "\"" + Exe + "\" --service";
    static readonly string Link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Name + ".lnk");

    static ManagementObject Service()
    {
        return CheckedService(Name, Command, User);
    }

    internal static ManagementObject CheckedService(string name, string command, string account)
    {
        var svc = new ManagementObject(@"Win32_Service.Name='" + name + "'");
        try
        {
            svc.Get();
            if (!String.Equals((string)svc["PathName"], command, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals((string)svc["StartName"], account, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Aynı isimde farklı bir hizmet var. İşlem yapılmadı.");
            return svc;
        }
        catch (ManagementException e) { svc.Dispose(); if (e.ErrorCode != ManagementStatus.NotFound) throw; return null; }
        catch { svc.Dispose(); throw; }
    }

    public bool Exists { get { using (var s = Service()) return s != null; } }
    public bool Running { get { using (var s = Service()) return s != null && (string)s["State"] == "Running"; } }

    internal static string[] ActiveTunnels()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up) continue;
            string n = (adapter.Name + " " + adapter.Description).ToLowerInvariant();
            if (adapter.Name == "wt0" || n.Contains("netbird")) names.Add("NetBird");
            else if (n.Contains("wireguard") || n.Contains("wintun")) names.Add("WireGuard / Wintun");
            else if (n.Contains("wiresock")) names.Add("WireSock");
            else if (n.Contains("tailscale")) names.Add("Tailscale");
            else if (n.Contains("vpn") || n.Contains("tap-windows") || adapter.NetworkInterfaceType == NetworkInterfaceType.Ppp ||
                adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel) names.Add("VPN");
        }
        return names.ToArray();
    }

    // The manual proxy only waits for its own app and never writes installation state.
    // Preserve its open connections while replacing the EXE, just like the running site service.
    internal static bool KeepManualProxy(Change change, string command)
    {
        if (change != Change.Install) return false;
        string prefix = "\"" + Exe + "\" ";
        if (!command.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        return System.Text.RegularExpressions.Regex.IsMatch(command.Substring(prefix.Length),
            "^--(?:app|chromium) \"[a-zA-Z]:\\\\[^\"\\r\\n]+\\.[eE][xX][eE]\"(?: --standard)?\\z");
    }

    public void CheckInstall(bool existing, Change change)
    {
        using (var key = Registry.LocalMachine.OpenSubKey(Uninstall))
            if (key != null && (!existing || !String.Equals(key.GetValue("InstallLocation") as string, DirectoryPath, StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Aynı isimde başka bir program kaydı var.");
        if (File.Exists(Link))
        {
            if (!existing || (File.GetAttributes(Link) & FileAttributes.ReparsePoint) != 0 ||
                !String.Equals(ShortcutTarget(Link), Exe, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Başlat menüsündeki mevcut kısayol farklı bir programa ait.");
        }
        if (!existing) return;
        using (var service = Service())
        using (var self = Process.GetCurrentProcess())
        using (var search = new ManagementObjectSearcher("SELECT ProcessId,ExecutablePath,CommandLine FROM Win32_Process WHERE Name='JosqueDPI.exe' OR Name='powershell.exe'"))
        using (var rows = search.Get())
            foreach (ManagementObject row in rows)
            using (row)
            {
                int id = Convert.ToInt32(row["ProcessId"]);
                if (id == self.Id || id == Convert.ToInt32(service["ProcessId"])) continue;
                string command = row["CommandLine"] as string ?? "";
                bool installed = String.Equals(row["ExecutablePath"] as string, Exe, StringComparison.OrdinalIgnoreCase);
                if (installed && (KeepManualProxy(change, command) || AppServices.OwnProcess(id))) continue;
                if (installed && (command.Equals("\"" + Exe + "\" --rollback", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("\"" + Exe + "\" --uninstall", StringComparison.OrdinalIgnoreCase))) continue;
                if (installed || command.IndexOf("\"" + Path.Combine(DirectoryPath, "JosqueDPI.ps1") + "\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new InvalidOperationException("Saatin yanındaki JosqueDPI simgesinden “Panelden çık”ı seçin. JosqueDPI ile açtığınız programları kapatıp tekrar deneyin.");
            }
    }

    internal static string ShortcutTarget(string path)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        dynamic link = shell.CreateShortcut(path);
        try { return link.TargetPath; }
        finally { Marshal.FinalReleaseComObject(link); Marshal.FinalReleaseComObject(shell); }
    }

    public void Register(string version)
    {
        if (version == null)
        {
            if (File.Exists(Link) && String.Equals(ShortcutTarget(Link), Exe, StringComparison.OrdinalIgnoreCase)) File.Delete(Link);
            Registry.LocalMachine.DeleteSubKey(Uninstall, false);
            return;
        }
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        dynamic link = shell.CreateShortcut(Link);
        try
        {
            link.TargetPath = Exe;
            link.Arguments = "";
            link.WorkingDirectory = DirectoryPath;
            link.Description = Name;
            link.Save();
        }
        finally { Marshal.FinalReleaseComObject(link); Marshal.FinalReleaseComObject(shell); }
        using (var key = Registry.LocalMachine.CreateSubKey(Uninstall))
        {
            key.SetValue("DisplayName", Name);
            key.SetValue("DisplayVersion", version);
            key.SetValue("Publisher", "Josquexecute");
            key.SetValue("DisplayIcon", Exe);
            key.SetValue("InstallLocation", DirectoryPath);
            key.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
        }
    }

    internal static void EnsureResult(ManagementBaseObject output)
    {
        if (output == null || output["ReturnValue"] == null)
            throw new IOException(Locale.Pick("Windows işlem sonucunu bildirmedi.", "Windows did not report the result of the operation."));
        uint result = Convert.ToUInt32(output["ReturnValue"]);
        if (result != 0) throw new InvalidOperationException(Locale.Pick("Windows işlemi tamamlanamadı. Kod ", "Windows could not complete the operation. Code ") + result);
    }

    public void CreateService()
    {
        RegisterService(Name, Name, Command, User);
        try
        {
            using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\JosqueDPI", true))
            {
                if (key == null) throw new IOException("Hizmet bulunamadı. Kurulumu tekrar açın.");
                key.SetValue("Description", Locale.Pick("Seçilen adresler için yerel bağlantı ve şifreli DNS.", "Local connections and encrypted DNS for selected sites."));
            }
            SetRecovery(Name);
        }
        catch { DeleteService(); throw; }
    }

    internal static void RegisterService(string name, string label, string command, string user)
    {
        using (var kind = new ManagementClass(@"root\cimv2:Win32_Service"))
        using (var args = kind.GetMethodParameters("Create"))
        {
            args["Name"] = name;
            args["DisplayName"] = label;
            args["PathName"] = command;
            args["StartName"] = user;
            args["ServiceType"] = (byte)16;
            args["ErrorControl"] = (byte)1;
            args["StartMode"] = "Manual";
            args["DesktopInteract"] = false;
            using (var result = kind.InvokeMethod("Create", args, null)) EnsureResult(result);
        }
    }

    internal static void SetRecovery(string name)
    {
        using (var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"),
            "failure " + name + " reset= 86400 actions= restart/3000/restart/10000/restart/30000") {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory }))
        {
            if (!process.WaitForExit(15000) || process.ExitCode != 0) throw new IOException("Hizmet kurtarma ayarları yapılamadı.");
        }
    }

    public void DeleteService()
    {
        using (var s = Service())
        {
            if (s == null) return;
            using (var result = s.InvokeMethod("Delete", null, null)) EnsureResult(result);
        }
    }

    public void RunService(bool active)
    {
        using (var s = Service())
        using (var controller = new ServiceController(Name))
        {
            if (s == null) throw new InvalidOperationException("Hizmet bulunamadı. Kurulumu tekrar açın.");
            using (var args = s.GetMethodParameters("ChangeStartMode"))
            {
                args["StartMode"] = active ? "Automatic" : "Manual";
                using (var result = s.InvokeMethod("ChangeStartMode", args, null)) EnsureResult(result);
            }
            if (active)
            {
                if (controller.Status == ServiceControllerStatus.Stopped) controller.Start();
                controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(18));
            }
            else if (controller.Status != ServiceControllerStatus.Stopped)
            {
                using (var process = Process.GetProcessById(Convert.ToInt32(s["ProcessId"])))
                {
                    IntPtr handle = process.Handle;
                    if (controller.Status != ServiceControllerStatus.StopPending) controller.Stop();
                    controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                    if (!process.WaitForExit(8000)) throw new IOException("Hizmet kapanamadı. Biraz sonra tekrar deneyin.");
                }
            }
        }
    }

    static DnsRule[] Request(bool effective, string method, Action<ManagementBaseObject> configure)
    {
        using (var cls = new ManagementClass(@"root\Microsoft\Windows\DNS:PS_DnsClientNrpt" + (effective ? "Policy" : "Rule")))
        using (var input = cls.GetMethodParameters(method))
        {
            if (effective) input["Effective"] = true;
            if (method != "Get") input["PassThru"] = true;
            if (configure != null) configure(input);
            using (var output = cls.InvokeMethod(method, input, null))
            {
                // The NRPT provider can return no WMI object at all for an empty query.
                if (output == null && method == "Get") return new DnsRule[0];
                EnsureResult(output);
                if (method != "Get") return null;
                var list = new List<DnsRule>();
                foreach (var row in (ManagementBaseObject[])output["cmdletOutput"] ?? new ManagementBaseObject[0])
                using (row)
                    list.Add(new DnsRule {
                        Name = effective ? null : (string)row["Name"],
                        Owned = !effective && (string)row["Comment"] == NetworkPolicy.Tag,
                        Zones = effective ? new[] { (string)row["Namespace"] } : (string[])row["Namespace"] ?? new string[0],
                        Servers = (string[])row["NameServers"]
                    });
                return list.ToArray();
            }
        }
    }

    public DnsRule[] Rules(bool effective) { return Request(effective, "Get", null); }

    [DllImport("dnsapi.dll", SetLastError = true)]
    static extern bool DnsFlushResolverCache();

    public void SetRule(DnsRule expected, string[] zones)
    {
        var now = Rules(false).Where(r => r.Owned).ToArray();
        if (expected == null ? now.Length != 0 : now.Length != 1 || now[0].Name != expected.Name || !now[0].Matches(expected.Zones))
            throw new IOException("DNS kuralları başka bir işlem tarafından değiştirildi.");
        if (zones == null)
        {
            if (expected == null) return;
            Request(false, "Remove", input => { input["Name"] = expected.Name; input["Force"] = true; });
        }
        else
        {
            Request(false, expected == null ? "Add" : "Set", input => {
                if (expected != null) input["Name"] = expected.Name;
                input["Namespace"] = zones;
                input["NameServers"] = new[] { JosqueRoutes.Address };
                input["Comment"] = NetworkPolicy.Tag;
                input["DisplayName"] = Name;
            });
        }
        var saved = Rules(false).Where(r => r.Owned).ToArray();
        if (zones == null ? saved.Length != 0 : saved.Length != 1 || !saved[0].Matches(zones))
            throw new IOException("Windows DNS kuralı uygulanmadı.");
        if (!DnsFlushResolverCache()) throw new IOException("Windows DNS önbelleği yenilenemedi.");
    }

    static bool Listening(int pid, string query)
    {
        using (var search = new ManagementObjectSearcher(@"root\StandardCimv2", query + " AND LocalAddress='" + JosqueRoutes.Address + "'"))
        using (var rows = search.Get())
            foreach (ManagementObject row in rows)
            using (row) if (Convert.ToInt32(row["OwningProcess"]) == pid) return true;
        return false;
    }

    public bool InUse
    {
        get
        {
            return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections()
                .Any(c => c.State == TcpState.Established && c.LocalEndPoint.Port == 443 &&
                    c.LocalEndPoint.Address.ToString() == JosqueRoutes.Address);
        }
    }

    public void CheckPorts()
    {
        var addr = IPAddress.Parse(JosqueRoutes.Address);
        var listener = new TcpListener(addr, 443);
        using (var udp = new UdpClient(AddressFamily.InterNetwork))
        try
        {
            listener.ExclusiveAddressUse = true;
            listener.Start(1);
            udp.ExclusiveAddressUse = true;
            udp.Client.Bind(new IPEndPoint(addr, 53));
        }
        catch (SocketException) { throw new IOException("Yerel DNS veya HTTPS bağlantı noktası başka bir programda açık."); }
        finally { listener.Stop(); }
    }

    public void Verify(Settings settings)
    {
        if (settings == null) return;
        using (var service = Service())
        {
            if (service == null || ((string)service["StartMode"] != (settings.Active ? "Auto" : "Manual")) ||
                ((string)service["State"] != (settings.Active ? "Running" : "Stopped")))
                throw new IOException("Hizmet beklenen durumda değil.");
            int pid = Convert.ToInt32(service["ProcessId"]);
            if (!settings.Active) return;
            if (!Listening(pid, "SELECT OwningProcess FROM MSFT_NetTCPConnection WHERE LocalPort=443 AND State=2") ||
                !Listening(pid, "SELECT OwningProcess FROM MSFT_NetUDPEndpoint WHERE LocalPort=53"))
                throw new IOException("Yerel DNS veya HTTPS hizmeti hazır değil.");
        }
        var zones = new HashSet<string>(Rules(true).Where(r => r.Local).SelectMany(r => r.Zones), StringComparer.OrdinalIgnoreCase);
        if (!settings.Namespaces().All(zones.Contains)) throw new IOException("Windows DNS kuralı uygulanmadı.");
        var addresses = System.Net.Dns.GetHostAddresses(settings.CheckHosts()[0]);
        if (addresses.Length == 0 || !addresses.All(a => a.ToString() == JosqueRoutes.Address)) throw new IOException("Yerel DNS doğrulanamadı.");
    }
}
