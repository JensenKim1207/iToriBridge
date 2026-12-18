<p align="center">
  <img src="docs/images/icon.png" width="112" alt="iToriBridge icon">
</p>

<h1 align="center">iToriBridge v2.0</h1>

<p align="center">
  See and control your spare iPhones (sub-iPhones) from your Windows PC<br>
  or from your main iPhone, at home or from anywhere.
</p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ko.md">한국어</a> | <a href="README.zh-CN.md">简体中文</a>
</p>

---

## Contents

1. [What is iToriBridge v2.0?](#1-what-is-itoribridge-v20)
2. [Account and device limit](#2-account-and-device-limit)
3. [Before you start: install Tailscale first](#3-before-you-start-install-tailscale-first)
4. [Sub-iPhone settings](#4-sub-iphone-settings)
5. [Installation and first-time pairing](#5-installation-and-first-time-pairing)
6. [How to use](#6-how-to-use)
7. [Troubleshooting and FAQ](#7-troubleshooting-and-faq)
8. [Privacy and security](#8-privacy-and-security)

---

## 1. What is iToriBridge v2.0?

iToriBridge lets you see and control a spare iPhone (the **sub-iPhone**) without holding it in your hand.

It has two parts that work together:

| Part | File | Runs on | What it does |
| --- | --- | --- | --- |
| **Windows PC bridge** | `iToriBridge-v2.0.0.exe` | The Windows PC that stays next to your sub-iPhones | Connects to the sub-iPhones over USB or Wi-Fi, shows their live screens, and lets you control them with your mouse and keyboard. It also relays the screens to your main iPhone. |
| **Main iPhone app** | `iToriBridge-v2.0.0.ipa` | Your main iPhone (or iPad) | Signs in with the same account and shows the sub-iPhones that are paired on your PC, so you can watch and touch them from anywhere. |

**Main features**

- **Smooth live screen**: the sub-iPhone screen is streamed as HEVC video, so it moves smoothly.
- **Touch control**: click, drag and press on the live screen, just like touching the phone.
- **Keyboard**: type on the sub-iPhone with your PC keyboard, including Korean/English switching.
- **Shortcuts**: `Ctrl + A / C / X / V / Z` work like on a PC.
- **Rotation**: turn the view to landscape when the sub-iPhone is sideways.
- **Volume**: Volume Up and Volume Down buttons for the selected sub-iPhone.
- **Remote access**: use your main iPhone from outside through **Tailscale**, a free, secure private network app.
- **Multiple phones**: the PC can show several sub-iPhones side by side (depending on your account's device limit, see below).

> This repository contains release builds and documentation only.

---

## 2. Account and device limit

You need a free iToriBridge account (email + password of 8 or more characters). You can create one inside the PC program or the main iPhone app.

> **Regular signed-up accounts can control 1 sub-iPhone.**

- A newly registered account can pair and control **one** sub-iPhone.
- The account badge in the PC program and in the main iPhone app shows your limit, for example **"체험판 · 최대 1대"** (Trial · up to 1 device).
- If a phone is beyond your limit, it is shown as over the limit and cannot be controlled.
- Regular accounts can also run the PC program on **one PC at a time**.

---

## 3. Before you start: install Tailscale first

If you only use iToriBridge on the **same Wi-Fi** as the PC, you can skip this step.
To use your **main iPhone from outside** (mobile data / LTE / 5G, or another Wi-Fi), install **Tailscale first**. Tailscale connects your PC and your main iPhone through a secure private network, wherever they are.

**Step 1. Install Tailscale on the Windows PC**

1. Open <https://tailscale.com/download> on the PC and download Tailscale for Windows.
2. Install it, then sign in (for example with a Google, Apple or Microsoft account).
3. Make sure Tailscale shows **Connected**.

**Step 2. Install Tailscale on your main iPhone**

1. On your main iPhone, open the **App Store** and search for **Tailscale**.
2. Install it and sign in with the **same Tailscale account** you used on the PC.
3. Allow the VPN configuration when iOS asks, and turn Tailscale **on**.

**Step 3. Check**

- In the Tailscale app on your main iPhone, your PC should appear in the device list as connected.
- The sub-iPhones do **not** need Tailscale. They only need to be connected to the PC (USB or the same Wi-Fi as the PC).

**Good to know**

- When Tailscale is on, the PC program automatically uses its Tailscale address (it starts with `100.`).
- If the internet on your main iPhone stops working while Tailscale is on (for example photos do not send), open **Tailscale → your account icon → DNS Settings** and turn off **"Use Tailscale DNS"**.

---

## 4. Sub-iPhone settings

Please set these on **each sub-iPhone** before pairing. They make remote control reliable and comfortable.

| # | Setting | Where | Why |
| --- | --- | --- | --- |
| 1 | **Developer Mode: ON** | *Settings → Privacy & Security → Developer Mode* | Required for remote control. The iPhone restarts; after it turns on again, unlock it and tap **Turn On**. |
| 2 | **Wired Accessories: Allow** | *Settings → Privacy & Security → Wired Accessories* | Lets the PC connect to the sub-iPhone over USB without asking every time. |
| 3 | **AssistiveTouch: ON** | *Settings → Accessibility → Touch → AssistiveTouch* | Makes remote touch and pointer control much smoother. **Strongly recommended.** |
| 4 | **Auto-Lock: Never** | *Settings → Display & Brightness → Auto-Lock → Never* | A locked sub-iPhone ends the remote connection. Keep the phone on a charger. |
| 5 | **Always On Display: ON** (if your model has it) | *Settings → Display & Brightness → Always On Display* | Keeps the screen awake and ready. |
| 6 | **Keyboard: keep the stock Apple keyboard** | *Settings → General → Keyboard* | iToriBridge works best with the default iOS keyboard (see below). |

### About the keyboard (automatic switching)

Keep the **stock Apple keyboard** on the sub-iPhone. iToriBridge switches automatically, so you do not need to press any button:

- **When you type from the PC**, iToriBridge attaches a virtual keyboard to the sub-iPhone. The on-screen keyboard goes down, so you can see more of the screen.
- **When you use the main iPhone**, iToriBridge detaches the virtual keyboard. The stock on-screen keyboard appears on the sub-iPhone, so you can type by touching it.

---

## 5. Installation and first-time pairing

### 5.1 Windows PC program

1. Download `iToriBridge-v2.0.0.exe` from the [Releases](https://github.com/JensenKim1207/iToriBridge/releases) page.
2. Double-click it to run. There is no installer. (Windows 10 / 11, 64-bit.)
3. Sign in with your iToriBridge account, or create a new account.

### 5.2 Pair a sub-iPhone with the PC (first time only)

1. Connect the sub-iPhone to the PC with a **USB cable**, or put it on the **same Wi-Fi** as the PC. Unlock the sub-iPhone. If it asks **"Trust This Computer?"**, tap **Trust**.
2. In the PC program, open the **연결 (Connect)** tab and click **+ 새 폰 페어링 (+ Pair new phone)**.
3. On the sub-iPhone, choose this PC when it appears, and enter the **6-digit code** shown on the PC.
4. The sub-iPhone appears in the **서브 아이폰 목록 (Sub-iPhone list)** and its live screen is shown.

You only pair **once**. After that, the PC finds the sub-iPhone again by itself, over USB when the cable is plugged in, or over Wi-Fi.

> **Developer Disk Image:** iToriBridge prepares the developer image that remote control needs **automatically**. If the status says the image is being prepared, wait a moment and keep the sub-iPhone unlocked.

### 5.3 Main iPhone app

1. Download `iToriBridge-v2.0.0.ipa` from the [Releases](https://github.com/JensenKim1207/iToriBridge/releases) page.
2. Install it on your main iPhone with a sideloading tool such as **Feather**, **Sideloadly**, **AltStore** or **TrollStore**. Install it as a regular app.
3. If iOS asks, allow **Local Network** for iToriBridge.

### 5.4 Connect from the main iPhone

1. Make sure the PC program is running and signed in (it can be minimized or in the tray).
2. Open iToriBridge on your main iPhone and sign in with the **same account** as the PC.
3. The sub-iPhones paired on your PC appear automatically under **PC에서 페어링된 내 아이폰 (My iPhones paired on the PC)**. Tap **접속 (Connect)** next to a sub-iPhone.
4. If the PC does not appear in the list, open **고급 · 직접 주소 입력 (Advanced · Enter address directly)** and enter the address shown on the PC under **아이폰 입력 주소 (Address for iPhone)**. You can copy it with **복사 (Copy)**, or click **QR 보기 (Show QR)** on the PC and scan the QR code with your main iPhone's Camera app to read the address.

You do not pair anything on the main iPhone. Pairing is done only on the PC.

---

## 6. How to use

### 6.1 On the Windows PC

**View modes**

- **1대 크게 보기 (Single large view)**: shows one sub-iPhone as large as possible.
- **여러 대 동시 보기(격자) (Multi-phone grid view)**: shows several sub-iPhones side by side. Click a phone to select it; keyboard and mouse input goes to the selected phone.
- Maximize the window to see the phone screens even larger.

**Bottom buttons** (for the selected sub-iPhone)

| Button | What it does |
| --- | --- |
| **소리 크게 (Volume Up)** | Turns the sub-iPhone volume up. |
| **소리 작게 (Volume Down)** | Turns the sub-iPhone volume down. |
| **가로 보기 (Rotate)** | Rotates the view: 0° → -90° → +90° → 0°. Each click moves to the next direction (the button label changes to **반대 가로** and **세로 보기**). |

**Background running**

- You can minimize the window or close it to the tray (the small icon area next to the clock). iToriBridge keeps running in the background and keeps the connections alive.
- When you open the window again, the live screens appear right away, without waiting on "Connecting".
- To quit completely, right-click the tray icon and choose **종료 (Exit)**.

### 6.2 PC keyboard and mouse

Click the live screen of a sub-iPhone first, then use the keyboard and mouse.

| What you want | How |
| --- | --- |
| **Korean / English switching** | Press `Ctrl + Space`, the `한/영` key, or `Caps Lock`. |
| **Double consonants (ㅆ, ㄲ, ㅃ, ㅉ, ㄸ) and capital letters** | Hold `Shift` and press the letter. |
| **Select all** | `Ctrl + A` |
| **Copy** | `Ctrl + C` |
| **Cut** | `Ctrl + X` |
| **Paste** | `Ctrl + V` |
| **Undo** | `Ctrl + Z` |
| **Scroll** | Put the mouse pointer on the phone screen and turn the **mouse wheel** up or down. |
| **Tap / drag** | Click, or click and drag on the live screen. |

The PC shortcuts are sent to the iPhone as the matching iPhone `Command` shortcuts.

### 6.3 On the main iPhone

1. Connect to a sub-iPhone as described in [5.4](#54-connect-from-the-main-iphone).
2. **Touch** the screen to tap, and **drag** to swipe. The sub-iPhone reacts as if you touched it directly.
3. Tap the small **≡** button on the right side to open **Back, Home, Lock, Volume, Rotate** and **Keyboard input**. You can drag this button to move it.
4. **Keyboard input** on the main iPhone sends English letters, numbers and symbols. For **Korean**, touch the stock on-screen keyboard shown on the sub-iPhone screen.
5. From outside, turn on **Tailscale** on both the PC and the main iPhone (same Tailscale account), then connect as usual.

---

## 7. Troubleshooting and FAQ

| Problem | What to try |
| --- | --- |
| Pairing does not start | For the **first pairing**, connect the sub-iPhone to the PC with USB, or put both on the **same Wi-Fi**. Unlock the sub-iPhone and tap **Trust** if asked. |
| The sub-iPhone screen is black or frozen | Unlock the sub-iPhone. Check that **Auto-Lock** is set to **Never**. |
| Touch does not work on one sub-iPhone | Check that **Developer Mode** and **AssistiveTouch** are on for that sub-iPhone. |
| The main iPhone cannot find the PC from outside | Make sure **Tailscale is on and connected** on **both** the PC and the main iPhone, and that both use the **same Tailscale account**. |
| "PC 프로그램과 다른 계정입니다" (Different account from the PC program) | Sign in on the main iPhone with the **same iToriBridge account** as the PC. |
| "오프라인 · PC 프로그램이 꺼져 있습니다" (Offline · PC program is off) | Start the PC program and sign in. It can stay minimized or in the tray. |
| The screen on the main iPhone stops | Open the **≡** menu, tap **연결 끊기 (Disconnect)**, then connect again. |
| The phone list shows over the limit | Regular accounts can control 1 sub-iPhone. See [Account and device limit](#2-account-and-device-limit). |
| Korean/English switching or `Shift` does not work | Click the live screen once so the phone is selected, then try again. |

---

## 8. Privacy and security

- The PC program opens only **one** network address: Tailscale when it is on, otherwise your local Wi-Fi/Ethernet. It never opens all networks.
- Sign-in information is stored protected on your PC and in the iOS Keychain on your main iPhone.
- The account server is used only for sign-in and the device limit. It never sees your screen or your touches.
- An administrator can block an account. A blocked account is signed out and its remote session ends.

---

## Author

Made by **Jensen Kim**.

Copyright (c) 2026 Jensen Kim. All rights reserved.
