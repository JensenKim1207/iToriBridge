# iToriBridge for Windows (open source)

WPF (.NET 8) bridge for the iToriBridge iPhone app. Builds to one `iToriBridge.exe` with no console window.

| Path | Purpose |
| --- | --- |
| `Core/RelayEngine.cs` | TCP relay: auto-chosen PC IPv4:port to the sub-phone's active path, bytes forwarded unchanged |
| `Core/SubPhoneLocator.cs` | Finds the sub-phone every 2 s: USB first (Apple NCM + mDNS, or usbmuxd tunnel), Wi-Fi mDNS when unplugged, manual override |
| `Core/Usbmux.cs`, `Core/Plist.cs` | usbmuxd client (127.0.0.1:27015, plist protocol): ListDevices, Connect |
| `Core/Mdns.cs` | Pure C# mDNS browser for `_remotepairing._tcp.local` (PTR → SRV/TXT/A/AAAA); Apple USB / LAN adapter finder |
| `Core/BindGuard.cs` | Refuses 0.0.0.0, ::, broadcast and any address that is not a local adapter |
| `Core/NetworkInfo.cs` | Lists adapters; `AutoBind()` picks Tailscale first, then private LAN/Wi-Fi (never a wildcard) |
| `Core/ApiClient.cs`, `Core/HeartbeatService.cs` | Sign-in and 60-second usage heartbeat; stops the bridge on 403 ACCOUNT_BLOCKED |
| `Core/TokenStore.cs` | Sign-in token protected with Windows DPAPI |
| `Core/Strings.cs` | All text in English, Korean, Simplified Chinese and Traditional Chinese (that order) |
| `MainWindow.xaml` | Full mode (880 x 560) and mini mode (360 x 210) |

Server address: `BridgeDefaults.ServerUrl` in `Core/AppSettings.cs` (one line), or `ServerUrl` in `%LOCALAPPDATA%\iToriBridge\settings.json`.

Build: `.github/workflows/build-itoribridge-pc.yml` on windows-latest. Artifact: `iToriBridge-windows`.

Author: Jensen Kim
