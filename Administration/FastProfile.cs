using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

// Only the fields below are translated to WireGuard's userspace configuration.
// Never run wg-quick commands or apply DNS and route settings to Windows.
internal sealed class FastProfile
{
    internal byte[] V4, V6, Config;
    internal int Mtu = 1380;
    internal string Identity, Endpoint;
    internal const int MaxBytes = 16384;

    static InvalidDataException Invalid()
    {
        return new InvalidDataException(Locale.Pick(
            "Tek sunuculu bir WireGuard .conf dosyası seçin. IPv4 adresi, tüm IPv4 trafiği ve sayısal sunucu adresi gerekli.",
            "Choose a single-peer WireGuard .conf file with IPv4, a default IPv4 route and a numeric endpoint."));
    }

    static string Hex(string value)
    {
        byte[] bytes;
        try { bytes = Convert.FromBase64String(value); }
        catch (FormatException) { throw Invalid(); }
        if (bytes.Length != 32 || bytes.All(x => x == 0)) throw Invalid();
        return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }

    static int Number(string value, int min, int max)
    {
        int n;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < min || n > max)
            throw Invalid();
        return n;
    }

    internal static FastProfile Parse(byte[] bytes)
    {
        if (bytes == null || bytes.Length > MaxBytes) throw Invalid();
        var p = new FastProfile();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int section = 0;
        string privateKey = null, publicKey = null, shared = null, endpoint = null;
        int keepalive = 25;
        bool v4 = false, v6 = false;
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { throw Invalid(); }
        foreach (var raw in text.Split('\n'))
        {
            string line = raw.Split('#')[0].Trim();
            if (line.Length == 0) continue;
            if (section == 0 && line.Equals("[Interface]", StringComparison.OrdinalIgnoreCase)) { section++; continue; }
            if (section == 1 && line.Equals("[Peer]", StringComparison.OrdinalIgnoreCase)) { section++; continue; }
            int at = line.IndexOf('=');
            if (section == 0 || at <= 0) throw Invalid();
            string key = line.Substring(0, at).Trim().ToLowerInvariant();
            string value = line.Substring(at + 1).Trim();
            if (value.Length == 0 || !seen.Add(key)) throw Invalid();
            switch (section + "/" + key)
            {
                case "1/privatekey": privateKey = Hex(value); break;
                case "1/address":
                    foreach (var part in value.Split(','))
                    {
                        string[] fields = part.Trim().Split('/');
                        IPAddress ip;
                        if (fields.Length > 2 || !IPAddress.TryParse(fields[0], out ip) || IPAddress.IsLoopback(ip) ||
                            ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) throw Invalid();
                        bool six = ip.AddressFamily == AddressFamily.InterNetworkV6;
                        if (fields.Length == 2) Number(fields[1], 0, six ? 128 : 32);
                        if (six) { if (p.V6 != null) throw Invalid(); p.V6 = ip.GetAddressBytes(); }
                        else { if (p.V4 != null) throw Invalid(); p.V4 = ip.GetAddressBytes(); }
                    }
                    break;
                case "1/mtu": p.Mtu = Number(value, 1280, 1420); break;
                case "1/dns": case "1/listenport": break;
                case "2/publickey": publicKey = Hex(value); break;
                case "2/presharedkey": shared = Hex(value); break;
                case "2/persistentkeepalive": keepalive = Number(value, 0, 65535); break;
                case "2/allowedips":
                    foreach (var range in value.Split(','))
                    {
                        if (range.Trim() == "0.0.0.0/0") v4 = true;
                        else if (range.Trim() == "::/0") v6 = true;
                        else throw Invalid();
                    }
                    break;
                case "2/endpoint":
                    int colon = value.LastIndexOf(':');
                    IPAddress server;
                    if (colon < 1 || !IPAddress.TryParse(value.Substring(0, colon), out server)) throw Invalid();
                    var a = server.GetAddressBytes();
                    if (a.Length != 4 || !JosqueProxy.IsPublic(a[0], a[1], a[2])) throw Invalid();
                    endpoint = new IPEndPoint(server, Number(value.Substring(colon + 1), 1, 65535)).ToString();
                    break;
                default: throw Invalid();
            }
        }
        if (!v4 || p.V4 == null || privateKey == null || publicKey == null || endpoint == null) throw Invalid();
        if (!v6) p.V6 = null;
        p.Identity = InstallFiles.Hash(Encoding.ASCII.GetBytes(privateKey));
        p.Endpoint = endpoint;
        if (keepalive == 0 || keepalive > 25) keepalive = 25;
        p.Config = Encoding.ASCII.GetBytes("private_key=" + privateKey + "\npublic_key=" + publicKey +
            (shared == null ? "" : "\npreshared_key=" + shared) + "\nendpoint=" + endpoint +
            "\nallowed_ip=0.0.0.0/0\n" + (p.V6 == null ? "" : "allowed_ip=::/0\n") +
            "persistent_keepalive_interval=" + keepalive + "\n");
        return p;
    }
}

internal static class FastStore
{
    internal const int MaxProfiles = 4;
    const int MaxBlob = MaxProfiles * (FastProfile.MaxBytes + 8) + 4096;
    internal static readonly string Folder = Path.Combine(WindowsHost.Data, "WireGuard");
    internal static readonly string Helper = Path.Combine(Folder, "JosqueTunnel.exe");
    static readonly InstallFiles Files = new InstallFiles(WindowsHost.DirectoryPath, WindowsHost.Data, "", WindowsHost.Exe);

    static string Temp(string id)
    {
        Guid guid;
        if (!Guid.TryParseExact(id, "N", out guid)) throw new InvalidDataException();
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JosqueDPI", guid.ToString("N") + ".wg");
    }

    internal static byte[] ReadFile(string path, int max)
    {
        using (var f = File.OpenRead(path))
        {
            if (f.Length > max) throw new InvalidDataException(Locale.Pick("Dosya çok büyük.", "File is too large."));
            using (var reader = new BinaryReader(f)) return reader.ReadBytes((int)f.Length);
        }
    }

    // Keep 3.0 single-profile files byte-for-byte compatible. A new set has
    // a zero prefix, impossible for a valid UTF-8 WireGuard configuration.
    internal static byte[] Pack(byte[][] items)
    {
        if (items.Length < 1 || items.Length > MaxProfiles) throw new InvalidDataException();
        if (items.Length == 1) return items[0];
        using (var buffer = new MemoryStream())
        using (var writer = new BinaryWriter(buffer))
        {
            writer.Write((byte)0);
            writer.Write((byte)items.Length);
            foreach (var data in items)
            {
                if (data.Length > FastProfile.MaxBytes) throw new InvalidDataException();
                writer.Write(data.Length);
                writer.Write(data);
            }
            return buffer.ToArray();
        }
    }

    internal static FastProfile[] Decode(byte[] data)
    {
        if (data.Length == 0 || data[0] != 0) return new[] { FastProfile.Parse(data) };
        using (var buffer = new MemoryStream(data))
        using (var reader = new BinaryReader(buffer))
        {
            reader.ReadByte();
            int count = reader.ReadByte();
            if (count < 2 || count > MaxProfiles) throw new InvalidDataException();
            var result = new FastProfile[count];
            for (int i = 0; i < count; i++)
            {
                int size = reader.ReadInt32();
                if (size <= 0 || size > FastProfile.MaxBytes || size > buffer.Length - buffer.Position) throw new InvalidDataException();
                byte[] raw = reader.ReadBytes(size);
                try { result[i] = FastProfile.Parse(raw); }
                finally { Array.Clear(raw, 0, raw.Length); }
            }
            if (buffer.Position != buffer.Length) throw new InvalidDataException();
            if (result.Select(p => p.Endpoint).Distinct().Count() != count)
                throw new InvalidDataException(Locale.Pick("Her sunucuyu bir kez seçin.", "Choose each server only once."));
            return result;
        }
    }

    static void Validate(byte[] data)
    {
        foreach (var p in Decode(data)) Array.Clear(p.Config, 0, p.Config.Length);
    }

    internal static string Stage(byte[] bytes)
    {
        Validate(bytes);
        string id = Guid.NewGuid().ToString("N");
        string path = Temp(id);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var blob = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            file.Write(blob, 0, blob.Length);
        return id;
    }

    internal static void Clear(string id) { File.Delete(Temp(id)); }

    internal static void Import(AppRules saved, AppRules next, string id)
    {
        var added = next == null ? new string[0] : next.FastApps.Except(saved == null ? new string[0] : saved.FastApps).ToArray();
        if (added.Length == 0 && id == null) return;
        if (added.Length != 1 || id == null || next.Account != AppRules.User) throw new InvalidDataException();
        byte[] data = ProtectedData.Unprotect(ReadFile(Temp(id), MaxBlob), null, DataProtectionScope.CurrentUser);
        try
        {
            Validate(data);
            InstallFiles.Prepare(Folder, "");
            Files.Write(Path.Combine(Folder, added[0] + ".wg"), ProtectedData.Protect(data, Encoding.ASCII.GetBytes(added[0]), DataProtectionScope.LocalMachine));
        }
        finally { Array.Clear(data, 0, data.Length); }
    }

    internal static FastProfile[] Load(string key)
    {
        InstallFiles.RequireProtected(Folder);
        string path = Path.Combine(Folder, key + ".wg");
        if (!InstallFiles.Present(path)) throw new InvalidDataException();
        byte[] data = ProtectedData.Unprotect(ReadFile(path, MaxBlob), Encoding.ASCII.GetBytes(key), DataProtectionScope.LocalMachine);
        try { return Decode(data); }
        finally { Array.Clear(data, 0, data.Length); }
    }

    internal static void Prepare(AppRules rules)
    {
        var keys = rules.FastApps;
        if (keys.Length == 0) return;
        InstallFiles.RequireProtected(Folder);
        byte[] image = Locale.Resource("JosqueTunnel.exe");
        if (!InstallFiles.Present(Helper) || !File.ReadAllBytes(Helper).SequenceEqual(image)) Files.Write(Helper, image);
        foreach (var key in keys)
        {
            foreach (var profile in Load(key)) Array.Clear(profile.Config, 0, profile.Config.Length);
        }
    }

    internal static void Retain(AppRules rules)
    {
        if (!Directory.Exists(Folder)) return;
        InstallFiles.RequireProtected(Folder);
        string[] keep = rules == null ? new string[0] : rules.FastApps;
        foreach (var file in Directory.GetFiles(Folder, "*.wg"))
        {
            var key = Path.GetFileNameWithoutExtension(file);
            if (key.Length == 64 && key.All(Uri.IsHexDigit) && !keep.Contains(key) && InstallFiles.Present(file)) File.Delete(file);
        }
        if (keep.Length == 0 && InstallFiles.Present(Helper)) File.Delete(Helper);
        if (Directory.GetFileSystemEntries(Folder).Length == 0) Directory.Delete(Folder);
    }
}
