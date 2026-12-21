using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

sealed partial class Dashboard
{
    void ShowCatalog()
    {
        ui.Catalog.Children.Clear();
        AddChoice("Discord", ui.Discord.IsChecked == true, delegate { UpdateBuiltIn(true, false); });
        AddChoice("Roblox", ui.Roblox.IsChecked == true, delegate { UpdateBuiltIn(false, false); });
        AddWebsite("Steam", "store.steampowered.com", "steamcommunity.com", "help.steampowered.com");
        AddWebsite("Twitch", "www.twitch.tv", "gql.twitch.tv", "static.twitchcdn.net");
        AddWebsite("Telegram Web", "web.telegram.org");
    }

    void AddChoice(string name, bool enabled, Action select)
    {
        var item = new Button {
            Margin = new Thickness(0, 0, 8, 8), IsEnabled = !enabled,
            Content = enabled ? name + Locale.Pick(" · Açık", " · On") : name
        };
        item.Click += delegate { select(); };
        ui.Catalog.Children.Add(item);
    }

    void AddWebsite(string name, params string[] addresses)
    {
        var existing = Profiles.FirstOrDefault(p => String.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        AddChoice(name, existing != null && existing.Enabled, delegate {
            EditSite(existing);
            if (existing != null)
            {
                enableOnSave = true;
                ui.SaveSite.Content = Locale.Pick("Kaydet ve aç", "Save and enable");
                ui.EditorHelp.Text = Locale.Pick("Kayıtlı adreslerinizi kontrol edin. Kaydettiğinizde profil açılacak.",
                    "Review your saved addresses. Saving will enable this profile.");
            }
            else
            {
                ui.EditorTitle.Text = ui.SiteName.Text = name;
                ui.Domains.Text = String.Join(Environment.NewLine, addresses);
                ui.EditorHelp.Text = Locale.T("Önerilen web adreslerini inceleyin. İsterseniz düzenleyip Ekle’ye basın. Bu adresler tüm programlarda geçerlidir.");
            }
        });
    }

    async void UpdateBuiltIn(bool discord, bool remove)
    {
        if (busy) return;
        if (dirty) { Feedback("Önce değişiklikleri uygulayın veya vazgeçin."); ui.HomeTab.IsChecked = true; return; }
        string name = discord ? "Discord" : "Roblox";
        if (remove && !confirm("Roblox profilini bilgisayar genelinden kaldırmak istiyor musunuz?")) return;
        if (!remove && !confirm(Locale.Pick(name + " için hazır profil tüm programlarda etkinleştirilsin mi?",
            "Enable the " + name + " profile for all applications?"))) return;
        bool? previous = ui.Discord.IsChecked;
        if (discord) ui.Discord.IsChecked = true;
        try
        {
            if (!await SaveConfiguration(config.Active, Profiles, !discord, remove ? (bool?)null : true))
            {
                ui.Discord.IsChecked = previous;
                return;
            }
            ResetEditor();
            ui.HomeTab.IsChecked = true;
            Feedback(config.Active ? (remove ? "Listeden çıkarıldı." : name + Locale.Pick(" hazır.", " is ready.")) : PausedMessage);
        }
        catch (Exception error) { ui.Discord.IsChecked = previous; Problem(error.Message); }
    }
}
