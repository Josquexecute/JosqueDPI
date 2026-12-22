using System;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

// Windows IP Helper reports network-order ports even though the table columns are DWORDs.
internal static class SocketOwner
{
    [DllImport("iphlpapi.dll")]
    static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool sorted, int family, int kind, int reserved);
    [DllImport("iphlpapi.dll")]
    static extern int GetExtendedUdpTable(IntPtr table, ref int size, bool sorted, int family, int kind, int reserved);

    static bool Address(IntPtr table, int offset, byte[] bytes, bool wildcard)
    {
        bool any = true, exact = true;
        for (int i = 0; i < bytes.Length; i += 4)
        {
            int value = Marshal.ReadInt32(table, offset + i);
            any &= value == 0;
            exact &= value == BitConverter.ToInt32(bytes, i);
        }
        return exact || (wildcard && any);
    }

    internal static int Find(IPEndPoint source, IPEndPoint target, bool udp = false)
    {
        var local = source.Address.GetAddressBytes();
        var remote = target == null ? null : target.Address.GetAddressBytes();
        bool v6 = local.Length == 16;
        int family = v6 ? 23 : 2;
        int start = udp || v6 ? 0 : 4, port = v6 ? 20 : 4;
        int stride = udp ? (v6 ? 28 : 12) : (v6 ? 56 : 24);
        int size = 16384;
        for (int attempt = 0; attempt < 3 && size >= 4 && size <= 16777216; attempt++)
        {
            int capacity = size;
            IntPtr rows = Marshal.AllocHGlobal(capacity);
            try
            {
                int err = udp ? GetExtendedUdpTable(rows, ref size, false, family, 1, 0) :
                    GetExtendedTcpTable(rows, ref size, false, family, target == null ? 3 : 4, 0);
                if (err == 122) continue;
                if (err != 0) return -1;
                int owner = -1, count = Marshal.ReadInt32(rows);
                for (int i = 0, p = 4; i < count && p + stride <= capacity; i++, p += stride)
                {
                    int addr = p + start;
                    if ((ushort)IPAddress.NetworkToHostOrder(Marshal.ReadInt16(rows, addr + port)) != source.Port ||
                        !Address(rows, addr, local, udp)) continue;
                    if (remote != null && !udp && ((ushort)IPAddress.NetworkToHostOrder(Marshal.ReadInt16(rows, addr + port * 2 + 4)) != target.Port ||
                        !Address(rows, addr + port + 4, remote, false))) continue;
                    int pid = Marshal.ReadInt32(rows, p + stride - 4);
                    if (owner != -1 && pid != owner) return -1;
                    owner = pid;
                }
                return owner;
            }
            finally { Marshal.FreeHGlobal(rows); }
        }
        return -1;
    }

    [DllImport("kernel32.dll")]
    static extern SafeProcessHandle OpenProcess(int rights, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, StringBuilder path, ref int size);
    [DllImport("advapi32.dll")]
    static extern bool OpenProcessToken(SafeProcessHandle process, int access, out IntPtr token);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    internal static bool Reserved(string path)
    {
        switch (System.IO.Path.GetFileName(path).ToLowerInvariant())
        {
            case "netbird.exe": case "netbird-ui.exe": case "rustdesk.exe":
            case "ssh.exe": case "sshd.exe": case "wiresock.exe": case "wiresock-client.exe":
            case "wiresock-service.exe": case "wiresockui.exe": case "wiresockvpnclient.exe":
            case "easyanticheat.exe": case "easyanticheat_eos.exe": case "beservice.exe":
            case "beservice_x64.exe": case "vgc.exe": case "vgtray.exe": case "faceitservice.exe":
            case "eaanticheat.gameservice.exe": case "eaanticheat.gameservicelauncher.exe":
            case "josquetunnel.exe": case "tor.exe": case "josquedpi.exe": return true;
            default: return false;
        }
    }

    internal static bool Selected(int pid, SecurityIdentifier user, Func<string, bool> includes)
    {
        if (pid <= 4) return false;
        using (var process = OpenProcess(0x1000, false, pid))
        {
            int size = 1024;
            var path = new StringBuilder(size);
            if (process.IsInvalid || !QueryFullProcessImageName(process, 0, path, ref size)) return false;
            string actual = path.ToString();
            if (Reserved(actual) || !includes(actual)) return false;
            IntPtr token;
            if (!OpenProcessToken(process, 8, out token)) return false;
            try { using (var identity = new WindowsIdentity(token)) return identity.User.Equals(user); }
            finally { CloseHandle(token); }
        }
    }
}
