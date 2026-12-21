using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Cryptography;
using System.Text;

internal static class NetworkMethods
{
    internal static string Key(IEnumerable<Guid> ids)
    {
        string value = String.Join(",", ids.Where(id => id != Guid.Empty).Distinct().OrderBy(id => id));
        if (value.Length == 0) return null;
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(value))).Replace("-", "");
    }

    internal static string Current()
    {
        try
        {
            var profiles = new List<Guid>();
            using (var query = new ManagementObjectSearcher(@"root\StandardCimv2",
                "SELECT InstanceID FROM MSFT_NetConnectionProfile WHERE IPv4Connectivity=4 OR IPv6Connectivity=4"))
            {
                query.Options.Timeout = TimeSpan.FromSeconds(3);
                using (var results = query.Get())
                    foreach (ManagementObject profile in results)
                    using (profile)
                    {
                        Guid id;
                        if (Guid.TryParse((string)profile["InstanceID"], out id)) profiles.Add(id);
                    }
            }
            return Key(profiles);
        }
        catch (Exception) { return null; } // Windows may hide connection profiles from Local Service.
    }

    internal static string[] History(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length > 4096 || (file.Attributes & FileAttributes.ReparsePoint) != 0) return new string[0];
        return File.ReadAllLines(path).Where(line => line.Length > 65 && line[64] == '|' &&
            line.Take(64).All(Uri.IsHexDigit) && JosqueProxy.Strategies.Contains(line.Substring(65))).Take(12).ToArray();
    }

    internal static int Recall(string path, string key)
    {
        if (key == null) return -1;
        string row = History(path).FirstOrDefault(l => l.StartsWith(key + "|", StringComparison.Ordinal));
        return row == null ? -1 : Array.IndexOf(JosqueProxy.Strategies, row.Substring(65));
    }

    internal static void Remember(string path, string key, string method)
    {
        if (key == null || !JosqueProxy.Strategies.Contains(method)) return;
        var lines = History(path);
        string entry = key + "|" + method;
        if (lines.FirstOrDefault() == entry) return;
        string temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllLines(temp, new[] { entry }.Concat(lines.Where(l => !l.StartsWith(key + "|", StringComparison.Ordinal))).Take(12));
            if (File.Exists(path)) AtomicFile.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
