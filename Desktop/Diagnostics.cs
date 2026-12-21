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

    void ResetChecks()
    {
        report = null;
        ui.TestRows.Children.Clear();
        ui.Check.IsEnabled = true;
        ui.SaveReport.IsEnabled = false;
        ui.Result.Text = "Henüz ölçüm yok";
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
            ui.LogText.Text = text.Length == 0 ? "Gösterilecek olay yok." : text;
            ui.LogText.ScrollToEnd();
        }
        catch (Exception e) { ui.LogText.Text = "Günlük okunamadı. " + e.Message; }
    }

    async Task<ConnectionCheck> CheckHost(string address)
    {
        var row = new DockPanel { Margin = new Thickness(0, 9, 0, 9) };
        var label = new TextBlock { Text = "Sınanıyor…", Margin = new Thickness(10, 0, 0, 0), Foreground = ColorBrush("#B0BCCD") };
        DockPanel.SetDock(label, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(new TextBlock { Text = address, TextWrapping = TextWrapping.Wrap });
        ui.TestRows.Children.Add(row);
        var result = await ConnectionCheck.Run(address);
        label.Text = Status(result);
        label.Foreground = ColorBrush(result.Http > 0 ? "#6CEAC3" : "#FFBE91");
        return result;
    }

    static string Status(ConnectionCheck result)
    {
        return result.Http == 0 ? result.Error : "TLS doğrulandı   ·   HTTP " + result.Http + "   ·   " + result.Milliseconds + " ms";
    }

    async void StartChecks()
    {
        if (!ui.Check.IsEnabled) return;
        if (!config.Active) { Feedback("Test için önce Bağlantı ekranında yönlendirmeyi başlatın."); return; }
        if (dirty) { Feedback("Önce bekleyen değişiklikleri uygulayın."); return; }
        ui.Check.IsEnabled = ui.SaveReport.IsEnabled = false;
        ui.TestRows.Children.Clear();
        ui.Result.Text = "Bağlantılar kontrol ediliyor…";
        var tested = config;
        try
        {
            var results = await Task.WhenAll(tested.CheckHosts().Select(CheckHost));
            if (closed || tested != config) return;
            report = results.Select(r => r.Host + "  " + Status(r)).ToArray();
            ui.Result.Text = results.Count(r => r.Http > 0) + " / " + results.Length + " adresin TLS bağlantısı doğrulandı";
            ui.SaveReport.IsEnabled = true;
            if (!dirty && ui.Test.IsVisible) Feedback("Test tamamlandı. Raporda yalnızca hedefler, süreler ve sonuçlar bulunur.");
        }
        catch (Exception e) { if (!closed && tested == config) ui.Result.Text = "Test tamamlanamadı. " + e.Message; }
        finally { if (!closed && tested == config) ui.Check.IsEnabled = true; }
    }

    void SaveReport()
    {
        try
        {
            var dialog = new SaveFileDialog { Filter = "Metin dosyası|*.txt", FileName = "JosqueDPI-test.txt" };
            if (dialog.ShowDialog(window) == true) File.WriteAllLines(dialog.FileName, report, Utf8);
        }
        catch (Exception e) { Problem(e.Message); }
    }
}
