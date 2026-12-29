<p align="center">
  <img src="docs/images/icon.png" width="112" alt="iToriBridge 圖示">
</p>

<h1 align="center">iToriBridge v2.1.5 · iPhone 手機牆（폰보드）</h1>

<p align="center">
  在 Windows 電腦上<b>只安裝 EXE</b>，即可把它變成 <b>iPhone 手機牆</b>：<br>
  在一個畫面中對多台備用 iPhone（副 iPhone）進行<b>即時監控 · 單獨控制 · 同步控制</b>。
</p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ko.md">한국어</a> | <a href="README.ja.md">日本語</a> | <a href="README.zh-CN.md">简体中文</a> | <a href="README.zh-TW.md">繁體中文</a>
</p>

<p align="center">
  <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.1.5.exe"><img src="https://img.shields.io/badge/%E4%B8%8B%E8%BC%89%20Windows%20%E9%9B%BB%E8%85%A6%E7%89%88%20%28.exe%29%20--%20%E4%B8%80%E9%8D%B5%E4%B8%8B%E8%BC%89-2ea44f?style=for-the-badge&logo=windows&logoColor=white" alt="一鍵直接下載 Windows 電腦版 iToriBridge-v2.1.5.exe" height="44"></a>
  &nbsp;
  <a href="https://apps.microsoft.com/detail/9MZNRDLFQ97M"><img src="https://img.shields.io/badge/Get%20it%20from-Microsoft%20Store-0078D4?style=for-the-badge&logo=microsoft&logoColor=white" alt="Get it from Microsoft Store" height="44"></a><br><br>
  <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.1.5.exe"><b>⬇️ 直接下載 iToriBridge-v2.1.5.exe（Windows 電腦版，約 67MB）— 點擊這裡</b></a><br>
  <sub>可選：主 iPhone 應用程式 <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.0.0.ipa">iToriBridge-v2.0.0.ipa</a> &nbsp;·&nbsp; 全部檔案：<a href="https://github.com/JensenKim1207/iToriBridge/releases/tag/v2.1.5">Releases v2.1.5</a> &nbsp;·&nbsp; 可選（外部連線用）：<a href="https://tailscale.com/download">下載 Tailscale</a></sub>
</p>

> [!CAUTION]
> <a id="required-2-steps"></a>
> ### 🚨 連線前必做的 2 個步驟
> **只要漏掉其中一步，iPhone 就無法連線。請在連線前務必先完成！**
>
> ### ✅ 第 1 步 — 在 Windows 電腦上安裝 Apple USB 驅動程式（必做）
> Windows 預設不包含 Apple 的 USB 驅動程式，若未安裝，iToriBridge 無法偵測透過 USB 連接的 iPhone。
>
> 以下兩者**任選其一**安裝即可：
> - **[Apple 裝置 App（Microsoft Store）](https://apps.microsoft.com/detail/9NP83LWLPZ9K)**
> - **[iTunes 64 位元直接下載（Apple 官方）](https://www.apple.com/itunes/download/win64)** &nbsp;·&nbsp; [iTunes 頁面（Apple 官方）](https://www.apple.com/itunes/)
>
> 安裝後請**重新插拔 USB 傳輸線**，iPhone 上出現「要信任這部電腦嗎？」時點 **信任**。
>
> ### ✅ 第 2 步 — 開啟 iPhone 開發者模式 + 在「隱私權與安全性」中配對（必做）
> 在 iPhone 上開啟 **設定 → 隱私權與安全性 → 開發者模式**，然後依照提示在 **隱私權與安全性** 中配對。
>
> <p align="center">
>   <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-zh-TW.mp4"><img src="https://img.shields.io/badge/%E2%96%B6%EF%B8%8F%20%E8%A7%80%E7%9C%8B%E9%85%8D%E5%B0%8D%E6%95%99%E5%AD%B8%E5%BD%B1%E7%89%87%20%28%E9%96%8B%E7%99%BC%E8%80%85%E6%A8%A1%E5%BC%8F%2B%E9%85%8D%E5%B0%8D%29-e11d48?style=for-the-badge&logo=apple&logoColor=white" alt="觀看 iPhone 開發者模式與配對影片 (繁體中文)" height="42"></a><br>
>   <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-zh-TW.mp4"><b>🎬 觀看繁體中文配對教學影片 (pairing-guide-zh-TW.mp4)</b></a><br>
>   <sub>其他語言：<a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-en.mp4">🇺🇸 English</a> · <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-ko.mp4">🇰🇷 한국어</a> · <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-ja.mp4">🇯🇵 日本語</a> · <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-zh-CN.mp4">🇨🇳 简体中文</a></sub>
> </p>
>
> 1. **開啟開發者模式：** 在 iPhone 開啟 **設定 → 隱私權與安全性 → 開發者模式** → 開啟並重新啟動。
> 2. **保持電腦配對視窗開啟：** 在電腦端點擊 **新副機配對**，並**保持該視窗開啟**（關閉則 iPhone 不會顯示）。
> 3. **在隱私權與安全性中配對：** 在 iPhone **設定 → 隱私權與安全性 → 開發者模式**（其他裝置）點擊 **`Pair with iToriBridge`** 並信任/輸入 PIN。

> [!NOTE]
> ### 🌍 v2.1.5 新功能 — 現已支援 33 種語言（含 RTL）！
> - **新增 21 種介面語言（共 33 種）：** 法語、德語、葡萄牙語、義大利語、阿拉伯語 (RTL)、印地語、印尼語、土耳其語、波蘭語、荷蘭語、馬來語、菲律賓語、烏克蘭語、波斯語 (RTL)、孟加拉語、瑞典語、捷克語、羅馬尼亞語、希臘語、匈牙利語、希伯來語 (RTL)，並自動偵測 Windows 系統語言。
> - **支援由右至左 (RTL) 版面：** 阿拉伯語、波斯語、希伯來語自動套用右對齊介面，同時保持 iPhone 畫面與 QR 碼不鏡像。
> - **更新視窗最佳化：** 不再顯示原始 HTML/Markdown 標籤，並依目前應用/系統語言清楚顯示更新內容。
>
> ### 🌍 v2.1.4 新功能 — 現已支援 12 種語言！
> - **新增 3 種介面語言：** **西班牙語 (Español)**、**俄語 (Русский)**、**泰語 (ภาษาไทย)**，現共支援 **12 種語言**（English · 한국어 · 日本語 · 简体中文 · 繁體中文 · Tiếng Việt · Eesti · မြန်မာ · Kiswahili · Español · Русский · ภาษาไทย）並自動偵測 Windows 系統語言（包括西班牙語、俄語和泰語 Windows）。
> - **一鍵自動更新：** 現有 `v2.1.3` 使用者啟動程式後即可透過更新彈窗一鍵升級。

> [!NOTE]
> ### 🌍 v2.1.3 新功能 — 現已支援 9 種語言！
> - **新增 4 種介面語言：** **越南語 (Tiếng Việt)**、**愛沙尼亞語 (Eesti)**、**緬甸語 (မြန်မာ)**、**史瓦希里語 (Kiswahili)**，現共支援 **9 種語言**並自動偵測 Windows 系統語言。
> - **一鍵自動更新：** 現有 `v2.1.2` 使用者啟動程式後即可透過更新彈窗一鍵升級。

> [!NOTE]
> ### ✨ v2.1.2 更新內容
> - **單台 USB / Wi-Fi 徽章與連線方式選擇：** 每台 iPhone 卡片清楚顯示 **USB**（藍色）/ **Wi-Fi**（綠色）徽章，支援依裝置選擇 **自動 (USB優先)**、**僅 USB** 或 **僅 Wi-Fi**，插入 USB 時自動從 Wi-Fi 切換至 USB。
> - **單台運作模式：** 每台 iPhone 可獨立即時切換 **效能**（1080p 最高畫質）、**速度**（720p，約 0.25 秒低延遲）、**穩定**（640p，畫面約 18 幀，2.5 秒緩衝，適合多台）模式，無需重新啟動。
> - **全選批次套用：** 勾選 2 台以上裝置（**全選**）時，點擊 **旋轉** 或更改 **連線方式/運作模式** 會一次套用到所有已勾選裝置。
> - **獨立彈出視窗：** 雙擊畫面標題列（或點擊 **↗**）即可彈出可自由縮放、支援 **F11 全螢幕** 的獨立視窗，主面板僅顯示 `<彈出視窗顯示中>`，避免重複算繪。
> - **介面與翻譯修正：** 修正 `AdapterTailscale` 等所有 5 語言缺失鍵，修正藍色啟用按鈕白字顯示、標題與「同步」徽章重疊及底部按鈕被裁切問題。

> - **電量與充電標記：** 卡片與畫面顯示電量百分比，充電或接上外部電源時顯示 **⚡**。約每 60 秒檢查一次。
> - **WASD 長按：** 按住 W/A/S/D、空白鍵或方向鍵時保持按下，支援斜向移動。
> - **畫面停止 5 秒自動恢復：** 串流中的手機 5 秒沒有畫面時，只重新連線該手機。再次停止時會拉長等待時間。
> - **重新連接：** 在手機卡片或手機畫面按右鍵，選擇 **重新連接**（順序：在獨立視窗中開啟、重新連接、重新命名、取消配對）。畫面上的 **↻** 與彈出視窗工具列也可以重新連接。在畫面按右鍵不會點到 iPhone。配對會保留。
> [!IMPORTANT]
> ### 🔓 100% 開源用戶端（可自行審查與建置）
> Windows **EXE** 與 iPhone **IPA** 的完整原始碼以 MIT 授權公開。您可以逐行閱讀，確認**沒有惡意軟體、間諜軟體或隱藏的資料收集**，也可以自行建置。
> - [`pc-client/`](pc-client/) — Windows 電腦手機牆原始碼 (C# / WPF)
> - [`ios-app/`](ios-app/) — iPhone App 原始碼 (SwiftUI)
> - [`native-engine/`](native-engine/) — 即時控制引擎 (Rust) 與預覽解碼器 (C)
> - [`BUILD.md`](BUILD.md) — 審查、建置以及核對發行檔案 SHA-256 的方法
> - [`LICENSE`](LICENSE) — MIT 授權

<p align="center">
  <img src="docs/images/01-hero-phoneboard-multisync.png" alt="Windows 電腦 iPhone 手機牆與同步控制" width="100%">
</p>

---

## 目錄

1. [概覽：主功能與可選附加功能](#1-概覽主功能與可選附加功能)
2. [5 秒快速註冊 · 為什麼要註冊？](#2-5-秒快速註冊--為什麼要註冊)
3. [主功能：安裝 Windows 電腦手機牆](#3-主功能安裝-windows-電腦手機牆)
4. [設定副 iPhone（注意開發者模式的順序！）](#4-設定副-iphone注意開發者模式的順序)
5. [電腦手機牆使用方法](#5-電腦手機牆使用方法)
6. [NEW 同步控制（一次操作已勾選的 iPhone）](#6-new-同步控制一次操作已勾選的-iphone)
7. [NEW 在另一台電腦上登入遠端控制](#7-new-在另一台電腦上登入遠端控制)
8. [可選附加功能 1：iPhone ↔ iPhone（同一 Wi-Fi）](#8-可選附加功能-1iphone--iphone同一-wi-fi)
9. [可選附加功能 2：外部 iPhone ↔ 家中/辦公室 iPhone（LTE / 5G）](#9-可選附加功能-2外部-iphone--家中辦公室-iphonelte--5g)
10. [故障排除 · 常見問題](#10-故障排除--常見問題)
11. [隱私與安全](#11-隱私與安全)

---

## 1. 概覽：主功能與可選附加功能

| 部分 | 功能 | 需要安裝 | Tailscale |
| --- | --- | --- | --- |
| **主功能：Windows 電腦手機牆** | 在電腦上即時監控副 iPhone、單獨控制、**同步控制**、**從另一台電腦遠端控制** | 電腦上安裝 **[`iToriBridge-v2.1.5.exe`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.1.5.exe)** | **不需要**（另一台電腦在外部網路時才需要） |
| **可選附加功能 1：iPhone ↔ iPhone** | 在同一 Wi-Fi 下用**主 iPhone** 控制副 iPhone | 主 iPhone 安裝 **[`iToriBridge-v2.0.0.ipa`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.0.0.ipa)** | **不需要** |
| **可選附加功能 2：外部 iPhone ↔ 家中/辦公室 iPhone** | 在外面（LTE / 5G、其他 Wi-Fi）用**主 iPhone** 控制家中或辦公室的副 iPhone | 主 iPhone 安裝 **`.ipa`** + 電腦和主 iPhone 安裝 **<a href="https://tailscale.com/download">Tailscale</a>** (<https://tailscale.com/download>) | **需要** |

- **只在電腦上使用時，一個 EXE 就夠了。** 不必安裝 `.ipa` 或 Tailscale。
- 附加功能是**可選的**，需要時再選擇使用。

<p align="center">
  <img src="docs/images/04-optional-addons-free-tier.png" alt="主功能電腦手機牆、可選附加功能 1 和 2、註冊後全部功能免費、最多 10 台和同步控制、無試用、不會自動轉為付費" width="100%">
</p>

---

## 2. 5 秒快速註冊 · 為什麼要註冊？

> ### ✅ 5 秒快速註冊
> - **無需信箱驗證。** 點擊註冊後即可馬上使用。
> - **任何信箱都可以**，臨時信箱（一次性信箱）也可以。
> - **密碼 8 位以上**即可。
> - **無需綁定信用卡。**

### 為什麼需要註冊？

1. **自動完成設定。** 在另一台電腦或主 iPhone 上用同一帳戶登入時，電腦的連線地址（IP 和埠）以及已連線的副 iPhone 列表會自動同步。**不需要手動輸入 IP 地址。**
2. **您的 iPhone 只屬於您的帳戶。** 已連線的副 iPhone 與您的帳戶綁定，同一網路中的其他人無法查看或控制它們。

### 費用說明

> - **沒有試用模式，也沒有 1 台限制。** 只需註冊（5 秒，可用臨時信箱），即可**免費使用全部功能：最多連線 10 台 iPhone、同步控制和另一台電腦遠端控制。**
> - **不會自動轉為付費會員。** 沒有隱藏費用，也不會要求信用卡資訊。

---

## 3. 主功能：安裝 Windows 電腦手機牆

<p align="center">
  <img src="docs/images/03-quick-setup-developer-mode.png" alt="3 步安裝與開發者模式順序說明" width="100%">
</p>

1. 在 [Releases](https://github.com/JensenKim1207/iToriBridge/releases) 頁面下載 **[`iToriBridge-v2.1.5.exe`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.1.5.exe)**。
2. 雙擊執行，無需安裝過程。（Windows 10 / 11，64 位）
3. 用 iToriBridge 帳戶**登入**或**快速註冊**。

> ### 💡 首次執行時如果出現“Windows 已保護你的電腦”
> 新程式可能會出現此確認視窗。按以下步驟即可執行：
>
> 1. 點擊 **更多資訊（More info）**。
> 2. 點擊 **仍要執行（Run anyway）**。

---

## 4. 設定副 iPhone（注意開發者模式的順序！）

> ### ⚠️ 最常見的設定障礙：找不到開發者模式！
> 一開始，iPhone 的 **設定 → 隱私與安全性** 最下方**不會顯示開發者模式**。
> 必須先用 USB 連線電腦，並在電腦程式中**先**點擊 **[+ 새 폰 페어링]（配對新手機）**，開發者模式選項才會出現。
>
> **順序：連線 USB → 先在電腦程式中點擊 [+ 새 폰 페어링 / 配對新手機] → 開啟 iPhone 設定 → 隱私與安全性 → 滾動到最下方 → 開發者模式出現了！→ 開啟並重啟**

### 4.1 配對副 iPhone（只需一次）

1. 用 **USB 線**將副 iPhone 連線到電腦。請解鎖副 iPhone。如果出現**“要信任此電腦嗎？”**，請點按**信任**。
2. 在電腦程式中開啟 **연결（連線）** 標籤，點擊 **[+ 새 폰 페어링]（配對新手機）**。← **這一步會讓開發者模式出現。**
3. **開啟開發者模式**（見下面 4.2）。
4. 副 iPhone 上出現這台電腦後選擇它，並輸入電腦上顯示的 **6 位數字**。
5. 副 iPhone 出現在**副 iPhone 列表**中，並顯示即時畫面。

配對**只需一次**。之後如果插著線，電腦會透過 USB 自動重新找到手機，否則透過同一 Wi-Fi 自動找到。

> **開發者映像檔**：遠端控制所需的開發者映像檔由 iToriBridge **自動準備**。如果顯示正在準備，請稍等並保持副 iPhone 解鎖。

#### 🎬 iPhone 詳細配對指南（影片教學）

#### ✅ 從安裝到首次連線一覽（6 步驟）

1. **安裝：** 用上方的下載按鈕下載 **`iToriBridge-v2.1.5.exe`** 並執行（不需安裝程序）。
2. **登入：** 用 iToriBridge 帳戶**登入**或快速註冊。
3. **新 iPhone 配對（保持開啟）：** 用 **USB** 連接副 iPhone，在**連線**分頁點擊 **[+ 새 폰 페어링]（新 iPhone 配對）**，並**保持視窗開啟，不要關閉。** ← 只有此視窗開啟時，iPhone 上才會顯示配對項目。
4. **iPhone 開發者模式：** 在 iPhone 上開啟 **設定 → 隱私權與安全性 → 最底部 → 開發者模式**（見下方 4.2）。
5. **6 位數字：** 在 iPhone 的**其他裝置**下點 **`Pair with iToriBridge`**，輸入電腦上顯示的 **6 位數字**。
6. **首次連線：** 副 iPhone 會自動加入清單。之後可透過 **USB** 或**同一 Wi-Fi** 直接連線。

> ### ⚠️ 必看提示：PC 端必須保持「新 iPhone 配對」視窗開啟！
> iPhone 的 **設定 → 隱私權與安全性 → 開發者模式 → 其他裝置** 中的 **`Pair with iToriBridge`** 項目，**只有在 PC 端配對視窗保持開啟時才會顯示**。
> 若關閉 PC 端的配對視窗，該連線項目會**立即消失**；重新開啟視窗即可再次出現。

- 🎥 **配對教學影片在本頁頂端的 [連線前必做的 2 個步驟](#required-2-steps) 中。**

**詳細步驟（前提：已開啟 iOS 開發者模式，且連線至同一 Wi-Fi 或 USB）：**
1. **先開啟 PC 配對視窗：** 在 Windows PC 版 iToriBridge 中點擊 **[+ 配對新手機]**，並**保持視窗開啟不要關閉**。
2. **開啟 iPhone 設定：** 在 iPhone 上開啟 **設定** 並向下捲動。
3. **進入開發者模式：** 點擊 **隱私權與安全性** → 捲動至**最底部** → 點擊 **開發者模式**（確認已開啟）。
4. **在其他裝置中選擇 PC：** 保持 PC 配對視窗開啟時，**其他裝置**下會顯示 **`Pair with iToriBridge ...`**，點擊它並在彈窗中確認配對。
5. **輸入 6 位數配對碼：** PC 視窗會顯示 **6 位數字**，請在 iPhone 上輸入相同的 6 位數代碼。
6. **配對完成！** 裝置將加入 **已配對的裝置** 並自動新增至 PC 手機面板，之後可透過 USB 或同一 Wi-Fi 自動連線。

### 4.2 開啟開發者模式

1. **先**完成上面的第 1～2 步（USB 連線 → **[+ 새 폰 페어링]**）。
2. 在副 iPhone 上開啟 **設定 → 隱私與安全性**，滾動到**最下方**。
3. 點按**開發者模式**並**開啟**。
4. iPhone 重啟後，解鎖並再次點按**開啟**。

### 4.3 副 iPhone 推薦設定

請在**每台副 iPhone** 上進行以下設定，讓遠端控制更穩定、更方便。

| # | 設定 | 位置 | 原因 |
| --- | --- | --- | --- |
| 1 | **開發者模式：開啟** | *設定 → 隱私與安全性 → 開發者模式*（按 4.2 的順序） | 遠端控制需要。 |
| 2 | **有線配件：允許** | *設定 → 隱私與安全性 → 有線配件* | 讓電腦透過 USB 連線時不必每次詢問。 |
| 3 | **輔助觸控（AssistiveTouch）：開啟** | *設定 → 輔助功能 → 觸控 → 輔助觸控* | 遠端觸控和游標操作更方便。**強烈建議開啟。** |
| 4 | **自動鎖定：永不** | *設定 → 顯示與亮度 → 自動鎖定 → 永不* | 副 iPhone 鎖定後遠端連線會斷開。請連線充電器。 |
| 5 | **始終顯示：開啟**（支援的機型） | *設定 → 顯示與亮度 → 始終顯示* | 讓螢幕保持可立即使用的狀態。 |
| 6 | **鍵盤：保留 iPhone 預設鍵盤** | *設定 → 通用 → 鍵盤* | iToriBridge 會自動切換虛擬鍵盤（見下文）。 |

### 鍵盤說明（自動切換）

副 iPhone 請保留 **iPhone 預設鍵盤**。iToriBridge 會自動切換，不需要按任何按鈕。

- **在電腦上輸入時**：虛擬鍵盤會自動連線。螢幕鍵盤會收起，可以看到更大的畫面。
- **在主 iPhone 上使用時**：虛擬鍵盤會自動斷開。副 iPhone 會顯示預設螢幕鍵盤，可以用觸控輸入。

---

## 5. 電腦手機牆使用方法

### 5.1 查看方式

- **多台同時查看（網格）**：並排查看多台副 iPhone 進行監控。
- **單台放大查看**：盡量放大顯示一台副 iPhone。
- 點擊手機畫面即可選中該手機，鍵盤和滑鼠輸入會傳送到選中的手機。
- 最大化視窗可以讓手機畫面顯示得更大。

### 5.2 下方按鈕（作用於選中的副 iPhone）

| 按鈕 | 作用 |
| --- | --- |
| **소리 크게（調高音量）** | 調高副 iPhone 的音量。 |
| **소리 작게（調低音量）** | 調低副 iPhone 的音量。 |
| **가로 보기（旋轉）** | 旋轉畫面：0° → -90° → +90° → 0°。 |

### 5.3 電腦鍵盤和滑鼠

請先點擊副 iPhone 的即時畫面，再使用鍵盤和滑鼠。

| 想要做的事 | 方法 |
| --- | --- |
| **點擊 / 拖動** | 點擊即時畫面，或按住並拖動。 |
| **滾動** | 將滑鼠游標放在手機畫面上，上下滾動**滑鼠滾輪**。 |
| **韓文/英文切換** | `Ctrl + Space`、`한/영` 鍵或 `Caps Lock` |
| **韓文雙子音和英文大寫** | 按住 `Shift` 輸入。 |
| **全選 / 複製 / 剪下 / 貼上 / 撤銷** | `Ctrl + A` / `Ctrl + C` / `Ctrl + X` / `Ctrl + V` / `Ctrl + Z` |

電腦快捷鍵會作為 iPhone 上相同功能的 `Command` 快捷鍵傳送。

### 5.4 背景執行

- 最小化視窗或關閉到系統匣（時鐘旁的小圖示區域）後，iToriBridge 仍會繼續執行並保持連線。
- 要從**另一台電腦遠端控制**或用**主 iPhone** 連線，這台電腦必須開機並執行 iToriBridge。
- 要完全結束，請右鍵點擊系統匣圖示並選擇 **종료（結束）**。

---

## 6. NEW 同步控制（一次操作已勾選的 iPhone）

<p align="center">
  <img src="docs/images/01-hero-phoneboard-multisync.png" alt="已勾選 iPhone 的同步控制" width="100%">
</p>

開啟**同步控制**後，在一台已勾選的 iPhone 上點擊、滑動或輸入時，**所有已勾選的 iPhone 都會在相同位置做相同的操作**。適合在多台手機上同時玩遊戲或做重複操作。

1. 在**多台同時查看（網格）** 中，勾選要一起操作的 iPhone 的**核取方塊**。
2. 開啟上方的**同步控制（동시 제어）**。
3. 在其中一台已勾選的 iPhone 上**點擊 · 滑動 · 鍵盤輸入**。
4. 所有已勾選的 iPhone 都會在**相同位置**做相同的操作。
5. 用完後關閉**同步控制**。未勾選的 iPhone 不受影響。

> **注意**：所有註冊帳戶都可以免費連線最多 **10 台**副 iPhone 並使用同步控制，沒有試用模式。為了讓相同操作落在正確位置，已勾選的 iPhone 應顯示相同的畫面佈局（相同的應用和按鈕位置）。

---

## 7. NEW 在另一台電腦上登入遠端控制

<p align="center">
  <img src="docs/images/02-remote-pc-and-keyboard.png" alt="在另一台電腦上用同一帳戶登入遠端控制，電腦鍵盤與滑鼠滾輪" width="100%">
</p>

如果連線副 iPhone 的**主電腦**處於開機狀態並執行著 iToriBridge，您可以在**另一台電腦**上用同一帳戶登入，查看並控制副 iPhone。

1. 保持**主電腦**（連線副 iPhone 的電腦）開機，執行 iToriBridge 並登入。最小化或放到系統匣也可以。
2. 在**另一台電腦**上下載並執行 [`iToriBridge-v2.1.5.exe`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.1.5.exe)。
3. 用與主電腦**相同的 iToriBridge 帳戶**登入。
4. 連線到主電腦的副 iPhone 會自動出現，不需要手動輸入 IP 地址。
5. 在另一台電腦上也可以用滑鼠和鍵盤控制，並使用同步控制。

- 如果另一台電腦與主電腦在**同一網路**（同一家庭或辦公室），不需要 Tailscale。
- 如果另一台電腦在**外面**（其他網路），請在主電腦和另一台電腦**兩台都**安裝 **Tailscale**，並用同一 Tailscale 帳戶登入。 (<https://tailscale.com/download>)

---

## 8. 可選附加功能 1：iPhone ↔ iPhone（同一 Wi-Fi）

只有想用**主 iPhone** 查看和控制副 iPhone 時才需要。只使用電腦手機牆時不需要。

> **請注意**
> - [`iToriBridge-v2.0.0.ipa`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.0.0.ipa) 是**未簽名的應用**，無法直接從 App Store 安裝。需要用 **Feather、AltStore、SideStore** 等側載應用安裝。
> - 此 `.ipa` 只能安裝在 **iOS 27.0 或更高版本**的 iPhone 上。iOS 26 及以下無法安裝。
> - 主電腦必須開機並執行 iToriBridge。

### 8.1 安裝 .ipa（側載）

1. 在**主 iPhone** 上安裝側載應用（例如 **Feather**、**AltStore** 或 **SideStore**）。
2. 在 [Releases](https://github.com/JensenKim1207/iToriBridge/releases) 頁面將 [`iToriBridge-v2.0.0.ipa`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.0.0.ipa) 下載到主 iPhone（Safari 或“檔案”應用）。
3. 在側載應用中開啟 `.ipa` 並點按**安裝**。各側載應用的介面略有不同，請按該應用的說明完成簽名和安裝。
4. 如果安裝後的應用無法開啟，請按側載應用的說明檢查**開發者信任**設定。
5. 首次開啟 iToriBridge 時如果詢問是否允許使用**區域網路**，請點按**允許**。

### 8.2 從主 iPhone 連線

1. 將主 iPhone 連線到與電腦**相同的 Wi-Fi**。
2. 在主 iPhone 上開啟 iToriBridge，用與電腦**相同的帳戶**登入。
3. 副 iPhone 會自動出現在 **PC에서 페어링된 내 아이폰（在電腦上配對的我的 iPhone）** 下方。點按旁邊的 **접속（連線）**。
4. 如果列表中沒有電腦，請開啟 **고급 · 직접 주소 입력（進階 · 直接輸入地址）**，輸入電腦上顯示的 **아이폰 입력 주소（iPhone 輸入地址）**。也可以使用電腦上的 **QR 보기（查看QR Code）**。
5. **點按**即觸控，**拖動**即滑動。點按右側的 **≡** 按鈕可開啟 **返回 · 主螢幕 · 鎖定 · 音量 · 旋轉 · 鍵盤輸入** 選單。

主 iPhone 上不需要配對。配對只在電腦上進行。

---

## 9. 可選附加功能 2：外部 iPhone ↔ 家中/辦公室 iPhone（LTE / 5G）

只有想在外面（LTE / 5G、其他 Wi-Fi）用主 iPhone 控制家中或辦公室的副 iPhone 時才需要。

1. 按[附加功能 1](#8-可選附加功能-1iphone--iphone同一-wi-fi) 在主 iPhone 上安裝 **`.ipa`**。
2. 在**主電腦**上安裝 Tailscale：<https://tailscale.com/download> → 安裝 → 登入 → 確認 **Connected**。
3. 在**主 iPhone** 的 App Store 安裝 **Tailscale**，用與電腦**相同的 Tailscale 帳戶**登入。如果詢問是否允許新增 VPN 設定，請允許，並**開啟** Tailscale。
4. 在外面時，確認主 iPhone 和電腦都已開啟 Tailscale，然後像平時一樣用相同的 iToriBridge 帳戶登入並連線。

- **副 iPhone 不需要 Tailscale。** 副 iPhone 只要連線到電腦（USB 或同一 Wi-Fi）即可。
- 開啟 Tailscale 後如果主 iPhone 無法上網，請在 **Tailscale → 帳戶圖示 → DNS Settings** 中關閉 **"Use Tailscale DNS"**。

---

## 10. 故障排除 · 常見問題

| 問題 | 請嘗試 |
| --- | --- |
| **設定中沒有顯示開發者模式** | 用 **USB** 將副 iPhone 連線到電腦，並**先**在電腦程式中點擊 **[+ 새 폰 페어링]（配對新手機）**。然後查看 **設定 → 隱私與安全性 → 最下方**。參見[第 4 節](#4-設定副-iphone注意開發者模式的順序)。 |
| 執行 EXE 時出現“Windows 已保護你的電腦” | 點擊 **更多資訊** → **仍要執行**。 |
| 配對無法開始 | 首次配對時，請用 **USB** 將副 iPhone 連線到電腦。解鎖手機，如有詢問請點按**信任**。 |
| 副 iPhone 畫面黑畫面或卡住 | 解鎖副 iPhone。確認**自動鎖定**為**永不**。 |
| 只有一台副 iPhone 無法觸控 | 確認該副 iPhone 的**開發者模式**和**輔助觸控**已開啟。 |
| 同步控制在部分手機上點到了其他位置 | 確認已勾選的 iPhone 畫面佈局和方向（直向/橫向）相同。 |
| 另一台電腦上看不到副 iPhone | 確認主電腦已開機、iToriBridge 正在執行並已登入，且另一台電腦用**相同帳戶**登入。如果在外面，兩台電腦都需要開啟 Tailscale。 |
| `.ipa` 無法安裝 | 確認主 iPhone 為 **iOS 27.0 或更高版本**。它是未簽名應用，需要側載應用。 |
| 在外面主 iPhone 找不到電腦 | 確認電腦和主 iPhone **都**已開啟 Tailscale，並且是**相同的 Tailscale 帳戶**。 |
| “離線 · 電腦程式未執行” | 開啟主電腦上的程式並登入。 |
| 手機列表顯示超出允許數量 | 註冊帳戶最多可以連線 10 台副 iPhone。如果連線超過 10 台，請斷開其中一台。 |
| 韓文/英文切換或 `Shift` 不起作用 | 點擊一次即時畫面選中手機後再試。 |

---

## 11. 隱私與安全

- 畫面和觸控資料在您的電腦與裝置之間直接傳輸。帳戶伺服器用於登入和可用數量確認。
- 已連線的副 iPhone 與登入的帳戶綁定，其他帳戶的使用者無法查看。
- 登入資訊在電腦上受保護儲存，在主 iPhone 上儲存在 iOS 鑰匙圈中。
- 從外面連線時使用 Tailscale 的加密連線。
- 管理員可以封鎖帳戶。被封鎖的帳戶會被登出，遠端連線也會結束。

> 本倉庫只包含釋出檔案和說明文件。

---

## 作者

由 **Jensen Kim** 製作。

Copyright (c) 2026 Jensen Kim. All rights reserved.
