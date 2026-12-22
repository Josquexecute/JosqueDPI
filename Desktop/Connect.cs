using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

sealed partial class Dashboard
{
    static bool Verified(string state)
    {
        int index, latency;
        var parts = (state ?? "").Split('/');
        return (parts.Length == 2 || (parts.Length == 3 && parts[2] == "rx")) &&
            Int32.TryParse(parts[0], out index) && index > 0 && index <= FastStore.MaxProfiles &&
            Int32.TryParse(parts[1], out latency) && latency > 0;
    }

    static string DescribeFast(string state)
    {
        if (!Verified(state)) return state == "blocked" ?
            Locale.Pick("Bağlantı kesildi · Trafik durdu, yeniden deneniyor", "Offline · Traffic paused, retrying") :
            Locale.Pick("Sunucu doğrulanıyor · Trafik bekliyor", "Verifying server · Traffic paused");
        var fields = state.Split('/');
        return Locale.Pick("Sunucu ", "Server ") + fields[0] +
            (fields.Length == 3 ? Locale.Pick(" · Yanıt alındı", " · Traffic received") :
                Locale.Pick(" · Doğrulandı", " · Verified")) +
            Locale.Pick(" · İlk bağlantı ", " · Initial connection ") + fields[1] + " ms";
    }

    readonly DispatcherTimer statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };

    void ScheduleStatus()
    {
        statusTimer.IsEnabled = !closed && window.IsVisible && window.WindowState != WindowState.Minimized &&
            ui.Home.IsVisible && apps.Any(a => a.Country != 0 && !a.Paused);
    }

    void WatchStatus()
    {
        statusTimer.Tick += delegate { if (!busy) RefreshAutomatic(); };
        ui.Home.IsVisibleChanged += delegate { ScheduleStatus(); };
        window.StateChanged += delegate { ScheduleStatus(); };
        window.Closed += delegate { statusTimer.Stop(); };
    }

    static string StageProfiles(string[] paths)
    {
        if (paths.Length < 1 || paths.Length > FastStore.MaxProfiles)
            throw new InvalidDataException(Locale.Pick("Bir ile dört arasında profil seçin.", "Choose one to four profiles."));
        var items = new byte[paths.Length][];
        byte[] data = null;
        try
        {
            for (int i = 0; i < paths.Length; i++) items[i] = FastStore.ReadFile(paths[i], FastProfile.MaxBytes);
            data = FastStore.Pack(items);
            return FastStore.Stage(data);
        }
        finally
        {
            foreach (var item in items) if (item != null) Array.Clear(item, 0, item.Length);
            if (data != null) Array.Clear(data, 0, data.Length);
        }
    }

    bool TorConsent(SavedApp item, int country, bool guard, bool driver)
    {
        string text = Locale.Pick(item.Label + " için ücretsiz Tor kullanılsın mı?\nÇıkış · ",
            "Use free Tor for " + item.Label + "?\nExit · ") + TorName(country) + "\n\n";
        if (driver) text += Locale.Pick(
            "WinDivert 2.2.2-A sürücüsü ve iki hizmet yönetici izniyle kurulur. Diğer kayıtlı uygulamalar duraklatılır. ",
            "The WinDivert 2.2.2-A driver and two services require administrator approval. Other saved apps will be paused. ");
        text += Locale.Pick(
            "Tor paketi (24 MB) doğrulanarak kurulur. Operatörünüz Tor kullanımını görebilir. Yalnızca tanınan yeni HTTPS bağlantıları yönlendirilir. ",
            "Tor (24 MB) is verified before installation. Your ISP can see Tor use. Only recognized new HTTPS connections are routed. ");
        if (guard) text += Locale.Pick(
            "WinDivert genel TCP ve UDP trafiğini süzer. Bu uygulamanın tanınan diğer internet bağlantıları engellenir. Sesli sohbet ve oyun durabilir. ",
            "WinDivert filters public TCP and UDP traffic. Other identified internet connections for this app are blocked. Voice or games may stop. ");
        return confirm(text + Locale.Pick(
            "Sistem DNS’i, diğer işlemler ve tanınamayan trafik IP adresinizi gösterebilir. Hız ve ülke garantisi yoktur.",
            "System DNS, other processes and unidentified traffic may expose your IP. Speed and country are not guaranteed."));
    }

    async Task ConnectApp(SavedApp app)
    {
        if (busy) return;
        if (!ui.AutoApps.IsEnabled) { Problem(ui.AutoHint.Text); return; }
        try
        {
            AppProxy.CheckPath(app.Path);
            var saved = AppRules.Read(dataDir);
            if (saved != null && AppRules.Digest(saved) != AppRules.Digest(RulesFor(apps)))
                throw new IOException(Locale.Pick("Liste değişti. Yeniden deneyin.", "The list changed. Try again."));
            var next = RulesFor(apps);
            if (app.Country == 0)
            {
                if (!TorConsent(app, AppRules.TorAuto, true, saved == null)) return;
                if (saved == null)
                    foreach (var other in apps) if (other != app) next.SetFlags(other.Path, AppRules.Paused);
                next.SetCountry(app.Path, AppRules.TorAuto);
                next.SetFlags(app.Path, AppRules.Shield);
            }
            else
            {
                if (app.Automatic && !confirm(Locale.Pick(
                    "Duraklatırsanız " + app.Label + " gerçek IP adresinizi kullanabilir. Devam edilsin mi?",
                    "Pausing may reveal your usual IP to " + app.Label + ". Continue?"))) return;
                next.SetFlags(app.Path, app.Automatic ? app.Flags | AppRules.Paused : app.Flags & ~AppRules.Paused);
            }
            if (await ApplyAutomatic(saved, next, next.NeedsConsent(saved)))
                Feedback(app.Label + Locale.Pick(" · Tamamen kapatıp kendi simgesinden açın.", " · Fully quit and reopen from its usual icon."));
        }
        catch (Exception e) { Problem(e.Message); }
        finally { RefreshAutomatic(); }
    }

    static bool Browser(string path)
    {
        switch (Path.GetFileName(path).ToLowerInvariant())
        {
            case "brave.exe": case "chrome.exe": case "msedge.exe": case "firefox.exe":
            case "opera.exe": case "vivaldi.exe": return true;
            default: return false;
        }
    }

    void CheckAppIP()
    {
        var app = CurrentApp;
        if (app == null || !Browser(app.Path) || !app.Automatic || busy) return;
        try
        {
            if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                throw new InvalidOperationException(Locale.Pick("Paneli normal kullanıcı olarak açın veya tarayıcıdan ifconfig.co adresine gidin.",
                    "Run the panel as a standard user or open ifconfig.co in the browser."));
            if (!confirm(Locale.Pick("ifconfig.co bu tarayıcının IP adresini ve ülkesini gösterir. Sayfa açılsın mı?",
                "ifconfig.co will see and display this browser's IP and country. Open the page?"))) return;
            string path = AppProxy.CheckPath(app.Path);
            using (Process.Start(new ProcessStartInfo(path, "https://ifconfig.co/") {
                UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path) })) { }
        }
        catch (Exception e) { Problem(e.Message); }
    }
}
