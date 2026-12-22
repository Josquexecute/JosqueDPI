using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

// Only the unprivileged HTTPS worker launches clients. No default exit and no direct fallback.
internal sealed class CountryExits : IDisposable
{
    sealed class Client : IDisposable
    {
        internal Process Process;
        internal IPEndPoint Endpoint;

        public void Dispose()
        {
            if (Process == null) return;
            try
            {
                if (!Process.HasExited) { Process.Kill(); Process.WaitForExit(3000); }
            }
            catch (InvalidOperationException) { }
            finally { Process.Dispose(); }
        }
    }

    readonly Dictionary<int, Client> clients = new Dictionary<int, Client>();
    bool disposed;

    static bool Enabled(AppRules rules, int country)
    {
        if (country <= 0 || country == AppRules.Fast || country >= AppRules.Codes.Length || rules == null || rules.Countries == null) return false;
        for (int i = 0; i < rules.Entries.Length; i++)
            if (rules.Countries[i] == '0' + country && (rules.Flags(rules.Entries[i]) & AppRules.Paused) == 0) return true;
        return false;
    }

    internal void Retain(AppRules rules)
    {
        lock (clients)
        {
            foreach (int key in new List<int>(clients.Keys))
            {
                if (Enabled(rules, key)) continue;
                clients[key].Dispose();
                clients.Remove(key);
            }
        }
    }

    public void Dispose()
    {
        lock (clients) { disposed = true; Retain(null); }
    }

    internal static string Arguments(int country, int port, string data)
    {
        if (country < 1 || country == AppRules.Fast || country >= AppRules.Codes.Length || port < 1024 || port > 65535)
            throw new InvalidDataException();
        using (var parent = Process.GetCurrentProcess())
            return "-f empty.conf --ClientOnly 1 --AvoidDiskWrites 1 --SafeSocks 1 --DataDirectory \"" + data +
                "\" --GeoIPFile geoip --GeoIPv6File geoip6 --SocksPort 127.0.0.1:" + port +
                (country == AppRules.TorAuto ? "" : " --ExitNodes {" + AppRules.Codes[country] + "} --StrictNodes 1") +
                " --__OwningControllerProcess " + parent.Id;
    }

    static Client Start(int country)
    {
        TorBundle.Verify(TorBundle.Folder);
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JosqueDPI", "Tor", AppRules.Codes[country]);
        Directory.CreateDirectory(data);
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        IPEndPoint endpoint;
        try { endpoint = (IPEndPoint)probe.LocalEndpoint; }
        finally { probe.Stop(); }
        var process = Process.Start(new ProcessStartInfo(Path.Combine(TorBundle.Folder, "tor.exe"),
            Arguments(country, endpoint.Port, data)) {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = TorBundle.Folder
        });
        return new Client { Process = process, Endpoint = endpoint };
    }

    internal Socket Connect(int country, string host)
    {
        Client child;
        lock (clients)
        {
            if (disposed || !Enabled(AppRules.Read(), country)) throw new IOException();
            if (!clients.TryGetValue(country, out child) || child.Process.HasExited)
            {
                if (child != null) { child.Dispose(); clients.Remove(country); }
                clients[country] = child = Start(country);
            }
        }
        var clock = Stopwatch.StartNew();
        while (SocketOwner.Find(child.Endpoint, null) != child.Process.Id)
        {
            if (child.Process.HasExited || clock.ElapsedMilliseconds >= 5000) throw new IOException();
            Thread.Sleep(100);
        }
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            socket.Connect(child.Endpoint);
            if (child.Process.HasExited || SocketOwner.Find(child.Endpoint, null) != child.Process.Id)
                throw new IOException();
            socket.ReceiveTimeout = 45000;
            socket.SendTimeout = 5000;
            using (var stream = new NetworkStream(socket, false)) Handshake(stream, host);
            socket.SendTimeout = socket.ReceiveTimeout = 0;
            return socket;
        }
        catch { socket.Dispose(); throw; }
    }

    internal static void Handshake(Stream stream, string host)
    {
        byte[] name = Encoding.ASCII.GetBytes(JosqueRoutes.Normalize(host));
        if (name.Length > 253) throw new InvalidDataException();
        stream.Write(new byte[] { 5, 1, 0 }, 0, 3);
        if (stream.ReadByte() != 5 || stream.ReadByte() != 0) throw new IOException();
        byte[] request = new byte[name.Length + 7];
        request[0] = 5;
        request[1] = 1;
        request[3] = 3;
        request[4] = (byte)name.Length;
        Buffer.BlockCopy(name, 0, request, 5, name.Length);
        request[request.Length - 2] = 1;
        request[request.Length - 1] = 187;
        stream.Write(request, 0, request.Length);
        if (stream.ReadByte() != 5 || stream.ReadByte() != 0 || stream.ReadByte() != 0) throw new IOException();
        int type = stream.ReadByte();
        int len = type == 1 ? 4 : type == 4 ? 16 : type == 3 ? stream.ReadByte() : 0;
        if (len <= 0) throw new IOException();
        for (int i = 0; i < len + 2; i++) if (stream.ReadByte() < 0) throw new EndOfStreamException();
    }
}
