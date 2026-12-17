<p align="center">
  <img src="docs/images/icon.png" width="112" alt="iToriBridge icon">
</p>

<h1 align="center">iToriBridge</h1>

<p align="center">
  See and control a second iPhone from your main iPhone or your Windows PC.<br>
  No ads. No accounts. No tracking.
</p>

---

## What it does

iToriBridge turns a spare iPhone (the **sub-phone**) into a phone you can reach from anywhere:

- **Live screen** of the sub-phone on your main iPhone, with tap, drag and press-and-hold.
- **Hardware buttons** from a slim floating toolbar: Home, Lock, Volume Up, Volume Down.
- **Screenshots** of the remote screen saved straight to Photos.
- **Quick Direct Address**: paste a Tailscale or router VPN address, test it, save it with a nickname and connect with one tap.
- **Phone Helper (Beta)**: open the sub-phone's Phone app, check missed calls and prepare a call without touching the sub-phone.
- **Floating Setup Guide**: a Picture-in-Picture card that stays on screen while you change settings, step by step.
- **Four languages**: English, Korean, Simplified Chinese and Traditional Chinese, switchable instantly inside the app.

## Downloads

All builds are published on the [Releases](https://github.com/JensenKim1207/iToriBridge/releases) page. Use the iPhone app and the Windows bridge together, or use the iPhone app on its own when both phones share a network you control.

| Platform | File | Install with |
| --- | --- | --- |
| iPhone / iPad (iOS 27 or later) | `iToriBridge.ipa` | Feather or SideStore |
| Windows 10 / 11 PC | `iToriBridge.exe` | Double-click to run (no installer) |

> This repository contains release builds and documentation only.

## Quick start (iPhone to iPhone)

1. **Install** `iToriBridge.ipa` on your main iPhone with Feather or SideStore. Install it as a regular app, not inside LiveContainer.
2. **Sign in or create an account** in iToriBridge with your email and a password of 8 or more characters.
3. **Turn on Developer Mode** on the sub-phone: *Settings > Privacy & Security > Developer Mode*.
4. **Turn off Auto-Lock** on the sub-phone: *Settings → Display & Brightness → Auto-Lock → Never*. A locked sub-phone ends the remote connection, so keep it on a charger.
5. **Allow Local Network** for iToriBridge on your main iPhone when asked: *Settings → Privacy & Security → Local Network → iToriBridge (or LiveContainer)*. If you open iToriBridge through LiveContainer, the switch is listed as **LiveContainer**.
6. **Pair once** with both phones on the same Wi-Fi: *Connect > Pair a New Phone*, then on the sub-phone open *Developer Mode > Other Devices* and choose **iToriBridge on (your phone name)**. Enter the code shown on your main iPhone.
7. **Connect**: tap the sub-phone under *Nearby Devices*.

To connect from outside your Wi-Fi, see [Connecting from anywhere](docs/USER_GUIDE.md#5-connecting-from-anywhere).

## Quick start (through the Windows PC bridge)

1. **Run the bridge** on the Windows PC that stays next to the sub-phone: double-click `iToriBridge.exe`, sign in with your iToriBridge account and press **Start Bridge**.
2. **Connect the sub-phone** to the PC with USB (first time: tap **Trust** on the sub-phone) or keep it on the same Wi-Fi as the PC. Turn off Auto-Lock on the sub-phone: *Settings → Display & Brightness → Auto-Lock → Never*.
3. **Copy the address** shown by the PC, for example `192.168.0.15:49152`, or scan the QR code with the main phone.
4. **Connect from the main phone**: in iToriBridge open *Connect > Quick Direct Address*, paste the address, tap **Test Connection**, then **Save** and **Connect**.

Details: [Windows PC bridge](docs/USER_GUIDE.md#10-windows-pc-bridge).

## Documentation

- [User Guide](docs/USER_GUIDE.md): installation, pairing, remote access, Phone Helper, the Windows PC bridge (`iToriBridge.exe`) and troubleshooting.

## Privacy and security

- Pairing keys and saved addresses are stored only in the iOS Keychain of your phone, readable only while the phone is unlocked and never included in backups.
- Sign-in uses an iToriBridge account. The account server receives only your email, a password hash, the app platform and version, and usage time (a short check every 60 seconds while the app is open). It never sees the screen, taps or anything on either phone; the remote session itself is end-to-end encrypted between the phones.
- The sign-in token is kept in the iOS Keychain (this device only, when unlocked). An administrator can block an account; a blocked account is signed out and its remote session ends.
- No analytics or ads.
- Release binaries are stripped of debug symbols.

## Phone Helper is a Beta

You can answer, decline and place calls by tapping the live screen. Call audio itself stays on the sub-phone because iOS does not share call sound with screen viewing. A call-audio relay through the Windows PC bridge is planned.

## Open-source notices

iToriBridge includes open-source components under their own licenses (MIT and others). The full notices are bundled with the app under *Guide & Settings > About > Open-Source Notices*.

## Author

Made by **Jensen Kim**.

Copyright (c) 2026 Jensen Kim. All rights reserved.
