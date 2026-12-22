using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;

// Only the packet service writes the map. The HTTPS worker can read original public
// destinations, never file names, request contents or the user's list of programs.
internal sealed class RouteTable : IDisposable
{
    const int Stride = 20, Length = 65536 * Stride;
    readonly MemoryMappedFile file;
    readonly MemoryMappedViewAccessor view;
    internal readonly string Name;
    internal static readonly byte[] Client4 = { 127, 55, 23, 7 };
    static readonly byte[] Local4 = IPAddress.Loopback.GetAddressBytes(), Local6 = IPAddress.IPv6Loopback.GetAddressBytes();

    internal RouteTable()
    {
        Name = "JosqueDPI.Applications." + Guid.NewGuid().ToString("N");
        var acl = new MemoryMappedFileSecurity();
        acl.AddAccessRule(new AccessRule<MemoryMappedFileRights>(WindowsIdentity.GetCurrent().User, MemoryMappedFileRights.FullControl, AccessControlType.Allow));
        acl.AddAccessRule(new AccessRule<MemoryMappedFileRights>(new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null), MemoryMappedFileRights.Read, AccessControlType.Allow));
        file = MemoryMappedFile.CreateNew(Name, Length, MemoryMappedFileAccess.ReadWrite, MemoryMappedFileOptions.None, acl, System.IO.HandleInheritability.None);
        view = file.CreateViewAccessor();
    }

    internal RouteTable(string name)
    {
        Name = name;
        file = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read);
        view = file.CreateViewAccessor(0, Length, MemoryMappedFileAccess.Read);
    }

    public void Dispose() { view.Dispose(); file.Dispose(); }

    internal IPAddress Destination(IPEndPoint peer, out int country)
    {
        country = 0;
        bool v6 = peer.Address.Equals(IPAddress.IPv6Loopback);
        if (!v6 && !peer.Address.Equals(new IPAddress(Client4))) return null;
        int offset = Stride * peer.Port, entry = view.ReadInt32(offset), length = entry & 255;
        country = entry >> 8;
        if (length != (v6 ? 16 : 4)) return null;
        byte[] bytes = new byte[length];
        view.ReadArray(offset + 4, bytes, 0, length);
        return IsInternet(bytes, 0, length == 16) ? new IPAddress(bytes) : null;
    }

    // Network byte order. Exclude LAN, link-local, CGNAT/VPN, multicast and documentation prefixes.
    internal static bool IsInternet(byte[] packet, int dest, bool v6)
    {
        if (!v6) return JosqueProxy.IsPublic(packet[dest], packet[dest + 1], packet[dest + 2]);
        return (packet[dest] & 224) == 32 && !(packet[dest] == 32 && packet[dest + 1] == 1 &&
            packet[dest + 2] == 13 && packet[dest + 3] == 184);
    }

    sealed class Entry
    {
        internal int Port, LocalPort, Last, Country;
        internal byte[] Source, Target, Interface;
        internal bool Closing;
    }

    readonly Entry[] reverse = new Entry[65536];
    readonly Dictionary<int, List<Entry>> forward = new Dictionary<int, List<Entry>>();
    int next = 1024, lastSweep = Environment.TickCount;

    internal static bool Same(byte[] stored, byte[] packet, int offset, int size)
    {
        if (stored.Length != size) return false;
        for (int i = 0; i < size; i++) if (stored[i] != packet[i + offset]) return false;
        return true;
    }

    internal static byte[] Copy(byte[] packet, int offset, int count)
    {
        var copy = new byte[count];
        Buffer.BlockCopy(packet, offset, copy, 0, count);
        return copy;
    }

    void Remove(Entry e)
    {
        var list = forward[e.LocalPort];
        list.Remove(e);
        if (list.Count == 0) forward.Remove(e.LocalPort);
        reverse[e.Port] = null;
        view.Write(Stride * e.Port, 0);
    }

    internal void Expire(int now)
    {
        if (unchecked((uint)(now - lastSweep)) < 30000) return;
        lastSweep = now;
        foreach (var e in reverse)
            if (e != null && unchecked((uint)(now - e.Last)) > (e.Closing ? 60000U : 7200000U)) Remove(e);
    }

    internal static int ReadPort(byte[] bytes, int offset) { return (bytes[offset] << 8) | bytes[offset + 1]; }
    static void Port(byte[] bytes, int offset, int value) { bytes[offset] = (byte)(value >> 8); bytes[offset + 1] = (byte)value; }

    internal enum Effect { Direct, Translated, Drop }

    // First SYN only. Connections open before activation or belonging to another process stay direct.
    internal Effect Process(byte[] data, int count, byte[] address, int listener, Func<IPEndPoint, IPEndPoint, bool, int> selected)
    {
        if (count < 20) return Effect.Direct;
        bool v6 = (data[0] >> 4) == 6;
        int size = v6 ? 16 : 4, src = v6 ? 8 : 12, dst = src + size;
        int off = v6 ? 40 : (data[0] & 15) * 4;
        if ((!v6 && ((data[0] >> 4) != 4 || (ReadPort(data, 6) & 0x3fff) != 0)) ||
            off < 20 || count < off + 8) return Effect.Direct;
        int protocol = data[v6 ? 6 : 9], sp = ReadPort(data, off), dp = ReadPort(data, off + 2);
        bool udp = protocol == 17;
        if ((!udp && (protocol != 6 || count < off + 20)) || sp == 0) return Effect.Direct;
        bool local = (address[10] & 4) != 0;
        bool syn = !udp && (data[off + 13] & 18) == 2;
        int now = Environment.TickCount;
        Entry route = null;
        if (local)
        {
            var loop = v6 ? Local6 : Local4;
            if (udp) return Effect.Direct;
            if (syn && dp == listener && Same(loop, data, dst, size)) return Effect.Drop;
            if (sp != listener || !Same(loop, data, src, size) ||
                !Same(v6 ? Local6 : Client4, data, dst, size)) return Effect.Direct;
            route = reverse[dp];
            if (route == null || route.Source.Length != size) return Effect.Drop;
            Buffer.BlockCopy(route.Target, 0, data, src, size);
            Buffer.BlockCopy(route.Source, 0, data, dst, size);
            Port(data, off, 443);
            Port(data, off + 2, route.LocalPort);
            Buffer.BlockCopy(route.Interface, 0, address, 16, 8);
            address[10] &= 0xf9;
        }
        else
        {
            if (dp != 443 || !IsInternet(data, dst, v6)) return Effect.Direct;
            if (udp)
            {
                // Only QUIC Initial packets on UDP/443. Leave voice, games and existing streams alone.
                if (count < off + 1208) return Effect.Direct;
                bool v1 = (data[off + 8] & 240) == 192 && ReadPort(data, off + 9) == 0 && ReadPort(data, off + 11) == 1;
                bool v2 = (data[off + 8] & 240) == 208 && ReadPort(data, off + 9) == 0x6b33 && ReadPort(data, off + 11) == 0x43cf;
                if (!v1 && !v2) return Effect.Direct;
                return selected(new IPEndPoint(new IPAddress(Copy(data, src, size)), sp),
                    new IPEndPoint(new IPAddress(Copy(data, dst, size)), dp), true) >= 0 ? Effect.Drop : Effect.Direct;
            }
            if (syn) Expire(now);
            List<Entry> list;
            if (forward.TryGetValue(sp, out list))
            {
                foreach (var e in list)
                    if (Same(e.Source, data, src, size) && Same(e.Target, data, dst, size)) { route = e; break; }
            }
            if (syn)
            {
                byte[] from = Copy(data, src, size), to = Copy(data, dst, size);
                int country = selected(new IPEndPoint(new IPAddress(from), sp), new IPEndPoint(new IPAddress(to), dp), false);
                if (country < 0)
                {
                    if (route != null) Remove(route);
                    return Effect.Direct;
                }
                // A lost FIN can leave the same tuple mapped to a previous exit or adapter.
                if (route != null && (route.Closing || route.Country != country || !Same(route.Interface, address, 16, 8)))
                {
                    Remove(route);
                    route = null;
                }
                if (route == null)
                {
                    int start = next;
                    do
                    {
                        next = next == 65535 ? 1024 : next + 1;
                        if (next == start) return country == 0 ? Effect.Direct : Effect.Drop;
                    } while (next == listener || reverse[next] != null);
                    route = new Entry { LocalPort = sp, Port = next, Country = country, Source = from, Target = to, Interface = Copy(address, 16, 8) };
                    if (!forward.TryGetValue(sp, out list)) forward.Add(sp, list = new List<Entry>());
                    list.Add(route);
                    reverse[next] = route;
                    view.WriteArray(next * Stride + 4, to, 0, size);
                    view.Write(next * Stride, size | (country << 8));
                }
            }
            if (route == null) return Effect.Direct;
            Buffer.BlockCopy(v6 ? Local6 : Client4, 0, data, src, size);
            Buffer.BlockCopy(v6 ? Local6 : Local4, 0, data, dst, size);
            Port(data, off, route.Port);
            Port(data, off + 2, listener);
            Array.Clear(address, 16, 8);
            address[16] = 1;
            address[10] |= 4;
        }
        if ((data[off + 13] & 5) != 0) route.Closing = true;
        route.Last = now;
        return Effect.Translated;
    }
}
