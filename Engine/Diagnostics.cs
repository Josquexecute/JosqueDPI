using System;
using System.Diagnostics;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

public sealed class ConnectionCheck
{
    static readonly SemaphoreSlim Pending = new SemaphoreSlim(8, 8);
    public string Host { get; private set; }
    public bool Routed { get; private set; }
    public int Http { get; private set; }
    public string Error { get; private set; }
    public long Milliseconds { get; private set; }

    public static async Task<ConnectionCheck> Run(string domain)
    {
        string host = JosqueRoutes.Normalize(domain);
        await Pending.WaitAsync().ConfigureAwait(false);
        try { return await Task.Run(() => Check(host)).ConfigureAwait(false); }
        finally { Pending.Release(); }
    }

    static ConnectionCheck Check(string host)
    {
        var result = new ConnectionCheck { Host = host };
        var timer = Stopwatch.StartNew();
        try
        {
            var records = Dns.GetHostAddresses(host);
            result.Routed = records.Length != 0 && Array.TrueForAll(records, a => a.ToString() == JosqueRoutes.Address);
            if (!result.Routed) { result.Error = "Yerel kurala ulaşmadı"; return result; }
            string path = host == "discord.com" ? "/api/v10/gateway" : "/";
            var request = (HttpWebRequest)WebRequest.Create("https://" + host + path);
            request.Method = "GET";
            request.AllowAutoRedirect = false;
            request.KeepAlive = false;
            request.Proxy = null;
            request.Timeout = 16000;
            request.ReadWriteTimeout = 5000;
            request.UserAgent = "JosqueDPI/" + JosqueProxy.Version;
            using (var response = (HttpWebResponse)request.GetResponse())
                result.Http = (int)response.StatusCode;
        }
        catch (WebException e)
        {
            using (var response = e.Response as HttpWebResponse)
            {
                if (response != null) result.Http = (int)response.StatusCode;
                else result.Error = e.Status == WebExceptionStatus.TrustFailure ? "Sertifika hatası" :
                    e.Status == WebExceptionStatus.Timeout ? "Zaman aşımı" : "Bağlantı kurulamadı";
            }
        }
        catch (Exception e) { result.Error = e.Message; }
        finally { result.Milliseconds = timer.ElapsedMilliseconds; }
        return result;
    }
}
