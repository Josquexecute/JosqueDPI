using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Management;
using System.Net;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

sealed class AppChoice
{
    public string Path { get; set; }
    public string Label { get; set; }
    public int Rank { get; set; }
    public string Hint { get { return Locale.T(Rank == 0 ? "Bağlantı’da göster" : "Ekle"); } }
    ImageSource icon;
    bool loaded;
    public ImageSource Icon
    {
        get
        {
            if (!loaded)
            {
                loaded = true;
                icon = IconFor(Path);
            }
            return icon;
        }
    }

    public static ImageSource IconFor(string path)
    {
        try
        {
            using (var item = System.Drawing.Icon.ExtractAssociatedIcon(AppProxy.CheckPath(path)))
                if (item != null) return Imaging.CreateBitmapSourceFromHIcon(item.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
        }
        catch (ArgumentException) { }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (Win32Exception) { }
        return null;
    }

    public static string LabelFor(string path)
    {
        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        return String.IsNullOrEmpty(name) ? "Uygulama" : Char.ToUpperInvariant(name[0]) + name.Substring(1);
    }
}

static class AppDiscovery
{
    static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    const string Prefix = @"Local\JosqueDPI.Lookup.";
    const int Capacity = 65536;

    static void ForEachProgram(Action<Process, string> action, string name = null)
    {
        int session;
        using (var self = Process.GetCurrentProcess()) session = self.SessionId;
        foreach (var process in name == null ? Process.GetProcesses() : Process.GetProcessesByName(name))
        using (process)
        {
            try
            {
                if (process.SessionId == session)
                {
                    using (var module = process.MainModule)
                        if (module != null) action(process, module.FileName);
                }
            }
            catch (Win32Exception) { }
            catch (InvalidOperationException) { }
            catch (NotSupportedException) { }
        }
    }

    public static AppChoice[] Choices(IEnumerable<string> saved, string self)
    {
        var choices = new Dictionary<string, AppChoice>(Paths);
        Action<string, int> add = (path, rank) => {
            AppChoice other;
            if (Paths.Equals(path, self) || (choices.TryGetValue(path, out other) && other.Rank <= rank)) return;
            try { path = AppProxy.CheckPath(path); }
            catch (IOException) { return; }
            catch (ArgumentException) { return; }
            catch (UnauthorizedAccessException) { return; }
            choices[path] = new AppChoice { Path = path, Label = AppChoice.LabelFor(path), Rank = rank };
        };
        foreach (var path in saved) add(path, 0);
        ForEachProgram((process, path) => add(path, process.MainWindowHandle != IntPtr.Zero ? 1 : 2));
        return choices.Values.OrderBy(c => c.Rank).ThenBy(c => c.Label).ToArray();
    }

    static void Query(string query, CancellationToken token, Action<ManagementBaseObject> visit)
    {
        token.ThrowIfCancellationRequested();
        using (var search = new ManagementObjectSearcher(@"root\StandardCimv2", query))
        {
            search.Options.Timeout = TimeSpan.FromSeconds(8);
            using (var rows = search.Get())
                foreach (ManagementBaseObject row in rows)
                using (row) { token.ThrowIfCancellationRequested(); visit(row); }
        }
    }

    public static HashSet<int> RunningIds(string path)
    {
        var ids = new HashSet<int>();
        ForEachProgram((process, file) => { if (Paths.Equals(file, path)) ids.Add(process.Id); }, Path.GetFileNameWithoutExtension(path));
        return ids;
    }

    public static string[] Find(string path, bool elevated, CancellationToken token)
    {
        var ids = RunningIds(path);
        if (ids.Count == 0) return new string[0];
        token.ThrowIfCancellationRequested();
        if (elevated) return ReadWithPermission(ids.First());

        var addresses = new HashSet<IPAddress>();
        Query("SELECT RemoteAddress, OwningProcess FROM MSFT_NetTCPConnection WHERE State=5 AND RemotePort=443", token, row => {
            IPAddress ip;
            if (ids.Contains(Convert.ToInt32(row["OwningProcess"])) && IPAddress.TryParse((string)row["RemoteAddress"], out ip)
                && !IPAddress.IsLoopback(ip)) addresses.Add(ip);
        });
        if (addresses.Count == 0) return new string[0];

        var resolved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var aliases = new List<Tuple<string, string, string>>();
        bool any = false;
        try
        {
            Query("SELECT Name,Entry,Type,Data FROM MSFT_DNSClientCache", token, row => {
                any = true;
                string target = (string)row["Data"], name = (string)row["Name"], entry = (string)row["Entry"];
                IPAddress ip;
                if (Convert.ToInt32(row["Type"]) == 5) aliases.Add(Tuple.Create(target, name, entry));
                else if (IPAddress.TryParse(target, out ip) && addresses.Contains(ip))
                {
                    resolved.Add(name);
                    resolved.Add(entry);
                }
            });
        }
        catch (ManagementException e)
        {
            if (e.ErrorCode == ManagementStatus.AccessDenied) throw new UnauthorizedAccessException();
            throw;
        }
        if (!any && !new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            throw new UnauthorizedAccessException();
        int count;
        do
        {
            count = resolved.Count;
            foreach (var alias in aliases)
                if (!String.IsNullOrEmpty(alias.Item1) && resolved.Contains(alias.Item1))
                {
                    resolved.Add(alias.Item2);
                    resolved.Add(alias.Item3);
                }
        } while (count != resolved.Count);
        var names = new HashSet<string>();
        foreach (string name in resolved)
            if (!String.IsNullOrEmpty(name))
                try { names.Add(JosqueRoutes.Normalize(name)); } catch (FormatException) { }
        return names.ToArray();
    }

    static string[] ReadWithPermission(int processId)
    {
        var key = Guid.NewGuid();
        using (var map = MemoryMappedFile.CreateNew(Prefix + key, Capacity))
        using (var worker = Process.Start(new ProcessStartInfo(typeof(AppDiscovery).Assembly.Location,
            "--lookup " + processId + " " + key) {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Environment.SystemDirectory
        }))
        {
            if (!worker.WaitForExit(20000) || worker.ExitCode != 0) throw new IOException("Adresler okunamadı.");
            using (var reader = new BinaryReader(map.CreateViewStream()))
                return reader.ReadString().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(JosqueRoutes.Normalize).ToArray();
        }
    }

    public static int WriteResults(string processId, string lookupKey)
    {
        int id;
        Guid key;
        if (!Int32.TryParse(processId, out id) || id <= 0 || !Guid.TryParse(lookupKey, out key) || key == Guid.Empty) return 2;
        try
        {
            using (var map = MemoryMappedFile.OpenExisting(Prefix + key, MemoryMappedFileRights.Write))
            using (var self = Process.GetCurrentProcess())
            using (var target = Process.GetProcessById(id))
            {
                if (target.SessionId != self.SessionId) return 2;
                string[] names;
                using (var module = target.MainModule) names = Find(module.FileName, false, CancellationToken.None);
                using (var writer = new BinaryWriter(map.CreateViewStream(0, Capacity, MemoryMappedFileAccess.Write)))
                    writer.Write(String.Join("\n", names));
                return 0;
            }
        }
        catch (Exception) { return 1; }
    }
}
