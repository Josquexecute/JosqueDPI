using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

internal sealed class UpdatePackage
{
    const string Url = "https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/";
    const int MaxSize = 16 * 1024 * 1024;
    internal readonly Version Version;
    readonly int length;
    readonly string hash;
    string installer;

    internal UpdatePackage(byte[] signed)
    {
        if (signed.Length == 0 || signed.Length > 32768) throw new InvalidDataException();
        var message = new SignedCms();
        message.Decode(signed);
        if (message.SignerInfos.Count != 1 || message.SignerInfos[0].Certificate == null ||
            !message.SignerInfos[0].Certificate.RawData.SequenceEqual(Locale.Resource("publisher.cer")) ||
            message.SignerInfos[0].DigestAlgorithm.Value != "2.16.840.1.101.3.4.2.1")
            throw new CryptographicException();
        // The embedded project certificate is the trust anchor, independent of the machine trust store.
        message.CheckSignature(true);
        var cert = message.SignerInfos[0].Certificate;
        if (DateTime.Now < cert.NotBefore || DateTime.Now >= cert.NotAfter) throw new CryptographicException();
        var fields = Encoding.ASCII.GetString(message.ContentInfo.Content).Split('|');
        if (fields.Length != 4 || fields[0] != "JosqueDPI" || !Version.TryParse(fields[1], out Version) ||
            Version.Revision != -1 || Version.Build < 0 || Version.ToString() != fields[1] ||
            !Int32.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out length) ||
            length <= 0 || length > MaxSize || fields[3].Length != 64 || !fields[3].All(Uri.IsHexDigit))
            throw new InvalidDataException();
        hash = fields[3];
    }

    internal bool NewerThan(string current) { return Version > new Version(current); }

    internal void Verify(byte[] file)
    {
        if (file.Length != length || InstallFiles.Hash(file) != hash) throw new CryptographicException();
    }

    static byte[] Read(string name, int limit, CancellationToken token)
    {
        var request = WebRequest.CreateHttp(Url + name);
        request.AllowAutoRedirect = false;
        request.Timeout = request.ReadWriteTimeout = 12000;
        request.UserAgent = "JosqueDPI/" + JosqueProxy.Version;
        request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        using (token.Register(request.Abort))
        using (var response = (HttpWebResponse)request.GetResponse())
        {
            if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > limit) throw new InvalidDataException();
            using (var input = response.GetResponseStream())
            using (var output = new MemoryStream())
            {
                var buffer = new byte[16384];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (output.Length + read > limit) throw new InvalidDataException();
                    output.Write(buffer, 0, read);
                }
                return output.ToArray();
            }
        }
    }

    internal static UpdatePackage Download(CancellationToken token)
    {
        var package = new UpdatePackage(Read("current.p7m", 32768, token));
        if (!package.NewerThan(JosqueProxy.Version)) return null;
        package.CacheInstaller(Path.Combine(Locale.Local, "Updates"),
            () => Read("JosqueDPI-Setup.exe", package.length, token));
        return package;
    }

    [ComImport, Guid("0968e258-16c7-4dba-aa86-462dd61e31a3")]
    class PersistentZoneIdentifier { }

    [ComImport, Guid("cd45f185-1b21-48e2-967b-ead743a8914e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IZoneIdentifier
    {
        void GetId(out uint zone);
        void SetId(uint zone);
    }

    void SaveInstaller(string file, byte[] bytes)
    {
        Verify(bytes);
        using (var saved = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            // .NET Framework rejects NTFS stream paths. Mark the empty file before writing any executable bytes.
            var zone = (IZoneIdentifier)new PersistentZoneIdentifier();
            zone.SetId((uint)System.Security.SecurityZone.Internet);
            ((IPersistFile)zone).Save(file, true);
            saved.Write(bytes, 0, bytes.Length);
        }
    }

    void CacheInstaller(string directory, Func<byte[]> fetch)
    {
        Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new IOException();
        string file = Path.Combine(directory, "JosqueDPI-" + Version + "-" + hash + ".exe");
        if (File.Exists(file))
        {
            try { CheckInstaller(file); installer = file; return; }
            catch (CryptographicException) { }
            catch (InvalidDataException) { }
        }
        byte[] bytes = fetch();
        string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            SaveInstaller(temp, bytes);
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        CheckInstaller(file);
        installer = file;
    }

    void CheckInstaller(string file)
    {
        var info = new FileInfo(file);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length != length) throw new InvalidDataException();
        Verify(File.ReadAllBytes(file));
        if (FileVersionInfo.GetVersionInfo(file).FileVersion != Version + ".0") throw new InvalidDataException();
    }

    internal void Start()
    {
        if (!NewerThan(JosqueProxy.Version) || installer == null) throw new InvalidOperationException();
        using (var locked = File.Open(installer, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            CheckInstaller(installer);
            using (var process = Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory }))
                if (process == null) throw new IOException();
        }
    }
}

sealed partial class Dashboard
{
    UpdatePackage update;
    CancellationTokenSource updating;
    DispatcherTimer updateTimer;
    int updateFailures;
    string Preference { get { return Path.Combine(Path.GetDirectoryName(appFile), "automatic-updates.txt"); } }

    void InitializeUpdates()
    {
        ui.UpdateNote.Text = Locale.Pick("Kurulu sürüm ", "Installed version ") + JosqueProxy.Version;
        try
        {
            ui.AutoUpdate.IsChecked = File.Exists(Preference) && File.ReadAllText(Preference) == "on";
            string file = Path.Combine(dataDir, "previous.txt");
            Version previous;
            if (File.Exists(file) && Version.TryParse(File.ReadAllText(file).Split('|')[0], out previous))
            {
                ui.UndoUpgrade.Content = Locale.Pick("Önceki sürüme dön", "Restore previous version") + " (" + previous + ")";
                ui.UndoUpgrade.Visibility = Visibility.Visible;
            }
        }
        catch (IOException) { ui.UpdateNote.Text = Locale.T("Güncelleme ayarları okunamadı."); }
        catch (UnauthorizedAccessException) { ui.UpdateNote.Text = Locale.T("Güncelleme ayarları okunamadı."); }
        ui.AutoUpdate.Click += delegate {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Preference));
                File.WriteAllText(Preference, ui.AutoUpdate.IsChecked == true ? "on" : "off");
                StopUpdates();
                BeginAutomaticUpdates();
            }
            catch (Exception e) { ui.AutoUpdate.IsChecked = ui.AutoUpdate.IsChecked != true; Problem(e.Message); }
        };
        ui.UpdateCheck.Click += delegate { CheckForUpdates(); };
        ui.UpdateReady.Click += delegate { ui.SettingsTab.IsChecked = true; };
        ui.UpdateInstall.Click += delegate {
            if (update == null || busy || !CanExit()) return;
            try { update.Start(); exiting = true; window.Close(); }
            catch (Exception) { Problem("Güncelleme açılamadı. Kurulu sürüm korundu. GitHub sayfasından kurucuyu yeniden indirebilirsiniz."); }
        };
        ui.UndoUpgrade.Click += delegate { StartMaintenance("--rollback"); };
    }

    void StopUpdates()
    {
        if (updateTimer != null) { updateTimer.Stop(); updateTimer = null; }
        updateFailures = 0;
        if (updating != null)
        {
            var pending = updating;
            updating = null;
            pending.Cancel();
            ui.UpdateNote.Text = Locale.Pick("Kontrol iptal edildi.", "Check cancelled.");
        }
        ui.UpdateCheck.IsEnabled = true;
    }

    void BeginAutomaticUpdates()
    {
        if (closed || updateTimer != null || ui.AutoUpdate.IsChecked != true || !Setup.Installed) return;
        updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        updateTimer.Tick += delegate { CheckForUpdates(); };
        updateTimer.Start();
        CheckForUpdates();
    }

    void ScheduleUpdate(bool failed)
    {
        if (updateTimer == null) return;
        updateFailures = failed ? Math.Min(updateFailures + 1, 3) : 0;
        int minutes = updateFailures == 0 ? 60 : updateFailures == 1 ? 2 : updateFailures == 2 ? 10 : 30;
        updateTimer.Interval = TimeSpan.FromMinutes(minutes);
        updateTimer.Start();
        if (failed) ui.UpdateNote.Text += Locale.Pick(" Sonraki deneme ", " Next try ") +
            DateTime.Now.AddMinutes(minutes).ToShortTimeString();
    }

    async void CheckForUpdates()
    {
        if (closed || updating != null) return;
        if (updateTimer != null) updateTimer.Stop();
        bool failed = true;
        using (var pending = new CancellationTokenSource(TimeSpan.FromSeconds(45)))
        {
            updating = pending;
            ui.UpdateCheck.IsEnabled = false;
            ui.UpdateNote.Text = Locale.T("Güncelleme kontrol ediliyor…");
            try
            {
                var result = await Task.Run(() => UpdatePackage.Download(pending.Token));
                if (closed || updating != pending) return;
                failed = false;
                bool notify = result != null && (update == null || result.Version != update.Version);
                update = result;
                ui.UpdateNote.Text = result == null ? Locale.T("En güncel sürümü kullanıyorsunuz.") :
                    Locale.Pick("Yeni sürüm indirildi ve doğrulandı. ", "Update downloaded and verified. ") + result.Version;
                ui.UpdateInstall.Visibility = ui.UpdateReady.Visibility = result == null ? Visibility.Collapsed : Visibility.Visible;
                if (result != null)
                {
                    ui.UpdateReady.Content = Locale.Pick("Güncelleme hazır · ", "Update ready · ") + result.Version;
                    if (notify && tray != null && !window.IsVisible)
                        tray.ShowBalloonTip(8000, "JosqueDPI " + result.Version,
                            Locale.Pick("Güncelleme hazır. Kurmak için tıklayın.", "Update ready. Click to review."),
                            System.Windows.Forms.ToolTipIcon.Info);
                }
                else ui.UpdateNote.Text += " · " + DateTime.Now.ToShortTimeString();
            }
            catch (Exception e)
            {
                if (!closed && updating == pending)
                    ui.UpdateNote.Text = Locale.T(e is WebException || e is OperationCanceledException ?
                        "Güncelleme sunucusuna ulaşılamadı. Daha sonra tekrar deneyin." :
                        "Güncelleme doğrulanamadı. Kurulu sürüm korundu.");
            }
            finally
            {
                if (updating == pending)
                {
                    updating = null;
                    ui.UpdateCheck.IsEnabled = true;
                    ScheduleUpdate(failed);
                }
            }
        }
    }
}
