using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

// Windows x64 Tor Expert Bundle. The archive and extracted files are pinned separately.
internal static class TorBundle
{
    internal const string Version = "16.0.4";
    internal static readonly string Folder = Path.Combine(WindowsHost.Data, "Tor-" + Version);
    const string Digest = "A604C095282582FB7A466A47C945715F0EA148CBE8BBFE71A070970C702DBBD9";
    const int Size = 23887396;
    static readonly string[] Names = { "tor.exe", "geoip", "geoip6" };
    static readonly string[] Digests = {
        "67A4E82AF0FF88E04D0CDA06D185CE9F140001F182D485295F6E0442925ABF43",
        "7A86EDC26EE017A58775A5370B0D27274203288C860134AAE23B7FC6CA35801B",
        "F0EBEADE3FF4859D5508654417BE7DFD6E93C6570F9AA491399A95C46199E263"
    };

    internal static void Verify(string root)
    {
        InstallFiles.RequireProtected(root);
        string config = Path.Combine(root, "empty.conf");
        if (!InstallFiles.Present(config) || new FileInfo(config).Length != 0) throw new InvalidDataException();
        for (int i = 0; i < Names.Length; i++)
        {
            string path = Path.Combine(root, Names[i]);
            if (!InstallFiles.Present(path) || new FileInfo(path).Length > 20000000 ||
                InstallFiles.Hash(File.ReadAllBytes(path)) != Digests[i]) throw new InvalidDataException("Tor dosyası doğrulanamadı.");
        }
    }

    internal static void Unpack(string root, byte[] package)
    {
        InstallFiles.RequireProtected(root);
        if (package.Length != Size || InstallFiles.Hash(package) != Digest) throw new InvalidDataException("Tor paketi doğrulanamadı.");
        var archive = Path.Combine(root, "package.tar.gz");
        using (var file = new FileStream(archive, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            file.Write(package, 0, package.Length);
        using (var tar = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"),
            "-xf package.tar.gz --strip-components 1 tor/tor.exe data/geoip data/geoip6") {
            UseShellExecute = false, WorkingDirectory = root, CreateNoWindow = true }))
        {
            if (!tar.WaitForExit(45000)) { tar.Kill(); throw new TimeoutException(); }
            if (tar.ExitCode != 0) throw new IOException("Tor paketi açılamadı.");
        }
        File.Delete(archive);
        using (File.Open(Path.Combine(root, "empty.conf"), FileMode.CreateNew)) { }
        Verify(root);
    }

    internal static void Prepare()
    {
        InstallFiles.RequireProtected(WindowsHost.Data);
        if (Directory.Exists(Folder)) { Verify(Folder); return; }
        string staging = Folder + "-" + Guid.NewGuid().ToString("N");
        InstallFiles.Prepare(staging, InstallFiles.ReadAccess);
        try
        {
            var url = "https://dist.torproject.org/torbrowser/" + Version + "/tor-expert-bundle-windows-x86_64-" + Version + ".tar.gz";
            Unpack(staging, DivertDriver.Download(url, Size));
            Directory.Move(staging, Folder);
        }
        finally
        {
            if (Directory.Exists(staging)) Clean(staging);
        }
    }

    static void Clean(string root)
    {
        InstallFiles.RequireProtected(root);
        foreach (var name in Names.Concat(new[] { "package.tar.gz", "empty.conf" }))
        {
            string path = Path.Combine(root, name);
            if (InstallFiles.Present(path)) File.Delete(path);
        }
        if (Directory.GetFileSystemEntries(root).Length == 0) Directory.Delete(root);
    }

    internal static void RemoveFiles()
    {
        if (!Directory.Exists(Folder)) return;
        Verify(Folder);
        Clean(Folder);
    }
}
