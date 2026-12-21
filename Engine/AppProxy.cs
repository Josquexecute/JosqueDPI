using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;

public sealed class AppProxy
{
    [DllImport("iphlpapi.dll")]
    static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int kind, uint reserved);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateJobObject(IntPtr attributes, string name);
    [DllImport("kernel32.dll")]
    static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll")]
    static extern bool IsProcessInJob(IntPtr process, IntPtr job, out bool result);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    readonly ManualResetEventSlim ready = new ManualResetEventSlim(false);
    IntPtr job;
    Process root;
    bool grouped;

    // TCP_TABLE_OWNER_PID_CONNECTIONS: IPv4 satırları 6 DWORD, portların ilk iki baytı ağ sırasında.
    static int Owner(IPEndPoint source, IPEndPoint target)
    {
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 4, 0);
        for (int i = 0; i < 3 && size >= 4 && size <= 16*1024*1024; i++)
        {
            IntPtr rows = Marshal.AllocHGlobal(size);
            try
            {
                int err = GetExtendedTcpTable(rows, ref size, false, 2, 4, 0);
                if (err == 122) continue;
                if (err != 0) return -1;
                int count = Marshal.ReadInt32(rows);
                int local = BitConverter.ToInt32(source.Address.GetAddressBytes(), 0);
                int remote = BitConverter.ToInt32(target.Address.GetAddressBytes(), 0);
                for (int j = 0, p = 4; j < count && p + 24 <= size; j++, p += 24)
                {
                    if (Marshal.ReadInt32(rows, p+4) == local && Marshal.ReadInt32(rows, p+12) == remote &&
                        (ushort)IPAddress.NetworkToHostOrder(Marshal.ReadInt16(rows, p+8)) == source.Port &&
                        (ushort)IPAddress.NetworkToHostOrder(Marshal.ReadInt16(rows, p+16)) == target.Port)
                        return Marshal.ReadInt32(rows, p+20);
                }
                return -1;
            }
            finally { Marshal.FreeHGlobal(rows); }
        }
        return -1;
    }

    bool BelongsToApp(TcpClient c)
    {
        if (!ready.Wait(5000) || root == null || root.HasExited) return false;
        int pid = Owner((IPEndPoint)c.Client.RemoteEndPoint, (IPEndPoint)c.Client.LocalEndPoint);
        if (pid == root.Id) return true;
        if (!grouped || pid <= 0) return false;
        bool member;
        using (var process = Process.GetProcessById(pid))
            return IsProcessInJob(process.Handle, job, out member) && member;
    }

    internal static string ReadConnect(Stream s)
    {
        var bytes = new byte[8192];
        for (int n = 0; n < bytes.Length; n++)
        {
            int b = s.ReadByte();
            if (b < 0) return null;
            bytes[n] = (byte)b;
            if (n < 3 || b != 10 || bytes[n-1] != 13 || bytes[n-2] != 10 || bytes[n-3] != 13) continue;
            string request = Encoding.ASCII.GetString(bytes, 0, n+1);
            string[] parts = request.Substring(0, request.IndexOf("\r\n", StringComparison.Ordinal)).Split(' ');
            string host = null;
            if (parts.Length == 3 && parts[0] == "CONNECT" && parts[1].EndsWith(":443", StringComparison.Ordinal) &&
                (parts[2] == "HTTP/1.0" || parts[2] == "HTTP/1.1"))
            {
                try { host = JosqueRoutes.Normalize(parts[1].Substring(0, parts[1].Length - 4)); }
                catch (FormatException) { }
            }
            byte[] response = Encoding.ASCII.GetBytes(host == null ? "HTTP/1.1 403 Forbidden\r\nConnection: close\r\n\r\n" :
                "HTTP/1.1 200 Connection Established\r\n\r\n");
            s.Write(response, 0, response.Length);
            return host;
        }
        return null;
    }

    public static string CheckPath(string path)
    {
        if (String.IsNullOrWhiteSpace(path) || path.Length < 7 || path[1] != ':' || path[2] != '\\' ||
            !Char.IsLetter(path[0]) || path.IndexOf(':', 2) >= 0 || path.IndexOf('"') >= 0 ||
            !String.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase) ||
            new DriveInfo(path.Substring(0, 3)).DriveType == DriveType.Network || !File.Exists(path))
            throw new ArgumentException("Bu bilgisayarda bulunan bir .exe dosyası seçin.");
        return Path.GetFullPath(path);
    }

    public int Run(string path, bool chromium, string arguments)
    {
        if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("Uygulamayı başlatmak için JosqueDPI'yi normal kullanıcı olarak açın.");
        path = CheckPath(path);
        var settings = new Settings { Mode = "auto", Sites = new SiteProfile[0] };
        int port = JosqueProxy.Start(settings, null, BelongsToApp);
        try
        {
            string proxy = "http://127.0.0.1:" + port;
            var info = new ProcessStartInfo(path) { WorkingDirectory = Path.GetDirectoryName(path), UseShellExecute = false };
            info.EnvironmentVariables["HTTPS_PROXY"] = proxy;
            info.Arguments = (chromium ? "--proxy-server=https=" + proxy + " --disable-quic " : "") + arguments;
            job = CreateJobObject(IntPtr.Zero, null);
            root = Process.Start(info);
            grouped = job != IntPtr.Zero && AssignProcessToJobObject(job, root.Handle);
            ready.Set();
            root.WaitForExit();
            return root.ExitCode;
        }
        finally
        {
            JosqueProxy.Stop();
            if (job != IntPtr.Zero) CloseHandle(job);
            if (root != null) root.Dispose();
            ready.Dispose();
        }
    }
}
