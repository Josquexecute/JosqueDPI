using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class AppRules
{
    public string Account { get; set; }
    public string[] Entries { get; set; }
    // One stable code per sorted path digest. A zero means the existing local route.
    public string Countries { get; set; }
    // Optional per-entry flags. Keep legacy serialized rules and their digests stable.
    public string States { get; set; }
    internal const int Paused = 1, Shield = 2;
    internal static readonly string[] Codes = { "", "nl", "de", "fr", "gb", "us", "ch", "", "auto" };
    internal const int Fast = 7;
    internal const int TorAuto = 8;
    internal bool HasTor { get { return Countries != null && Countries.Any(c => c != '0' && c != 'W'); } }
    internal string[] FastApps { get { return Entries.Where((key, i) => Countries != null && Countries[i] == 'W').ToArray(); } }
    internal string[] ActiveFast { get { return FastApps.Where(k => (Flags(k) & Paused) == 0).ToArray(); } }
    internal string[] Guarded { get { return Entries.Where(k => Flags(k) == Shield).ToArray(); } }

    internal int Flags(string key)
    {
        int i = Array.BinarySearch(Entries, key, StringComparer.Ordinal);
        return i < 0 || States == null ? 0 : States[i] - '0';
    }

    internal void SetFlags(string path, int flags)
    {
        int i = Array.BinarySearch(Entries, Key(path), StringComparer.Ordinal);
        if (i < 0 || flags < 0 || flags > 3) throw new InvalidDataException();
        var states = (States ?? new string('0', Entries.Length)).ToCharArray();
        states[i] = (char)('0' + flags);
        States = states.All(c => c == '0') ? null : new string(states);
    }
    const string FileName = "applications.json";
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    SecurityIdentifier owner;

    internal static string User { get { using (var user = WindowsIdentity.GetCurrent()) return user.User.Value; } }

    internal static string Key(string path) { return InstallFiles.Hash(Utf8.GetBytes(path.ToUpperInvariant())); }

    internal static AppRules ForUser(string[] paths)
    {
        return new AppRules { Account = User, Entries = paths.Select(Key).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray() };
    }

    internal bool Includes(string path) { return Array.BinarySearch(Entries, Key(path), StringComparer.Ordinal) >= 0; }

    internal int Country(string path)
    {
        int index = Array.BinarySearch(Entries, Key(path), StringComparer.Ordinal);
        return index < 0 ? -1 : Countries == null ? 0 : Countries[index] == 'W' ? Fast : Countries[index] - '0';
    }

    internal void SetCountry(string path, int country)
    {
        int index = Array.BinarySearch(Entries, Key(path), StringComparer.Ordinal);
        if (index < 0 || country < 0 || country > TorAuto) throw new InvalidDataException();
        char[] values = (Countries ?? new string('0', Entries.Length)).ToCharArray();
        values[index] = country == Fast ? 'W' : (char)('0' + country);
        Countries = values.All(c => c == '0') ? null : new string(values);
    }

    internal bool NeedsConsent(AppRules old)
    {
        if (!HasTor) return false;
        if (old == null || old.Account != Account || old.Countries == null) return true;
        for (int i = 0; i < Entries.Length; i++)
        {
            if (Countries[i] == '0' || Countries[i] == 'W') continue;
            int index = Array.BinarySearch(old.Entries, Entries[i], StringComparer.Ordinal);
            if (index < 0 || old.Countries[index] != Countries[i] ||
                (Flags(Entries[i]) & Shield) > (old.Flags(Entries[i]) & Shield)) return true;
        }
        return false;
    }

    internal int Route(int pid)
    {
        if (owner == null) owner = new SecurityIdentifier(Account);
        int result = -1;
        return SocketOwner.Selected(pid, owner, path => (Flags(Key(path)) & Paused) == 0 && (result = Country(path)) >= 0) ? result : -1;
    }

    internal byte[] ToBytes()
    {
        object value = States != null ? (object)this : Countries == null ? (object)new { Account, Entries } :
            new { Account, Entries, Countries };
        return Utf8.GetBytes(new JavaScriptSerializer().Serialize(value));
    }
    internal static AppRules Parse(byte[] bytes)
    {
        if (bytes == null || bytes.Length > 20480) throw new InvalidDataException();
        var data = new JavaScriptSerializer().Deserialize<AppRules>(Utf8.GetString(bytes));
        if (data == null || String.IsNullOrWhiteSpace(data.Account) || data.Entries == null ||
            data.Entries.Length > 256 || data.Entries.Any(e => e == null || e.Length != 64 || !e.All(Uri.IsHexDigit)) ||
            data.Entries.Distinct().Count() != data.Entries.Length ||
            !data.Entries.SequenceEqual(data.Entries.OrderBy(x => x, StringComparer.Ordinal))) throw new InvalidDataException();
        var sid = new SecurityIdentifier(data.Account);
        if (data.Countries != null && (data.Countries.Length != data.Entries.Length ||
            data.Countries.All(c => c == '0') || data.Countries.Any(c => c != 'W' && c != '8' && (c < '0' || c > '6'))))
            throw new InvalidDataException();
        if (data.States != null && (data.States.Length != data.Entries.Length || data.States.All(c => c == '0') ||
            data.States.Where((c,i) => c < '0' || c > '3' || (c >= '2' && (data.Countries == null ||
            data.Countries[i] == '0' || data.Countries[i] == 'W'))).Any())) throw new InvalidDataException();
        if (!sid.IsAccountSid() || !String.Equals(sid.Value, data.Account, StringComparison.Ordinal)) throw new InvalidDataException();
        return data;
    }

    internal static AppRules Read(string folder = null)
    {
        var path = Path.Combine(folder ?? WindowsHost.Data, FileName);
        if (!InstallFiles.Present(path)) return null;
        return Parse(File.ReadAllBytes(path));
    }

    internal static string Digest(AppRules rules) { return rules == null ? "none" : InstallFiles.Hash(rules.ToBytes()); }

    internal static void Write(AppRules rules)
    {
        InstallFiles.RequireProtected(WindowsHost.Data);
        var path = Path.Combine(WindowsHost.Data, FileName);
        if (rules == null) File.Delete(path);
        else new InstallFiles(WindowsHost.DirectoryPath, WindowsHost.Data, "", WindowsHost.Exe).Write(path, rules.ToBytes());
    }
}
