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
        foreach (var app in selection)
        {
            if (app.Country != 0) rules.SetCountry(app.Path, app.Country);
            if (app.Flags != 0) rules.SetFlags(app.Path, app.Flags);
        }
        return rules;
    }

    static string[] CountryNames { get { return Locale.English ?
        new[] { "Pick a country", "Netherlands", "Germany", "France", "United Kingdom", "United States", "Switzerland", "Automatic" } :
        new[] { "Ülke seçin", "Hollanda", "Almanya", "Fransa", "Birleşik Krallık", "ABD", "İsviçre", "Otomatik" }; } }

    static int TorIndex(int choice) { return choice == AppRules.TorAuto ? 7 : choice; }
    static string TorName(int choice) { return CountryNames[TorIndex(choice)]; }

    int Choice { get { return ui.ModeList.SelectedIndex == 1 ? AppRules.Fast :
        ui.ModeList.SelectedIndex == 2 ? (ui.CountryList.SelectedIndex == 7 ? AppRules.TorAuto :
            ui.CountryList.SelectedIndex > 0 ? ui.CountryList.SelectedIndex : -1) : 0; } }

    int ChoiceFlags { get { return ui.ModeList.SelectedIndex == 2 && ui.Guard.IsChecked == true ? AppRules.Shield : 0; } }

    void UpdateMode()
    {
        int choice = Choice;
        bool fast = choice == AppRules.Fast;
        bool saved = CurrentApp != null && choice == CurrentApp.Country && ChoiceFlags == CurrentApp.Flags;
        ui.CheckAppIP.Visibility = saved && CurrentApp.Automatic && Browser(CurrentApp.Path) ?
            Visibility.Visible : Visibility.Collapsed;
        ui.CountryList.Visibility = ui.ModeList.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        ui.Guard.Visibility = ui.CountryControls.Visibility == Visibility.Visible ? ui.CountryList.Visibility : Visibility.Collapsed;
        ui.ApplyCountry.IsEnabled = !saved && CurrentApp != null && choice >= 0;
        ui.ApplyCountry.Content = fast && !saved && CurrentApp != null && CurrentApp.Country != AppRules.Fast ?
            Locale.Pick("Profil seç", "Choose profiles") : Locale.Pick("Kaydet", "Save");
        bool hasProfile = CurrentApp != null && CurrentApp.Country == AppRules.Fast;
        ui.GetProfile.Visibility = fast && !hasProfile ? Visibility.Visible : Visibility.Collapsed;
        ui.CountryHelp.Text = fast ? (hasProfile ?
            Locale.Pick("Ülkeyi WireGuard profili belirler. Profili değiştirmek için önce Normal modu kaydedin.",
                "Your WireGuard profile determines the country. Save Normal first to replace it.") :
            Locale.Pick("1–4 ücretsiz WireGuard profili seçin. En hızlı yanıt veren sunucu denenir.",
                "Select 1–4 free WireGuard profiles. The fastest responding server is preferred.")) :
            choice == 0 ? Locale.Pick("Kendi IP adresinizi kullanırsınız.", "Uses your own IP address.") :
            ChoiceFlags == AppRules.Shield ? Locale.Pick("Ses ve oyun durabilir. Sistem DNS’i ve diğer işlemler korunmaz.",
                "Voice and games may stop. System DNS and other processes are excluded.") :
            Locale.Pick("Tor yalnızca yeni HTTPS bağlantılarını yönlendirir. Diğer trafik IP adresinizi gösterebilir.",
                "Tor routes new HTTPS connections only. Other traffic can reveal your IP.");
    }

    void ShowCountry()
    {
        var item = CurrentApp;
        ui.CountryBox.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
        bool enabled = item != null && ui.AutoApps.IsChecked == true && ui.AutoApps.IsEnabled;
        ui.CountryTitle.Text = item == null ? "" : item.Label + " · " + Locale.T("Bağlantı modu") + " (Beta)";
        ui.EnableForCountry.Visibility = !enabled && ui.AutoApps.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        ui.Launch.Visibility = item != null && (item.Automatic || item.Country != 0) ? Visibility.Collapsed : Visibility.Visible;
        int country = item == null ? 0 : item.Country;
        ui.ModeList.SelectedIndex = country == 0 ? 0 : country == AppRules.Fast ? 1 : 2;
        ui.CountryList.SelectedIndex = country == AppRules.Fast ? 0 : TorIndex(country);
        ui.CountryControls.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        ui.Guard.IsChecked = item != null && item.Guarded;
        UpdateMode();
        if (!enabled) ui.CountryHelp.Text = ui.AutoApps.IsEnabled ?
            Locale.Pick("Önce otomatik yönlendirmeyi açın.", "First turn on automatic routing.") : ui.AutoHint.Text;
    }

    async Task SaveCountry()
    {
        var item = CurrentApp;
        int country = Choice;
        int flags = ChoiceFlags;
        if (busy || item == null || country < 0 || (country == item.Country && flags == item.Flags)) return;
        string import = null;
        try
        {
            var saved = AppRules.Read(dataDir);
            if (saved == null || saved.Account != AppRules.User || saved.Country(item.Path) != item.Country ||
                saved.Flags(AppRules.Key(item.Path)) != item.Flags)
                throw new IOException(Locale.Pick("Liste değişti. Yeniden deneyin.", "The list changed. Try again."));
            if (item.Country == AppRules.Fast && country != AppRules.Fast && !confirm(Locale.Pick(
                "Hızlı mod kapanacak ve içe aktarılan profil kopyası silinecek. Devam edilsin mi?",
                "Fast mode will turn off and the imported profile will be removed. Continue?"))) return;
            if (country == AppRules.Fast && item.Country != AppRules.Fast)
            {
                if (!confirm(Locale.Pick(
                    item.Label + " için Hızlı mod açılsın mı?\n\nWireGuard profilinizi yalnızca güvendiğiniz bir sağlayıcıdan alın. Profil bu bilgisayarda Windows ile şifrelenir. WinDivert genel TCP ve UDP trafiğini süzer. Sadece bu uygulamanın tanınan internet bağlantıları tünele gider. Tünel yanıt vermezse bu bağlantılar durur.\n\nWindows DNS, yerel ağ, diğer işlemler ve tanınamayan bağlantılar kapsam dışıdır. Hizmet durursa gerçek IP görünebilir. Hız ve ülke garantisi yok.\n\nProfil seçilsin mi?",
                    "Enable Fast for " + item.Label + "?\n\nChoose a WireGuard profile from a trusted provider. Windows encrypts the profile locally. WinDivert filters public TCP and UDP traffic. Only recognized internet connections from this app use the tunnel. They stop if the tunnel does not respond.\n\nWindows DNS, LAN, other processes and unidentified connections are excluded. Service shutdown may expose your IP. Speed and country are not guaranteed.\n\nChoose profile?"))) return;
                var picker = new Microsoft.Win32.OpenFileDialog { Filter = "WireGuard (*.conf)|*.conf", CheckFileExists = true, Multiselect = true };
                if (picker.ShowDialog(window) != true) return;
                import = StageProfiles(picker.FileNames);
            }
            else if (country != AppRules.Fast && country != 0 && !TorConsent(item, country, flags != 0, false)) return;
            var next = AppRules.Parse(saved.ToBytes());
            next.SetCountry(item.Path, country);
            next.SetFlags(item.Path, flags);
            if (await ApplyAutomatic(saved, next, next.NeedsConsent(saved), import))
                Feedback(Locale.Pick("Kaydedildi. Uygulamayı tamamen kapatıp yeniden açın.", "Saved. Fully close and reopen the app."));
        }
        catch (Exception e) { Problem(e.Message); }
        finally
        {
            if (import != null) try { FastStore.Clear(import); } catch (Exception e) { Problem(e.Message); }
            RefreshAutomatic();
        }
    }

    void RefreshAutomatic()
    {
        try
        {
            var saved = AppRules.Read(dataDir);
            bool owner = saved == null || saved.Account == AppRules.User;
            bool enabled = owner && saved != null;
            bool active = enabled && AppServices.Ready(saved);
            string[] fast = enabled ? saved.ActiveFast : new string[0];
            string[] states = active && fast.Length != 0 ? AppServices.Handshakes(saved) : new string[0];
            bool refresh = false;
            foreach (var app in apps)
            {
                int country = enabled ? Math.Max(0, saved.Country(app.Path)) : 0;
                string key = AppRules.Key(app.Path);
                int flags = enabled ? saved.Flags(key) : 0;
                int i = Array.IndexOf(fast, key);
                string status = i < 0 || i >= states.Length ? "" : states[i];
                if (app.Flags != flags || app.Status != status || app.Configured != enabled)
                { app.Flags = flags; app.Status = status; app.Configured = enabled; refresh = true; }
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
                fast.Length != 0 ?
                Locale.Pick("Hızlı mod · Uygulamayı yeniden açıp IP adresinizi kontrol edin.", "Fast mode · Reopen the app and check your IP.") :
                Locale.Pick("Uygulamaları kendi simgelerinden açın.", "Open your apps from their usual icons.")) :
                Locale.Pick("Uygulamaları kendi simgesinden açmak için WinDivert gerekir.", "Enable WinDivert to open apps normally.");
            foreach (var app in apps)
            {
                bool routed = active && !app.Paused && saved.Includes(app.Path);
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
        ScheduleStatus();
    }

    async Task<bool> ApplyAutomatic(AppRules old, AppRules next, bool accepted = false, string import = null)
    {
        Feedback(Locale.Pick("Uygulama yönlendirmesi güncelleniyor…", "Updating app routing…"));
        string payload = next == null ? "off" : Convert.ToBase64String(next.ToBytes());
        if (accepted) Feedback(Locale.Pick("Tor hazırlanıyor. İlk indirme yaklaşık 24 MB.", "Preparing Tor. The first download is about 24 MB."));
        bool ok = await manage("-Action AutoApps -Expected " + AppRules.Digest(old) + " -Applications " + payload +
            " -AcceptDriver" + (import != null ? " -AcceptFast " + import : accepted ? " -AcceptTor" : ""));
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
                "Tüm uygulamalar Normal moda dönecek. JosqueDPI içindeki WireGuard profilleri silinecek. Devam edilsin mi?",
                "All apps will return to Normal. Imported WireGuard profiles will be removed from JosqueDPI. Continue?"))) return;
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
            if (current.FastApps.Except(desired.FastApps).Any())
            {
                // Removing the final copy of a key cannot be undone by replaying the EXE list.
                var original = apps;
                var before = CurrentApp;
                SaveApps(next, selected);
                bool done = false;
                try { done = await ApplyAutomatic(current, desired); return done; }
                finally { if (!done) SaveApps(original, before); }
            }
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
