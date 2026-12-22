using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

sealed partial class Dashboard
{
    string[] report;
    int checkId;
    bool checking;

    void ResetChecks()
    {
        checkId++;
        checking = false;
        report = null;
        ui.TestRows.Children.Clear();
        ui.Check.IsEnabled = true;
        ui.SaveReport.IsEnabled = false;
        ui.TestDetails.IsExpanded = false;
        ui.TestDetails.Visibility = ui.FixAndCheck.Visibility = Visibility.Collapsed;
        ui.VpnStatus.Text = ui.QuickHint.Text = "";
        ui.NextStep.Text = Locale.T("Hizmeti, VPN çakışmalarını ve seçili adresleri kontrol edin.");
        ui.Result.Text = Locale.T("Henüz ölçüm yok");
    }

    async void RepairAndCheck()
    {
        if (busy || checking || !config.Active || dirty) return;
        try
        {
            if (!confirm("JosqueDPI hizmeti ve kendi DNS kuralları yeniden uygulansın mı? Açık bağlantılar kısa süre kesilebilir.")) return;
            if (!await manage("-Action Repair")) return;
            ReadSettings();
            ui.TestTab.IsChecked = true;
            StartChecks();
        }
        catch (Exception e) { Problem(e.Message); }
    }

    void UpdateLog()
    {
        try
        {
            string path = Path.Combine(dataDir, @"Engine\service.log");
            var lines = new Queue<string>(120);
            if (File.Exists(path))
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (stream.Length > 65536) stream.Seek(-65536, SeekOrigin.End);
                using (var reader = new StreamReader(stream, Utf8))
                {
                    if (stream.Position > 0) reader.ReadLine();
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (lines.Count == 120) lines.Dequeue();
                        lines.Enqueue(line);
                    }
                }
            }
            string text = String.Join(Environment.NewLine, lines.Where(l => ui.OnlyErrors.IsChecked != true || l.Contains("[!]")));
            ui.LogText.Text = text.Length == 0 ? Locale.T("Gösterilecek olay yok.") : text;
            ui.LogText.ScrollToEnd();
        }
        catch (Exception e) { ui.LogText.Text = Locale.Pick("Günlük okunamadı. ", "Cannot read log. ") + e.Message; }
    }

    static string CheckLabel(ConnectionCheck check)
    {
        return check.Manifest == null ? check.Host : Locale.Pick("Discord güncelleme", "Discord update") +
            (check.Manifest == "app" ? " · App" : " · Phoenix");
    }

    async Task<ConnectionCheck> CheckHost(string address, string manifest, bool compare)
    {
        var row = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
        var label = new TextBlock { Text = Locale.T("Sınanıyor…") };
        var name = new TextBlock { Text = address, FontWeight = FontWeights.SemiBold };
        row.Children.Add(name);
        row.Children.Add(label);
        ui.TestRows.Children.Add(row);
        var result = await ConnectionCheck.Compare(address, manifest, compare);
        name.Text = CheckLabel(result);
        label.Text = (compare ? "JosqueDPI  " : "") + Status(result);
        label.Foreground = ColorBrush(result.Http > 0 ? "#6CEAC3" : "#FFBE91");
        if (compare) row.Children.Add(new TextBlock { Text = DirectStatus(result),
            Foreground = ColorBrush(result.Direct.Http > 0 ? "#6CEAC3" : "#FFBE91") });
        return result;
    }

    static string Status(ConnectionCheck result)
    {
        return result.Http == 0 ? Locale.T(result.Error) : Locale.Pick("TLS doğrulandı", "TLS verified") +
            "   ·   HTTP " + result.Http + "   ·   " + result.Milliseconds + " ms";
    }

    static string DirectStatus(ConnectionCheck result) { return Locale.Pick("Doğrudan  ", "Direct  ") + Status(result.Direct); }

    sealed class NetworkReview
    {
        internal string Tunnel, Reason;
        internal bool Conflict, Restricted;

        internal static NetworkReview Inspect(Settings settings)
        {
            var result = new NetworkReview();
            try
            {
                result.Tunnel = String.Join(", ", WindowsHost.ActiveTunnels());
                var system = new WindowsHost();
                var rules = system.Rules(false);
                var effective = system.Rules(true);
                try
                {
                    if (DnsRule.Inspect(rules, effective, settings, settings) == null)
                        result.Reason = Locale.T("JosqueDPI DNS kuralı eksik.");
                }
                catch (InvalidOperationException e)
                {
                    result.Reason = Locale.T(e.Message);
                    result.Conflict = true;
                }
                if (!result.Conflict && result.Reason == null) system.Verify(settings);
            }
            catch (IOException e) { result.Reason = Locale.T(e.Message); }
            catch (Exception) { result.Restricted = true; }
            return result;
        }
    }

    async void StartChecks(bool compare = false)
    {
        if (!ui.Check.IsEnabled || checking || !config.Active || dirty) return;
        ResetChecks();
        int id = checkId;
        checking = true;
        UpdateActions();
        ui.Result.Text = ui.QuickHint.Text = Locale.T("Bağlantılar kontrol ediliyor…");
        ui.TestDetails.Visibility = Visibility.Visible;
        var tested = config;
        try
        {
            var review = Task.Run(() => NetworkReview.Inspect(tested));
            var tasks = tested.CheckHosts().Select(h => CheckHost(h, null, compare)).ToList();
            if (tested.Discord)
                foreach (var part in new[] { "app", "phoenix" }) tasks.Add(CheckHost("updates.discord.com", part, compare));
            var results = await Task.WhenAll(tasks);
            var network = await review;
            if (closed || id != checkId) return;
            int ok = results.Count(r => r.Http > 0);
            bool success = ok == results.Length && network.Reason == null;
            string status = success ? Locale.T("Bağlantı hazır") : ok > 0 && ok < results.Length ?
                Locale.T("Bazı adreslere ulaşılamadı") : Locale.T("Bağlantı kontrol edilmeli");
            ui.QuickHint.Text = status;
            ui.Result.Text = (compare ? "JosqueDPI" : status) + "  ·  " + ok + " / " + results.Length;
            ui.NextStep.Text = network.Reason ?? Locale.T(success ?
                "Seçilen tüm adreslere ulaşıldı. Uygulamanızı açabilirsiniz." :
                "İnternet bağlantınızı kontrol edin. Sorun sürerse Onar ve tekrar dene’yi kullanın.");
            ui.FixAndCheck.Visibility = success || network.Conflict ? Visibility.Collapsed : Visibility.Visible;
            ui.VpnStatus.Text = String.IsNullOrEmpty(network.Tunnel) ? "" : Locale.Pick("Etkin tünel: ", "Active tunnel: ") + network.Tunnel +
                Locale.Pick(". VPN ayarları değiştirilmedi.", ". VPN settings were left unchanged.");
            if (network.Restricted) ui.VpnStatus.Text += " " + Locale.T("Windows tüm DNS ve hizmet bilgilerini göstermedi.");
            if (compare)
            {
                int normal = results.Count(r => r.Direct.Http > 0);
                ui.NextStep.Text = Locale.Pick("Doğrudan bağlantı", "Direct connection") + "  " + normal +
                    " / " + results.Length + Environment.NewLine + (network.Reason == null && normal > ok ?
                    Locale.Pick("Doğrudan bağlantıyla daha fazla adrese ulaşıldı.", "More sites responded directly.") : ui.NextStep.Text);
            }
            report = results.Select(r => CheckLabel(r) + "   " + (compare ? "JosqueDPI  " : "") + Status(r) +
                (compare ? Environment.NewLine + DirectStatus(r) : "")).ToArray();
            ui.SaveReport.IsEnabled = true;
            if (ui.Test.IsVisible) Feedback("Test tamamlandı. Raporda yalnızca hedefler, süreler ve sonuçlar bulunur.");
        }
        catch (Exception e)
        {
            if (closed || id != checkId) return;
            ui.Result.Text = ui.QuickHint.Text = Locale.T("Kontrol tamamlanamadı.");
            ui.NextStep.Text = Locale.T(e.Message);
        }
        finally
        {
            if (!closed && id == checkId) { checking = false; UpdateActions(); }
        }
    }

    void SaveReport()
    {
        try
        {
            var dialog = new SaveFileDialog { Filter = Locale.Pick("Metin dosyası|*.txt", "Text file|*.txt"), FileName = "JosqueDPI-test.txt" };
            if (dialog.ShowDialog(window) == true) File.WriteAllLines(dialog.FileName, report, Utf8);
        }
        catch (Exception e) { Problem(e.Message); }
    }
}
