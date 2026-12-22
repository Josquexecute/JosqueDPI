using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

public sealed class ConnectionCheck
{
    static readonly SemaphoreSlim Pending = new SemaphoreSlim(8, 8);
    public string Host { get; private set; }
    public bool Routed { get; private set; }
    public int Http { get; private set; }
    public string Error { get; private set; }
    public long Milliseconds { get; private set; }
    public string Manifest { get; private set; }
    public ConnectionCheck Direct { get; private set; }

    public static Task<ConnectionCheck> Run(string domain) { return Compare(domain, null, false); }

    internal static async Task<ConnectionCheck> Compare(string domain, string manifest, bool direct)
    {
        string host = JosqueRoutes.Normalize(domain);
        if (manifest != null && (host != "updates.discord.com" || manifest != "app" && manifest != "phoenix"))
            throw new ArgumentException("manifest");
        await Pending.WaitAsync().ConfigureAwait(false);
        try
        {
            var routed = Task.Run(() => Probe(host, manifest, true));
            var normal = direct ? Task.Run(() => Probe(host, manifest, false)) : null;
            var result = await routed.ConfigureAwait(false);
            if (normal != null) result.Direct = await normal.ConfigureAwait(false);
            return result;
        }
        finally { Pending.Release(); }
    }

    // Use the same request and TLS hostname for both paths. Do not follow redirects.
    static ConnectionCheck Probe(string host, string manifest, bool route)
    {
        var result = new ConnectionCheck { Host = host, Manifest = manifest };
        var clock = Stopwatch.StartNew();
        try
        {
            string ip;
            if (route)
            {
                var records = Dns.GetHostAddresses(host);
                result.Routed = records.Length > 0 && Array.TrueForAll(records, a => a.ToString() == JosqueRoutes.Address);
                if (!result.Routed) { result.Error = "Yerel kurala ulaşmadı"; return result; }
                ip = JosqueRoutes.Address;
            }
            else
            {
                var ips = JosqueProxy.Resolve(host);
                if (ips == null || ips.Length == 0) throw new IOException();
                ip = ips[0];
            }
            foreach (var protocol in manifest == null ? new[] { SslProtocols.None } :
                new[] { SslProtocols.Tls12, SslProtocols.None })
            using (var socket = JosqueProxy.ConnectWithTimeout(ip, 3500))
            {
                if (socket == null) throw new IOException();
                using (var deadline = new Timer(_ => socket.Close(), null, 16000, Timeout.Infinite))
                using (var tls = new SslStream(new System.Net.Sockets.NetworkStream(socket)))
                {
                    result.Http = Request(tls, host, manifest, protocol);
                    if (result.Http == 0) { result.Error = "Güncelleme listesi doğrulanamadı"; break; }
                }
            }
        }
        catch (AuthenticationException) { result.Error = "Sertifika hatası"; }
        catch (Exception) { result.Error = clock.ElapsedMilliseconds >= 16000 ? "Zaman aşımı" : "Bağlantı kurulamadı"; }
        finally
        {
            if (result.Error != null) result.Http = 0;
            result.Milliseconds = clock.ElapsedMilliseconds;
        }
        return result;
    }

    internal static int Request(SslStream tls, string host, string manifest, SslProtocols protocol)
    {
        string path = host == "discord.com" ? "/api/v10/gateway" : "/";
        if (manifest != null) path = "/distributions/" + manifest +
            "/manifests/latest?install_id=0&channel=stable&platform=win&arch=x64";
        tls.AuthenticateAsClient(host, null, protocol, true);
        var msg = Encoding.ASCII.GetBytes("GET " + path + " HTTP/1.0\r\nHost: " + host +
            "\r\nUser-Agent: JosqueDPI/" + JosqueProxy.Version +
            "\r\nAccept: " + (manifest == null ? "*/*" : "application/json") + "\r\nConnection: close\r\n\r\n");
        tls.Write(msg, 0, msg.Length);
        return ReadResponse(tls, manifest != null);
    }

    sealed class ReleaseInfo
    {
        public ReleaseInfo full { get; set; }
        public int[] host_version { get; set; }
        public string url { get; set; }
    }

    internal static int ReadResponse(Stream stream, bool manifest)
    {
        var data = new byte[manifest ? 512 * 1024 : 4096];
        int len = 0, count;
        while (len < data.Length && (count = stream.Read(data, len, data.Length - len)) != 0)
        {
            len += count;
            if (!manifest && Array.IndexOf(data, (byte)10, 0, len) >= 0) break;
        }
        string response = Encoding.UTF8.GetString(data, 0, len);
        int code;
        if (len < 13 || !(response.StartsWith("HTTP/1.0 ", StringComparison.Ordinal) ||
            response.StartsWith("HTTP/1.1 ", StringComparison.Ordinal)) ||
            !Int32.TryParse(response.Substring(9, 3), out code) || code < 200 || code > 599 ||
            response.IndexOf("\r\n", StringComparison.Ordinal) < 12) throw new IOException();
        if (!manifest) return code;
        int body = response.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (code != 200 || body < 0 || len == data.Length) return 0;
        try
        {
            var root = new JavaScriptSerializer { RecursionLimit = 32 }.Deserialize<ReleaseInfo>(response.Substring(body + 4));
            Uri uri;
            return root != null && root.full != null && root.full.host_version != null &&
                root.full.host_version.Length >= 2 && Array.TrueForAll(root.full.host_version, part => part >= 0) &&
                Uri.TryCreate(root.full.url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps ? code : 0;
        }
        catch (ArgumentException) { return 0; }
        catch (InvalidOperationException) { return 0; }
    }
}
