# JosqueDPI 4.0 for Windows

[Download JosqueDPI-Setup.exe](https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe) · [Terms](../TERMS.en.txt) · [Türkçe](kullanim.md)

Version 4.0.2 reduces memory use for idle connections and stops status polling when the panel is hidden. [Benchmark results](testler.md#402-performans-ve-uyumluluk) include a remote WireGuard demo server. The demo was slower than the direct connection. Game compatibility depends on the game and its security software.

Version 4.0.1 refreshes the route when a new connection reuses a port after an exit country or adapter change. [Scenario tests](testler.md#senaryo-testleri) cover both IPv4 and IPv6.

## Get started

1. Open the installer on Windows 10 version 1809 or later, or Windows 11. Select **English** if the installer opens in Turkish.
2. Review the terms. If you agree, check the box, choose **Install** and approve the Windows administrator prompt. The default enables Discord at Windows startup. The optional hosts file setting is off.
3. Select **Check connection**, then reopen Discord if it was already running.

The installer is signed with the project's own certificate. Windows may show an unknown publisher warning. The installer leaves your trusted root store unchanged. [File verification and test results in Turkish](testler.md#indirilen-dosyayı-kontrol-etme)

![Connection screen with only Discord enabled](home-en.png)

## Choose which apps to use

Select **Add app**, choose the app and press **Connect**. Review the first-use prompt for automatic Tor exit selection and extra protection. If routing was off, other existing entries start paused. Fully quit the app and reopen it normally. **Pause** keeps your settings and may reveal your usual IP. **Connect** resumes the selected mode.

Extra protection blocks identified public UDP and non-443 TCP connections for the selected app. Voice and games can stop. This requires a running driver and services. Other processes, system DNS, existing sessions, unrecognized traffic and some IPv6 packets can still reveal your IP. Select **Mode and country** to change the settings. With a supported browser, check your IP at ifconfig.co.

### Other options

- **Add app → Brave** saves an executable without asking for sites. On **Connection**, turn on **Route apps automatically**, review the prompt and approve WinDivert if you agree. Close Brave and reopen it from its usual icon. The setting applies to other listed and newly added EXEs too.
- **Choose sites** next to an app adds computer-wide rules. Review suggested domains before saving. A shared server can produce unrelated suggestions. Presets include Discord, Roblox, Steam, Twitch and Telegram Web.
- **Add site** accepts a link. Only the hostname is saved. Manual entries match that exact hostname. These settings affect every program and user accessing that address on the PC.
- **Route apps automatically** requires Windows x64 and administrator approval. It downloads [WinDivert 2.2.2-A](https://github.com/basil00/WinDivert/releases/tag/v2.2.2) from GitHub, checks SHA-256 hashes and adds two services. JosqueDPIApps runs as SYSTEM and JosqueDPIWeb runs as Local Service. The whole machine's port 443 traffic is filtered. New public HTTPS connections are routed by user and full executable path. QUIC v1/v2 initial packets from selected apps are dropped to encourage TCP fallback. Hidden hostnames, DNS restrictions, other ports, separate child executables, VPNs and security products may affect access.
- Turn the switch off to remove automatic rules and helpers. **Stop** controls computer-wide site rules separately. In driverless mode, use **Start** to launch a compatible app with local proxy settings. Ordinary shortcuts then use normal networking.

**X** hides the panel in the notification area. Click the icon to reopen it. Right-click and select **Exit panel** to quit the panel. **Stop** turns off computer-wide site rules. To disable automatic app routing, turn off **Route apps automatically** separately.

Discord update checks now verify both App and Phoenix over TLS 1.2 and the Windows default. For repeated **Update failed** errors, try Automatic in 4.0 and fully restart Discord. If Discord is the only enabled site profile, try **multi** in advanced settings.

## Fast mode (beta)

Choose **Connection → Mode and country → Fast**. **Get free profile** opens [Proton VPN’s guide](https://protonvpn.com/support/wireguard-configurations). Download a configuration from your free account, then use **Choose profiles** to import 1–4 of your own `.conf` files. The app selects a responding server by initial authenticated connection time and retries on failure. This value does not measure game latency or throughput. Never share it. The provider controls server availability, exit country and performance. Fully quit and reopen the app. Check your exit IP before use. Saving a profile does not confirm a working tunnel.

WinDivert filters public TCP and UDP traffic. Recognized connections for your chosen app use WireGuard and do not fall back to a direct connection if the peer is silent. This requires a running driver and service. Windows DNS, LAN, other processes, unidentified connections, fragments and some IPv6 headers are excluded. Your IP can be exposed. Windows encrypts the imported copy. Save **Normal** to remove it or replace it. Turning automatic routing off removes all imported copies.

Use one peer per file, a numeric IPv4 endpoint, an IPv4 tunnel address and a default IPv4 route. IPv6 requires a tunnel address and `::/0`. Otherwise identified public IPv6 traffic is blocked. Profile DNS and scripts are not applied. Up to eight distinct profiles can run at once. Local tests cover profile selection. The separate remote test used the bundled tunnel helper without the Windows packet filter.

## Optional country selection (beta)

On Windows x64, open **Connection → Mode and country**, select **Private**, choose a country and press **Save**. Automatic routing must be on. The first approval downloads the official Tor package (about 24 MB). Quit and reopen the selected app. To go back, save **Normal** and reopen the app. Turning off automatic routing clears all country selections.

The free Tor network does not require an account. You can request the Netherlands, Germany, France, the United Kingdom, the United States or Switzerland. Speed, exit availability and geolocation vary.

To check the result, open [ifconfig.co](https://ifconfig.co/) in the selected browser. In the 2.2.0 test, it reported the Netherlands for Brave and a different IP address for the direct connection. Some sites display a Tor label instead of a country or block Tor connections.

Only eligible new HTTPS connections from the selected executable are sent to Tor. If that exit fails, the intercepted connection is closed. Your ISP may see Tor use. Other traffic, including WebRTC, DNS, UDP and other executables, can reveal your usual IP. This is not an anonymity guarantee.

## Compare connections

Select **Compare connections** to test configured sites directly and through JosqueDPI. Direct tests use an encrypted DNS lookup and expose your usual exit address to each site. With Discord enabled, the two update checks require HTTP 200 and valid version and download fields. The comparison does not measure Tor or install Discord updates.

## If something goes wrong

If automatic routing times out while a game is running, close the game normally and try again. We observed this once with Easy Anti-Cheat running. The cause is unconfirmed. You can still use **Start** for compatible apps.

If versions 2.0.0 or 2.0.1 show “Object reference not set to an instance of an object” after **Install**, [download the current installer](https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe) again. This release handles empty Windows DNS policy responses and fixes the installer launch issue. If the old panel is running, exit it from the notification area before starting the new installer.

Run **Check connection**. If a DNS conflict is reported, turn off the conflicting profile. When available, choose **Repair and retry** to reapply JosqueDPI's own rules and check again. Routed connections may briefly disconnect. JosqueDPI leaves VPN services, adapter DNS, system proxy and firewall settings alone.

A successful TLS connection can return HTTP 403 or 404. These checks do not sign you in, join a voice call or start a game. With country selection off, the local proxy keeps your usual IP address. Gameplay and voice over UDP are outside the tunnel.

## Updates and removal

Select **Settings → Check for updates**. Automatic checks and downloads are opt-in and run when the panel starts and hourly while it is open or in the notification area. Failed checks retry after 2, 10 and then 30 minutes. Verified downloads are cached. At sign-in, look for the JosqueDPI icon under hidden icons. Check **Settings** and Windows Startup apps if it is missing. Update metadata is signed. The panel verifies the publisher and installer hash before launching the installer. Installation requires your approval.

To update from 1.x, exit the panel from the notification area, close programs launched through JosqueDPI and run the [new installer](https://raw.githubusercontent.com/Josquexecute/JosqueDPI/main/windows/JosqueDPI-Setup.exe). Profiles are preserved. Major upgrades restart the engine. Before rolling back to an earlier major version, switch paused apps and apps with extra protection, automatic country selection or Fast mode to Normal. Keep your own copy of any WireGuard profiles.

When a verified backup is available, **Settings → Restore previous version** restores the previous files. To remove JosqueDPI, exit the panel and use Windows **Installed apps**. Backups, logs, user preferences and reports may remain.

[Source and license](../LICENSE) · [Home](../README.md)
