# iToriBridge User Guide

This guide covers the iPhone app (`iToriBridge.ipa`) and the Windows PC bridge (`iToriBridge.exe`).

- [1. Words used in this guide](#1-words-used-in-this-guide)
- [2. Requirements](#2-requirements)
- [3. Installing the iPhone app](#3-installing-the-iphone-app)
- [4. Pairing the sub-phone](#4-pairing-the-sub-phone)
- [5. Connecting from anywhere](#5-connecting-from-anywhere)
- [6. Using the remote screen](#6-using-the-remote-screen)
- [7. Phone Helper (Beta)](#7-phone-helper-beta)
- [8. Floating Setup Guide (Picture in Picture)](#8-floating-setup-guide-picture-in-picture)
- [9. Language](#9-language)
- [10. Windows PC bridge](#10-windows-pc-bridge)
- [11. Troubleshooting](#11-troubleshooting)
- [12. Privacy and security](#12-privacy-and-security)

---

## 1. Words used in this guide

| Term | Meaning |
| --- | --- |
| **Main phone** | The iPhone you hold. iToriBridge is installed here. |
| **Sub-phone** | The iPhone you want to see and control. It can stay at home or at the office. |
| **Direct address** | The network address of the sub-phone, for example a Tailscale address such as `100.101.102.103`. |

## 2. Requirements

**Main phone**
- iOS 27 or later.
- Feather or SideStore to install the IPA.

**Sub-phone**
- Developer Mode turned on.
- Auto-Lock set to **Never** (*Settings → Display & Brightness → Auto-Lock → Never*).
- Kept charged, connected to the network and unlocked at least once after each restart.

**For access from outside your Wi-Fi (optional)**
- Tailscale (or another VPN, such as a router VPN) signed in on **both** phones.

## 3. Installing the iPhone app

1. Download `iToriBridge.ipa` from the Releases page.
2. Open Feather or SideStore and import the file.
3. Install it. Run iToriBridge as a regular installed app.

> Do not run iToriBridge inside LiveContainer. Local Network access and Picture in Picture only work for a real installed app.

4. Open iToriBridge. When iOS asks for **Local Network** access, choose **Allow**. To check it later, open *Settings → Privacy & Security → Local Network* and turn on **iToriBridge (or LiveContainer)**. If you open iToriBridge through LiveContainer, iOS lists the switch as **LiveContainer**.
5. Sign in with your email and password, or tap **No account? Create one**. Passwords need at least 8 characters. You stay signed in until you choose **Sign out** in the **Guide** tab.
6. If iOS hides your phone's name from apps, iToriBridge asks for a name once. The sub-phone shows this name while pairing.

## 4. Pairing the sub-phone

Pairing is done once, with both phones on the same Wi-Fi.

1. On the sub-phone, turn on **Developer Mode**: *Settings > Privacy & Security > Developer Mode*. The phone restarts; unlock it and choose **Turn On**.
   - If the Developer Mode switch is missing, install any sideloaded app on the sub-phone first; the switch then appears.
2. On the sub-phone, turn off **Auto-Lock**: *Settings → Display & Brightness → Auto-Lock → Never*. When the sub-phone locks, the remote connection ends. Keep the sub-phone on a charger.
3. On the main phone, open the **Connect** tab and tap **Pair a New Phone**. Keep this screen open.
4. On the sub-phone, open *Settings > Privacy & Security > Developer Mode*, scroll to **Other Devices** and choose **iToriBridge on (your phone name)**.
5. A six-digit code appears on the main phone. Enter it on the sub-phone.
6. The sub-phone now appears under **Nearby Devices**. Tap it to connect.

> Connect once on the same Wi-Fi after pairing. iToriBridge remembers the sub-phone's connection details so that the direct address works later from anywhere.

## 5. Connecting from anywhere

When you are away from the sub-phone's Wi-Fi, connect with its direct address.

### 5.1 Get the address (Tailscale example)

1. Install Tailscale on **both** phones and sign in with the same account.
2. Turn Tailscale on on both phones.
3. In Tailscale on the main phone, find the sub-phone and copy its address (it looks like `100.x.x.x`).

### 5.2 Add it in iToriBridge

1. Open **Connect > Quick Direct Address**.
2. Tap **Paste**. The field checks the format as you type and tells you whether it looks like a Tailscale, home network or public address.
3. Leave the port alone. The default port `49152` is filled in and tucked away under **Advanced Port**. If iToriBridge already knows the port the sub-phone used on Wi-Fi, it offers it there.
4. Tap **Test Connection**.
   - Green with a time in milliseconds: the sub-phone answered.
   - Red: follow the hint shown (see [Troubleshooting](#11-troubleshooting)).
5. Tap **Save**, pick a nickname such as *Office Phone* or *Home Sub-Phone*, and choose which paired phone lives at this address.

### 5.3 Connect

Under **Saved Addresses**, tap **Connect** on the card. Long-press a card to delete it.

## 6. Using the remote screen

- **Tap, drag, press and hold** directly on the live image. A quick touch is a tap; holding briefly becomes a press-and-hold; moving becomes a drag.
- **Toolbar** at the bottom (tap the small arrow to hide or show it):

| Button | Action |
| --- | --- |
| Home | Home button |
| Lock | Side (lock) button |
| Volume Up / Volume Down | Volume buttons |
| Camera | Save the current remote screen to Photos |
| Phone | Open Phone Helper (Beta) |
| X | Disconnect |

- The arrow at the top right minimizes the remote screen. The session keeps running; reopen it from the **Session** tab.

## 7. Phone Helper (Beta)

Phone Helper sends button presses and keyboard input to the sub-phone to save you a few taps.

| Tool | What happens on the sub-phone |
| --- | --- |
| **Open Phone app** | Goes to the Home Screen, opens Search and launches the Phone app. |
| **Check missed calls** | Opens the Phone app; then tap **Recents** on the live screen. |
| **Prepare a call** | Types the number into Search. You tap **Call** yourself, so nothing is dialed by accident. |

- If the sub-phone uses another language and "Phone" is not found, enter the app name shown on the sub-phone under **Search word for the Phone app**.
- **Call audio:** iOS keeps call sound and the microphone on the sub-phone; it is never shared with screen viewing. You can answer and end calls remotely, but you talk on the sub-phone. A call-audio relay through the Windows PC bridge is planned.

## 8. Floating Setup Guide (Picture in Picture)

The **Guide & Settings** tab contains a floating guide with four steps:

1. Turn on Developer Mode
2. Turn off Auto-Lock (Settings → Display & Brightness → Auto-Lock → Never)
3. Allow Local Network (Settings → Privacy & Security → Local Network → iToriBridge (or LiveContainer))
4. Install the IPA directly (Feather or SideStore, outside LiveContainer)
5. Connect from anywhere (Tailscale or VPN address)

How to use it:

1. Tap **Start Floating Guide**. A small window appears.
2. Leave iToriBridge and open Settings, Tailscale or your installer. The guide stays on top.
3. Use the window's **skip buttons** for the next or previous step. **Play** advances automatically; **Pause** holds the current step.

If Picture in Picture is not available, the same steps are shown as swipeable cards below the preview.

## 9. Language

iToriBridge starts in your phone's language when it is English, Korean or Chinese, and English otherwise. Change it at any time in **Guide & Settings > Language**: English, Korean, Simplified Chinese or Traditional Chinese. The change applies instantly.

## 10. Windows PC bridge

`iToriBridge.exe` is a standalone Windows program. It runs on the PC that stays next to the sub-phone and gives the main phone one stable address to connect to. It has a bright window, four languages (English, Korean, Simplified Chinese, Traditional Chinese), no ads and no installer.

### 10.1 Start the bridge

1. Download `iToriBridge.exe` from the Releases page and double-click it.
2. Connect the sub-phone to the PC with a USB cable the first time and tap **Trust** on the sub-phone. Keep Developer Mode on, set Auto-Lock to **Never** (*Settings → Display & Brightness → Auto-Lock → Never*) and keep the sub-phone unlocked.
3. Press **Start Bridge**. The status card shows the sub-phone model and whether it is connected by USB or Wi-Fi.
4. The PC shows the address to enter on the main phone, for example `192.168.0.15:49152`. Press **Copy** or scan the QR code.

### 10.2 Connect the main phone

1. On the main phone, open iToriBridge and go to *Connect > Quick Direct Address*.
2. Paste the PC address (or type `IP:49152`).
3. Tap **Test Connection**, then **Save** with a nickname, then **Connect**.
4. Pair the sub-phone once as described in [Pairing the sub-phone](#4-pairing-the-sub-phone) before the first remote session.

### 10.3 Settings

| Setting | What it does |
| --- | --- |
| **Port** | `49152` by default, the same default the iPhone app uses. |
| **Network address to listen on** | Choose one specific PC address: the home/office LAN address (for example `192.168.0.15`) or the Tailscale address (`100.x.x.x`). The bridge never listens on all networks at once. |
| **Start with Windows / minimize to tray** | Keeps the bridge ready after a restart. |
| **Run self-check** | Checks the sub-phone link, the chosen address and the port, and shows the result in plain words. |

### 10.4 From outside your Wi-Fi

Install Tailscale on the PC and on the main phone, sign in with the same account, and select the PC's Tailscale address in the bridge settings. Enter that address with port `49152` on the main phone.

Notes:
- The sub-phone must be unlocked and have Developer Mode turned on.
- A sub-phone accepts one controller at a time. If another controller is connected, disconnect it first.

## 11. Troubleshooting

| Message or symptom | What to do |
| --- | --- |
| No phone under **Nearby Devices** | Put both phones on the same Wi-Fi, allow Local Network for **iToriBridge (or LiveContainer)** (*Settings > Privacy & Security > Local Network*), then pair. |
| **Phone found, port closed** | Unlock the sub-phone and keep Developer Mode on. If you changed the port, check **Advanced Port**. |
| **No answer** | Make sure Tailscale (or your VPN) is on on both phones and the sub-phone is awake. |
| **Address not found** | Check the spelling or paste the numeric address. |
| **Connect to this phone once on the same Wi-Fi first** | Connect from **Nearby Devices** once while both phones share a Wi-Fi, then try the direct address again. |
| **Sub-phone is locked** | Unlock the sub-phone once and try again. To stop it from locking again, set *Settings → Display & Brightness → Auto-Lock → Never*. |
| Connection drops after a few minutes | The sub-phone locked itself. Set *Settings → Display & Brightness → Auto-Lock → Never* and keep it on a charger. |
| **This account has been blocked** | An administrator blocked the account. Contact the administrator. |
| **Sub-phone is busy** | Another controller (for example the Windows PC bridge or another phone) is connected. Disconnect it first. |
| **Pair again** | The saved pairing is no longer accepted. Pair again on the same Wi-Fi. |
| Floating guide does not appear | Make sure iToriBridge is installed directly (not inside LiveContainer) and Picture in Picture is allowed in *Settings > General > Picture in Picture*. |

## 12. Privacy and security

- **Keychain only:** pairing keys, the sub-phone's connection details and saved addresses are stored in the iOS Keychain with "this device only, when unlocked" protection. They are not written to plain files and are not included in backups.
- **Account server:** sign-in uses an iToriBridge account. The server receives only your email, a password hash, the app platform and version, and usage time (a short check every 60 seconds while the app is open). It never sees the screen, taps or anything on either phone. The sign-in token is kept in the Keychain with the same protection. No analytics or ads.
- **Blocked accounts:** an administrator can block an account. A blocked account is signed out on its next check and the remote session ends.
- **Hardened builds:** release binaries are stripped of debug symbols and debug logging.

---

Made by **Jensen Kim**. Copyright (c) 2026 Jensen Kim. All rights reserved.
