// JosqueDPI · EMYDPI v2.0.0'dan türetilmiştir. İzinler ve telif için LICENSE dosyasına bakın.
// https://github.com/yigitislamoglu/EMYDPI/tree/v2.0.0
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

public static class JosqueProxy
{
    public const string Version = "4.0.2";
    static readonly object LogLock = new object();
    static string LogPath, StatePath;
    static string networkKey, historyPath;
    static readonly object StateLock = new object();
    static int activeVersion;
    static string Mode = "auto";
    static string[] Domains = new string[0];
    static Func<TcpClient, bool> OwnsConnection;
    static TcpListener Listener, V6Listener;
    static RouteTable OriginalTarget;
    static Func<int, string, Socket> ExitSocket;
    static Socket Dns;
    static volatile bool Stopped;
    static readonly Semaphore Connections = new Semaphore(192, 192);
    static readonly Semaphore DnsSlots = new Semaphore(64, 64);

    // ================= yöntemler =================
    // oob2     : kaydın 1. baytından sonra 1 bayt TCP "acil veri" (URG). Sunucu bu baytı akıştan atar, DPI akışı
    //            farklı birleştirebilir.
    // oob      : aynısı, acil bayt alan adının 1. harfinden sonra.
    // disorder : ilk 2 bayt TTL=1 ile gönderilir ve yolda kaybolur; Windows onu sonradan tekrar yollar. Sunucu
    //            parçaları sıraya koyar, DPI ise paketin başını sonda görür.
    // fake     : önce içinde zararsız bir alan adı olan SAHTE ClientHello, sunucuya ulaşamayacak kadar kısa ömürlü
    //            (TTL=5) gönderilir. DPI onu okur ve bağlantıya izin verir; gerçeği hemen arkasından gider.
    // fake3/8  : aynısı, operatör cihazının yakın / uzak olduğu hatlar için TTL=3 / TTL=8.
    // mix      : tlsrec + disorder + fake bir arada.
    // tlsrec   : ClientHello alan adının 1. harfinden iki TLS kaydına bölünür.
    // recfrag  : tlsrec + alan adı bitene kadar 1 baytlık TCP parçaları.
    // multi    : alan adı 3 baytlık çok sayıda TLS kaydına bölünür.
    // frag     : alan adı bitene kadar 1 baytlık TCP parçaları.
    public static readonly string[] Strategies = {
        "plain", "tlsrec", "oob2", "oob", "disorder", "fake", "fake8", "fake3", "mix", "recfrag", "multi", "frag", "split2"
    };
    const string StateVersion = "v5:";
    const int ConnectTimeoutMs = 3000;
    const int ReplyTimeoutMs = 3000;

    static volatile int Learned = Array.IndexOf(Strategies, "tlsrec");
    static readonly Dictionary<string, int> HostLearned = new Dictionary<string, int>();
    static readonly object UpdateLock = new object();
    static int updateNetwork = -1, updateMethod = -1, updateChecked;
    static string updateAddress;
    static readonly int[] FailStreak = new int[Strategies.Length];

    // ================= log =================
    // [+] başarılı   [i] bilgi   [!] sorun
    public static void Log(string msg)
    {
        string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + msg;
        if (LogPath == null) return;
        lock (LogLock)
        {
            try
            {
                FileInfo fi = new FileInfo(LogPath);
                if (fi.Exists && fi.Length > 512 * 1024)
                {
                    // son yarısını sakla, tamamen silme
                    string old = File.ReadAllText(LogPath, Encoding.UTF8);
                    int cut = old.IndexOf('\n', old.Length / 2);
                    File.WriteAllText(LogPath, cut > 0 ? old.Substring(cut + 1) : "", new UTF8Encoding(false));
                }
                File.AppendAllText(LogPath, line + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }
    }

    // Aynı sorun art arda yüzlerce kez yazılmasın
    static readonly Dictionary<string, DateTime> LastLog = new Dictionary<string, DateTime>();
    static void LogOnce(string key, int seconds, string msg)
    {
        lock (LastLog)
        {
            if (LastLog.Count > 1024) LastLog.Clear();
            DateTime t;
            if (LastLog.TryGetValue(key, out t) && (DateTime.Now - t).TotalSeconds < seconds) return;
            LastLog[key] = DateTime.Now;
        }
        Log(msg);
    }

    static string ServiceOf(string host)
    {
        if (JosqueRoutes.Within(host, JosqueRoutes.Roblox)) return "Roblox";
        if (JosqueRoutes.Within(host, JosqueRoutes.Discord)) return "Discord";
        return "Özel profil";
    }

    public static int Start(Settings settings, string logPath, Func<TcpClient, bool> ownsConnection)
    {
        return StartCore(settings, logPath, ownsConnection, null, 0);
    }

    internal static void StartAutomatic(int port, RouteTable target, Func<int, string, Socket> exit)
    {
        if (target == null || port < 1024 || port > 65535) throw new ArgumentException();
        ExitSocket = exit;
        StartCore(new Settings { Mode = "auto", Sites = new SiteProfile[0] }, null, null, target, port);
    }

    static int StartCore(Settings settings, string logPath, Func<TcpClient, bool> ownsConnection, RouteTable target, int port)
    {
        OriginalTarget = target;
        OwnsConnection = ownsConnection;
        Domains = settings.Namespaces();
        var tests = settings.CheckHosts();
        TestHost = tests.Length == 0 || ownsConnection != null ? null : tests[0];
        Mode = settings.Mode;
        LogPath = logPath;
        StatePath = logPath == null ? null : Path.Combine(Path.GetDirectoryName(logPath), "strategy.txt");
        historyPath = logPath == null ? null : Path.Combine(Path.GetDirectoryName(logPath), "networks.txt");
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        ServicePointManager.DefaultConnectionLimit = 32;
        ThreadPool.SetMinThreads(32, 32);
        if (Mode == "auto") LoadLearned(netVersion);
        bool application = ownsConnection != null || target != null;
        Listener = application ? new TcpListener(IPAddress.Loopback, port) :
            new TcpListener(IPAddress.Parse(JosqueRoutes.Address), 443);
        try
        {
            Listener.ExclusiveAddressUse = true;
            Listener.Start(256);
            if (!application) StartDns(JosqueRoutes.Address);
            NetworkChange.NetworkAddressChanged += OnNetworkChanged;
            NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
            if (target != null && Socket.OSSupportsIPv6)
            {
                V6Listener = new TcpListener(IPAddress.IPv6Loopback, port);
                V6Listener.ExclusiveAddressUse = true;
                V6Listener.Start(256);
                new Thread(() => Accept(V6Listener)) { IsBackground = true }.Start();
            }
            new Thread(() => Accept(Listener)) { IsBackground = true }.Start();
            Log("[+] JosqueDPI " + Version + " başladı · yöntem: " + Mode);
            if (Mode == "auto" && TestHost != null) ThreadPool.QueueUserWorkItem(delegate { Tune(); });
            return ((IPEndPoint)Listener.LocalEndpoint).Port;
        }
        catch { Stop(); throw; }
    }

    public static void Stop()
    {
        Stopped = true;
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
        lock (StateLock)
        {
            if (pendingNetwork != null) pendingNetwork.Dispose();
            pendingNetwork = null;
        }
        if (Listener != null) Listener.Stop();
        if (V6Listener != null) V6Listener.Stop();
        if (Dns != null) Dns.Close();
    }

    static void Accept(TcpListener listener)
    {
        while (!Stopped)
        {
            TcpClient client;
            try { client = listener.AcceptTcpClient(); }
            catch (ObjectDisposedException) { return; }
            catch (InvalidOperationException) { return; }
            catch (SocketException) { if (!Stopped) Thread.Sleep(150); continue; }
            if (!IPAddress.IsLoopback(((IPEndPoint)client.Client.RemoteEndPoint).Address) || !Connections.WaitOne(0))
            {
                client.Close();
                continue;
            }
            // Handshakes may block on DNS or Tor. The relay releases this thread once connected.
            var worker = new Thread(Handle, 256 * 1024) { IsBackground = true };
            worker.Start(client);
        }
    }

    static int netVersion = 0;
    static Timer pendingNetwork;
    static void OnNetworkChanged(object sender, EventArgs args)
    {
        // Coalesce Wi-Fi/VPN events without keeping a thread asleep for each one.
        lock (StateLock)
        {
            if (Stopped) return;
            if (pendingNetwork != null) pendingNetwork.Dispose();
            pendingNetwork = new Timer(RefreshNetwork, Interlocked.Increment(ref netVersion), 2000, Timeout.Infinite);
        }
    }

    static void RefreshNetwork(object version)
    {
        int my = (int)version;
        if (Stopped || my != netVersion) return;
        lock (HostLearned)
        {
            HostLearned.Clear();
            Array.Clear(FailStreak, 0, FailStreak.Length);
        }
        lock (Cache) Cache.Clear();
        GoodResolver = 0;
        if (Mode == "auto") LoadLearned(my);
        if (Stopped || my != netVersion) return;
        LogOnce("net", 10, "[i] Ağ değişti (Wi-Fi, modem veya VPN). Bağlantı yeniden kontrol ediliyor.");
        if (TestHost != null && Mode == "auto") Tune();
    }

    static void LoadLearned(int generation)
    {
        string key = StatePath == null ? null : NetworkMethods.Current();
        int learned = -1;
        try
        {
            learned = NetworkMethods.Recall(historyPath, key);
            if (learned < 0 && (key == null || !File.Exists(historyPath)) && File.Exists(StatePath))
            {
                string s = File.ReadAllText(StatePath).Trim();
                if (s.StartsWith(StateVersion, StringComparison.Ordinal)) learned = Array.IndexOf(Strategies, s.Substring(StateVersion.Length));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        lock (StateLock)
        {
            if (generation != netVersion || Stopped) return;
            activeVersion = generation;
            networkKey = key;
            Learned = learned >= 0 ? learned : Array.IndexOf(Strategies, "tlsrec");
        }
    }

    static void SaveLearned(int i, int generation)
    {
        bool changed;
        lock (StateLock)
        {
            if (Stopped || generation != netVersion || generation != activeVersion) return;
            changed = Learned != i;
            Learned = i;
            if (StatePath == null) return;
            try
            {
                NetworkMethods.Remember(historyPath, networkKey, Strategies[i]);
                File.WriteAllText(StatePath, StateVersion + Strategies[i]);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        if (changed) Log("[i] Bu hatta işe yarayan yöntem kaydedildi: " + Strategies[i]);
    }

    static bool ReadExact(Stream s, byte[] buf, int off, int len)
    {
        while (len > 0)
        {
            int n = s.Read(buf, off, len);
            if (n <= 0) return false;
            off += n; len -= n;
        }
        return true;
    }

    static bool IsAllowed(string host)
    {
        return JosqueRoutes.Matches(host, Domains);
    }

    // Bazı TLS kitaplıkları tek ClientHello mesajını birden fazla kayıtta gönderir.
    static byte[] ReadHello(Stream stream, byte[] header)
    {
        byte[] body = null;
        int target = -1;
        for (int parts = 0; parts < 32; parts++)
        {
            byte[] current = parts == 0 ? header : new byte[5];
            if (!ReadExact(stream, current, 0, 5) || current[0] != 0x16 || current[1] != 3) return null;
            int length = (current[3] << 8) | current[4];
            int offset = body == null ? 0 : body.Length;
            if (length < 1 || length + offset > 16384) return null;
            Array.Resize(ref body, offset + length);
            if (!ReadExact(stream, body, offset, length) || body[0] != 1) return null;
            if (body.Length < 4) continue;
            if (target < 0) target = 4 + (body[1] << 16) + (body[2] << 8) + body[3];
            if (target > 16384 || target < 40 || body.Length > target) return null;
            if (body.Length < target) continue;
            header[3] = (byte)(target >> 8);
            header[4] = (byte)target;
            return body;
        }
        return null;
    }

    static string ParseSni(byte[] body, out int nameOffset, out int nameLen)
    {
        nameOffset = -1; nameLen = 0;
        try
        {
            int p = 0;
            if (body[p] != 0x01) return null;        // ClientHello
            p += 4;                                  // handshake başlığı
            p += 2 + 32;                             // sürüm + random
            p += 1 + body[p];                        // session id
            p += 2 + ((body[p] << 8) | body[p + 1]); // cipher suites
            p += 1 + body[p];                        // compression
            int extEnd = p + 2 + ((body[p] << 8) | body[p + 1]);
            if (extEnd != body.Length) return null;
            p += 2;
            while (p + 4 <= extEnd)
            {
                int type = (body[p] << 8) | body[p + 1];
                int len = (body[p + 2] << 8) | body[p + 3];
                p += 4;
                if (p + len > extEnd) return null;
                if (type == 0)
                {
                    if (len < 6 || ((body[p] << 8) | body[p + 1]) != len - 2) return null;
                    int q = p + 2;                   // server_name_list uzunluğu
                    if (body[q] == 0)                // host_name
                    {
                        nameLen = (body[q + 1] << 8) | body[q + 2];
                        nameOffset = q + 3;
                        if (nameLen <= 0 || nameLen > 253 || nameOffset + nameLen != p + len) return null;
                        string name = Encoding.ASCII.GetString(body, nameOffset, nameLen).ToLowerInvariant();
                        foreach (char ch in name)
                            if (!((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '.')) return null;
                        return name;
                    }
                }
                p += len;
            }
        }
        catch { }
        return null;
    }

    // ================= şifreli DNS =================
    // Önce Cloudflare. 0,4 sn içinde cevap gelmezse beklemeden yedekler de sorulur, ilk doğru cevap kullanılır.
    // (Bazı operatörler 1.1.1.1'i engelliyor; bu yüzden Cloudflare'in birden fazla adresi var.)
    static readonly string[] Resolvers = {
        "https://1.1.1.1/dns-query", "https://[2606:4700:4700::1111]/dns-query", "https://1.0.0.1/dns-query",
        "https://8.8.8.8/dns-query", "https://[2001:4860:4860::8888]/dns-query", "https://8.8.4.4/dns-query",
        "https://94.140.14.140/dns-query", "https://162.159.36.1/dns-query", "https://162.159.46.1/dns-query"
    };
    static readonly string[] ResolverNames = {
        "Cloudflare 1.1.1.1", "Cloudflare IPv6", "Cloudflare 1.0.0.1", "Google 8.8.8.8", "Google IPv6",
        "Google 8.8.4.4", "AdGuard 94.140.14.140", "Cloudflare 162.159.36.1", "Cloudflare 162.159.46.1"
    };
    static volatile int GoodResolver = 0;
    class CacheEntry { public string[] Ips; public DateTime Expires; }
    static readonly Dictionary<string, CacheEntry> Cache = new Dictionary<string, CacheEntry>();

    static byte[] BuildQuery(string host, int type, int id)
    {
        List<byte> q = new List<byte>(new byte[] { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 });
        foreach (string label in host.TrimEnd('.').Split('.'))
        {
            byte[] b = Encoding.ASCII.GetBytes(label);
            q.Add((byte)b.Length); q.AddRange(b);
        }
        q.AddRange(new byte[] { 0, (byte)(type >> 8), (byte)type, 0, 1 });
        return q.ToArray();
    }

    static int SkipName(byte[] m, int p)
    {
        while (p < m.Length)
        {
            int l = m[p];
            if (l == 0) return p + 1;
            if ((l & 0xC0) == 0xC0) return p + 2;
            p += 1 + l;
        }
        return p;
    }

    // Yerel ağ adresleri ve operatör engel sayfası gerçek sunucu olamaz (sahte DNS cevabı)
    internal static bool IsPublic(byte a, byte b, byte c)
    {
        if (a == 0 || a == 10 || a == 127 || a >= 224) return false;
        if (a == 169 && b == 254) return false;
        if (a == 172 && b >= 16 && b <= 31) return false;
        if (a == 192 && b == 168) return false;
        if (a == 100 && b >= 64 && b <= 127) return false;
        if (a == 192 && (b == 0 && (c == 0 || c == 2) || b == 88 && c == 99)) return false;
        if (a == 198 && (b == 18 || b == 19 || b == 51 && c == 100)) return false;
        if (a == 203 && b == 0 && c == 113) return false;
        if (a == 195 && b == 175 && c == 254) return false;
        return true;
    }

    static string[] ParseAnswer(byte[] m, byte[] query, int want, out int ttl)
    {
        ttl = 300;
        List<string> res = new List<string>();
        if (m.Length < query.Length || (m[2] & 0xFA) != 0x80 || m[0] != query[0] || m[1] != query[1] ||
            m[4] != 0 || m[5] != 1) throw new IOException("Beklenmeyen DNS yanıtı.");
        for (int i = 12; i < query.Length; i++)
            if (m[i] != query[i]) throw new IOException("DNS sorusu eşleşmedi.");
        int rcode = m[3] & 0x0F;
        if (rcode == 3) return res.ToArray();                              // böyle bir ad yok
        if (rcode != 0) throw new IOException("DNS hatası " + rcode);
        int an = (m[6] << 8) | m[7], p = query.Length;
        for (int i = 0; i < an; i++)
        {
            p = SkipName(m, p);
            if (p + 10 > m.Length) throw new IOException("Eksik DNS yanıtı.");
            int type = (m[p] << 8) | m[p + 1];
            int family = (m[p + 2] << 8) | m[p + 3];
            int t = (m[p + 4] << 24) | (m[p + 5] << 16) | (m[p + 6] << 8) | m[p + 7];
            int rdlen = (m[p + 8] << 8) | m[p + 9];
            p += 10;
            if (p + rdlen > m.Length) throw new IOException("Eksik DNS adresi.");
            if (family == 1 && type == want)
            {
                if (type == 1 && rdlen == 4 && IsPublic(m[p], m[p + 1], m[p + 2]))
                    res.Add(m[p] + "." + m[p + 1] + "." + m[p + 2] + "." + m[p + 3]);
                if (type == 28 && rdlen == 16 && (m[p] & 0xE0) == 0x20 &&
                    !(m[p] == 0x20 && (m[p+1] == 2 || (m[p+1] == 1 && (m[p+2] == 0 || (m[p+2] == 13 && m[p+3] == 184))))) &&
                    !(m[p] == 0x3F && (m[p+1] & 0xF0) == 0xF0))
                {
                    byte[] ip = new byte[16];
                    Array.Copy(m, p, ip, 0, ip.Length);
                    res.Add(new IPAddress(ip).ToString());
                }
                ttl = Math.Min(ttl, t);
            }
            p += rdlen;
        }
        return res.ToArray();
    }

    static string[] QueryOne(int r, string host, int type, out int ttl)
    {
        string url = Resolvers[r];
        byte[] query = BuildQuery(host, type, 0);
        string dns = Convert.ToBase64String(query).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url + "?dns=" + dns);
        req.Accept = "application/dns-message";
        req.Timeout = 2500;
        req.ReadWriteTimeout = 2500;
        req.Proxy = null;
        req.AllowAutoRedirect = false;
        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
        using (Stream s = resp.GetResponseStream())
        using (MemoryStream ms = new MemoryStream())
        {
            if (resp.StatusCode != HttpStatusCode.OK || !resp.ContentType.StartsWith("application/dns-message", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Geçersiz DNS yanıtı.");
            byte[] buf = new byte[4096];
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0)
            {
                if (ms.Length + n > 65535) throw new IOException("DNS yanıtı çok uzun.");
                ms.Write(buf, 0, n);
            }
            return ParseAnswer(ms.ToArray(), query, type, out ttl);
        }
    }

    class Race { public string[] Ips; public int Ttl; public volatile int Winner = -1; public int Left; public ManualResetEventSlim Done = new ManualResetEventSlim(false); }

    static string[] Lookup(string host, int type)
    {
        int version = netVersion;
        List<int> order = new List<int>();
        order.Add(GoodResolver);
        for (int i = 0; i < Resolvers.Length; i++) if (!order.Contains(i)) order.Add(i);
        Race race = new Race();
        race.Left = order.Count;
        int next = 0;
        int[] waves = { 1, 2, 2, 4 };
        for (int w = 0; w < waves.Length && race.Winner < 0; w++)
        {
            for (int k = 0; k < waves[w] && next < order.Count; k++)
            {
                int r = order[next++];
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        int ttl;
                        string[] ips = QueryOne(r, host, type, out ttl);
                        lock (race) { if (race.Winner < 0) { race.Ips = ips; race.Ttl = ttl; race.Winner = r; race.Done.Set(); } }
                    }
                    catch { }
                    if (Interlocked.Decrement(ref race.Left) == 0) race.Done.Set();
                });
            }
            race.Done.Wait(w == waves.Length - 1 ? 3000 : 400);
        }
        if (race.Winner < 0 || version != netVersion) return null;
        if (GoodResolver != race.Winner)
        {
            GoodResolver = race.Winner;
            LogOnce("dns" + race.Winner, 600, "[i] DNS sunucusu: " + ResolverNames[race.Winner]);
        }
        if (race.Ips.Length > 0)
        {
            int ttl = Math.Max(1, Math.Min(race.Ttl, 1800));
            lock (Cache)
            {
                if (Cache.Count >= 1024) Cache.Clear();
                Cache[type + ":" + host] = new CacheEntry { Ips = race.Ips, Expires = DateTime.UtcNow.AddSeconds(ttl) };
            }
        }
        return race.Ips;
    }

    static readonly object[] ResolutionLocks = Array.ConvertAll(new int[64], delegate(int i) { return new object(); });
    static string[] ResolveRecord(string host, int type)
    {
        lock (ResolutionLocks[host.GetHashCode() & 63])
        {
            CacheEntry e;
            lock (Cache)
                if (Cache.TryGetValue(type + ":" + host, out e) && e.Expires > DateTime.UtcNow) return e.Ips;
            return Lookup(host, type);
        }
    }

    internal static string[] Resolve(string host)
    {
        var ips = ResolveRecord(host, 1);
        if (ips != null && ips.Length == 0 && Socket.OSSupportsIPv6)
            return ResolveRecord(host, 28);
        return ips;
    }

    static void StartDns(string ip)
    {
        Socket s = Dns = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        s.ExclusiveAddressUse = true;
        s.IOControl(unchecked((int)0x9800000C), new byte[] { 0, 0, 0, 0 }, null);
        s.Bind(new IPEndPoint(IPAddress.Parse(ip), 53));
        var thread = new Thread(delegate ()
        {
            while (!Stopped)
            {
                try
                {
                    byte[] buf = new byte[1500];
                    EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    int n = s.ReceiveFrom(buf, ref from);
                    if (!IPAddress.IsLoopback(((IPEndPoint)from).Address) || !DnsSlots.WaitOne(0)) continue;
                    EndPoint to = from;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try { byte[] a = AnswerDns(buf, n); if (a != null) s.SendTo(a, to); }
                        catch (SocketException) { }
                        catch (ObjectDisposedException) { }
                        finally { DnsSlots.Release(); }
                    });
                }
                catch (ObjectDisposedException) { return; }
                catch (SocketException) { if (!Stopped) Thread.Sleep(50); }
            }
        });
        thread.IsBackground = true;
        thread.Start();
    }

    static byte[] AnswerDns(byte[] q, int n)
    {
        if (n < 17 || (q[2] & 0xF8) != 0 || q[4] != 0 || q[5] != 1) return null;
        StringBuilder name = new StringBuilder();
        int p = 12;
        while (p < n && q[p] != 0)
        {
            int l = q[p];
            if (l > 63 || p + 1 + l >= n) return null;
            if (name.Length > 0) name.Append('.');
            name.Append(Encoding.ASCII.GetString(q, p + 1, l));
            p += 1 + l;
        }
        int qEnd = p + 5;
        if (qEnd > n) return null;
        int type = (q[p + 1] << 8) | q[p + 2];
        string host = name.ToString().ToLowerInvariant();
        if (host.Length > 253 || q[p+3] != 0 || q[p+4] != 1) return null;

        byte rcode = 0;
        string[] ips = new string[0];
        if (!IsAllowed(host)) rcode = 5;                          // REFUSED
        else if (type == 1 || type == 28)
        {
            try { if (JosqueRoutes.Normalize(host) != host) return null; }
            catch (FormatException) { return null; }
            // Ses sunucuları (*.discord.media) farklı portlar kullanabildiği için gerçek adresleri verilir
            if (host.EndsWith(".discord.media") && host != "latency.discord.media")
            {
                ips = ResolveRecord(host, type);
                if (ips == null) { ips = new string[0]; rcode = 2; }
            }
            else if (type == 1) ips = new string[] { JosqueRoutes.Address };
        }
        int max = (512 - qEnd) / (type == 28 ? 28 : 16);
        if (ips.Length > max) Array.Resize(ref ips, max);
        List<byte> a = new List<byte>(qEnd + 16 * ips.Length);
        for (int i = 0; i < qEnd; i++) a.Add(q[i]);
        a[2] = (byte)(0x80 | (q[2] & 0x01)); a[3] = (byte)(0x80 | rcode);
        a[4] = 0; a[5] = 1; a[6] = 0; a[7] = (byte)ips.Length; a[8] = a[9] = a[10] = a[11] = 0;
        foreach (string ip in ips)
        {
            byte[] bytes = IPAddress.Parse(ip).GetAddressBytes();
            a.AddRange(new byte[] { 0xC0, 0x0C, 0, (byte)type, 0, 1, 0, 0, 0, 15, 0, (byte)bytes.Length });
            a.AddRange(bytes);
        }
        return a.ToArray();
    }

    // ================= gönderim =================
    static byte[] Record(byte[] hdr, byte[] body, int off, int len)
    {
        byte[] r = new byte[5 + len];
        r[0] = hdr[0]; r[1] = hdr[1]; r[2] = hdr[2];
        r[3] = (byte)(len >> 8); r[4] = (byte)len;
        Array.Copy(body, off, r, 5, len);
        return r;
    }

    static byte[] Join(byte[] a, byte[] b)
    {
        byte[] r = new byte[a.Length + b.Length];
        Array.Copy(a, r, a.Length); Array.Copy(b, 0, r, a.Length, b.Length);
        return r;
    }

    static void Send(Socket s, byte[] b, int off, int len)
    {
        while (len > 0)
        {
            int n = s.Send(b, off, len, SocketFlags.None);
            if (n <= 0) throw new IOException("Bağlantı kapandı.");
            off += n; len -= n;
        }
    }

    static void SendChunked(Socket s, byte[] b, int until, int chunk, int delayMs)
    {
        until = Math.Min(until, b.Length);
        int i = 0;
        for (; i < until; i += chunk) { Send(s, b, i, Math.Min(chunk, until - i)); Thread.Sleep(delayMs); }
        if (i < b.Length) Send(s, b, i, b.Length - i);
    }

    // Parça TTL=1 ile gider, ilk yönlendiricide ölür. TTL geri alınınca Windows onu normal şekilde tekrar yollar.
    static void SendLost(Socket s, byte[] b, int off, int len)
    {
        short ttl = s.Ttl;
        s.Ttl = 1;
        Send(s, b, off, len);
        Thread.Sleep(5);
        s.Ttl = ttl;
    }

    [DllImport("mswsock.dll", SetLastError = true)]
    static extern bool TransmitFile(IntPtr socket, IntPtr file, int bytes, int perSend, IntPtr overlapped, IntPtr buffers, int flags);
    [DllImport("kernel32.dll")]
    static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")]
    static extern IntPtr CreateEvent(IntPtr sa, bool manual, bool initial, string name);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sa, uint mode, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteFile(IntPtr h, byte[] b, int n, out int written, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern uint SetFilePointer(IntPtr h, int low, IntPtr high, uint origin);
    static void PutFile(IntPtr h, byte[] b, int off, int len)
    {
        byte[] part = new byte[len];
        Array.Copy(b, off, part, 0, len);
        int w;
        SetFilePointer(h, 0, IntPtr.Zero, 0);
        if (!WriteFile(h, part, len, out w, IntPtr.Zero) || w != len) throw new IOException("geçici dosya yazılamadı");
    }
    // İstemci Windows'larda aynı anda en fazla 2 TransmitFile çalışır; fazlası sırada beklerse sahte veri gitmez
    static readonly Semaphore FakeSlots = new Semaphore(2, 2);

    // Sahte veriyi kısa ömürlü paketle gönderir, aynı yere gerçek veriyi koyar.
    // Windows dosyadan gönderilen veriyi kopyalamaz: paket yolda kaybolup tekrar gönderildiğinde dosyanın
    // güncel içeriği (gerçek veri) gider. Böylece sürücü veya yönetici yetkisi olmadan sahte paket gönderilebilir.
    static void SendFake(Socket s, byte[] real, byte[] fake, int off, int len, short fakeTtl)
    {
        if (!FakeSlots.WaitOne(3000)) throw new IOException("sahte paket sırası dolu");
        string path = Path.Combine(Path.GetTempPath(), "josquedpi-" + Guid.NewGuid().ToString("N") + ".tmp");
        IntPtr fh = new IntPtr(-1), ov = IntPtr.Zero, ev = IntPtr.Zero;
        short ttl = s.Ttl;
        bool started = false;
        try
        {
            // okuma+yazma, yeni dosya, geçici + kapanınca silinir
            fh = CreateFile(path, 0xC0000000, 0, IntPtr.Zero, 1, 0x04000100, IntPtr.Zero);
            if (fh == new IntPtr(-1)) throw new IOException("geçici dosya açılamadı");
            PutFile(fh, fake, off, len);
            SetFilePointer(fh, 0, IntPtr.Zero, 0);
            int size = Marshal.SizeOf(typeof(NativeOverlapped));
            ov = Marshal.AllocHGlobal(size);
            for (int i = 0; i < size; i++) Marshal.WriteByte(ov, i, 0);
            ev = CreateEvent(IntPtr.Zero, true, false, null);
            NativeOverlapped no = new NativeOverlapped(); no.EventHandle = ev;
            Marshal.StructureToPtr(no, ov, false);
            s.Ttl = fakeTtl;
            if (!TransmitFile(s.Handle, fh, len, len, ov, IntPtr.Zero, 0x20 | 0x04))
            {
                int err = Marshal.GetLastWin32Error();
                if (err != 997) throw new IOException("TransmitFile " + err);      // 997: işlem sürüyor
            }
            started = true;
            Thread.Sleep(4);
            PutFile(fh, real, off, len);
        }
        finally
        {
            try { s.Ttl = ttl; } catch { }
            IntPtr f = fh, o = ov, e = ev; bool st = started;
            ThreadPool.QueueUserWorkItem(delegate
            {
                // veri karşıya ulaşana (veya bağlantı kapanana) kadar dosya açık kalmalı
                if (st && WaitForSingleObject(e, 15000) != 0)
                {
                    try { s.Close(); } catch (ObjectDisposedException) { }
                    if (WaitForSingleObject(e, 5000) != 0) return; // Devam eden çekirdek işleminin belleğini serbest bırakma.
                }
                if (f != new IntPtr(-1)) CloseHandle(f);
                if (o != IntPtr.Zero) Marshal.FreeHGlobal(o);
                if (e != IntPtr.Zero) CloseHandle(e);
                FakeSlots.Release();
            });
        }
    }

    // ClientHello'nun aynı uzunlukta, engelsiz bir ad taşıyan kopyası
    static byte[] MakeFake(byte[] data, int nameAt, int nameLen)
    {
        byte[] f = (byte[])data.Clone();
        Random rnd = new Random(Guid.NewGuid().GetHashCode());
        const string tail = ".com";
        for (int i = 0; i < nameLen; i++)
        {
            int t = i - (nameLen - tail.Length);
            f[nameAt + i] = (byte)(t >= 0 ? tail[t] : (char)('a' + rnd.Next(26)));
        }
        return f;
    }

    static void SendHello(Socket ss, string strategy, byte[] hdr, byte[] body, int nameOff, int nameLen)
    {
        int recLen = body.Length;
        int a = nameOff + 1;
        byte[] all = new byte[5 + recLen];
        Array.Copy(hdr, all, 5); Array.Copy(body, 0, all, 5, recLen);

        switch (strategy)
        {
            case "plain":
                Send(ss, all, 0, all.Length);
                break;
            case "split2":
                Send(ss, all, 0, 2);
                Thread.Sleep(2);
                Send(ss, all, 2, all.Length - 2);
                break;
            case "oob":
            case "oob2":
                {
                    int cut = strategy == "oob" ? 5 + a : 1;
                    Send(ss, all, 0, cut);
                    if (strategy == "oob2") Thread.Sleep(5);
                    ss.Send(new byte[] { 0 }, 0, 1, SocketFlags.OutOfBand);   // sunucu bu baytı akıştan atar
                    if (strategy == "oob2") Thread.Sleep(5);
                    Send(ss, all, cut, all.Length - cut);
                    break;
                }
            case "disorder":
                SendLost(ss, all, 0, 2);
                Send(ss, all, 2, all.Length - 2);
                break;
            case "fake":
            case "fake3":
            case "fake8":
                {
                    short t = (short)(strategy == "fake" ? 5 : strategy == "fake3" ? 3 : 8);
                    byte[] fk = MakeFake(all, 5 + nameOff, nameLen);
                    Send(ss, all, 0, 2);
                    SendFake(ss, all, fk, 2, all.Length - 3, t);
                    Send(ss, all, all.Length - 1, 1);    // sunucu eksik parçayı hemen istesin
                    break;
                }
            case "mix":
                {
                    byte[] fb = MakeFake(body, nameOff, nameLen);
                    byte[] two = Join(Record(hdr, body, 0, a), Record(hdr, body, a, recLen - a));
                    byte[] fk = Join(Record(hdr, fb, 0, a), Record(hdr, fb, a, recLen - a));
                    SendLost(ss, two, 0, 2);
                    SendFake(ss, two, fk, 2, two.Length - 3, 5);
                    Send(ss, two, two.Length - 1, 1);
                    break;
                }
            case "tlsrec":
                Send(ss, Record(hdr, body, 0, a), 0, 5 + a);
                Thread.Sleep(5);
                Send(ss, Record(hdr, body, a, recLen - a), 0, 5 + recLen - a);
                break;
            case "recfrag":
                {
                    byte[] two = Join(Record(hdr, body, 0, a), Record(hdr, body, a, recLen - a));
                    int from = Math.Max(0, 5 + a - 8);
                    Send(ss, two, 0, from);
                    Thread.Sleep(2);
                    byte[] rest = new byte[two.Length - from];
                    Array.Copy(two, from, rest, 0, rest.Length);
                    SendChunked(ss, rest, (5 + nameOff + nameLen + 5) - from + 4, 1, 1);
                    break;
                }
            case "multi":
                {
                    List<int> cuts = new List<int>();
                    for (int c = a; c < nameOff + nameLen; c += 3) cuts.Add(c);
                    cuts.Add(nameOff + nameLen);
                    cuts.Add(recLen);
                    int prev = 0;
                    foreach (int c in cuts)
                    {
                        if (c <= prev) continue;
                        Send(ss, Record(hdr, body, prev, c - prev), 0, 5 + c - prev);
                        Thread.Sleep(2);
                        prev = c;
                    }
                    break;
                }
            default: // frag
                SendChunked(ss, all, 5 + nameOff + nameLen + 4, 1, 2);
                break;
        }
    }

    internal static Socket ConnectWithTimeout(string ip, int ms)
    {
        IPAddress address = IPAddress.Parse(ip);
        Socket s = null;
        try
        {
            s = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            s.NoDelay = true;
            IAsyncResult ar = s.BeginConnect(address, 443, null, null);
            using (WaitHandle done = ar.AsyncWaitHandle) if (!done.WaitOne(ms)) throw new IOException("zaman aşımı");
            s.EndConnect(ar);
            return s;
        }
        catch (Exception) { if (s != null) s.Close(); return null; }
    }

    enum TryResult { Ok, NoConnect, Blocked, Timeout }

    internal static bool IsUpdateHost(string host)
    {
        return host == "updates.discord.com" || host == "dl2.discordapp.net" ||
            host.EndsWith(".dl2.discordapp.net", StringComparison.Ordinal);
    }

    // A server hello alone did not prove that older Discord builds could
    // complete TLS 1.2. Probe our own request, never replay a user's session.
    internal static int ChooseUpdateMethod(int preferred, Func<int, bool> works)
    {
        var tried = new HashSet<int>();
        foreach (int i in new[] { preferred, Array.IndexOf(Strategies, "multi"),
            Array.IndexOf(Strategies, "split2"), Array.IndexOf(Strategies, "recfrag"), 0 })
            if (i >= 0 && i < Strategies.Length && tried.Add(i) && works(i)) return i;
        return -1;
    }

    static int ValidateUpdater(string address, int preferred, int generation)
    {
        lock (UpdateLock)
        {
            if (updateNetwork == generation && updateAddress == address &&
                unchecked((uint)(Environment.TickCount - updateChecked)) < (updateMethod < 0 ? 30000U : 600000U))
                return updateMethod;
            var time = Stopwatch.StartNew();
            int chosen = ChooseUpdateMethod(preferred, delegate(int i) {
                int left = 4400 - (int)time.ElapsedMilliseconds;
                if (left <= 0 || Stopped || netVersion != generation) return false;
                try
                {
                    using (var s = ConnectWithTimeout(address, Math.Min(1000, left)))
                    {
                        if (s == null) return false;
                        using (var deadline = new Timer(_ => s.Close(), null, Math.Max(1, Math.Min(2000, 4400 - (int)time.ElapsedMilliseconds)), Timeout.Infinite))
                        using (var tls = new SslStream(new HelloStream(s, Strategies[i])))
                            return ConnectionCheck.Request(tls, "updates.discord.com", "app", SslProtocols.Tls12) == 200;
                    }
                }
                catch (Exception) { return false; }
            });
            updateAddress = address;
            updateNetwork = generation;
            updateChecked = Environment.TickCount;
            updateMethod = chosen;
            if (chosen >= 0) Log("[+] Discord TLS 1.2 · HTTP 200 · " + Strategies[chosen]);
            return chosen;
        }
    }

    internal static bool ServerHello(byte[] data, int length)
    {
        if (length < 6 || data[0] != 22 || data[1] != 3 || data[2] > 3 || data[5] != 2) return false;
        int size = (data[3] << 8) | data[4];
        return size >= 1 && size <= 16384;
    }

    // NoConnect: sunucuya hiç ulaşılamadı (internet / IP sorunu). Blocked: bağlantı kuruldu ama geçerli cevap yok (DPI).
    static TryResult TryStrategy(string ip, string strategy, byte[] hdr, byte[] body, int nameOff, int nameLen,
                                 bool automatic, int remaining, out Socket server, out byte[] first, out int firstLen)
    {
        first = null; firstLen = 0;
        var clock = Stopwatch.StartNew();
        server = ConnectWithTimeout(ip, Math.Min(remaining, automatic ? 1500 : ConnectTimeoutMs));
        if (server == null) return TryResult.NoConnect;
        try
        {
            server.SendTimeout = Math.Max(1, remaining - (int)clock.ElapsedMilliseconds);
            SendHello(server, strategy, hdr, body, nameOff, nameLen);
            int deadline = Math.Min(remaining, (int)clock.ElapsedMilliseconds + (automatic ? 1750 : ReplyTimeoutMs));
            byte[] buf = new byte[16384];
            int n = 0;
            while (n < 6)
            {
                int left = deadline - (int)clock.ElapsedMilliseconds;
                if (left <= 0) throw new SocketException((int)SocketError.TimedOut);
                server.ReceiveTimeout = left;
                int read = server.Receive(buf, n, buf.Length - n, SocketFlags.None);
                if (read == 0 || buf[0] != 22) throw new IOException();
                n += read;
            }
            if (!ServerHello(buf, n)) throw new IOException();
            server.SendTimeout = server.ReceiveTimeout = 0;
            first = buf; firstLen = n;
            return TryResult.Ok;
        }
        catch (Exception error)
        {
            try { server.Close(); } catch { }
            server = null;
            var socketError = error as SocketException;
            if (socketError != null && socketError.SocketErrorCode == SocketError.TimedOut) return TryResult.Timeout;
            return TryResult.Blocked;
        }
    }

    // ================= otomatik ayar =================
    // SslStream'in gönderdiği ilk veriyi (ClientHello) seçilen yöntemle yollayan ara akış
    class HelloStream : Stream
    {
        readonly Socket s; readonly NetworkStream ns; readonly string strategy; bool sent;
        public HelloStream(Socket s, string strategy) { this.s = s; this.strategy = strategy; ns = new NetworkStream(s, true); }
        public override void Write(byte[] b, int off, int n)
        {
            if (!sent && n > 5 && b[off] == 0x16)
            {
                sent = true;
                byte[] hdr = new byte[5]; Array.Copy(b, off, hdr, 0, 5);
                byte[] body = new byte[n - 5]; Array.Copy(b, off + 5, body, 0, n - 5);
                int no, nl;
                if (ParseSni(body, out no, out nl) != null) { SendHello(s, strategy, hdr, body, no, nl); return; }
            }
            ns.Write(b, off, n);
        }
        public override int Read(byte[] b, int off, int n) { return ns.Read(b, off, n); }
        public override void Flush() { ns.Flush(); }
        public override bool CanRead { get { return true; } }
        public override bool CanWrite { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanTimeout { get { return true; } }
        public override int ReadTimeout { get { return ns.ReadTimeout; } set { ns.ReadTimeout = value; } }
        public override int WriteTimeout { get { return ns.WriteTimeout; } set { ns.WriteTimeout = value; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override long Seek(long o, SeekOrigin w) { throw new NotSupportedException(); }
        public override void SetLength(long v) { throw new NotSupportedException(); }
        protected override void Dispose(bool d) { if (d) ns.Dispose(); base.Dispose(d); }
    }

    // Gerçek bir TLS bağlantısı kurar, sertifikayı doğrular ve küçük bir istek gönderip cevap bekler.
    // Döner: geçen süre (ms), -1: engellendi / hata, -2: sunucuya ulaşılamadı
    static int Probe(string host, string ip, string strategy)
    {
        Stopwatch sw = Stopwatch.StartNew();
        Socket s = ConnectWithTimeout(ip, ConnectTimeoutMs);
        if (s == null) return -2;
        try
        {
            s.ReceiveTimeout = s.SendTimeout = ReplyTimeoutMs + 500;
            using (HelloStream hs = new HelloStream(s, strategy))
            using (SslStream ssl = new SslStream(hs))
            {
                ssl.AuthenticateAsClient(host, null, SslProtocols.None, false);
                byte[] req = Encoding.ASCII.GetBytes("HEAD / HTTP/1.1\r\nHost: " + host + "\r\nUser-Agent: JosqueDPI\r\nConnection: close\r\n\r\n");
                ssl.Write(req);
                byte[] b = new byte[64];
                int n = ssl.Read(b, 0, b.Length);
                return n > 0 && b[0] == 'H' ? (int)sw.ElapsedMilliseconds : -1;
            }
        }
        catch { return -1; }
        finally { try { s.Close(); } catch { } }
    }

    static int[] ProbeAll(string host, string ip, string[] strategies)
    {
        int[] res = new int[strategies.Length];
        Thread[] ts = new Thread[strategies.Length];
        for (int i = 0; i < strategies.Length; i++)
        {
            int k = i;
            ts[i] = new Thread(delegate () { res[k] = Probe(host, ip, strategies[k]); }, 256 * 1024);
            ts[i].IsBackground = true;
            ts[i].Start();
        }
        foreach (Thread t in ts) t.Join();
        return res;
    }

    // Çalışan en iyi yöntemi seçer; seçileni ikinci bir bağlantıyla doğrular. Yoksa -1.
    static int PickBest(int[] ms, string host, string ip)
    {
        List<int> ok = new List<int>();
        for (int i = 0; i < ms.Length; i++) if (ms[i] >= 0) ok.Add(i);
        // listedeki öncelik de hesaba katılır: küçük süre farkı yüzünden zayıf yönteme geçme
        ok.Sort(delegate (int x, int y) { return (ms[x] + x * 60).CompareTo(ms[y] + y * 60); });
        foreach (int i in ok) if (Probe(host, ip, Strategies[i]) >= 0) return i;
        return -1;
    }

    static string TestHost;
    static readonly object TuneLock = new object();
    static DateTime lastTune = DateTime.MinValue;

    static void Tune()
    {
        int generation = netVersion;
        DateTime asked = DateTime.Now;
        lock (TuneLock)
        {
            if (lastTune > asked) return;                                           // beklerken başkası yaptı
            string host = TestHost;
            if (host == null) return;
            string[] ips = Resolve(host);
            if (ips == null || ips.Length == 0) { LogOnce("tunedns", 60, "[!] Şifreli DNS yanıt vermedi."); return; }
            string ip = ips[0];
            for (int t = 0; t < 2; t++)
            {
                int r = Probe(host, ips[t % ips.Length], Strategies[Learned]);
                if (r >= 0)
                {
                    if (generation != netVersion || Stopped) return;
                    SaveLearned(Learned, generation);
                    Log("[+] Bağlantı hazır · yöntem: " + Strategies[Learned] + " · " + r + " ms");
                    lastTune = DateTime.Now;
                    return;
                }
                if (r == -1) break;
                if (t == 1) { LogOnce("tunenet", 60, "[!] İnternete ulaşılamıyor. Bağlantı gelince kendiliğinden devam edecek."); return; }
            }
            Log("[i] " + Strategies[Learned] + " yöntemi bu hatta geçemedi. Tüm yöntemler deneniyor...");
            int[] ms = ProbeAll(host, ip, Strategies);
            int best = PickBest(ms, host, ip);
            lastTune = DateTime.Now;
            if (generation != netVersion || Stopped) return;
            if (best >= 0) { SaveLearned(best, generation); Log("[+] Bağlantı hazır · yöntem: " + Strategies[best] + " · " + ms[best] + " ms"); }
            else LogOnce("tunefail", 60, "[!] Yöntemler doğrulanamadı. Bağlantı testini çalıştırın.");
        }
    }

    static List<int> BuildOrder(string host)
    {
        List<int> order = new List<int>();
        if (Mode != "auto")
        {
            int i = Array.IndexOf(Strategies, Mode);
            order.Add(i < 0 ? 0 : i);
            return order;
        }
        lock (HostLearned)
        {
            int h;
            if (HostLearned.TryGetValue(host, out h)) order.Add(h);
        }
        if (!order.Contains(Learned)) order.Add(Learned);
        if (IsUpdateHost(host))
        {
            int split = Array.IndexOf(Strategies, "split2");
            if (!order.Contains(split)) order.Insert(1, split);
            if (!order.Contains(0)) order.Add(0);
        }
        return order;
    }

    // ================= bağlantı =================
    static async void Handle(object o)
    {
        int generation = netVersion;
        TcpClient client = (TcpClient)o;
        Socket server = null;
        string host = "?";
        try
        {
            client.NoDelay = true;
            client.ReceiveTimeout = 10000;
            NetworkStream cs = client.GetStream();
            string requested = null;
            IPAddress destination = null;
            int country = 0;
            if (OriginalTarget != null)
            {
                destination = OriginalTarget.Destination((IPEndPoint)client.Client.RemoteEndPoint, out country);
                if (destination == null) return;
            }
            if (OwnsConnection != null)
            {
                if (!OwnsConnection(client)) return;
                requested = AppProxy.ReadConnect(cs);
                if (requested == null) return;
            }
            byte[] hdr = new byte[5];
            byte[] body = ReadHello(cs, hdr);
            if (body == null) return;
            client.ReceiveTimeout = 0;

            int nameOff, nameLen;
            host = ParseSni(body, out nameOff, out nameLen);
            if (host == null) { client.Close(); return; }
            if (host != JosqueRoutes.Normalize(host)) return;
            if (destination == null && (requested == null ? !IsAllowed(host) : requested != host)) return;
            if (country != 0)
            {
                // Keep both resolution and TLS on the selected exit. Never retry through the ISP.
                if (ExitSocket == null) return;
                server = ExitSocket(country, host);
                if (server == null) return;
                SendHello(server, "plain", hdr, body, nameOff, nameLen);
                await Relay(client, cs, server, null, 0).ConfigureAwait(false);
                return;
            }
            if (requested != null && TestHost == null) Interlocked.CompareExchange(ref TestHost, host, null);
            string svc = ServiceOf(host);
            Stopwatch sw = Stopwatch.StartNew();

            string[] ips = Resolve(host);
            if (destination != null && (ips == null || ips.Length == 0)) ips = new[] { destination.ToString() };
            if (ips == null || ips.Length == 0)
            {
                LogOnce("res" + host, 60, "[!] " + svc + " için DNS yanıtı alınamadı. İnternet bağlantınızı kontrol edin.");
                client.Close(); return;
            }

            List<int> order = BuildOrder(host);
            if (Mode == "auto" && host == "updates.discord.com")
            {
                int verified = ValidateUpdater(ips[0], order[0], generation);
                if (verified >= 0) { order.Remove(verified); order.Insert(0, verified); }
            }
            byte[] first = null; int firstLen = 0;
            int used = -1, ipIdx = 0, noConnect = 0;
            bool relooked = false, update = IsUpdateHost(host);
            int timeouts = 0, attempts = 0, budget = Mode == "auto" && update ? 10000 : 14000;
            List<int> blocked = new List<int>();
            for (int k = 0; server == null; )
            {
                if (attempts != 0 && (sw.ElapsedMilliseconds >= budget || timeouts >= 3 ||
                    (client.Client.Poll(0, SelectMode.SelectRead) && client.Client.Available == 0))) break;
                if (k >= order.Count)
                {
                    if (Mode != "auto") break;
                    int nextIdx = -1;
                    for (int i = 0; i < Strategies.Length && nextIdx < 0; i++) if (!order.Contains(i)) nextIdx = i;
                    if (nextIdx < 0) break;
                    order.Add(nextIdx);
                }
                if (noConnect >= Math.Min(ips.Length, update ? 5 : 3))
                {
                    // kayıtlı IP'lere ulaşılamadı: IP değişmiş olabilir, bir kez taze DNS sorgusuyla tekrar dene
                    if (relooked) break;
                    relooked = true;
                    string[] fresh = Lookup(host, ips[0].Contains(":") ? 28 : 1);
                    if (Socket.OSSupportsIPv6 && !ips[0].Contains(":") &&
                        (fresh == null || string.Join(",", fresh) == string.Join(",", ips)))
                        fresh = ResolveRecord(host, 28);
                    if (fresh == null || fresh.Length == 0 || string.Join(",", fresh) == string.Join(",", ips)) break;
                    ips = fresh; ipIdx = 0; noConnect = 0;
                }
                int remaining = budget - (int)sw.ElapsedMilliseconds;
                if (remaining <= 0) break;
                attempts++;
                TryResult r = TryStrategy(ips[ipIdx % ips.Length], Strategies[order[k]], hdr, body, nameOff, nameLen,
                    Mode == "auto", remaining, out server, out first, out firstLen);
                if (r == TryResult.Ok) { used = order[k]; break; }
                // A reset is immediate. Try one alternative on the same update server before changing IP.
                if (!update || r != TryResult.Blocked || attempts % 2 == 0) ipIdx++;
                if (r == TryResult.Timeout) timeouts++;
                if (r == TryResult.NoConnect) { noConnect++; continue; }   // yöntem sorunu değil: aynı yöntemle başka IP
                noConnect = 0;
                blocked.Add(order[k]);
                k++;
            }
            if (server == null)
            {
                if (blocked.Count == 0) LogOnce("down" + host, 30, "[!] " + svc + " sunucusuna ulaşılamıyor. İnternet kesik olabilir.");
                else LogOnce("blk" + host, 30, "[!] " + svc + " bağlantısı kurulamadı (" + blocked.Count + " yöntem denendi).");
                client.Close();
                return;
            }
            if (Mode == "auto" && generation == netVersion)
            {
                bool switchGlobal;
                lock (HostLearned)
                {
                    if (HostLearned.Count >= 1024) HostLearned.Clear();
                    HostLearned[host] = used;
                    FailStreak[used] = 0;
                    if (!update) foreach (int b in blocked) FailStreak[b]++;
                    switchGlobal = !update && blocked.Contains(Learned) && FailStreak[Learned] >= 2;
                }
                if (switchGlobal) SaveLearned(used, generation);
            }

            Log("[+] " + svc + ": bağlandı · " + Strategies[used] + " · " + sw.ElapsedMilliseconds + " ms");
            await Relay(client, cs, server, first, firstLen).ConfigureAwait(false);
        }
        catch { }
        finally
        {
            try { client.Close(); }
            finally
            {
                try { if (server != null) server.Close(); }
                finally { Connections.Release(); }
            }
        }
    }

    static async Task Relay(TcpClient client, NetworkStream cs, Socket server, byte[] first, int firstLen)
    {
        server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        NetworkStream ss = new NetworkStream(server, true);
        if (firstLen > 0) cs.Write(first, 0, firstLen);
        Socket cliSock = client.Client;
        var up = Pump(cs, ss, server, cliSock);
        await Pump(ss, cs, cliSock, server).ConfigureAwait(false);
        if (!up.IsCompleted) await Task.WhenAny(up, Task.Delay(2000)).ConfigureAwait(false);
    }

    static async Task Pump(Stream from, Stream to, Socket toSock, Socket fromSock)
    {
        // Keep idle sockets small. Grow once when a transfer fills the first buffer.
        byte[] buf = new byte[4096];
        bool clean = false;
        try
        {
            int n;
            while ((n = await from.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false)) > 0)
            {
                await to.WriteAsync(buf, 0, n).ConfigureAwait(false);
                if (n == buf.Length && buf.Length == 4096) buf = new byte[64 * 1024];
            }
            clean = true;
        }
        catch { }
        if (clean)
        {
            try { toSock.Shutdown(SocketShutdown.Send); } catch { }
        }
        else
        {
            try { toSock.Close(); } catch { }
            try { fromSock.Close(); } catch { }
        }
    }
}
