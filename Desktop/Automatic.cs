using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

sealed partial class Dashboard
{
    static AppRules RulesFor(SavedApp[] selection)
    {
        if (selection.Length > 256) throw new InvalidOperationException(Locale.Pick(
            "Otomatik yönlendirmeye en fazla 256 uygulama eklenebilir.", "Automatic routing supports up to 256 apps."));
        var rules = AppRules.ForUser(selection.Select(a => a.Path).ToArray());
        foreach (var app in selection) if (app.Country != 0) rules.SetCountry(app.Path, app.Country);
        return rules;
    }

    static string[] CountryNames { get { return Locale.English ?
        new[] { "Off · My IP", "Netherlands", "Germany", "France", "United Kingdom", "United States", "Switzerland" } :
        new[] { "Kapalı · Kendi IP adresim", "Hollanda", "Almanya", "Fransa", "Birleşik Krallık", "ABD", "İsviçre" }; } }

    void ShowCountry()
    {
        var item = CurrentApp;
        ui.CountryBox.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
        bool enabled = item != null && ui.AutoApps.IsChecked == true && ui.AutoApps.IsEnabled;
        ui.CountryTitle.Text = item == null ? "" : item.Label + " · " + Locale.T("IP ve ülke seçimi") + " (Beta)";
        ui.EnableForCountry.Visibility = !enabled && ui.AutoApps.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        ui.Launch.Visibility = item != null && (item.Automatic || item.Country != 0) ? Visibility.Collapsed : Visibility.Visible;
        ui.CountryList.SelectedIndex = item == null ? 0 : item.Country;
        ui.CountryControls.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        ui.CountryHelp.Text = enabled ? item.Country != 0 ?
            Locale.Pick("Uygulamayı kapatıp kendi simgesinden açın. İlk bağlantı yavaş olabilir.",
                "Quit the app and reopen it normally. The first connection may be slow.") :
            Locale.Pick("Ücretsiz Tor ağı yalnızca yeni HTTPS bağlantılarında kullanılır.", "The free Tor network is used for new HTTPS connections only.") :
            ui.AutoApps.IsEnabled ? Locale.Pick("Ülke seçmek için önce otomatik yönlendirmeyi açın.", "Turn on automatic routing to select a country.") :
            ui.AutoHint.Text;
        ui.ApplyCountry.IsEnabled = false;
    }

    async Task SaveCountry()
    {
        var item = CurrentApp;
        int country = ui.CountryList.SelectedIndex;
        if (busy || item == null || country < 0 || country == item.Country) return;
        try
        {
            var saved = AppRules.Read(dataDir);
            if (saved == null || saved.Account != AppRules.User || saved.Country(item.Path) != item.Country)
                throw new IOException(Locale.Pick("Liste değişti. Yeniden deneyin.", "The list changed. Try again."));
            if (country != 0 && !confirm(Locale.Pick(
                item.Label + " için " + CountryNames[country] + " seçilsin mi?\n\nÜcretsiz Tor paketi (24 MB) torproject.org üzerinden indirilip doğrulanır. Operatörünüz Tor kullanımını görebilir. Yalnızca bu uygulamanın uygun yeni HTTPS bağlantıları yönlendirilir. Diğer trafik gerçek IP adresinizi gösterebilir. Bazı siteler açılmayabilir. Hız ve ülke garanti edilmez.\n\nDevam edilsin mi?",
                "Use " + CountryNames[country] + " for " + item.Label + "?\n\nThe free Tor package (24 MB) is downloaded from torproject.org and verified. Your ISP can see Tor use. Only eligible new HTTPS connections from this app are routed. Other traffic may expose your IP. Some sites may not work. Speed and country are not guaranteed.\n\nContinue?"))) return;
            var next = AppRules.Parse(saved.ToBytes());
            next.SetCountry(item.Path, country);
            if (await ApplyAutomatic(saved, next, country != 0))
                Feedback(Locale.Pick("Kaydedildi. Uygulamayı tamamen kapatıp yeniden açın.", "Saved. Fully close and reopen the app."));
        }
        catch (Exception e) { Problem(e.Message); }
        finally { RefreshAutomatic(); ShowCountry(); }
    }

    void RefreshAutomatic()
    {
        try
        {
            var saved = AppRules.Read(dataDir);
            bool owner = saved == null || saved.Account == AppRules.User;
            bool enabled = owner && saved != null;
            bool active = enabled && AppServices.Ready(saved);
            bool refresh = false;
            foreach (var app in apps)
            {
                int country = enabled ? Math.Max(0, saved.Country(app.Path)) : 0;
                if (app.Country != country) { app.Country = country; refresh = true; }
            }
            bool repair = enabled && (AppRules.Digest(saved) != AppRules.Digest(RulesFor(apps)) || (!active && apps.Length > 0));
            ui.AutoSection.Visibility = apps.Length != 0 || enabled ? Visibility.Visible : Visibility.Collapsed;
            ui.AutoApps.IsChecked = enabled;
            ui.AutoApps.IsEnabled = owner && (enabled || (ui.AddApp.IsEnabled && DivertDriver.Supported));
            ui.RetryAuto.Visibility = repair && ui.AddApp.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
            ui.AutoHint.Text = !owner ? Locale.T("Otomatik yönlendirme başka bir kullanıcıya ait.") :
                !DivertDriver.Supported ? Locale.T("Otomatik uygulama yönlendirmesi Windows x64 gerektirir.") :
                repair ? Locale.Pick("Liste veya hizmet hazır değil. Yeniden deneyin.", "The list or service isn't ready. Try again.") :
                enabled ? (apps.Length == 0 ? Locale.Pick("Yeni bir uygulama eklediğinizde çalışır.", "Starts when you add an app.") :
                Locale.Pick("WinDivert açık · Kendi simgelerini kullanın. Yalnızca HTTPS.", "WinDivert on · Use the usual app icons. HTTPS only.")) :
                Locale.Pick("Uygulamaları kendi simgesinden açmak için WinDivert gerekir.", "Enable WinDivert to open apps normally.");
            foreach (var app in apps)
            {
                bool routed = active && saved.Includes(app.Path);
                if (app.Automatic != routed) { app.Automatic = routed; refresh = true; }
            }
            if (refresh) ui.HomeApps.Items.Refresh();
        }
        catch (Exception e)
        {
            ui.AutoSection.Visibility = Visibility.Visible;
            ui.AutoApps.IsEnabled = false;
            ui.AutoApps.IsChecked = false;
            ui.RetryAuto.Visibility = Visibility.Collapsed;
            ui.AutoHint.Text = Locale.T(e.Message);
            foreach (var app in apps) { app.Automatic = false; app.Country = 0; }
            ui.HomeApps.Items.Refresh();
        }
        ShowCountry();
    }

    async Task<bool> ApplyAutomatic(AppRules old, AppRules next, bool accepted = false)
    {
        Feedback(Locale.Pick("Uygulama yönlendirmesi güncelleniyor…", "Updating app routing…"));
        string payload = next == null ? "off" : Convert.ToBase64String(next.ToBytes());
        if (accepted) Feedback(Locale.Pick("Tor hazırlanıyor. İlk indirme yaklaşık 24 MB.", "Preparing Tor. The first download is about 24 MB."));
        bool ok = await manage("-Action AutoApps -Expected " + AppRules.Digest(old) + " -Applications " + payload +
            " -AcceptDriver" + (accepted ? " -AcceptTor" : ""));
        if (!ok) Feedback(Locale.Pick("Değişiklik uygulanmadı.", "The change wasn't applied."));
        return ok;
    }

    async Task ToggleAutomatic(bool enable)
    {
        try
        {
            var current = AppRules.Read(dataDir);
            if (enable && current == null)
            {
                if (!confirm(Locale.Pick(
                    "Uygulamaları her açılışta yönlendir?\n\nWinDivert 2.2.2-A GitHub’dan indirilip doğrulanır. Windows x64 sürücüsü ve iki yardımcı hizmet yönetici izniyle kurulur. Paket hizmeti SYSTEM, HTTPS hizmeti Yerel Hizmet hesabında çalışır.\n\nBu hesaptaki listede bulunan ve daha sonra ekleyeceğiniz EXE’lerin yeni HTTPS bağlantıları yönlendirilir. Sürücü sistem genelinde 443 trafiğini süzer. Seçili uygulamalarda QUIC yerine TCP denenir. IP ülkeniz değişmez. VPN veya güvenlik yazılımıyla çakışma ve bağlantı kesintisi olabilir.\n\nAynı anahtarı kapatarak kaldırabilirsiniz. Devam edilsin mi?",
                    "Route apps every time they open?\n\nJosqueDPI downloads and verifies WinDivert 2.2.2-A from GitHub. The Windows x64 driver and two helper services require administrator rights. The packet service runs as SYSTEM and the HTTPS service as Local Service.\n\nThe driver filters system-wide port 443 traffic. It routes new HTTPS connections for listed executables, including future additions, under this account. Selected apps are prompted to fall back from QUIC to TCP. This does not change your IP country. Connections may drop and VPN or security software may conflict.\n\nTurn this switch off to remove the feature. Continue?"))) return;
            }
            if (!enable && current != null && current.Countries != null && !confirm(Locale.Pick(
                "Tüm uygulamalarda ülke seçimi de kapanacak. Devam edilsin mi?",
                "Country selection will also be turned off for all apps. Continue?"))) return;
            if (enable && !ui.AddApp.IsEnabled) return;
            if (await ApplyAutomatic(current, enable ? RulesFor(apps) : null))
                Feedback(enable ? Locale.Pick("Otomatik yönlendirme açıldı.", "Automatic routing enabled.") :
                    Locale.Pick("Otomatik yönlendirme kapatıldı. Açık bağlantıları yeniden başlatın.", "Automatic routing disabled. Reopen active connections."));
        }
        catch (Exception e) { Problem(e.Message); }
        finally { RefreshAutomatic(); }
    }

    async Task<bool> SaveSelection(SavedApp[] next, SavedApp selected)
    {
        var current = AppRules.Read(dataDir);
        if (current == null || current.Account != AppRules.User)
        {
            SaveApps(next, selected);
            RefreshAutomatic();
            return true;
        }
        if (AppRules.Digest(current) != AppRules.Digest(RulesFor(apps)))
        {
            RefreshAutomatic();
            throw new IOException(Locale.Pick("Önce Bağlantı ekranında Yeniden dene’ye basın.", "First select Retry on Connection."));
        }
        var desired = RulesFor(next);
        try
        {
            if (!await ApplyAutomatic(current, desired)) return false;
            Exception failure;
            try { SaveApps(next, selected); return true; }
            catch (Exception e)
            {
                failure = e;
            }
            if (!await ApplyAutomatic(desired, current, current.Countries != null))
                throw new IOException(Locale.Pick("Liste kaydedilemedi. Bağlantı ekranında Yeniden dene’ye basın.", "List could not be saved. Select Retry on Connection."), failure);
            throw new IOException(failure.Message, failure);
        }
        finally { RefreshAutomatic(); }
    }
}
