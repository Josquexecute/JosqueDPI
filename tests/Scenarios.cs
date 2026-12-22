using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

// Test assembly only. All packet addresses are synthetic.
internal static partial class Maintenance
{
    static void Scenarios()
    {
        Profiles();
        Discord();
        Socks();
        Routes();
        MixedTraffic();
        StalledTunnel();
        PortReuse();
    }

    static void Profiles()
    {
        var paths = new[] { @"C:\Test A\browser.exe", @"C:\Örnek B\browser.exe" };
        var choices = (from mode in Enumerable.Range(0,9)
                       from flags in Enumerable.Range(0, mode == 0 || mode == AppRules.Fast ? 2 : 4)
                       select new { mode, flags }).ToArray();
        int count = 0;
        foreach (var a in choices)
        foreach (var b in choices)
        {
            var rules = AppRules.ForUser(new[] {paths[1], paths[0], paths[0].ToUpperInvariant()});
            rules.SetCountry(paths[0],a.mode);
            rules.SetFlags(paths[0],a.flags);
            rules.SetCountry(paths[1],b.mode);
            rules.SetFlags(paths[1],b.flags);
            var saved = AppRules.Parse(rules.ToBytes());
            string label = "profile " + a + " / " + b;
            Check(saved.Entries.Length == 2 && AppRules.Digest(saved) == AppRules.Digest(rules) &&
                !saved.NeedsConsent(rules), label + " restore");
            for (int i = 0; i < 2; i++)
            {
                var choice = i == 0 ? a : b;
                string key = AppRules.Key(paths[i]);
                Check(saved.Country(paths[i]) == choice.mode && saved.Flags(key) == choice.flags &&
                    saved.ActiveFast.Contains(key) == (choice.mode == AppRules.Fast && choice.flags == 0) &&
                    saved.Guarded.Contains(key) == (choice.flags == AppRules.Shield), label + " isolation");
            }
            rules.SetCountry(paths[0],b.mode);
            rules.SetFlags(paths[0],b.flags);
            bool tor = b.mode != 0 && b.mode != AppRules.Fast;
            Check(rules.NeedsConsent(saved) == (tor && (a.mode != b.mode || a.flags < 2 && b.flags >= 2)),label + " consent");
            count++;
        }
        var full = AppRules.ForUser(Enumerable.Range(1,256).Select(i => @"C:\Test\" + i + ".exe").ToArray());
        full.Countries = new string('8',256);
        full.States = new string('2',256);
        Check(AppRules.Parse(full.ToBytes()).Guarded.Length == 256, "maximum list");
        Console.WriteLine("PASS {0} pairs of app states, consent, same EXE names and 256 entries", count);
    }

    static void Discord()
    {
        int count = 0;
        var names = JosqueProxy.Strategies;
        for (int i = 0; i < names.Length; i++)
        {
            var order = new[] {names[i],"multi","split2","recfrag","plain"}.Distinct().ToList();
            for (int mask = 0; mask < 1 << order.Count; mask++)
            {
                int n = 0;
                int chosen = JosqueProxy.ChooseUpdateMethod(i, index => {
                    Check(n < order.Count && names[index] == order[n], "unexpected retry " + names[i]);
                    return (mask & (1 << n++)) != 0;
                });
                int first = order.FindIndex(name => (mask & (1 << order.IndexOf(name))) != 0);
                Check(first < 0 ? chosen == -1 && n == order.Count : chosen >= 0 && names[chosen] == order[first] && n == first+1,
                    "Discord " + names[i] + "/" + mask);
                count++;
            }
        }
        Console.WriteLine("PASS {0} Discord updater success/failure combinations",count);
    }

    static void Socks()
    {
        int count = 0;
        foreach (var ep in new[] { new byte[] {1,127,0,0,1}, new byte[] {3,3,97,98,99},
            new byte[] {4}.Concat(IPAddress.IPv6Loopback.GetAddressBytes()).ToArray() })
        {
            var bytes = new byte[] {5,0,5,0,0}.Concat(ep).Concat(new byte[] {1,187}).ToArray();
            for (int n = 0; n <= bytes.Length; n++)
            using (var stream = new SocksTest(bytes.Take(n).ToArray()))
            {
                bool ok = true;
                try { CountryExits.Handshake(stream,"example.org"); }
                catch (IOException) { ok = false; }
                Check(ok == (n == bytes.Length), "SOCKS response " + ep[0] + "/" + n);
                count++;
            }
        }
        Console.WriteLine("PASS {0} complete and interrupted Tor proxy responses",count);
    }

    static void Port(byte[] p, int i, int port)
    {
        p[i] = (byte)(port >> 8);
        p[i+1] = (byte)port;
    }

    static byte[] Packet(string target, bool udp, int from, int to)
    {
        var dest = IPAddress.Parse(target).GetAddressBytes();
        bool six = dest.Length == 16;
        int h = six ? 40 : 20;
        var p = new byte[h + (udp ? 8 : 20)];
        p[0] = (byte)(six ? 96 : 69);
        Port(p,six ? 4 : 2,six ? p.Length-h : p.Length);
        p[six ? 6 : 9] = (byte)(udp ? 17 : 6);
        IPAddress.Parse(six ? "2001:db8::2" : "192.168.1.2").GetAddressBytes().CopyTo(p,six ? 8 : 12);
        dest.CopyTo(p,h-dest.Length);
        Port(p,h,from);
        Port(p,h+2,to);
        if (udp) Port(p,h+4,8);
        else { p[h+12] = 80; p[h+13] = 2; }
        return p;
    }

    static void Routes()
    {
        var excluded = new[] { "127.0.0.1","10.0.0.1","172.16.0.1","172.31.255.255","192.168.1.1",
            "100.64.0.1","100.127.255.255","169.254.1.1","192.0.2.1","198.51.100.1","203.0.113.1",
            "224.0.0.1","::1","fe80::1","fc00::1","fd00::1","2001:db8::1","ff02::1" };
        var peer = new FastFlows.Peer(IPAddress.Parse("10.2.0.2").GetAddressBytes(),IPAddress.Parse("fd00::2").GetAddressBytes(),1380);
        int count = 0;
        foreach (bool udp in new[] {false,true})
        foreach (int port in new[] {22,53,80,443,3478,21116,50000})
        foreach (string ip in excluded.Concat(new[] {"1.1.1.1","2606:4700:4700::1111"}))
        foreach (int route in new[] {FastFlows.Direct,FastFlows.Drop,0})
        {
            bool local = excluded.Contains(ip);
            int calls = 0;
            var flows = new FastFlows(new[] {peer}, (src,dst,u) => { calls++; return route; });
            var p = Packet(ip,udp,49001,port);
            var original = (byte[])p.Clone();
            var meta = new byte[80];
            meta[16] = 7;
            int observed = flows.Outbound(p,p.Length,meta);
            string label = ip + "/" + port + (udp ? " udp " : " tcp ") + route;
            Check(observed == (local ? FastFlows.Direct : route) && calls == (local ? 0 : 1),label);
            if (observed < 0) Check(original.SequenceEqual(p),label + " unchanged");
            else
            {
                int h = p[0] == 96 ? 40 : 20, length = h == 40 ? 16 : 4, offset = h-length*2;
                var reply = (byte[])p.Clone();
                Array.Copy(p,h-length,reply,offset,length);
                Array.Copy(p,offset,reply,h-length,length);
                Port(reply,h,port);
                Port(reply,h+2,49001);
                Check(flows.Inbound(0,reply,reply.Length,meta) && meta[16] == 7 &&
                    RouteTable.Same(RouteTable.Copy(original,offset,length),reply,h-length,length),label + " return");
                flows.Replace(0,null);
                Check(flows.Outbound(original,original.Length,meta) == FastFlows.Drop,label + " disconnected");
                flows.Replace(0,peer);
                if (!udp) Check(flows.Outbound(original,original.Length,meta) == 0,label + " reconnect");
            }
            count++;
        }
        Console.WriteLine("PASS {0} TCP/UDP, IPv4/IPv6, local/public, selected/unselected paths",count);
    }

    static void MixedTraffic()
    {
        const int listener = 41430;
        using (var table = new RouteTable())
        using (var reader = new RouteTable(table.Name))
        {
            var ports = new HashSet<int>();
            int calls = 0;
            Func<IPEndPoint,IPEndPoint,bool,int> select = (a,b,udp) => { calls++; return a.Port % 2 == 0 ? 8 : -1; };
            var direct = new[] { Packet("1.1.1.1",true,50000,50001), Packet("8.8.8.8",false,50001,21116),
                Packet("100.64.1.2",false,50002,22) };
            for (int i = 0; i < 4096; i++)
            {
                bool six = (i & 2) != 0;
                string host = six ? "2606:4700:4700::1111" : "1.1.1.1";
                var tcp = Packet(host,false,30000+i,443);
                var effect = table.Process(tcp,tcp.Length,new byte[80],listener,select);
                if (i % 2 == 0)
                {
                    int port = RouteTable.ReadPort(tcp,six ? 40 : 20);
                    int country;
                    var local = six ? IPAddress.IPv6Loopback : new IPAddress(RouteTable.Client4);
                    Check(effect == RouteTable.Effect.Translated && ports.Add(port) &&
                        IPAddress.Parse(host).Equals(reader.Destination(new IPEndPoint(local,port),out country)) && country == 8,
                        "routed application " + i);
                }
                else Check(effect == RouteTable.Effect.Direct,"unselected TLS " + i);
                foreach (var p in direct)
                    Check(table.Process(p,p.Length,new byte[80],listener,select) == RouteTable.Effect.Direct,"voice/remote/SSH " + i);
            }
            Check(calls == 4096 && ports.Count == 2048,"unrelated traffic must not trigger ownership lookup");
            Console.WriteLine("PASS 4096 interleaved HTTPS flows with simulated voice, remote desktop and VPN/SSH packets");
        }
    }

    static void PortReuse()
    {
        int tests = 0;
        foreach (string host in new[] { "1.1.1.1", "2606:4700:4700::1111" })
        using (var table = new RouteTable())
        using (var reader = new RouteTable(table.Name))
        {
            bool six = host.Contains(":");
            var client = six ? IPAddress.IPv6Loopback : new IPAddress(RouteTable.Client4);
            int lastPort = 0, lastMode = -1;
            foreach (int mode in new[] {0,0,1,1,2,8,8,0,-1,1,-1})
            {
                // Reuse a socket tuple with no FIN/RST (sleep, lost close or quick app restart).
                var syn = Packet(host,false,30101,443);
                var effect = table.Process(syn,syn.Length,new byte[80],41430,(a,b,u) => mode);
                int actual;
                int port = RouteTable.ReadPort(syn,six ? 40 : 20);
                if (mode < 0) Check(effect == RouteTable.Effect.Direct,"reused port goes direct");
                else
                {
                    Check(effect == RouteTable.Effect.Translated &&
                        reader.Destination(new IPEndPoint(client,port),out actual) != null && actual == mode,
                        "stale routing on port reuse " + lastMode + " -> " + mode);
                    if (lastMode == mode) Check(port == lastPort,"retransmitted SYN retains port");
                }
                if (lastMode >= 0 && lastMode != mode)
                    Check(reader.Destination(new IPEndPoint(client,lastPort),out actual) == null,"stale route removed");
                lastMode = mode;
                lastPort = port;
                tests++;
            }
            var metadata = new byte[80];
            for (byte adapter = 1; adapter <= 2; adapter++)
            {
                metadata[16] = adapter;
                var syn = Packet(host,false,30202,443);
                table.Process(syn,syn.Length,(byte[])metadata.Clone(),41430,(a,b,u) => 1);
                int port = RouteTable.ReadPort(syn,six ? 40 : 20);
                if (adapter == 2) Check(port != lastPort,"adapter change invalidates stale interface");
                lastPort = port;
            }
        }
        Console.WriteLine("PASS {0} mode changes and SYN retries on reused IPv4/IPv6 ports",tests);
    }

    static void StalledTunnel()
    {
        var flows = new FastFlows(new FastFlows.Peer[1], (a,b,u) => 0);
        using (var loading = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        using (var pool = new PacketRouter.Pool("","",key => {
            loading.Set();
            if (!release.Wait(5000)) throw new TimeoutException();
            throw new IOException();
        },flows,0,(data,n) => {}))
        {
            var check = Task.Run(() => pool.Check());
            try
            {
                Check(loading.Wait(3000),"pool load");
                var send = Task.Run(() => pool.Send(new byte[40],40));
                Check(send.Wait(1500) && !send.Result,"blocked profile load must not hold receive queue");
            }
            finally { release.Set(); check.Wait(); }
            Check(pool.Status() == "blocked","failed pool");
        }
        Console.WriteLine("PASS stalled tunnel initialization does not block the receive loop");
    }
}
