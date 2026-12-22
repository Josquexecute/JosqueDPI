using System;
using Microsoft.Win32;

// The interactive installer owns this per-user setting, independent of Windows services.
internal static class PanelStartup
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "JosqueDPI";
    internal static readonly string Command = "\"" + WindowsHost.Exe + "\" --tray";

    internal static bool Enabled
    {
        get
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Run))
                return key != null && String.Equals(key.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static void Set(bool enabled)
    {
        if (enabled == Enabled) return;
        using (var key = Registry.CurrentUser.CreateSubKey(Run))
        {
            if (enabled)
            {
                if (key.GetValue(Name) != null) throw new InvalidOperationException(Locale.Pick(
                    "JosqueDPI başlangıç adı başka bir komut tarafından kullanılıyor.",
                    "Another command is using the JosqueDPI startup entry."));
                key.SetValue(Name, Command, RegistryValueKind.String);
            }
            else key.DeleteValue(Name, false);
        }
    }
}
