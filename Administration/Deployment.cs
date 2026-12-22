using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

internal enum Change { Install, Apply, Repair, Rollback, Uninstall }

internal sealed class Deployment
{
    readonly InstallFiles files;
    readonly ISystemHost host;

    internal Deployment(InstallFiles files, ISystemHost host)
    {
        this.files = files;
        this.host = host;
    }

    static void RestoreFile(InstallFiles files, string path, byte[] bytes)
    {
        if (bytes == null) File.Delete(path);
        else files.Write(path, bytes);
    }

    static void Recover(Action step, ref Exception error)
    {
        try { step(); }
        catch (Exception e) { if (error == null) error = e; }
    }

    internal void Execute(Change change, bool consent, bool useHosts, bool paused, string encoded, string expected)
    {
        Exclusive(() => Apply(change, consent, useHosts, paused, encoded, expected));
    }

    internal static void Exclusive(Action action)
    {
        using (var gate = new Mutex(false, @"Global\JosqueDPI.Configuration.6bf59446"))
        {
            bool held = false;
            try
            {
                try { held = gate.WaitOne(0); } catch (AbandonedMutexException) { held = true; }
                if (!held) throw new InvalidOperationException("Başka bir JosqueDPI işlemi devam ediyor.");
                action();
            }
            finally { if (held) gate.ReleaseMutex(); }
        }
    }

    void Apply(Change change, bool consent, bool useHosts, bool paused, string encoded, string expected)
    {
        bool install = change == Change.Install, rollback = change == Change.Rollback, remove = change == Change.Uninstall;
        if (install && !consent) throw new InvalidOperationException("Kurulum için kullanım koşullarını okuyup onaylayın.");
        bool exists = host.Exists;
        if (!exists && !install) throw new InvalidOperationException("Hizmet bulunamadı. Kurulumu tekrar açın.");
        if (!exists && Directory.Exists(files.Root)) throw new IOException("Aynı isimde bir kurulum klasörü zaten var.");
        if (exists) InstallFiles.RequireProtected(files.Root);
        bool changeFiles = install || rollback || remove;
        if (changeFiles) host.CheckInstall(exists, change);
        if (Directory.Exists(files.Data)) InstallFiles.RequireProtected(files.Data);
        if (!exists && InstallFiles.Present(files.SettingsFile)) throw new IOException("Önceki ayarlar korundu. Kurulum klasörünü kontrol edin.");
        byte[] saved = exists && InstallFiles.Present(files.SettingsFile) ? File.ReadAllBytes(files.SettingsFile) : null;
        if (exists && saved == null) throw new IOException("Kayıtlı ayarlar bulunamadı.");
        Settings old = exists ? Settings.Parse(Encoding.UTF8.GetString(saved).TrimStart('\uFEFF')) : null;
        Settings next = remove ? null : exists ? old : Settings.NewInstallation(!paused, useHosts);
        if (change == Change.Apply)
        {
            if (!String.Equals(expected, InstallFiles.Hash(saved), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Ayarlar başka bir pencerede değişti. Paneli yeniden açın.");
            next = Settings.Parse(new UTF8Encoding(false, true).GetString(Convert.FromBase64String(encoded)));
            if (next.Hosts && !old.Hosts && !useHosts) throw new InvalidOperationException("hosts için ayrıca onay verin.");
        }
        bool active = next != null && next.Active;
        bool running = exists && host.Running;
        var rule = DnsRule.Inspect(host.Rules(false), active ? host.Rules(true) : new DnsRule[0], old, next);
        if (active && !running) host.CheckPorts();
        string before = InstallFiles.Present(files.Hosts) ? NetworkPolicy.HostsEncoding.GetString(File.ReadAllBytes(files.Hosts)) : "";
        string after = NetworkPolicy.UpdateHosts(before, old, next);
        if (before != after && !File.Exists(files.Hosts)) throw new IOException("hosts dosyası mevcut değil.");

        files.PrepareData();
        var pointer = InstallFiles.Present(files.Pointer) ? File.ReadAllBytes(files.Pointer) : null;
        var restore = rollback ? files.Previous() : null;
        var version = exists ? InstallFiles.VersionIn(files.Root) : null;
        if (install && exists && new Version(version) > new Version(JosqueProxy.Version))
            throw new InvalidOperationException("Daha yeni bir sürüm kurulu. Geri dönmek için Ayarlar bölümünü kullanın.");
        if (rollback && new Version(InstallFiles.VersionIn(restore)) < new Version(1, 1, 0) && !old.Roblox.HasValue)
            throw new InvalidOperationException("Önceki sürüm bu ayarlarla uyumlu değil.");
        // A major upgrade must load the new engine even with a live Discord session.
        bool keepRunning = install && running && active && rule != null && before == after &&
            new Version(version).Major == new Version(JosqueProxy.Version).Major && host.InUse;
        if (keepRunning) host.Verify(next);
        bool serviceTouched = false, created = false, settingsTouched = false, hostsTouched = false;
        bool filesTouched = false, registered = false, rulesTouched = false, pointerTouched = false;
        var automatic = changeFiles && host is WindowsHost ? AppRules.Read() : null;
        if (rollback && automatic != null && (automatic.States != null || automatic.FastApps.Length > 0 || (automatic.Countries ?? "").Contains("8")) &&
            new Version(InstallFiles.VersionIn(restore)) < new Version(4, 0, 0))
            throw new InvalidOperationException(Locale.Pick("Geri dönmek için duraklatılmış, ek korumalı, Hızlı veya Otomatik ülke seçili uygulamaları Normal moda alın.",
                "Before rolling back, switch paused apps and apps using extra protection, Fast or automatic country selection to Normal."));
        if (rollback && automatic != null && automatic.Countries != null && new Version(InstallFiles.VersionIn(restore)) < new Version(2, 2, 0))
            throw new InvalidOperationException("Geri dönmeden önce uygulamaların ülke seçimini kapatın.");
        bool automaticTouched = false;
        var copy = changeFiles && exists ? files.SaveCopy() : null;
        try
        {
            if (automatic != null)
            {
                automaticTouched = true;
                AppServices.StopAll();
            }
            if (running && !keepRunning)
            {
                serviceTouched = true;
                host.RunService(false);
            }
            if (install || rollback)
            {
                filesTouched = true;
                files.Deploy(restore);
                if (!exists) { host.CreateService(); created = true; }
            }
            if (before != after)
            {
                NetworkPolicy.WriteHosts(files.Hosts, files.Backup, before, after);
                hostsTouched = true;
            }
            if (install && !exists || change == Change.Apply)
            {
                settingsTouched = true;
                files.Write(files.SettingsFile, Encoding.UTF8.GetBytes(next.ToJson()));
            }
            if (!remove && !keepRunning)
            {
                serviceTouched = true;
                host.RunService(active);
            }
            string[] wanted = active ? next.Namespaces() : null;
            if (active ? rule == null || !rule.Matches(wanted) || change == Change.Repair : rule != null)
            {
                rulesTouched = true;
                host.SetRule(rule, wanted);
            }
            if (!remove) host.Verify(next);
            if (changeFiles)
            {
                if (automatic != null)
                {
                    bool supported = !remove && new Version(InstallFiles.VersionIn(files.Root)) >= new Version(2, 1, 0);
                    AppServices.Restore(supported ? automatic : null);
                }
                registered = true;
                host.Register(remove ? null : InstallFiles.VersionIn(files.Root));
                pointerTouched = true;
                if (remove || rollback) files.SelectPrevious(null);
                else if (exists && version != JosqueProxy.Version) files.SelectPrevious(copy);
                if (remove)
                {
                    filesTouched = true;
                    files.Remove();
                    settingsTouched = true;
                    File.Move(files.SettingsFile, Path.Combine(copy, "settings.json"));
                    host.DeleteService();
                    if (automatic != null) FastStore.Retain(null);
                }
            }
        }
        catch (Exception failure)
        {
            // A locked file or registry entry must not prevent independent network recovery.
            Exception undo = null;
            if (automaticTouched) Recover(AppServices.StopAll, ref undo);
            if (serviceTouched) Recover(() => { if (host.Exists && host.Running) host.RunService(false); }, ref undo);
            if (hostsTouched) Recover(() => NetworkPolicy.WriteHosts(files.Hosts, files.Backup, after, before), ref undo);
            if (settingsTouched) Recover(() => RestoreFile(files, files.SettingsFile, saved), ref undo);
            if (pointerTouched) Recover(() => RestoreFile(files, files.Pointer, pointer), ref undo);
            if (filesTouched) Recover(() => {
                if (exists) files.Deploy(copy);
                else files.Remove();
            }, ref undo);
            if (registered) Recover(() => host.Register(version), ref undo);
            if (automaticTouched) Recover(() => AppServices.Restore(automatic), ref undo);
            if (created) Recover(host.DeleteService, ref undo);
            if (serviceTouched && exists) Recover(() => host.RunService(running), ref undo);
            if (rulesTouched) Recover(() => {
                var current = host.Rules(false).SingleOrDefault(r => r.Owned);
                if (current != null && !(active && current.Matches(next.Namespaces())) &&
                    !(rule != null && current.Matches(rule.Zones))) throw new IOException("DNS kuralları başka bir işlem tarafından değiştirildi.");
                if (current == null ? rule != null : rule == null || !current.Matches(rule.Zones))
                    host.SetRule(current, rule == null ? null : rule.Zones);
            }, ref undo);
            if (exists && running == old.Active && (rule != null || !old.Active)) Recover(() => host.Verify(old), ref undo);
            if (undo != null)
                throw new IOException(Locale.T(failure.Message) + " " + Locale.Pick("Geri alma tamamlanamadı. ", "Recovery was incomplete. ") +
                    Locale.T(undo.Message) + " " + files.Backup, undo);
            throw new IOException(Locale.T(failure.Message) + " " + Locale.Pick("Değişiklikler geri alındı.", "Changes were rolled back."), failure);
        }
    }
}
