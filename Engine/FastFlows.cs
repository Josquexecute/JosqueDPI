using System;
using System.Collections.Generic;
using System.Net;

// A return packet is valid only on the peer and exact flow that sent the request.
// No Windows routes, local listeners or virtual adapters are added.
internal sealed class FastFlows
{
    internal const int Direct = -1, Drop = -2;
    internal sealed class Peer
    {
        internal readonly byte[] V4, V6;
        internal readonly int Mtu;
        internal Peer(byte[] v4, byte[] v6, int mtu) { V4 = v4; V6 = v6; Mtu = mtu; }
    }

    sealed class Flow
    {
        internal int Peer, Checked, Used;
        internal byte[] Source, Target, Interface;
        internal bool Closing;
    }

    readonly Peer[] peers;
    readonly Func<IPEndPoint, IPEndPoint, bool, int> choose;
    readonly Dictionary<long, List<Flow>> flows = new Dictionary<long, List<Flow>>();
    int last = Environment.TickCount;

    internal FastFlows(Peer[] configs, Func<IPEndPoint, IPEndPoint, bool, int> select)
    {
        peers = configs;
        choose = select;
    }

    internal void Replace(int index, Peer config)
    {
        lock (flows)
        {
            peers[index] = config;
            foreach (var list in flows.Values)
                foreach (var flow in list)
                    if (flow.Peer == index) flow.Peer = Drop;
        }
    }

    static int Header(byte[] p, int count, out bool six, out bool udp)
    {
        six = count >= 40 && count <= p.Length && p[0] >> 4 == 6;
        udp = false;
        if (count < 20 || count > p.Length || (!six && ((p[0] >> 4) != 4 || (RouteTable.ReadPort(p, 6) & 0x3fff) != 0)))
            return 0;
        int h = six ? 40 : (p[0] & 15) * 4;
        int proto = p[six ? 6 : 9];
        udp = proto == 17;
        if (h < 20 || (!udp && proto != 6) || count < h + (udp ? 8 : 20) ||
            (six ? RouteTable.ReadPort(p, 4) + 40 : RouteTable.ReadPort(p, 2)) != count) return 0;
        if (udp) return RouteTable.ReadPort(p, h + 4) == count - h ? h : 0;
        int len = (p[h + 12] >> 4) * 4;
        return len >= 20 && h + len <= count ? h : 0;
    }

    static long Key(bool six, bool udp, int local, int remote)
    {
        return ((six ? 2L : 0L) + (udp ? 1L : 0L)) << 32 | ((long)local << 16) | (uint)remote;
    }

    static void ClampMss(byte[] p, int h, int limit)
    {
        int end = h + (p[h + 12] >> 4) * 4;
        for (int i = h + 20; i < end;)
        {
            if (p[i] == 0) break;
            if (p[i] == 1) { i++; continue; }
            if (i + 1 >= end || p[i + 1] < 2 || i + p[i + 1] > end) break;
            if (p[i] == 2 && p[i + 1] == 4 && RouteTable.ReadPort(p, i + 2) > limit)
            {
                p[i + 2] = (byte)(limit >> 8);
                p[i + 3] = (byte)limit;
            }
            i += p[i + 1];
        }
    }

    static bool Old(Flow f, int now)
    {
        return unchecked((uint)(now - f.Used)) > (f.Closing ? 30000U : 600000U);
    }

    void Expire(int now)
    {
        if (unchecked((uint)(now - last)) < 30000) return;
        last = now;
        var empty = new List<long>();
        foreach (var pair in flows)
        {
            pair.Value.RemoveAll(f => Old(f, now));
            if (pair.Value.Count == 0) empty.Add(pair.Key);
        }
        foreach (var k in empty) flows.Remove(k);
    }

    internal int Outbound(byte[] p, int count, byte[] address)
    {
        bool six, udp;
        int h = Header(p, count, out six, out udp);
        int src = six ? 8 : 12, len = six ? 16 : 4, dst = src + len;
        if (h == 0 || !RouteTable.IsInternet(p, dst, six)) return Direct;
        int local = RouteTable.ReadPort(p, h), remote = RouteTable.ReadPort(p, h + 2);
        bool syn = !udp && (p[h + 13] & 18) == 2;
        long k = Key(six, udp, local, remote);
        int now = Environment.TickCount;
        lock (flows)
        {
            Expire(now);
            Flow f = null;
            List<Flow> list;
            if (flows.TryGetValue(k, out list))
                foreach (var item in list)
                    if (RouteTable.Same(item.Source, p, src, len) && RouteTable.Same(item.Target, p, dst, len)) { f = item; break; }
            if (f == null || syn || (udp && unchecked((uint)(now - f.Checked)) >= 1000))
            {
                byte[] source = RouteTable.Copy(p, src, len), target = RouteTable.Copy(p, dst, len);
                int selected = choose(new IPEndPoint(new IPAddress(source), local), new IPEndPoint(new IPAddress(target), remote), udp);
                if (f != null && !f.Closing && f.Peer != Direct && selected == Direct) return Drop;
                if (f == null)
                {
                    if (list == null)
                    {
                        if (flows.Count >= 65536) return selected == Direct ? Direct : Drop;
                        flows.Add(k, list = new List<Flow>());
                    }
                    if (list.Count >= 128) return selected == Direct ? Direct : Drop;
                    f = new Flow { Source = source, Target = target };
                    list.Add(f);
                }
                f.Peer = selected;
                f.Interface = RouteTable.Copy(address, 16, 8);
                f.Checked = now;
                f.Closing = false;
            }
            f.Used = now;
            if (!udp && (p[h + 13] & 5) != 0) f.Closing = true;
            if (f.Peer < 0) return f.Peer;
            var peer = peers[f.Peer];
            if (peer == null) return Drop;
            byte[] tunnel = six ? peer.V6 : peer.V4;
            if (tunnel == null || count > 65535) return Drop;
            if (syn) ClampMss(p, h, peer.Mtu - h - 20);
            Buffer.BlockCopy(tunnel, 0, p, src, len);
            return f.Peer;
        }
    }

    internal bool Inbound(int peer, byte[] p, int count, byte[] address)
    {
        bool six, udp;
        int h = Header(p, count, out six, out udp);
        int src = six ? 8 : 12, len = six ? 16 : 4, dst = src + len;
        if (h == 0 || !RouteTable.IsInternet(p, src, six)) return false;
        var config = peers[peer];
        if (config == null) return false;
        var ip = six ? config.V6 : config.V4;
        if (ip == null || !RouteTable.Same(ip, p, dst, len)) return false;
        long k = Key(six, udp, RouteTable.ReadPort(p, h + 2), RouteTable.ReadPort(p, h));
        lock (flows)
        {
            List<Flow> list;
            if (!flows.TryGetValue(k, out list)) return false;
            Flow match = null;
            foreach (var f in list)
            {
                if (f.Peer != peer || Old(f, Environment.TickCount) || !RouteTable.Same(f.Target, p, src, len)) continue;
                if (match != null) return false;
                match = f;
            }
            if (match == null) return false;
            match.Used = Environment.TickCount;
            if (!udp && (p[h + 13] & 2) != 0) ClampMss(p, h, peers[peer].Mtu - h - 20);
            Buffer.BlockCopy(match.Source, 0, p, dst, len);
            Array.Clear(address, 0, address.Length);
            Buffer.BlockCopy(match.Interface, 0, address, 16, 8);
            if (six) address[10] = 16;
            return true;
        }
    }
}
