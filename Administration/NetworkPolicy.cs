using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class NetworkPolicy
{
    internal const string Tag = "JosqueDPI-6bf59446-5c18-4e5e-80fd-7ef89b328e94";
    // A one-to-one byte mapping preserves existing UTF-8 and Windows text verbatim.
    public static readonly Encoding HostsEncoding = Encoding.GetEncoding(28591);

    public static string Block(Settings config)
    {
        if (config == null || !config.Hosts || !config.Active) return "";
        var names = config.Namespaces().Where(n => !n.StartsWith(".")).Concat(config.CheckHosts())
            .Distinct().OrderBy(n => n, StringComparer.Ordinal);
        return "\r\n# JosqueDPI BEGIN\r\n" + String.Join("\r\n", names.Select(n => JosqueRoutes.Address + "\t" + n))
            + "\r\n# JosqueDPI END\r\n";
    }

    public static string UpdateHosts(string text, Settings previous, Settings next)
    {
        string block = Block(previous);
        if (block.Length != 0)
        {
            int offset = text.IndexOf(block, StringComparison.Ordinal);
            if (offset < 0)
            {
                // 1.x sorted the managed lines using the Windows locale. Accept exactly the same set.
                const string start = "\r\n# JosqueDPI BEGIN\r\n", end = "\r\n# JosqueDPI END\r\n";
                offset = text.IndexOf(start, StringComparison.Ordinal);
                int finish = offset < 0 ? -1 : text.IndexOf(end, offset + start.Length, StringComparison.Ordinal);
                string actual = finish < 0 ? "" : text.Substring(offset, finish + end.Length - offset);
                if (!actual.Split('\n').OrderBy(s => s, StringComparer.Ordinal).SequenceEqual(
                    block.Split('\n').OrderBy(s => s, StringComparer.Ordinal)))
                    throw new IOException("hosts bölümümüz sonradan değişmiş. Dosya korunuyor.");
                block = actual;
            }
            text = text.Remove(offset, block.Length);
        }
        if (Regex.IsMatch(text, @"# JosqueDPI (BEGIN|END)", RegexOptions.IgnoreCase))
            throw new IOException("hosts dosyasında başka bir JosqueDPI bölümü var.");
        if (next != null && next.Active)
        {
            string[] targets = next.Namespaces();
            foreach (var line in text.Split('\n'))
            {
                var fields = Regex.Split(line.Split('#')[0].Trim(), @"\s+");
                foreach (var field in fields.Skip(1))
                {
                    string host = field.TrimEnd('.').ToLowerInvariant();
                    if (JosqueRoutes.Matches(host, targets))
                        throw new IOException(Locale.Pick("hosts dosyasında " + host + " için kayıt var. Mevcut kayıt değiştirilmeyecek.",
                            "The hosts file already contains " + host + ". The entry was left unchanged."));
                }
            }
        }
        return text + Block(next);
    }

    public static void WriteHosts(string path, string backup, string before, string after)
    {
        if (before == after) return;
        if ((File.GetAttributes(path) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0 || before.Contains('\0'))
            throw new IOException("hosts dosyasına güvenle yazılamıyor.");
        using (var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            var data = HostsEncoding.GetBytes(before);
            var actual = new byte[data.Length];
            if (stream.Length != data.Length || stream.Read(actual, 0, data.Length) != data.Length || !actual.SequenceEqual(data))
                throw new IOException("hosts başka bir program tarafından değiştirildi. Yeniden deneyin.");
            string copy = Path.Combine(backup, "hosts-" + Guid.NewGuid().ToString("N") + ".bak");
            File.WriteAllBytes(copy, data);
            if (!File.ReadAllBytes(copy).SequenceEqual(data)) throw new IOException("hosts yedeği doğrulanamadı.");
            try { ReplaceContents(stream, HostsEncoding.GetBytes(after)); }
            catch { ReplaceContents(stream, data); throw; }
        }
    }

    static void ReplaceContents(FileStream stream, byte[] bytes)
    {
        stream.Position = 0;
        stream.Write(bytes, 0, bytes.Length);
        stream.SetLength(bytes.Length);
        stream.Flush(true);
    }

    public static bool Overlaps(string zone, string[] targets)
    {
        string scope = (zone ?? "").Trim().TrimEnd('.').ToLowerInvariant();
        if (scope == "" || scope == "*") return true;
        if (scope.StartsWith("*.")) scope = scope.Substring(1);
        if (JosqueRoutes.Matches(scope.TrimStart('.'), targets)) return true;
        return scope.StartsWith(".") && targets.Any(t => t.TrimStart('.').EndsWith(scope, StringComparison.Ordinal));
    }
}

internal sealed class DnsRule
{
    internal string Name;
    internal string[] Zones, Servers;
    internal bool Owned;
    internal bool Local { get { return Servers != null && Servers.Length == 1 && Servers[0] == JosqueRoutes.Address; } }
    internal bool Matches(string[] zones)
    {
        return Local && Zones.Length == zones.Length && Zones.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .SequenceEqual(zones.OrderBy(x => x, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
    }

    internal static DnsRule Inspect(DnsRule[] rules, DnsRule[] effective, Settings previous, Settings next)
    {
        var ours = rules.Where(r => r.Owned).ToArray();
        if (ours.Length > 1 || (ours.Length == 1 && (previous == null || !ours[0].Matches(previous.Namespaces()))))
            throw new InvalidOperationException("JosqueDPI DNS kuralı dışarıdan değişmiş. Diğer kurallar korundu.");
        if (next != null && next.Active)
        {
            string[] zones = next.Namespaces();
            var other = rules.Where(r => !r.Owned).Concat(effective.Where(r => !r.Local));
            if (other.Any(rule => rule.Zones.Any(zone => NetworkPolicy.Overlaps(zone, zones))))
                throw new InvalidOperationException("Bir adres VPN veya Windows DNS kuralıyla çakışıyor. İlgili profili kapatıp tekrar deneyin.");
        }
        return ours.SingleOrDefault();
    }
}
