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
        int handshake, latency;
        internal int Latency { get { return Volatile.Read(ref latency); } }
        internal bool Verified { get { return !Failed && Latency > 0 &&
            unchecked((uint)(Environment.TickCount - Volatile.Read(ref handshake))) < 180000U; } }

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
                            if (size < 20 && size != 4) break;
                            for (int off = 0; off < size;)
                            {
                                int part = output.Read(packet, off, size - off);
                                if (part == 0) return;
                                off += part;
                            }
                            if (size == 4)
                            {
                                int ms = (RouteTable.ReadPort(packet, 0) << 16) | RouteTable.ReadPort(packet, 2);
                                Volatile.Write(ref handshake, Environment.TickCount);
                                if (ms > 0) Volatile.Write(ref latency, ms);
                                continue;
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
            if (!Verified || count > 65535) return false;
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
            if (input != null) try { input.Dispose(); } catch (IOException) { }
            if (output != null) try { output.Dispose(); } catch (IOException) { }
            if (writer != null && writer.IsAlive) writer.Join();
            if (reader != null && reader.IsAlive) reader.Join();
            child.Dispose();
            frames.Dispose();
        }
    }

    // Each distinct profile set has one selected exit. No user data is sent
    // while authenticating candidates. A timeout leaves the app blocked.
    internal sealed class Pool : IDisposable
    {
        readonly string exe, key;
        readonly Func<string,FastProfile[]> load;
        readonly FastFlows flows;
        readonly int index;
        readonly Action<byte[],int> inbound;
        readonly object gate = new object();
        int returned;
        internal void Received() { Volatile.Write(ref returned, 1); }
        readonly List<Tunnel> candidates = new List<Tunnel>();
        FastProfile[] profiles;
        Tunnel active;
        int started, retry, delay = 4000, winner;
        bool closed;
        internal Pool(string exe, string key, Func<string,FastProfile[]> load, FastFlows flows, int index, Action<byte[],int> inbound)
        {
            this.exe = exe; this.key = key; this.load = load; this.flows = flows;
            this.index = index; this.inbound = inbound;
        }

        internal static int Best(int[] times)
        {
            int best = -1;
            for (int i = 0; i < times.Length; i++)
                if (times[i] > 0 && (best < 0 || times[i] < times[best])) best = i;
            return best;
        }

        void Begin()
        {
            profiles = load(key);
            try
            {
                foreach (var p in profiles)
                {
                    Tunnel t = null;
                    try
                    {
                        t = new Tunnel(exe, p.Config, (data, count) => {
                            if (t != null && ReferenceEquals(t, Volatile.Read(ref active)) && t.Verified) inbound(data, count);
                        });
                    }
                    catch (IOException) { } // Preserve the profile number even if one helper fails.
                    catch (Win32Exception) { }
                    candidates.Add(t);
                }
                started = Environment.TickCount;
            }
            finally { foreach (var p in profiles) Array.Clear(p.Config, 0, p.Config.Length); }
        }

        void Stop()
        {
            var old = Interlocked.Exchange(ref active, null);
            if (old != null) flows.Replace(index, null);
            if (old != null) old.Dispose();
            Volatile.Write(ref returned, 0);
            foreach (var t in candidates) if (t != null) t.Dispose();
            candidates.Clear();
            profiles = null;
        }

        internal void Check()
        {
            lock (gate)
            {
                if (closed || (active != null && active.Verified)) return;
                int now = Environment.TickCount;
                if (active == null && candidates.Count == 0)
                {
                    if (retry != 0 && unchecked(now - retry) < 0) return;
                    retry = 0;
                    try { Begin(); return; }
                    catch (Exception) { Stop(); }
                }
                if (candidates.Count > 0)
                {
                    int best = Best(candidates.Select(t => t != null && t.Verified ? t.Latency : 0).ToArray());
                    if (best >= 0)
                    {
                        var p = profiles[best];
                        winner = best + 1;
                        flows.Replace(index, new FastFlows.Peer(p.V4, p.V6, p.Mtu));
                        Volatile.Write(ref active, candidates[best]);
                        candidates.RemoveAt(best);
                        foreach (var other in candidates) if (other != null) other.Dispose();
                        candidates.Clear();
                        profiles = null;
                        delay = 4000;
                        return;
                    }
                    if (unchecked((uint)(now - started)) < 10000U && candidates.Any(t => t != null && !t.Failed)) return;
                }
                Stop();
                retry = unchecked(Environment.TickCount + delay);
                delay = Math.Min(delay * 2, 60000);
            }
        }

        internal string Status()
        {
            lock (gate)
            {
                if (active != null && active.Verified) return winner + "/" + active.Latency + (Volatile.Read(ref returned) != 0 ? "/rx" : "");
                return retry == 0 ? "waiting" : "blocked";
            }
        }

        internal bool Send(byte[] data, int count)
        {
            // The receive loop also reinjects unrelated traffic. Never wait for a helper.
            if (!Monitor.TryEnter(gate)) return false;
            try { return active != null && active.Send(data, count); }
            finally { Monitor.Exit(gate); }
        }

        public void Dispose()
        {
            lock (gate) { closed = true; Stop(); }
        }
    }

    internal sealed class FastRouter : IDisposable
    {
        internal const string Filter = "outbound and !loopback and !fragment and !impostor and (tcp or udp) and " + Internet;
        internal const string GuardFilter = Filter + " and (udp or tcp.DstPort != 443)";
        readonly IntPtr handle;
        readonly FastFlows routes;
        readonly List<Pool> tunnels = new List<Pool>();
        readonly HashSet<string> guarded;
        readonly Dictionary<string, int> selected = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly SecurityIdentifier account;
        readonly Thread worker;
        volatile bool stopping;
        internal bool Failed { get { return !worker.IsAlive; } }
        internal void Check() { foreach (var pool in tunnels) pool.Check(); }
        internal string Status(string key) { return tunnels[selected[key]].Status(); }

        internal FastRouter(AppRules rules)
        {
            account = new SecurityIdentifier(rules.Account);
            guarded = new HashSet<string>(rules.Guarded);
            if (rules.ActiveFast.Length > 0 && !File.ReadAllBytes(FastStore.Helper).SequenceEqual(Locale.Resource("JosqueTunnel.exe")))
                throw new InvalidDataException("WireGuard doğrulanamadı.");
            var groups = new List<string>();
            var fingerprints = new List<string>();
            var used = new HashSet<string>();
            foreach (string key in rules.ActiveFast)
            {
                var set = FastStore.Load(key);
                var fingerprint = String.Join(",", set.Select(p => InstallFiles.Hash(p.Config) + "/" +
                    Convert.ToBase64String(p.V4) + "/" + Convert.ToBase64String(p.V6 ?? new byte[0]) + "/" + p.Mtu));
                foreach (var p in set) Array.Clear(p.Config, 0, p.Config.Length);
                int index = fingerprints.IndexOf(fingerprint);
                if (index < 0)
                {
                    foreach (var p in set)
                        if (!used.Add(p.Identity + "/" + p.Endpoint))
                            throw new InvalidDataException(Locale.Pick("Aynı sunucu için aynı profil listesini seçin.", "Use the same list for a shared server."));
                    if (used.Count > 8) throw new InvalidDataException(Locale.Pick("En fazla sekiz sunucu seçin.", "Select at most eight servers."));
                    index = groups.Count;
                    groups.Add(key);
                    fingerprints.Add(fingerprint);
                }
                selected.Add(key, index);
            }
            routes = new FastFlows(new FastFlows.Peer[groups.Count], Select);
            try
            {
                foreach (var key in groups)
                {
                    int index = tunnels.Count;
                    byte[] address = new byte[80];
                    tunnels.Add(new Pool(FastStore.Helper, key, FastStore.Load, routes, index, (data, count) => {
                        if (stopping || !routes.Inbound(index, data, count, address)) return;
                        int sent;
                        if (WinDivertHelperCalcChecksums(data, count, address, 0))
                            if (WinDivertSend(handle, data, count, out sent, address)) tunnels[index].Received();
                    }));
                }
                handle = WinDivertOpen(groups.Count == 0 ? GuardFilter : Filter, 0, 50, 0);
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
            return SocketOwner.Selected(pid, account, path => {
                var key = AppRules.Key(path);
                if (guarded.Contains(key)) { index = !udp && remote.Port == 443 ? FastFlows.Direct : FastFlows.Drop; return true; }
                return selected.TryGetValue(key, out index);
            }) ?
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
