using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;

internal sealed partial class PacketRouter : IDisposable
{
    const string Dll = "WinDivert.dll";
    [DllImport(Dll, SetLastError = true, CharSet = CharSet.Ansi, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern IntPtr WinDivertOpen(string filter, int layer, short priority, ulong flags);
    [DllImport(Dll, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool WinDivertRecv(IntPtr h, [Out] byte[] data, int length, out int size, [Out] byte[] address);
    [DllImport(Dll, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool WinDivertSend(IntPtr h, byte[] data, int length, out int size, byte[] address);
    [DllImport(Dll)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool WinDivertHelperCalcChecksums([In, Out] byte[] data, int length, [In, Out] byte[] address, ulong flags);
    [DllImport(Dll)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool WinDivertShutdown(IntPtr h, int how);
    [DllImport(Dll)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool WinDivertClose(IntPtr h);

    readonly RouteTable routes;
    readonly int port;
    readonly Thread thread;
    readonly Func<IPEndPoint, IPEndPoint, bool, int> select;
    readonly IntPtr device;
    volatile bool stopping;
    internal volatile bool Failed;
    internal int Connections, Quic;

    internal static bool InUse()
    {
        // The REFLECT snapshot contains open WinDivert handles, not network packets.
        IntPtr h = WinDivertOpen("true", 4, 0, 0x15);
        if (h == new IntPtr(-1)) return Marshal.GetLastWin32Error() != 1060;
        try
        {
            if (!WinDivertShutdown(h, 3)) return true;
            int count;
            byte[] data = new byte[65536];
            return WinDivertRecv(h, data, data.Length, out count, new byte[80]) ||
                Marshal.GetLastWin32Error() != 232;
        }
        finally { WinDivertClose(h); }
    }

    const string Internet = "((ip and (ip.SrcAddr < 100.64.0.0 or ip.SrcAddr > 100.127.255.255) and " +
        "ip.DstAddr >= 1.0.0.0 and ip.DstAddr < 224.0.0.0 and (ip.DstAddr < 10.0.0.0 or ip.DstAddr >= 11.0.0.0) and " +
        "(ip.DstAddr < 100.64.0.0 or ip.DstAddr >= 100.128.0.0) and (ip.DstAddr < 172.16.0.0 or ip.DstAddr >= 172.32.0.0) and " +
        "(ip.DstAddr < 192.168.0.0 or ip.DstAddr >= 192.169.0.0)) or " +
        "(ipv6 and ipv6.DstAddr >= 2000:: and ipv6.DstAddr < 4000:: and ipv6.SrcAddr < fc00::))";

    internal PacketRouter(RouteTable table, int listener, Func<int, int> match)
    {
        routes = table;
        port = listener;
        select = delegate(IPEndPoint from, IPEndPoint to, bool udp)
        {
            int pid = SocketOwner.Find(from, to, udp);
            int country = pid <= 0 ? -1 : match(pid);
            if (country < 0) return -1;
            if (udp) Interlocked.Increment(ref Quic);
            else Interlocked.Increment(ref Connections);
            return country;
        };

        // Capture only outbound web traffic. Do not divert return traffic, VPN addresses or other loopback ports.
        string filter = "outbound and !impostor and !fragment and (" +
            "(loopback and tcp and (tcp.SrcPort == " + port + " or (tcp.DstPort == " + port + " and tcp.Syn and !tcp.Ack))) or " +
            "(!loopback and ((tcp and tcp.DstPort == 443) or " +
            "(udp and udp.DstPort == 443 and udp.PayloadLength >= 1200 and udp.Payload[0] >= 192)) and " +
            Internet + "))";
        device = WinDivertOpen(filter, 0, 40, 0);
        if (device == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
        thread = new Thread(Receive) { IsBackground = true, Name = "JosqueDPI HTTPS" };
        try { thread.Start(); }
        catch { WinDivertClose(device); throw; }
    }

    void Receive()
    {
        try
        {
            byte[] packet = new byte[65700], address = new byte[80];
            int count;
            while (WinDivertRecv(device, packet, packet.Length, out count, address))
            {
                var result = stopping ? RouteTable.Effect.Direct : routes.Process(packet, count, address, port, select);
                if (result == RouteTable.Effect.Drop) continue;
                if (result == RouteTable.Effect.Translated && !WinDivertHelperCalcChecksums(packet, count, address, 0)) continue;
                int sent;
                if (!WinDivertSend(device, packet, count, out sent, address))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 6 || error == 995) break;
                }
            }
        }
        catch (Exception) { Failed = true; }
        finally
        {
            if (!stopping)
            {
                Failed = true;
                WinDivertShutdown(device, 3);
            }
        }
    }

    public void Dispose()
    {
        if (stopping) return;
        stopping = true;
        WinDivertShutdown(device, 1);
        if (!thread.Join(4000)) WinDivertShutdown(device, 3);
        WinDivertClose(device);
        if (!thread.Join(4000)) throw new IOException("WinDivert durdurulamadı.");
    }
}
