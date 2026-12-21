using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;
using System.Threading;

// İkinci bir uygulama aynı portu kullanmaya çalışırken yalnızca başlatılan süreç ağacı bağlanabilmeli.
static class AppProbe
{
    static int Main()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string result = Path.Combine(dir, "result.txt");
        try
        {
            bool elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            if (elevated) throw new Exception("Başlatıcı yönetici yetkisini düşürmedi.");
            var proxy = new Uri(Environment.GetEnvironmentVariable("HTTPS_PROXY"));
            if (proxy.Host != "127.0.0.1" || proxy.Scheme != "http") throw new Exception("Beklenmeyen proxy.");
            using (var client = new TcpClient())
            {
                client.ReceiveTimeout = 4000;
                client.Connect(IPAddress.Loopback, proxy.Port);
                var stream = client.GetStream();
                byte[] request = Encoding.ASCII.GetBytes("CONNECT example.com:443 HTTP/1.1\r\nHost: example.com:443\r\n\r\n");
                stream.Write(request, 0, request.Length);
                if (new StreamReader(stream).ReadLine() != "HTTP/1.1 200 Connection Established")
                    throw new Exception("Ana işlem bağlantı kuramadı.");
            }
            using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "curl.exe"),
                "--disable --silent --show-error --connect-timeout 10 --max-time 17 --output NUL -w \"%{http_code} %{remote_ip} %{http_connect}\" https://example.com/") {
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
                }))
            {
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0 || output.Trim() != "200 127.0.0.1 200") throw new Exception("Alt işlem bağlantı kuramadı. curl " + p.ExitCode);
            }
            File.WriteAllText(Path.Combine(dir, "port.txt"), proxy.Port.ToString());
            using (var wait = new FileSystemWatcher(dir, "completed"))
                if (!File.Exists(Path.Combine(dir, "completed")) && wait.WaitForChanged(WatcherChangeTypes.Created, 12000).TimedOut)
                    throw new Exception("Dış işlem kontrolü zaman aşımına uğradı.");
            File.WriteAllText(result, "PASS");
            return 0;
        }
        catch (Exception e)
        {
            File.WriteAllText(result, "FAIL " + e.Message);
            return 1;
        }
    }
}
