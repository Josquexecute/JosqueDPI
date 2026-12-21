using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public static class JosqueRoutes
{
    public const string Address = "127.53.53.53";
    public static readonly string[] Discord = { "discord.com", "discord.gg", "discord.media",
        "discord.co", "discord.new", "discord.gift", "discord.dev", "discordapp.com",
        "discordapp.net", "discordcdn.com" };
    public static readonly string[] Roblox = { "roblox.com", "ro.blox.com" };
    static readonly Regex ValidLabel = new Regex(@"^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$", RegexOptions.CultureInvariant);
    static readonly HashSet<string> PrivateSuffixes = new HashSet<string> {
        "localhost", "local", "internal", "localdomain", "home", "lan", "arpa", "invalid", "onion", "test", "example"
    };

    public static string Normalize(string input)
    {
        if (String.IsNullOrWhiteSpace(input) || input.Length > 1024)
            throw new FormatException("Geçerli bir alan adı girin.");
        string name = input.Trim();
        if (name.EndsWith(".", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 1);
        try { name = new IdnMapping { UseStd3AsciiRules = true }.GetAscii(name).ToLowerInvariant(); }
        catch (ArgumentException) { throw new FormatException("Adres biçimi geçersiz. Örnek: www.site.com"); }
        string[] labels = name.Split('.');
        string end = labels[labels.Length-1];
        IPAddress ip;
        if (name.Length > 253 || labels.Length < 2 || end.Length < 2 || PrivateSuffixes.Contains(end) ||
            !Regex.IsMatch(end, "[a-z]") || IPAddress.TryParse(name, out ip))
            throw new FormatException("Yerel ad veya IP yerine tam bir internet alan adı girin.");
        foreach (string label in labels)
            if (!ValidLabel.IsMatch(label)) throw new FormatException("Alan adını kontrol edin.");
        return name;
    }

    public static bool Matches(string host, string[] domains)
    {
        foreach (string domain in domains)
            if (host == domain || (domain[0] == '.' && host.Length > domain.Length && host.EndsWith(domain, StringComparison.Ordinal))) return true;
        return false;
    }

    public static bool Within(string host, string[] roots)
    {
        foreach (string root in roots)
            if (host == root || host.EndsWith("." + root, StringComparison.Ordinal)) return true;
        return false;
    }
}

public sealed class SiteProfile
{
    public string Name { get; set; }
    public string[] Domains { get; set; }
    public bool Enabled { get; set; }
}

public sealed class Settings
{
    public bool Discord { get; set; }
    // Eski kurulumlarda false, kullanıcının kapattığı hazır profili ifade eder.
    public bool? Roblox { get; set; }
    public bool Hosts { get; set; }
    public bool Active { get; set; }
    public string Mode { get; set; }
    public SiteProfile[] Sites { get; set; }

    public static Settings NewInstallation(bool active, bool hosts)
    {
        return new Settings { Discord = true, Active = active, Hosts = hosts, Mode = "auto", Sites = new SiteProfile[0] };
    }

    public static Settings Parse(string json)
    {
        if (String.IsNullOrEmpty(json) || json.Length > 65536) throw new FormatException("Ayar dosyası geçersiz.");
        var codec = new JavaScriptSerializer { RecursionLimit = 8 };
        Settings s = codec.Deserialize<Settings>(json);
        if (s == null || s.Sites == null || s.Sites.Length > 64)
            throw new FormatException("Profil listesini kontrol edin.");
        if (s.Mode != "auto" && Array.IndexOf(JosqueProxy.Strategies, s.Mode) < 0)
            throw new FormatException("Geçersiz bağlantı yöntemi.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Discord" };
        if (s.Roblox.HasValue) names.Add("Roblox");
        var sites = new HashSet<string>();
        foreach (SiteProfile item in s.Sites)
        {
            if (item == null || String.IsNullOrWhiteSpace(item.Name) || item.Name.Length > 48 ||
                Regex.IsMatch(item.Name, @"[\p{C}]") || !names.Add(item.Name = item.Name.Trim()))
                throw new FormatException("Kısa ve benzersiz bir profil adı girin.");
            if (item.Domains == null || item.Domains.Length == 0 || item.Domains.Length > 64)
                throw new FormatException("Bir profil için 1 ile 64 arasında alan adı girin.");
            for (int i = 0; i < item.Domains.Length; i++)
            {
                string host = JosqueRoutes.Normalize(item.Domains[i]);
                if (!sites.Add(host) || (s.Discord && JosqueRoutes.Within(host, JosqueRoutes.Discord)) ||
                    (s.Roblox == true && JosqueRoutes.Within(host, JosqueRoutes.Roblox)))
                    throw new FormatException("Adres başka bir profilde bulunuyor: " + host);
                item.Domains[i] = host;
            }
        }
        if (sites.Count > 192 || (s.Active && s.Namespaces().Length == 0))
            throw new FormatException("En az bir aktif profil seçin. En fazla 192 özel adres eklenebilir.");
        return s;
    }

    public string ToJson()
    {
        var codec = new JavaScriptSerializer();
        // Eski sürümler Roblox için null okuyamaz, eksik alanı kapalı sayar.
        if (!Roblox.HasValue) return codec.Serialize(new { Discord, Hosts, Active, Mode, Sites });
        return codec.Serialize(this);
    }

    public string[] Namespaces()
    {
        var rules = new List<string>();
        if (Discord) foreach (string d in JosqueRoutes.Discord) { rules.Add(d); rules.Add("." + d); }
        if (Roblox == true) foreach (string d in JosqueRoutes.Roblox) { rules.Add(d); rules.Add("." + d); }
        foreach (SiteProfile item in Sites) if (item.Enabled) rules.AddRange(item.Domains);
        return rules.ToArray();
    }

    public string[] CheckHosts()
    {
        var hosts = new List<string>();
        if (Discord) hosts.AddRange(new[] { "discord.com", "gateway.discord.gg", "cdn.discordapp.com", "media.discordapp.net" });
        if (Roblox == true) hosts.AddRange(new[] { "www.roblox.com", "auth.roblox.com", "gamejoin.roblox.com" });
        foreach (SiteProfile item in Sites) if (item.Enabled) hosts.AddRange(item.Domains);
        return hosts.ToArray();
    }
}
