using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

sealed partial class Dashboard
{
    SiteProfile editing;
    string initialName, initialDomains, selectedPath;
    CancellationTokenSource search;
    bool askPermission, enableOnSave;

    void InitializeSites()
    {
        ui.GoSites.Click += delegate { EditSite(); };
        ui.AddGlobal.Click += delegate { EditSite(picker: true); };
        ui.SwapEntry.Click += delegate { EditSite(picker: ui.Editor.Visibility == Visibility.Visible); };
        ui.CancelSite.Click += delegate { ResetEditor(); ui.HomeTab.IsChecked = true; };
        ui.SaveSite.Click += delegate { SaveSite(false); };
        ui.RemoveSite.Click += delegate { SaveSite(true); };
        ui.RemoveRoblox.Click += delegate { UpdateBuiltIn(false, true); };
        ui.Suggest.Click += delegate { StartDiscovery(askPermission); };
        ui.Finding.IsVisibleChanged += delegate { UpdateProgress(); };
        window.StateChanged += delegate { UpdateProgress(); };
        ui.SiteRows.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(delegate(object sender, RoutedEventArgs e) {
            var button = e.OriginalSource as ButtonBase;
            if (button == null) return;
            if ((string)button.Tag == "ToggleSite") SetDirty();
            if ((string)button.Tag == "EditSite") EditSite((SiteProfile)button.DataContext);
        }));
        window.AddHandler(ToggleButton.ClickEvent, new RoutedEventHandler(delegate(object sender, RoutedEventArgs e) {
            var toggle = e.OriginalSource as CheckBox;
            if (toggle == null || toggle.Template == null || !Animate) return;
            var thumb = toggle.Template.FindName("Thumb", toggle) as FrameworkElement;
            if (thumb == null) return;
            var move = new TranslateTransform();
            thumb.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(
                toggle.IsChecked == true ? -20 : 20, 0, TimeSpan.FromMilliseconds(120)) {
                EasingFunction = new QuadraticEase(),
                FillBehavior = FillBehavior.Stop
            });
        }));
    }

    void UpdateProgress()
    {
        ui.Finding.IsIndeterminate = ui.Finding.IsVisible && window.WindowState != WindowState.Minimized && Animate;
    }

    static IEnumerable<string> ParseAddresses(string text)
    {
        foreach (string token in Regex.Split(text.Trim(), @"\s+"))
        {
            if (token.Length == 0) continue;
            if (!Regex.IsMatch(token, @"[/#?:@\\]"))
            {
                foreach (var part in token.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                    yield return JosqueRoutes.Normalize(part);
                continue;
            }
            var link = Regex.IsMatch(token, "^https?://", RegexOptions.IgnoreCase) ? token : "https://" + token;
            Uri uri;
            if (token.Contains("\\") || !Uri.TryCreate(link, UriKind.Absolute, out uri) ||
                uri.UserInfo.Length != 0 || uri.HostNameType != UriHostNameType.Dns)
                throw new FormatException("Bir site adresi veya geçerli bir web bağlantısı girin.");
            yield return JosqueRoutes.Normalize(uri.Host);
        }
    }

    IEnumerable<string> CheckedAddresses()
    {
        return ui.Suggestions.Children.Cast<CheckBox>().Where(b => b.IsChecked == true).Select(b => (string)b.Content);
    }

    bool EditorChanged()
    {
        return ui.Editor.Visibility == Visibility.Visible &&
            (ui.SiteName.Text != initialName || ui.Domains.Text != initialDomains || CheckedAddresses().Any());
    }

    void ResetEditor()
    {
        CancelDiscovery();
        editing = null;
        enableOnSave = false;
        selectedPath = null;
        ui.Suggestions.Children.Clear();
        ui.SuggestionScroll.ScrollToTop();
        ClearPrograms();
        ui.AppSearch.Clear();
        ui.SiteName.Clear();
        ui.Domains.Clear();
        ui.Editor.Visibility = ui.SaveSite.Visibility = ui.RemoveSite.Visibility = ui.InputError.Visibility = Visibility.Collapsed;
        ui.Picker.Visibility = ui.SwapEntry.Visibility = Visibility.Visible;
        ui.EditorTitle.Text = Locale.T("Uygulama ekle");
        ui.SwapEntry.Content = Locale.T("Site ekle");
    }

    void EditSite(SiteProfile site = null, string path = null, bool picker = false)
    {
        if (EditorChanged() && !confirm("Kaydetmediğiniz değişiklikler silinsin mi?"))
        {
            ui.SitesTab.IsChecked = true;
            return;
        }
        ResetEditor();
        if (picker)
        {
            if (ui.SitesTab.IsChecked == true) UpdatePrograms();
            ui.SitesTab.IsChecked = true;
            ui.AppSearch.Focus();
            return;
        }
        editing = site;
        selectedPath = path;
        ui.Picker.Visibility = Visibility.Collapsed;
        ui.Editor.Visibility = ui.SaveSite.Visibility = Visibility.Visible;
        ui.Discovery.Visibility = path != null ? Visibility.Visible : Visibility.Collapsed;
        ui.SwapEntry.Content = Locale.T("Uygulama seç");
        ui.SaveSite.Content = Locale.T("Ekle");
        ui.AddressLabel.Text = Locale.T("Site adresi");
        ui.EditorHelp.Text = Locale.T("Bağlantıyı yapıştırın. Yalnızca site adı kaydedilir. Aynı siteyi açan tüm programlar etkilenir.");
        if (site != null)
        {
            ui.EditorTitle.Text = Locale.T("Düzenle");
            ui.Domains.Text = String.Join(Environment.NewLine, site.Domains);
            ui.SiteName.Text = site.Name;
            ui.SaveSite.Content = Locale.T("Kaydet");
            ui.SwapEntry.Visibility = Visibility.Collapsed;
            ui.RemoveSite.Visibility = Visibility.Visible;
        }
        else if (path != null)
        {
            var label = AppChoice.LabelFor(path);
            ui.EditorTitle.Text = ui.SiteName.Text = label.Substring(0, Math.Min(ui.SiteName.MaxLength, label.Length));
            ui.EditorHelp.Text = Locale.T("Bu uygulamanın kullandığı adresleri seçin. Aynı adresleri açan diğer programlar da etkilenir.");
            ui.AddressLabel.Text = Locale.T("Kendiniz de bağlantı yapıştırabilirsiniz");
            ui.SwapEntry.Content = Locale.T("Uygulama değiştir");
        }
        else ui.EditorTitle.Text = Locale.T("Site ekle");
        initialName = ui.SiteName.Text;
        initialDomains = ui.Domains.Text;
        ui.SitesTab.IsChecked = true;
        ui.PageScroll.ScrollToTop();
        if (path == null) ui.Domains.Focus();
        else StartDiscovery(false);
    }

    async void SaveSite(bool remove)
    {
        try
        {
            var profiles = Profiles.ToList();
            int index = editing == null ? -1 : profiles.FindIndex(p => p.Name == editing.Name);
            if (editing != null && index < 0) throw new InvalidOperationException("Liste değişti. Kaydı yeniden açın.");
            string name = ui.SiteName.Text.Trim();
            if (remove)
            {
                if (index < 0 || !confirm(Locale.Pick("'" + editing.Name + "' bilgisayar genelindeki listeden çıkarılsın mı?",
                    "Remove '" + editing.Name + "' from the computer-wide list?"))) return;
                profiles.RemoveAt(index);
            }
            else
            {
                var domains = ParseAddresses(ui.Domains.Text).Concat(CheckedAddresses()).Distinct().OrderBy(d => d).ToArray();
                if (domains.Length == 0) throw new FormatException("Bir adres seçin veya site bağlantısını yapıştırın.");
                if (name.Length == 0) name = domains[0].Substring(0, Math.Min(ui.SiteName.MaxLength, domains[0].Length));
                var profile = new SiteProfile { Name = name, Domains = domains, Enabled = index < 0 || enableOnSave || profiles[index].Enabled };
                if (index < 0) profiles.Add(profile);
                else profiles[index] = profile;
            }
            if (dirty && !confirm("Bekleyen ayar değişiklikleri de uygulansın mı?")) return;
            if (!await SaveConfiguration(config.Active, profiles.ToArray()))
                throw new InvalidOperationException("Kaydedilemedi. Seçimleriniz bu ekranda duruyor.");
            ResetEditor();
            ui.HomeTab.IsChecked = true;
            Feedback(!config.Active ? PausedMessage :
                remove ? "Listeden çıkarıldı." : name + Locale.Pick(" kaydedildi. Gerekirse açık uygulamayı yeniden başlatın.", " saved. Restart the app if needed."));
        }
        catch (Exception e)
        {
            ui.InputError.Text = Locale.T(e.Message);
            ui.InputError.Visibility = Visibility.Visible;
            ui.InputError.BringIntoView();
        }
    }

    void CancelDiscovery()
    {
        if (search != null) { search.Cancel(); search = null; }
        ui.Finding.Visibility = Visibility.Collapsed;
        ui.Suggest.IsEnabled = true;
    }

    void ShowSuggestions(IEnumerable<string> names)
    {
        var chosen = new HashSet<string>(CheckedAddresses());
        ui.Suggestions.Children.Clear();
        foreach (var address in chosen.Union(names).OrderBy(n => n))
            ui.Suggestions.Children.Add(new CheckBox { Content = address, IsChecked = chosen.Contains(address) });
        ui.DiscoveryHint.Text = Locale.T(ui.Suggestions.Children.Count > 0 ?
            "Yalnızca tanıdığınız adresleri işaretleyin. Aynı sunucudaki başka siteler de görünebilir." :
            "Adres bulunamadı. Uygulamada bir sayfa açıp Tekrar bul düğmesine basın veya aşağıya bağlantı yapıştırın.");
    }

    async void StartDiscovery(bool elevated)
    {
        CancelDiscovery();
        var path = selectedPath;
        if (path == null) return;
        ui.InputError.Visibility = Visibility.Collapsed;
        ui.Finding.Visibility = Visibility.Visible;
        ui.DiscoveryHint.Text = Locale.T("Uygulamanın kullandığı adresler aranıyor…");
        ui.Suggest.IsEnabled = askPermission = false;
        ui.Suggest.Content = Locale.T("Tekrar bul");
        using (var current = new CancellationTokenSource())
        {
            search = current;
            try
            {
                var names = await Task.Run(() => AppDiscovery.Find(path, elevated, current.Token));
                if (search == current) ShowSuggestions(names);
            }
            catch (Exception e)
            {
                if (search != current) return;
                if (e is UnauthorizedAccessException && !elevated)
                {
                    ui.Suggest.Content = Locale.T("İzinle bul");
                    askPermission = true;
                    ui.DiscoveryHint.Text = Locale.T("Windows adresleri göstermedi. Yalnızca bu arama için yönetici izni verebilir veya bağlantıyı yapıştırabilirsiniz.");
                }
                else ui.DiscoveryHint.Text = Locale.T("Adresler okunamadı. Tekrar deneyin veya bağlantı yapıştırın.");
            }
            finally { if (search == current) CancelDiscovery(); }
        }
    }
}
