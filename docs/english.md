# JosqueDPI 2.0 for Windows

[Download JosqueDPI-Setup.exe](https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe) · [Terms](../TERMS.en.txt) · [Türkçe](kullanim.md)

## Get started

1. Open the installer on Windows 10 version 1809 or later, or Windows 11. Select **English** if the installer opens in Turkish.
2. Review the terms. If you agree, check the box, choose **Install** and approve the Windows administrator prompt. The default enables Discord at Windows startup. The optional hosts file setting is off.
3. Select **Check connection**, then reopen Discord if it was already running.

The installer is signed with the project's own certificate. Windows may show an unknown publisher warning. The installer leaves your trusted root store unchanged. [File verification and test results in Turkish](testler.md#indirilen-dosyayı-kontrol-etme)

![Connection screen with only Discord enabled](home-en.png)

## Choose which apps to use

- **Add app → Brave** saves Brave to **Connection** without asking for sites. You can also drop a local executable or shortcut onto Connection. Quit Brave completely, then select **Start** on its row. **Manage** opens the saved entry in **Single app**.
- **Choose sites** next to an app adds computer-wide rules. Review suggested domains before saving. A shared server can produce unrelated suggestions. Presets include Discord, Roblox, Steam, Twitch and Telegram Web.
- **Add site** accepts a link. Only the hostname is saved. Manual entries match that exact hostname. These settings affect every program and user accessing that address on the PC.
- **Single app** and **Connection** share the same saved list. Routing applies when you launch the app from JosqueDPI. The program must support HTTPS_PROXY or Chromium proxy flags. Normal shortcuts, UDP and game traffic are outside this mode. Computer-wide rules still apply independently.

**X** hides the panel in the notification area. Click the icon to reopen it. Right-click and select **Exit panel** to quit the panel. **Stop** turns off computer-wide routing and automatic service startup.

## If something goes wrong

If versions 2.0.0 or 2.0.1 show “Object reference not set to an instance of an object” after **Install**, [download the current installer](https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe) again. This release handles empty Windows DNS policy responses and fixes the installer launch issue. If the old panel is running, exit it from the notification area before starting the new installer.

Run **Check connection**. If a DNS conflict is reported, turn off the conflicting profile. When available, choose **Repair and retry** to reapply JosqueDPI's own rules and check again. Routed connections may briefly disconnect. JosqueDPI leaves VPN services, adapter DNS, system proxy and firewall settings alone.

A successful TLS connection can return HTTP 403 or 404. These checks do not sign you in, join a voice call or start a game. JosqueDPI routes selected HTTPS connections. It does not hide your IP address or tunnel gameplay and voice traffic over UDP.

## Updates and removal

Select **Settings → Check for updates**. Automatic checks and downloads are opt-in and run when the panel starts and every 12 hours while it is running. Update metadata is signed. The panel verifies the publisher and installer hash before launching the installer. Installation requires your approval.

To update from 1.x, exit the panel from the notification area, close programs launched through JosqueDPI and run the [new installer](https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe). Profiles are preserved. If active connections are in use, the running service can switch to the new engine at its next start.

When a verified backup is available, **Settings → Restore previous version** restores the previous files. To remove JosqueDPI, exit the panel and use Windows **Installed apps**. Backups, logs, user preferences and reports may remain.

[Source and license](../LICENSE) · [Home](../README.md)
