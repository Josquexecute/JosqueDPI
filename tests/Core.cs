using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;

static partial class Core
{
    static int cases;
    static void AutomaticFlows()
    {
        using (var table = new RouteTable())
        {
            const int listener = 41430;
            var net = new byte[80];
            var tcp = new byte[40];
            tcp[0] = 0x45; tcp[9] = 6; tcp[12] = 192; tcp[13] = 168; tcp[15] = 3;
            tcp[16] = 1; tcp[19] = 1; tcp[20] = 190; tcp[21] = 91; tcp[22] = 1; tcp[23] = 187;
            int matches = 0;
            int country;
            Func<IPEndPoint,IPEndPoint,bool,int> choose = (local, remote, udp) => { matches++; return 2; };
            Check(table.Process(tcp, 40, net, listener, choose) == RouteTable.Effect.Direct && matches == 0, "Önceden açık bağlantı");
            tcp[33] = 2;
            tcp[16] = 100; tcp[17] = 64;
            Check(table.Process(tcp, 40, net, listener, choose) == RouteTable.Effect.Direct && matches == 0, "NetBird hariç");
            tcp[16] = 1; tcp[17] = 0;
            Check(table.Process(tcp, 40, net, listener, (a,b,c) => -1) == RouteTable.Effect.Direct, "Başka EXE");
            var original = (byte[])tcp.Clone();
            Check(table.Process(tcp, 40, net, listener, choose) == RouteTable.Effect.Translated && matches == 1, "Yeni bağlantı");
            int port = RouteTable.ReadPort(tcp, 20);
            Check(RouteTable.ReadPort(tcp, 22) == listener && tcp[16] == 127 && net[10] == 4, "Yalnızca yerel port");
            Check(table.Destination(new IPEndPoint(IPAddress.Loopback, port), out country) == null, "Başka istemci reddedildi");
            Check(table.Destination(new IPEndPoint(new IPAddress(RouteTable.Client4), port), out country).ToString() == "1.0.0.1" && country == 2, "Doğru hedef ve ülke");
            var ack = (byte[])original.Clone();
            ack[33] = 16;
            Check(table.Process(ack, 40, new byte[80], listener, choose) == RouteTable.Effect.Translated && matches == 1, "Tekrar süreç araması yok");
            Check(table.Process(original, 40, new byte[80], listener, (a,b,c) => -1) == RouteTable.Effect.Direct &&
                table.Destination(new IPEndPoint(new IPAddress(RouteTable.Client4), port), out country) == null && country == 0, "Port tekrar kullanıldı");
            byte[] packet = new byte[1228];
            Array.Copy(original, packet, 28);
            packet[9] = 17; packet[28] = 192;
            Check(table.Process(packet, packet.Length, new byte[80], listener, choose) == RouteTable.Effect.Direct, "Sıradan UDP");
            packet[32] = 1;
            Check(table.Process(packet, packet.Length, new byte[80], listener, choose) == RouteTable.Effect.Drop, "QUIC Initial");
            Check(table.Process(packet, packet.Length, new byte[80], listener, (a,b,c) => -1) == RouteTable.Effect.Direct, "İlgisiz QUIC");
        }
    }
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Static;
    static MethodInfo Proxy(string method) { return typeof(JosqueProxy).GetMethod(method, Private); }
    static void Check(bool passed, string name)
    {
        if (!passed) throw new Exception(name);
        cases++;
    }
    static void Reject(Action action, string name)
    {
        try { action(); }
        catch (FormatException) { cases++; return; }
        catch (ArgumentException) { cases++; return; }
        catch (TargetInvocationException e) { if (e.InnerException is IOException) { cases++; return; } throw; }
        throw new Exception(name);
    }
    static byte[] Query(string host, int type)
    {
        return (byte[])Proxy("BuildQuery").Invoke(null, new object[] { host, type, 12345 });
    }
    static byte[] Answer(byte[] packet)
    {
        return (byte[])Proxy("AnswerDns").Invoke(null, new object[] { packet, packet.Length });
    }
    static string[] Parse(byte[] packet, byte[] query, int type)
    {
        return (string[])Proxy("ParseAnswer").Invoke(null, new object[] { packet, query, type, 0 });
    }
    static byte[] Response(byte[] question, int type, string ip)
    {
        byte[] bytes = IPAddress.Parse(ip).GetAddressBytes();
        var packet = new List<byte>(question);
        packet[2] = 129;
        packet[7] = 1;
        packet.AddRange(new byte[] { 192,12,0,(byte)type,0,1,0,0,0,60,0,(byte)bytes.Length });
        packet.AddRange(bytes);
        return packet.ToArray();
    }
    static string ReadHello(byte[] data)
    {
        object[] args = { new MemoryStream(data), new byte[5] };
        var body = (byte[])Proxy("ReadHello").Invoke(null, args);
        if (body == null) return null;
        return (string)Proxy("ParseSni").Invoke(null, new object[] { body, 0, 0 });
    }
    static byte[] Hello(string host)
    {
        var message = new List<byte> { 1,0,0,0,3,3 };
        message.AddRange(new byte[32]);
        message.AddRange(new byte[] { 0, 0,2,19,1, 1,0, 0,(byte)(9+host.Length), 0,0,0,(byte)(5+host.Length),
            0,(byte)(3+host.Length), 0,0,(byte)host.Length });
        message.AddRange(Encoding.ASCII.GetBytes(host));
        message[3] = (byte)(message.Count-4);
        return message.ToArray();
    }
    static byte[] Record(byte[] message, int cut)
    {
        var wire = new List<byte>();
        for (int offset = 0; offset < message.Length;)
        {
            int len = offset == 0 ? cut : message.Length - offset;
            wire.AddRange(new byte[] {22,3,1,(byte)(len >> 8),(byte)len});
            for (int i=0; i<len; i++) wire.Add(message[offset++]);
        }
        return wire.ToArray();
    }
    static string Connect(string request)
    {
        using (var stream = new MemoryStream())
        {
            byte[] bytes = Encoding.ASCII.GetBytes(request + "\r\n\r\n");
            stream.Write(bytes,0,bytes.Length);
            stream.Position = 0;
            return AppProxy.ReadConnect(stream);
        }
    }
    static void CountryRoute()
    {
        var exit = new TcpListener(IPAddress.Loopback, 0);
        exit.Start();
        try
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            using (var table = new RouteTable())
            using (var worker = new RouteTable(table.Name))
            using (var browser = new TcpClient(new IPEndPoint(new IPAddress(RouteTable.Client4), 0)))
            {
                int source = ((IPEndPoint)browser.Client.LocalEndPoint).Port;
                typeof(RouteTable).GetField("next", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(table, source - 1);
                var packet = new byte[40];
                packet[0] = 69; packet[9] = 6; packet[12] = 192; packet[13] = 168; packet[15] = 3;
                packet[16] = 1; packet[19] = 1; packet[20] = 190; packet[21] = 91; packet[22] = 1; packet[23] = 187; packet[33] = 2;
                Check(table.Process(packet, 40, new byte[80], port, (a,b,c) => 1) == RouteTable.Effect.Translated &&
                    RouteTable.ReadPort(packet,20)==source, "translated test client");
                JosqueProxy.StartAutomatic(port, worker, (country, host) => {
                    if (country != 1 || host != "example.com") throw new IOException();
                    var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    socket.Connect(exit.LocalEndpoint);
                    return socket;
                });
                browser.Connect(IPAddress.Loopback, port);
                browser.ReceiveTimeout=4000;
                byte[] hello = Hello("example.com");
                byte[] split = Record(hello, 2);
                browser.GetStream().Write(split,0,split.Length);
                Check(System.Threading.SpinWait.SpinUntil(() => exit.Pending(),4000), "country socket reached");
                using (var server = exit.AcceptTcpClient())
                {
                    server.ReceiveTimeout=3000;
                    var stream = server.GetStream();
                    foreach (byte b in Record(hello,hello.Length))
                        if (stream.ReadByte()!=b) throw new IOException("unexpected exit payload");
                    stream.WriteByte(42);
                    Check(browser.GetStream().ReadByte()==42, "country response reaches correct client");
                }
            }
        }
        finally { exit.Stop(); JosqueProxy.Stop(); }
    }

    static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--relay") { RelayLoad(); return; }
        AutomaticFlows();
        CountryRoute();
        var fresh = Settings.Parse(Settings.NewInstallation(true, false).ToJson());
        Check(fresh.Discord && fresh.Roblox == null && fresh.Sites.Length == 0, "yeni kurulumda yalnızca Discord");
        Check(!fresh.ToJson().Contains("\"Roblox\""), "yeni kurulumda eski motorun okuyamayacağı null alan yok");
        Check(fresh.Active && !fresh.Hosts && fresh.Mode == "auto", "ilk kurulum ayarları");
        Check(fresh.CheckHosts().Length == 4 && Array.TrueForAll(fresh.CheckHosts(),
            h => JosqueRoutes.Within(h, JosqueRoutes.Discord)), "yalnızca Discord bağlantı testi");
        Check(!JosqueRoutes.Matches("www.roblox.com", fresh.Namespaces()), "yeni kurulumda Roblox kuralı yok");
        var paused = Settings.NewInstallation(false, true);
        Check(!paused.Active && paused.Hosts && paused.Discord && paused.Roblox == null, "durdurulmuş kurulum");
        var legacy = Settings.Parse(@"{""Active"":true,""Mode"":""auto"",""Discord"":true,""Roblox"":true,""Sites"":[]}");
        Check(JosqueRoutes.Matches("auth.roblox.com", legacy.Namespaces()) && legacy.CheckHosts().Length == 7, "eski Roblox profili");
        legacy.Roblox = false;
        Check(Settings.Parse(legacy.ToJson()).Roblox == false, "eski kapalı profil korunur");
        var config = Settings.Parse(@"{""Active"":true,""Mode"":""auto"",""Discord"":true,""Sites"":[{""Name"":""Türkçe"",""Enabled"":true,""Domains"":[""ÖRNEK.com.""]}]}");
        string[] scopes = config.Namespaces();
        Check(config.Sites[0].Domains[0] == "xn--rnek-4qa.com", "IDN");
        Check(Settings.Parse(config.ToJson()).ToJson() == config.ToJson(), "ayar dönüşümü");
        Check(JosqueRoutes.Matches("discord.com",scopes) && JosqueRoutes.Matches("a.b.discord.com",scopes), "alt alan adı");
        foreach (string h in new[] { "notdiscord.com", "discord.com.invalid", "roblox.com", "sub.xn--rnek-4qa.com", "www.roblox.com" })
            Check(!JosqueRoutes.Matches(h,scopes), "ayrım " + h);
        foreach (string h in new[] { "127.0.0.1","0x7f000001","localhost","intranet.local","https://example.com",
            "a..com","a_b.com","*.example.com","123.ru:443","-bad.net","bad-.net","e.com\nx.io","a.user@a.net",
            "a.example/","[::1]","example.com#foo","a.com..",new string('a',64)+".com" })
            Reject(delegate { JosqueRoutes.Normalize(h); }, h);
        foreach (string invalid in new[] {
            @"{""Active"":true,""Mode"":""auto"",""Sites"":[]}",
            @"{""Active"":true,""Mode"":""bogus"",""Sites"":[],""Discord"":true}",
            @"{""Mode"":""auto"",""Sites"":[{""Name"":""Discord"",""Domains"":[""abc.org""]}]}",
            @"{""Mode"":""auto"",""Roblox"":false,""Sites"":[{""Name"":""Roblox"",""Domains"":[""abc.org""]}]}",
            @"{""Mode"":""auto"",""Sites"":[{""Name"":""Test"",""Domains"":[""a.com"",""A.COM.""]}]}",
            @"{""Mode"":""auto"",""Discord"":true,""Sites"":[{""Name"":""Test"",""Domains"":[""cdn.discord.com""]}]}" })
            Reject(delegate { Settings.Parse(invalid); }, "geçersiz profil");
        typeof(JosqueProxy).GetField("Domains", Private).SetValue(null, scopes);
        byte[] question = Query("discord.com",1);
        byte[] local = Answer(question);
        Check(local[0]==question[0] && local[1]==question[1] && local[7]==1 && local[local.Length-4]==127, "yerel DNS A");
        Check(Answer(Query("discord.com",28))[7]==0, "yerel AAAA");
        Check(Answer(Query("www.roblox.com",1))[3]%16==5, "kapalı profil DNS reddi");
        Check(Answer(Query("xn--rnek-4qa.com",1))[7]==1, "özel profil");
        Check(Answer(Query("z.xn--rnek-4qa.com",1))[3]%16==5, "özel alt alan adı");
        Check(Answer(Query("discord.com",65))[7]==0, "HTTPS kaydı");
        foreach (string ip in new[] { "127.0.0.1","10.0.0.1","100.64.0.1","169.254.169.254","192.168.0.1",
          "172.16.0.2","192.0.2.1","198.51.100.3","203.0.113.10","224.0.0.1","255.255.255.255","0.0.0.0" })
             Check(Parse(Response(question,1,ip),question,1).Length==0, "özel IPv4 " + ip);
        Check(Parse(Response(question,1,"1.1.1.1"),question,1)[0]=="1.1.1.1","IPv4");
        var q6 = Query("ipv6.google.com",28);
        foreach (string ip in new[] {"::1","fe80::1","fd00::1","::ffff:127.0.0.1","2001:db8::1","ff02::1","2002:7f00:1::"})
            Check(Parse(Response(q6,28,ip),q6,28).Length==0, "özel IPv6 " + ip);
        Check(Parse(Response(q6,28,"2606:4700:4700::1111"), q6,28).Length==1, "IPv6");
        byte[] bad = Response(question,1,"1.1.1.1");
        bad[0] ^= 1;
        Reject(delegate { Parse(bad, question,1); }, "DNS işlem kimliği");
        bad[0] ^= 1; bad[14] ^= 1;
        Reject(delegate { Parse(bad, question,1); }, "DNS soru adı");
        bad[14] ^= 1; bad[2] |= 2;
        Reject(delegate { Parse(bad, question,1); }, "DNS kesik yanıt");
        foreach (int n in new[] { 0, 2, 5, 12, 16, 18, 20, question.Length-1 }) {
            byte[] truncated = new byte[n]; Array.Copy(question,truncated,n);
            Check(Answer(truncated)==null,"eksik DNS "+n);
        }
        Check(Connect("CONNECT discord.com:443 HTTP/1.1")=="discord.com","CONNECT");
        foreach (string request in new[] { "GET / HTTP/1.1", "CONNECT 127.0.0.1:443 HTTP/1.1", "CONNECT a.example.org:80 HTTP/1.1",
             "CONNECT localhost:443 HTTP/1.0", "CONNECT a.net:443 HTTP/9", new string('X', 8200) })
            Check(Connect(request)==null, "CONNECT reddi");
        Check(JosqueProxy.IsUpdateHost("updates.discord.com") && JosqueProxy.IsUpdateHost("cdn.dl2.discordapp.net") &&
            !JosqueProxy.IsUpdateHost("nodl2.discordapp.net") && !JosqueProxy.IsUpdateHost("updates.discord.com.local"), "Discord güncelleme kapsamı");
        var order=(List<int>)Proxy("BuildOrder").Invoke(null,new object[]{"updates.discord.com"});
        int multi = Array.IndexOf(JosqueProxy.Strategies,"multi"), rec = Array.IndexOf(JosqueProxy.Strategies,"tlsrec");
        Check(JosqueProxy.ChooseUpdateMethod(rec, i => i == multi) == multi, "TLS 1.2 reset selects working multi");
        int attempts = 0;
        Check(JosqueProxy.ChooseUpdateMethod(multi, i => { attempts++; return false; }) == -1 && attempts == 4,
            "failed updater probes stay unverified without duplicates");
        Check(order.Count>=2 && JosqueProxy.Strategies[order[1]]=="split2" && order.Contains(0), "Discord indirme yedek yöntem sırası");
        byte[] serverHello = {22,3,3,0,56,2};
        Check(JosqueProxy.ServerHello(serverHello,6) && !JosqueProxy.ServerHello(serverHello,5) &&
            !JosqueProxy.ServerHello(new byte[]{21,3,3,0,2,2},6) && !JosqueProxy.ServerHello(new byte[]{22,3,3,0,0,2},6) &&
            !JosqueProxy.ServerHello(new byte[]{22,3,3,0,4,1},6), "eksik veya geçersiz TLS yanıtı");
        string okHttp = "HTTP/1.0 200 OK\r\n\r\n";
        string manifest = "{\"full\":{\"host_version\":[1,0,3],\"url\":\"https://example.org/file\"}}";
        Func<string,int> read = response => ConnectionCheck.ReadResponse(new MemoryStream(Encoding.UTF8.GetBytes(response)),true);
        Check(read(okHttp+manifest)==200 && read(okHttp+"{}")==0 && read(okHttp+"<html>")==0 &&
            read(okHttp+manifest.Replace("https:","http:"))==0 && read(okHttp.Replace("200","403")+manifest)==0,
            "güncelleme listesi şema ve durum denetimi");
        byte[] hello=Hello("discord.com");
        for(int i=1; i<=hello.Length; i++)
           Check(ReadHello(Record(hello,i))=="discord.com","TLS kayıt bölünmesi "+i);
        hello[3]--;
        Check(ReadHello(Record(hello,hello.Length))==null,"hatalı TLS başlığı");
        Check(ReadHello(new byte[] {22,3,1,127,255})==null,"TLS kayıt boyutu");
        var rand = new Random(42);
        for(int i=0;i<250;i++) {
            byte[] input = new byte[rand.Next(0,512)];
            rand.NextBytes(input);
            Answer(input);
            ReadHello(input);
        }
        Check(new HashSet<string>(JosqueProxy.Strategies).Count == JosqueProxy.Strategies.Length,"yöntem listesi");
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var lineA = NetworkMethods.Key(new[] { first });
        var lineB = NetworkMethods.Key(new[] { second });
        Check(lineA != lineB && NetworkMethods.Key(new Guid[0]) == null, "farklı ağlar, kimliksiz ağ");
        Check(NetworkMethods.Key(new[] { first, second }) == NetworkMethods.Key(new[] { second, first, first }), "bağdaştırıcı sırasından bağımsız");
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            NetworkMethods.Remember(path, lineA, "plain");
            using (var locked = File.OpenRead(path))
            {
                bool rejected = false;
                try { NetworkMethods.Remember(path, lineB, "tlsrec"); }
                catch (IOException error) { rejected = error.HResult == unchecked((int)0x80070020); }
                Check(rejected && NetworkMethods.History(path).Length == 1 && NetworkMethods.Recall(path, lineB) == -1,
                    "kilitli geçmiş değişmemeli");
                Check(!Array.Exists(Directory.GetFiles(Path.GetDirectoryName(path)), f => f.StartsWith(path + ".", StringComparison.OrdinalIgnoreCase)),
                    "başarısız kaydın geçici dosyası temizlenmeli");
            }
            using (var reader = File.OpenRead(path))
            using (var release = new System.Threading.Timer(_ => reader.Close(), null, 15, System.Threading.Timeout.Infinite))
                NetworkMethods.Remember(path, lineB, "tlsrec");
            Check(NetworkMethods.Recall(path, lineA) == Array.IndexOf(JosqueProxy.Strategies,"plain") &&
                NetworkMethods.Recall(path, lineB) == Array.IndexOf(JosqueProxy.Strategies,"tlsrec"), "ağ değişince yöntemi geri çağır");
            NetworkMethods.Remember(path, lineA, "not-a-method");
            Check(NetworkMethods.History(path).Length == 2 && !File.ReadAllText(path).Contains(first.ToString()), "geçersiz yöntem ve gizlilik");
            for (int n=0; n<15; n++) NetworkMethods.Remember(path, NetworkMethods.Key(new[] { Guid.NewGuid() }), "plain");
            Check(NetworkMethods.History(path).Length == 12 && NetworkMethods.Recall(path, lineA) == -1, "sınırlı yerel geçmiş");
            File.WriteAllText(path, lineB + "|invalid\r\njunk");
            Check(NetworkMethods.Recall(path, lineB) == -1, "bozuk geçmiş");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
        Console.WriteLine("PASS  {0} kontroller + 250 bozuk veri örneği ({1} bit)", cases, IntPtr.Size*8);
    }
}
