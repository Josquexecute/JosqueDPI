using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

internal sealed partial class PacketRouter
{
    // Keep the filter alive on tunnel failure. A full queue or dead peer must never
    // cause a selected packet to be sent directly, nor stall another program.
    internal sealed class Tunnel : IDisposable
    {
        readonly BlockingCollection<byte[]> frames = new BlockingCollection<byte[]>(512);
        readonly Process child;
        readonly Stream input, output;
        readonly Thread reader, writer;
        internal volatile bool Failed;

        static byte[] Frame(byte[] packet, int count)
        {
            byte[] frame = new byte[count + 2];
            frame[0] = (byte)(count >> 8);
            frame[1] = (byte)count;
            Buffer.BlockCopy(packet, 0, frame, 2, count);
            return frame;
        }

        internal Tunnel(string exe, byte[] config, Action<byte[], int> receive)
        {
            child = Process.Start(new ProcessStartInfo(exe) {
                UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe),
                CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true
            });
            try
            {
                input = child.StandardInput.BaseStream;
                output = child.StandardOutput.BaseStream;
                var init = Frame(config, config.Length);
                try { input.Write(init, 0, init.Length); input.Flush(); }
                finally { Array.Clear(init, 0, init.Length); }
                var ready = Task.Run(() => output.ReadByte() == 0 && output.ReadByte() == 0);
                if (!ready.Wait(4000) || !ready.Result) throw new IOException("WireGuard başlatılamadı.");
                reader = new Thread(() => {
                    try
                    {
                        byte[] packet = new byte[65535];
                        while (!Failed)
                        {
                            int hi = output.ReadByte(), lo = output.ReadByte();
                            if (hi < 0 || lo < 0) break;
                            int size = hi * 256 + lo;
                            if (size < 20) break;
                            for (int off = 0; off < size;)
                            {
                                int part = output.Read(packet, off, size - off);
                                if (part == 0) return;
                                off += part;
                            }
                            receive(packet, size);
                        }
                    }
                    catch (IOException) { }
                    catch (ObjectDisposedException) { }
                    finally { Failed = true; }
                }) { IsBackground = true };
                writer = new Thread(() => {
                    try
                    {
                        foreach (var frame in frames.GetConsumingEnumerable())
                        {
                            if (Failed) break;
                            input.Write(frame, 0, frame.Length);
                            if (frames.Count == 0) input.Flush();
                        }
                    }
                    catch (IOException) { }
                    catch (ObjectDisposedException) { }
                    finally { Failed = true; }
                }) { IsBackground = true };
                reader.Start();
                writer.Start();
            }
            catch { Dispose(); throw; }
        }

        internal bool Send(byte[] packet, int count)
        {
            if (Failed || count > 65535) return false;
            return frames.TryAdd(Frame(packet, count));
        }

        public void Dispose()
        {
            Failed = true;
            frames.CompleteAdding();
            if (!child.HasExited)
            {
                try { child.Kill(); } catch (InvalidOperationException) { }
                child.WaitForExit(2000);
            }
            if (input != null) input.Dispose();
            if (output != null) output.Dispose();
            if (writer != null && writer.IsAlive) writer.Join();
            if (reader != null && reader.IsAlive) reader.Join();
            child.Dispose();
            frames.Dispose();
        }
    }

    internal sealed class FastRouter : IDisposable
    {
        internal const string Filter = "outbound and !loopback and !fragment and !impostor and (tcp or udp) and " + Internet;
        readonly IntPtr handle;
        readonly FastFlows routes;
        readonly List<Tunnel> tunnels = new List<Tunnel>();
        readonly Dictionary<string, int> selected = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly SecurityIdentifier account;
        readonly Thread worker;
        volatile bool stopping;
        internal bool Failed { get { return !worker.IsAlive || tunnels.Any(t => t.Failed); } }

        internal FastRouter(AppRules rules)
        {
            account = new SecurityIdentifier(rules.Account);
            if (!File.ReadAllBytes(FastStore.Helper).SequenceEqual(Locale.Resource("JosqueTunnel.exe")))
                throw new InvalidDataException("WireGuard doğrulanamadı.");
            var profiles = new List<FastProfile>();
            foreach (string key in rules.FastApps)
            {
                var profile = FastStore.Load(key);
                int index = profiles.FindIndex(p => p.Identity == profile.Identity);
                if (index < 0)
                {
                    if (profiles.Count >= 8) throw new InvalidDataException("En fazla sekiz farklı WireGuard profili kullanılabilir.");
                    index = profiles.Count;
                    profiles.Add(profile);
                }
                else if (profile.Mtu != profiles[index].Mtu || !profile.Config.SequenceEqual(profiles[index].Config) ||
                    !profile.V4.SequenceEqual(profiles[index].V4) || !(profile.V6 ?? new byte[0]).SequenceEqual(profiles[index].V6 ?? new byte[0]))
                    throw new InvalidDataException("Her sunucu için ayrı bir WireGuard anahtarı kullanın.");
                selected.Add(key, index);
            }
            routes = new FastFlows(profiles.Select(p => new FastFlows.Peer(p.V4, p.V6, p.Mtu)).ToArray(), Select);
            try
            {
                foreach (var profile in profiles)
                {
                    int index = tunnels.Count;
                    byte[] address = new byte[80];
                    try
                    {
                        tunnels.Add(new Tunnel(FastStore.Helper, profile.Config, (data, count) => {
                            if (stopping || !routes.Inbound(index, data, count, address)) return;
                            int sent;
                            if (WinDivertHelperCalcChecksums(data, count, address, 0))
                                WinDivertSend(handle, data, count, out sent, address);
                        }));
                    }
                    finally { Array.Clear(profile.Config, 0, profile.Config.Length); }
                }
                handle = WinDivertOpen(Filter, 0, 50, 0);
                if (handle == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
                worker = new Thread(Receive) { IsBackground = true, Name = "JosqueDPI WireGuard" };
                worker.Start();
            }
            catch { Dispose(); throw; }
        }

        int Select(IPEndPoint local, IPEndPoint remote, bool udp)
        {
            int pid = SocketOwner.Find(local, remote, udp);
            int index = -1;
            return SocketOwner.Selected(pid, account, path => selected.TryGetValue(AppRules.Key(path), out index)) ?
                index : FastFlows.Direct;
        }

        void Receive()
        {
            byte[] packet = new byte[65700], address = new byte[80];
            int count;
            while (WinDivertRecv(handle, packet, packet.Length, out count, address))
            {
                int peer = routes.Outbound(packet, count, address);
                if (peer == FastFlows.Direct)
                {
                    int sent;
                    WinDivertSend(handle, packet, count, out sent, address);
                }
                else if (peer >= 0 && !stopping && WinDivertHelperCalcChecksums(packet, count, address, 0))
                    tunnels[peer].Send(packet, count);
            }
        }

        public void Dispose()
        {
            stopping = true;
            bool opened = handle != IntPtr.Zero && handle != new IntPtr(-1);
            if (opened) WinDivertShutdown(handle, 3);
            if (worker != null && worker.IsAlive) worker.Join();
            foreach (var tunnel in tunnels) tunnel.Dispose();
            if (opened) WinDivertClose(handle);
        }
    }
}
