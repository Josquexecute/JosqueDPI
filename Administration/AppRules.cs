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
    const string FileName = "applications.json";
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    SecurityIdentifier owner;

    internal static string User { get { using (var user = WindowsIdentity.GetCurrent()) return user.User.Value; } }

    static string Key(string path) { return InstallFiles.Hash(Utf8.GetBytes(path.ToUpperInvariant())); }

    internal static AppRules ForUser(string[] paths)
    {
        return new AppRules { Account = User, Entries = paths.Select(Key).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray() };
    }

    internal bool Includes(string path) { return Array.BinarySearch(Entries, Key(path), StringComparer.Ordinal) >= 0; }

    internal bool Matches(int pid)
    {
        if (owner == null) owner = new SecurityIdentifier(Account);
        return SocketOwner.Selected(pid, owner, Includes);
    }

    internal byte[] ToBytes() { return Utf8.GetBytes(new JavaScriptSerializer().Serialize(this)); }
    internal static AppRules Parse(byte[] bytes)
    {
        if (bytes == null || bytes.Length > 20480) throw new InvalidDataException();
        var data = new JavaScriptSerializer().Deserialize<AppRules>(Utf8.GetString(bytes));
        if (data == null || String.IsNullOrWhiteSpace(data.Account) || data.Entries == null ||
            data.Entries.Length > 256 || data.Entries.Any(e => e == null || e.Length != 64 || !e.All(Uri.IsHexDigit)) ||
            data.Entries.Distinct().Count() != data.Entries.Length ||
            !data.Entries.SequenceEqual(data.Entries.OrderBy(x => x, StringComparer.Ordinal))) throw new InvalidDataException();
        var sid = new SecurityIdentifier(data.Account);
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
