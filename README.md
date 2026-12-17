<p align="center">
  <img src="docs/images/icon.png" width="112" alt="iTapBridge icon">
</p>

<h1 align="center">iTapBridge</h1>

<p align="center">
  See and control a second iPhone from your main iPhone or your Windows PC.<br>
  No ads. No accounts. No tracking.
</p>

---

## What it does

iTapBridge turns a spare iPhone (the **sub-phone**) into a phone you can reach from anywhere:

- **Live screen** of the sub-phone on your main iPhone, with tap, drag and press-and-hold.
- **Hardware buttons** from a slim floating toolbar: Home, Lock, Volume Up, Volume Down.
- **Screenshots** of the remote screen saved straight to Photos.
- **Quick Direct Address**: paste a Tailscale or router VPN address, test it, save it with a nickname and connect with one tap.
- **Phone Helper (Beta)**: open the sub-phone's Phone app, check missed calls and prepare a call without touching the sub-phone.
- **Floating Setup Guide**: a Picture-in-Picture card that stays on screen while you change settings, step by step.
- **Four languages**: English, Korean, Simplified Chinese and Traditional Chinese, switchable instantly inside the app.

## Downloads

All builds are published on the [Releases](https://github.com/JensenKim1207/iTapBridge/releases) page.

| Platform | File | Install with |
| --- | --- | --- |
| iPhone / iPad (iOS 27 or later) | `iTapBridge.ipa` | Feather or SideStore |
| Windows 10 / 11 | `iTapBridge-Windows.exe` | Double-click to run |

> This repository contains release builds and documentation only.

## Quick start (iPhone to iPhone)

1. **Install** `iTapBridge.ipa` on your main iPhone with Feather or SideStore. Install it as a regular app, not inside LiveContainer.
2. **Turn on Developer Mode** on the sub-phone: *Settings > Privacy & Security > Developer Mode*.
3. **Allow Local Network** for iTapBridge on your main iPhone when asked.
4. **Pair once** with both phones on the same Wi-Fi: *Connect > Pair a New Phone*, then on the sub-phone open *Developer Mode > Other Devices* and choose **iTapBridge on (your phone name)**. Enter the code shown on your main iPhone.
5. **Connect**: tap the sub-phone under *Nearby Devices*.

To connect from outside your Wi-Fi, see [Connecting from anywhere](docs/USER_GUIDE.md#5-connecting-from-anywhere).

## Documentation

- [User Guide](docs/USER_GUIDE.md): installation, pairing, remote access, Phone Helper, Windows client and troubleshooting.

## Privacy and security

- Pairing keys and saved addresses are stored only in the iOS Keychain of your phone, readable only while the phone is unlocked and never included in backups.
- iTapBridge has no servers, accounts, analytics or ads. Phones talk to each other directly.
- Release binaries are stripped of debug symbols.

## Phone Helper is a Beta

You can answer, decline and place calls by tapping the live screen. Call audio itself stays on the sub-phone because iOS does not share call sound with screen viewing. A call-audio relay through the Windows client is planned.

## Open-source notices

iTapBridge includes open-source components under their own licenses (MIT and others). The full notices are bundled with the app under *Guide & Settings > About > Open-Source Notices*.

## Author

Made by **Jensen Kim**.

Copyright (c) 2026 Jensen Kim. All rights reserved.
