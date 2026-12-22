using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

internal sealed class InstallFiles
{
    internal const string ReadAccess = "(A;OICI;0x1200a9;;;BU)(A;OICI;0x1200a9;;;LS)";
    const string EngineAccess = "(A;OICI;0x1200a9;;;BU)(A;OICI;0x1301bf;;;LS)";
    internal const string App = "JosqueDPI.exe";
    static readonly string[] Documents = { "LICENSE", "KULLANIM-KOSULLARI.txt", "TERMS.en.txt" };
    static readonly string[] Legacy = { "Routing.ps1", "Manage.ps1", "JosqueDPI.ps1", "Dashboard.xaml" };
    static readonly string[] Known = Documents.Concat(Legacy).Concat(new[] { App }).ToArray();
    internal readonly string Root, Data, Backup, SettingsFile, Hosts, Pointer, Source;

    internal InstallFiles(string root, string data, string hosts, string source)
    {
        Root = root;
        Data = data;
        Hosts = hosts;
        Backup = Path.Combine(data, "Backup");
        Pointer = Path.Combine(data, "previous.txt");
        SettingsFile = Path.Combine(data, "settings.json");
        Source = source;
    }

    internal static string Hash(byte[] content)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(content)).Replace("-", "");
    }

    internal static bool Present(string path)
    {
        try
        {
            FileAttributes attrs = File.GetAttributes(path);
            if ((attrs & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("Güvenli bir dosya bekleniyor.");
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    static bool Admin(SecurityIdentifier sid)
    {
        return sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || sid.IsWellKnown(WellKnownSidType.LocalSystemSid);
    }

    internal static void RequireProtected(string dir, bool engine = false)
    {
        if ((File.GetAttributes(dir) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new IOException("Güvenli bir klasör bekleniyor.");
        var acl = Directory.GetAccessControl(dir);
        if (!Admin((SecurityIdentifier)acl.GetOwner(typeof(SecurityIdentifier)))) throw new IOException("Klasör sahibi doğrulanamadı.");
        const FileSystemRights write = FileSystemRights.Write | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles |
            FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
        foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            var sid = (SecurityIdentifier)rule.IdentityReference;
            if (rule.AccessControlType == AccessControlType.Allow && !Admin(sid) &&
                !(engine && sid.IsWellKnown(WellKnownSidType.LocalServiceSid)) && (rule.FileSystemRights & write) != 0)
                throw new IOException("Klasör için beklenmeyen yazma izni var.");
        }
    }

    internal static void Prepare(string dir, string access)
    {
        if (!Directory.Exists(dir))
        {
            var acl = new DirectorySecurity();
            acl.SetSecurityDescriptorSddlForm("O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)" + access);
            Directory.CreateDirectory(dir, acl);
        }
        RequireProtected(dir, access == EngineAccess);
    }

    internal void PrepareData()
    {
        Prepare(Data, ReadAccess);
        Prepare(Backup, "");
        Prepare(Path.Combine(Data, "Engine"), EngineAccess);
        Present(Pointer);
        Present(SettingsFile);
    }

    internal static string VersionIn(string folder)
    {
        var v = FileVersionInfo.GetVersionInfo(Path.Combine(folder, App));
        return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart).ToString();
    }

    internal string SaveCopy()
    {
        RequireProtected(Root);
        string folder = Path.Combine(Backup, Guid.NewGuid().ToString("N"));
        Prepare(folder, "");
        var manifest = new StringBuilder();
        foreach (string name in Known)
        {
            string path = Path.Combine(Root, name);
            if (!Present(path)) continue;
            var content = File.ReadAllBytes(path);
            Write(Path.Combine(folder, name), content);
            manifest.AppendLine(name + "|" + Hash(content));
        }
        Write(Path.Combine(folder, "files.txt"), Encoding.UTF8.GetBytes(manifest.ToString()));
        ValidateCopy(folder);
        return folder;
    }

    static void ValidateCopy(string folder)
    {
        RequireProtected(folder);
        foreach (string name in new[] { App, "files.txt", "LICENSE", "KULLANIM-KOSULLARI.txt" })
            if (!Present(Path.Combine(folder, name))) throw new IOException("Önceki sürüm yedeği eksik.");
        var entries = File.ReadAllLines(Path.Combine(folder, "files.txt"));
        int count = 0;
        foreach (string name in Known)
        {
            string path = Path.Combine(folder, name);
            if (!Present(path)) continue;
            count++;
            if (!entries.Contains(name + "|" + Hash(File.ReadAllBytes(path)))) throw new IOException("Önceki sürüm yedeği doğrulanamadı.");
        }
        if (count != entries.Length) throw new IOException("Önceki sürüm yedeği eksik.");
    }

    internal string Previous()
    {
        if (!Present(Pointer)) throw new IOException("Geri dönülebilecek bir sürüm bulunamadı.");
        var value = File.ReadAllText(Pointer).Split('|');
        Guid id;
        if (value.Length != 2 || !Guid.TryParseExact(value[1], "N", out id)) throw new IOException("Önceki sürüm yedeği doğrulanamadı.");
        string source = Path.Combine(Backup, id.ToString("N"));
        ValidateCopy(source);
        if (VersionIn(source) != value[0]) throw new IOException("Önceki sürüm yedeği doğrulanamadı.");
        return source;
    }

    internal void SelectPrevious(string folder)
    {
        if (folder == null) File.Delete(Pointer);
        else Write(Pointer, Encoding.UTF8.GetBytes(VersionIn(folder) + "|" + Path.GetFileName(folder)));
    }

    internal void Write(string path, byte[] bytes)
    {
        string temp = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (Present(path))
            {
                string old = Path.GetFileName(path) == App ? Path.Combine(Backup, Guid.NewGuid().ToString("N") + ".old") : null;
                AtomicFile.Replace(temp, path, old);
                if (old != null)
                {
                    try { File.Delete(old); } catch (IOException) { /* Windows can hold a running image until it exits. */ }
                    catch (UnauthorizedAccessException) { }
                }
            }
            else File.Move(temp, path);
            if (!File.ReadAllBytes(path).SequenceEqual(bytes)) throw new IOException("Kaydedilen dosya doğrulanamadı.");
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal void Deploy(string restore)
    {
        Prepare(Root, ReadAccess);
        if (restore != null) ValidateCopy(restore);
        foreach (string name in Known)
        {
            string dest = Path.Combine(Root, name);
            byte[] bytes;
            if (restore != null)
            {
                string path = Path.Combine(restore, name);
                bytes = Present(path) ? File.ReadAllBytes(path) : null;
            }
            else if (name == App) bytes = File.ReadAllBytes(Source);
            else bytes = Documents.Contains(name) ? Locale.Resource(name) : null;
            bool exists = Present(dest);
            if (bytes == null) { if (exists) File.Delete(dest); }
            else if (!exists || !File.ReadAllBytes(dest).SequenceEqual(bytes)) Write(dest, bytes);
        }
        if (VersionIn(Root) != (restore == null ? JosqueProxy.Version : VersionIn(restore)))
            throw new IOException("Kurulan sürüm doğrulanamadı.");
    }

    internal void Remove()
    {
        if (!Directory.Exists(Root)) return;
        RequireProtected(Root);
        foreach (string name in Known)
        {
            string file = Path.Combine(Root, name);
            if (!Present(file)) continue;
            if (name == App) File.Move(file, Path.Combine(Backup, Guid.NewGuid().ToString("N") + ".old"));
            else File.Delete(file);
        }
        if (!Directory.EnumerateFileSystemEntries(Root).Any()) Directory.Delete(Root);
    }
}
