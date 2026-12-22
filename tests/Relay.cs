using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

static partial class Core
{
    static void ReadExact(NetworkStream stream, byte[] buffer, int size)
    {
        for (int n = 0; n < size;)
        {
            int read = stream.Read(buffer, n, size-n);
            if (read == 0) throw new EndOfStreamException();
            n += read;
        }
    }

    // Real loopback sockets, synthetic destinations. Hold many connections while one transfers data.
    static void RelayLoad()
    {
        const int count = 80;
        var exit = new TcpListener(IPAddress.Loopback,0);
        var clients = new List<TcpClient>();
        var servers = new List<TcpClient>();
        var hello = Hello("example.com");
        var wire = Record(hello,hello.Length);
        var buf = new byte[32768];
        var next = typeof(RouteTable).GetField("next", BindingFlags.NonPublic | BindingFlags.Instance);
        exit.Start();
        try
        {
            var portProbe = new TcpListener(IPAddress.Loopback,0);
            portProbe.Start();
            int port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
            portProbe.Stop();
            using (var table = new RouteTable())
            using (var worker = new RouteTable(table.Name))
            using (var process = Process.GetCurrentProcess())
            {
                JosqueProxy.StartAutomatic(port,worker,(country,host) => {
                    if (country != 1 || host != "example.com") throw new IOException();
                    var socket = new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                    socket.Connect(exit.LocalEndpoint);
                    return socket;
                });
                var cpu = process.TotalProcessorTime;
                for (int i = 0; i < count; i++)
                {
                    var client = new TcpClient(new IPEndPoint(new IPAddress(RouteTable.Client4),0));
                    clients.Add(client);
                    int src = ((IPEndPoint)client.Client.LocalEndPoint).Port;
                    next.SetValue(table,src-1);
                    var p = new byte[40];
                    p[0]=69; p[9]=6; p[12]=192; p[13]=168; p[15]=3; p[16]=1; p[19]=1;
                    p[20]=(byte)(src>>8); p[21]=(byte)src; p[22]=1; p[23]=187; p[33]=2;
                    Check(table.Process(p,40,new byte[80],port,(a,b,u)=>1) == RouteTable.Effect.Translated &&
                        RouteTable.ReadPort(p,20) == src,"relay mapping");
                    client.Connect(IPAddress.Loopback,port);
                    client.SendTimeout=client.ReceiveTimeout=5000;
                    client.GetStream().Write(wire,0,wire.Length);
                    Check(SpinWait.SpinUntil(exit.Pending,4000),"relay accept");
                    var server=exit.AcceptTcpClient();
                    servers.Add(server);
                    server.SendTimeout=server.ReceiveTimeout=5000;
                    ReadExact(server.GetStream(),buf,wire.Length);
                    server.GetStream().WriteByte((byte)i);
                    Check(client.GetStream().ReadByte()==i,"isolated response");
                }
                process.Refresh();
                Console.WriteLine("LOAD sessions={0} threads={1} privateMiB={2:F1} residentMiB={3:F1} managedMiB={4:F1} openCPUms={5:F1}",
                    count,process.Threads.Count,process.PrivateMemorySize64/1048576.0,process.WorkingSet64/1048576.0,
                    GC.GetTotalMemory(false)/1048576.0,(process.TotalProcessorTime-cpu).TotalMilliseconds);
                Check(process.Threads.Count < count,"idle sessions must not retain one worker per socket");
                cpu=process.TotalProcessorTime;
                var watch=Stopwatch.StartNew();
                for(int direction=0; direction<2; direction++)
                {
                    var source=(direction==0 ? clients : servers)[0].GetStream();
                    var target=(direction==0 ? servers : clients)[0].GetStream();
                    var block = new byte[buf.Length];
                    var writer=Task.Run(() => {
                        for (int j=0;j<1024;j++)
                        {
                            block[0]=(byte)j;
                            block[block.Length-1]=(byte)(255-j);
                            source.Write(block,0,block.Length);
                        }
                    });
                    for (int j=0;j<1024;j++)
                    {
                        ReadExact(target,buf,buf.Length);
                        Check(buf[0]==(byte)j && buf[buf.Length-1]==(byte)(255-j),"relay stream integrity");
                    }
                    writer.GetAwaiter().GetResult();
                }
                Console.WriteLine("LOAD transferMiB=64 ms={0} processCPUms={1:F1}",watch.ElapsedMilliseconds,
                    (process.TotalProcessorTime-cpu).TotalMilliseconds);
                for(int i=0;i<count;i++)
                {
                    var clientStream = clients[i].GetStream();
                    var serverStream = servers[i].GetStream();
                    clients[i].Client.Shutdown(SocketShutdown.Send);
                    Check(serverStream.ReadByte()==-1,"upload EOF");
                    serverStream.WriteByte(37);
                    servers[i].Client.Shutdown(SocketShutdown.Send);
                    Check(clientStream.ReadByte()==37 && clientStream.ReadByte()==-1,"half-close response");
                }
                Console.WriteLine("PASS relay load, both directions, isolation and half-close");
                var flags = BindingFlags.Static | BindingFlags.NonPublic;
                var change = typeof(JosqueProxy).GetMethod("OnNetworkChanged",flags);
                var pending = typeof(JosqueProxy).GetField("pendingNetwork",flags);
                for(int i=0;i<40;i++) change.Invoke(null,new object[] {null,EventArgs.Empty});
                Check(pending.GetValue(null) != null,"delayed network refresh");
                JosqueProxy.Stop();
                Check(pending.GetValue(null) == null,"stop cancels queued network refresh");
            }
        }
        finally
        {
            foreach(var client in clients) client.Close();
            foreach(var server in servers) server.Close();
            exit.Stop();
            JosqueProxy.Stop();
        }
    }
}
