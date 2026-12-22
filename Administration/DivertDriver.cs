using System;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Microsoft.Win32;

internal static class DivertDriver
{
    const string Url = "https://github.com/basil00/WinDivert/releases/download/v2.2.2/WinDivert-2.2.2-A.zip";
    const string Archive = "63CB41763BB4B20F600B6DE04E991A9C2BE73279E317D4D82F237B150C5F3F15";
    internal static readonly string Folder = Path.Combine(WindowsHost.Data, "WinDivert-2.2.2-A");
    static readonly string[] Files = { "WinDivert64.sys", "WinDivert.dll", "LICENSE" };
    static readonly string[] Digests = {
        "8DA085332782708D8767BCACE5327A6EC7283C17CFB85E40B03CD2323A90DDC2",
        "C1E060EE19444A259B2162F8AF0F3FE8C4428A1C6F694DCE20DE194AC8D7D9A2",
        "14A0CB5214D536E4FDAE6AA3F5696F981EEDA106CD026E9794BBA489EE79D628"
    };

    internal static bool Supported
    {
        get
        {
            return Environment.Is64BitProcess && String.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"),
                "AMD64", StringComparison.OrdinalIgnoreCase);
        }
    }

    static string FileAt(int index) { return Path.Combine(Folder, Files[index]); }

    internal static byte[] Download(string url, int limit)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var request = WebRequest.CreateHttp(url);
        request.UserAgent = "JosqueDPI/" + JosqueProxy.Version;
        request.Timeout = request.ReadWriteTimeout = limit > 1000000 ? 60000 : 20000;
        using (var response = (HttpWebResponse)request.GetResponse())
        using (var stream = response.GetResponseStream())
        using (var result = new MemoryStream())
        {
            if (response.ResponseUri.Scheme != Uri.UriSchemeHttps || response.StatusCode != HttpStatusCode.OK)
                throw new InvalidDataException();
            byte[] block = new byte[16384];
            int n;
            while ((n = stream.Read(block, 0, block.Length)) != 0)
            {
                if (result.Length + n > limit) throw new InvalidDataException();
                result.Write(block, 0, n);
            }
            return result.ToArray();
        }
    }

    internal static byte[][] VerifyArchive(byte[] archive)
    {
        if (archive.Length != 405137 || InstallFiles.Hash(archive) != Archive) throw new InvalidDataException("WinDivert indirmesi doğrulanamadı.");
        var payload = new byte[Files.Length][];
        using (var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read))
        {
            for (int i = 0; i < Files.Length; i++)
            {
                var entry = zip.GetEntry("WinDivert-2.2.2-A/" + (i < 2 ? "x64/" : "") + Files[i]);
                if (entry == null || entry.Length > 1048576) throw new InvalidDataException();
                using (var input = entry.Open())
                using (var output = new MemoryStream())
                {
                    input.CopyTo(output);
                    payload[i] = output.ToArray();
                    if (InstallFiles.Hash(payload[i]) != Digests[i]) throw new InvalidDataException();
                }
            }
        }
        return payload;
    }

    static bool Valid(int index)
    {
        var path = FileAt(index);
        if (!InstallFiles.Present(path)) return false;
        if (new FileInfo(path).Length > 1048576 || InstallFiles.Hash(File.ReadAllBytes(path)) != Digests[index])
            throw new IOException("WinDivert dosyası doğrulanamadı. Üzerine yazılmadı.");
        return true;
    }

    internal static void Prepare()
    {
        if (!Supported) throw new PlatformNotSupportedException("Otomatik uygulama yönlendirmesi Windows x64 gerektirir.");
        InstallFiles.RequireProtected(WindowsHost.Data);
        InstallFiles.Prepare(Folder, "");
        byte[][] payload = null;
        for (int i = 0; i < Files.Length; i++)
        {
            if (Valid(i)) continue;
            if (payload == null) payload = VerifyArchive(Download(Url, 405137));
            using (var file = new FileStream(FileAt(i), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(payload[i], 0, payload[i].Length);
            if (!Valid(i)) throw new IOException();
        }
    }

    internal static void StopIfIdle()
    {
        using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\WinDivert"))
            if (key == null || !IsOurs(key) || PacketRouter.InUse()) return;
        try
        {
            using (var driver = new ServiceController("WinDivert"))
            {
                if (driver.Status != ServiceControllerStatus.Running) return;
                driver.Stop();
                driver.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(6));
            }
        }
        catch (InvalidOperationException e)
        {
            // WinDivert marks its service for deletion. A successful stop may remove it before the status query.
            var cause = e.InnerException as Win32Exception;
            if (cause == null || cause.NativeErrorCode != 1060) throw;
        }
    }

    internal static void RemoveFiles()
    {
        if (!Directory.Exists(Folder)) return;
        InstallFiles.RequireProtected(Folder);
        using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\WinDivert"))
            if (key != null && IsOurs(key)) return;
        for (int i = 0; i < Files.Length; i++)
            if (Valid(i)) File.Delete(FileAt(i));
        if (Directory.GetFileSystemEntries(Folder).Length == 0) Directory.Delete(Folder);
    }

    static bool IsOurs(RegistryKey key)
    {
        return String.Equals(key.GetValue("ImagePath") as string, @"\??\" + FileAt(0), StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern int GetModuleFileName(IntPtr module, System.Text.StringBuilder file, int count);

    internal static void Load()
    {
        InstallFiles.RequireProtected(WindowsHost.Data);
        InstallFiles.RequireProtected(Folder);
        if (!Supported || !Valid(0) || !Valid(1)) throw new IOException("WinDivert dosyaları eksik.");
        using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\WinDivert"))
            if (key != null && !IsOurs(key))
                throw new IOException("Başka bir WinDivert sürücüsü kullanımda. Mevcut sürücü değiştirilmedi.");
        IntPtr handle = LoadLibraryEx(FileAt(1), IntPtr.Zero, 0x900);
        if (handle == IntPtr.Zero) throw new Win32Exception();
        var path = new System.Text.StringBuilder(1024);
        if (GetModuleFileName(handle, path, path.Capacity) == 0 || !String.Equals(path.ToString(), FileAt(1), StringComparison.OrdinalIgnoreCase))
            throw new IOException("WinDivert klasörü doğrulanamadı.");
    }
}
