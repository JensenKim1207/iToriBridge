<p align="center">
  <img src="docs/images/icon.png" width="112" alt="iToriBridge 图标">
</p>

<h1 align="center">iToriBridge v2.1.5 · iPhone 手机看板（폰보드）</h1>

<p align="center">
  在 Windows 电脑上<b>只安装 EXE</b>，即可把它变成 <b>iPhone 手机看板</b>：<br>
  在一个画面中对多台备用 iPhone（副 iPhone）进行<b>实时监控 · 单独控制 · 同步控制</b>。
</p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ko.md">한국어</a> | <a href="README.ja.md">日本語</a> | <a href="README.zh-CN.md">简体中文</a> | <a href="README.zh-TW.md">繁體中文</a>
</p>

<p align="center">
  <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.1.5.exe"><img src="https://img.shields.io/badge/%E4%B8%8B%E8%BD%BD%20Windows%20%E7%94%B5%E8%84%91%E7%89%88%20%28.exe%29%20--%20%E4%B8%80%E9%94%AE%E4%B8%8B%E8%BD%BD-2ea44f?style=for-the-badge&logo=windows&logoColor=white" alt="一键直接下载 Windows 电脑版 iToriBridge-v2.1.5.exe" height="44"></a>
  &nbsp;
  <a href="https://apps.microsoft.com/detail/9MZNRDLFQ97M"><img src="https://img.shields.io/badge/Get%20it%20from-Microsoft%20Store-0078D4?style=for-the-badge&logo=microsoft&logoColor=white" alt="Get it from Microsoft Store" height="44"></a><br><br>
  <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.1.5.exe"><b>⬇️ 直接下载 iToriBridge-v2.1.5.exe（Windows 电脑版，约 67MB）— 点击这里</b></a><br>
  <sub>可选：主 iPhone 应用 <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.0.0.ipa">iToriBridge-v2.0.0.ipa</a> &nbsp;·&nbsp; 全部文件：<a href="https://github.com/JensenKim1207/iToriBridge/releases/tag/v2.1.5">Releases v2.1.5</a> &nbsp;·&nbsp; 可选（外部连接用）：<a href="https://tailscale.com/download">下载 Tailscale</a></sub>
</p>

> [!CAUTION]
> <a id="required-2-steps"></a>
> ### 🚨 连接前必做的 2 个步骤
> **只要漏掉其中一步，iPhone 就无法连接。请在连接前务必先完成！**
>
> ### ✅ 第 1 步 — 在 Windows 电脑上安装 Apple USB 驱动程序（必做）
> Windows 默认不包含 Apple 的 USB 驱动程序，如果不安装，iToriBridge 无法识别通过 USB 连接的 iPhone。
>
> 以下两者**任选其一**安装即可：
> - **[Apple 设备应用（Microsoft Store）](https://apps.microsoft.com/detail/9NP83LWLPZ9K)**
> - **[iTunes 64 位直接下载（Apple 官方）](https://www.apple.com/itunes/download/win64)** &nbsp;·&nbsp; [iTunes 页面（Apple 官方）](https://www.apple.com/itunes/)
>
> 安装后请**重新插拔 USB 数据线**，iPhone 上出现“要信任此电脑吗？”时点 **信任**。
>
> ### ✅ 第 2 步 — 开启 iPhone 开发者模式 + 在“隐私与安全性”中配对（必做）
> 在 iPhone 上开启 **设置 → 隐私与安全性 → 开发者模式**，然后按提示在 **隐私与安全性** 中配对。
>
> <p align="center">
>   <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-zh-CN.mp4"><img src="https://img.shields.io/badge/%E2%96%B6%EF%B8%8F%20%E8%A7%82%E7%9C%8B%E9%85%8D%E5%AF%B9%E6%95%99%E7%A8%8B%E8%A7%86%E9%A2%91%20%28%E5%BC%80%E5%8F%91%E8%80%85%E6%A8%A1%E5%BC%8F%2B%E9%85%8D%E5%AF%B9%29-e11d48?style=for-the-badge&logo=apple&logoColor=white" alt="观看 iPhone 开发者模式与配对视频 (简体中文)" height="42"></a><br>
>   <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-zh-CN.mp4"><b>🎬 观看简体中文配对教程视频 (pairing-guide-zh-CN.mp4)</b></a><br>
>   <sub>其他语言：<a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-en.mp4">🇺🇸 English</a> · <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-ko.mp4">🇰🇷 한국어</a> · <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-ja.mp4">🇯🇵 日本語</a> · <a href="https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.2/pairing-guide-zh-TW.mp4">🇹🇼 繁體中文</a></sub>
> </p>
>
> 1. **开启开发者模式：** 在 iPhone 打开 **设置 → 隐私与安全性 → 开发者模式** → 开启并重启。
> 2. **保持电脑配对窗口打开：** 在电脑端点击 **新副机配对**，并**保持该窗口打开**（关闭则 iPhone 不会显示）。
> 3. **在隐私与安全性中配对：** 在 iPhone **设置 → 隐私与安全性 → 开发者模式**（其他设备）点击 **`Pair with iToriBridge`** 并信任/输入 PIN。

> [!NOTE]
> ### 🌍 v2.1.5 新功能 — 现已支持 33 种语言（含 RTL）！
> - **新增 21 种界面语言（共 33 种）：** 法语、德语、葡萄牙语、意大利语、阿拉伯语 (RTL)、印地语、印度尼西亚语、土耳其语、波兰语、荷兰语、马来语、菲律宾语、乌克兰语、波斯语 (RTL)、孟加拉语、瑞典语、捷克语、罗马尼亚语、希腊语、匈牙利语、希伯来语 (RTL)，并自动检测 Windows 系统语言。
> - **支持从右到左 (RTL) 布局：** 阿拉伯语、波斯语、希伯来语自动适配右对齐界面，同时保持 iPhone 画面与二维码不镜像。
> - **更新弹窗优化：** 彻底去除原始 HTML/Markdown 标签，并根据当前应用/系统语言清晰显示更新说明。
>
> ### 🌍 v2.1.4 新功能 — 现已支持 12 种语言！
> - **新增 3 种界面语言：** **西班牙语 (Español)**、**俄语 (Русский)**、**泰语 (ภาษาไทย)**，现共支持 **12 种语言**（English · 한국어 · 日本語 · 简体中文 · 繁體中文 · Tiếng Việt · Eesti · မြန်မာ · Kiswahili · Español · Русский · ภาษาไทย）并自动匹配 Windows 系统语言（包括西班牙语、俄语和泰语 Windows）。
> - **一键自动更新：** 现有 `v2.1.3` 用户启动程序后即可通过更新弹窗一键升级。

> [!NOTE]
> ### 🌍 v2.1.3 新功能 — 现已支持 9 种语言！
> - **新增 4 种界面语言：** **越南语 (Tiếng Việt)**、**爱沙尼亚语 (Eesti)**、**缅甸语 (မြန်မာ)**、**斯瓦希里语 (Kiswahili)**，现共支持 **9 种语言**并自动匹配 Windows 系统语言。
> - **一键自动更新：** 现有 `v2.1.2` 用户启动程序后即可通过更新弹窗一键升级。

> [!NOTE]
> ### ✨ v2.1.2 更新内容
> - **单台 USB / Wi-Fi 徽章与连接方式选择：** 每台 iPhone 卡片清晰显示 **USB**（蓝色）/ **Wi-Fi**（绿色）徽章，支持按设备选择 **自动 (USB优先)**、**仅 USB** 或 **仅 Wi-Fi**，插入 USB 时自动从 Wi-Fi 切换至 USB。
> - **单台运行模式：** 每台 iPhone 可独立实时切换 **性能**（1080p 最高画质）、**速度**（720p，约 0.25 秒低延迟）、**稳定**（640p，画面约 18 帧，2.5 秒缓冲，适合多台）模式，无需重启。
> - **全选批量应用：** 勾选 2 台及以上设备（**全选**）时，点击 **旋转** 或更改 **连接方式/运行模式** 会一次性应用到所有已勾选设备。
> - **独立弹出窗口：** 双击画面标题栏（或点击 **↗**）即可弹出可自由缩放、支持 **F11 全屏** 的独立窗口，主面板仅显示 `<弹出窗口显示中>`，避免重复渲染。
> - **界面与翻译修复：** 修复 `AdapterTailscale` 等所有 5 语言缺失键，修复蓝色激活按钮白字显示、标题与「同步」徽章重叠及底部按钮被裁切问题。

> - **电量与充电标记：** 卡片和画面显示电量百分比，充电或接入外部电源时显示 **⚡**。约每 60 秒检查一次。
> - **WASD 长按：** 按住 W/A/S/D、空格或方向键时保持按下，支持斜向移动。
> - **画面停止 5 秒自动恢复：** 正在传输的手机 5 秒没有画面时，仅重新连接该手机。再次停止时会延长等待时间。
> - **重新连接：** 右键点击手机卡片或手机画面，选择 **重新连接**（顺序：在独立窗口中打开、重新连接、重命名、取消配对）。画面上的 **↻** 和弹出窗口工具栏也可以重新连接。右键点击画面不会点到 iPhone。配对会保留。
> [!IMPORTANT]
> ### 🔓 100% 开源客户端（可自行审查与构建）
> Windows **EXE** 和 iPhone **IPA** 的完整源代码以 MIT 许可证公开。您可以逐行阅读，确认**没有恶意软件、间谍软件或隐藏的数据收集**，也可以自行构建。
> - [`pc-client/`](pc-client/) — Windows 电脑手机看板源代码 (C# / WPF)
> - [`ios-app/`](ios-app/) — iPhone 应用源代码 (SwiftUI)
> - [`native-engine/`](native-engine/) — 实时控制引擎 (Rust) 与预览解码器 (C)
> - [`BUILD.md`](BUILD.md) — 审查、构建以及核对发布文件 SHA-256 的方法
> - [`LICENSE`](LICENSE) — MIT 许可证

<p align="center">
  <img src="docs/images/01-hero-phoneboard-multisync.png" alt="Windows 电脑 iPhone 手机看板与同步控制" width="100%">
</p>

---

## 目录

1. [概览：主功能与可选附加功能](#1-概览主功能与可选附加功能)
2. [5 秒快速注册 · 为什么要注册？](#2-5-秒快速注册--为什么要注册)
3. [主功能：安装 Windows 电脑手机看板](#3-主功能安装-windows-电脑手机看板)
4. [设置副 iPhone（注意开发者模式的顺序！）](#4-设置副-iphone注意开发者模式的顺序)
5. [电脑手机看板使用方法](#5-电脑手机看板使用方法)
6. [NEW 同步控制（一次操作已勾选的 iPhone）](#6-new-同步控制一次操作已勾选的-iphone)
7. [NEW 在另一台电脑上登录远程控制](#7-new-在另一台电脑上登录远程控制)
8. [可选附加功能 1：iPhone ↔ iPhone（同一 Wi-Fi）](#8-可选附加功能-1iphone--iphone同一-wi-fi)
9. [可选附加功能 2：外部 iPhone ↔ 家中/办公室 iPhone（LTE / 5G）](#9-可选附加功能-2外部-iphone--家中办公室-iphonelte--5g)
10. [故障排除 · 常见问题](#10-故障排除--常见问题)
11. [隐私与安全](#11-隐私与安全)

---

## 1. 概览：主功能与可选附加功能

| 部分 | 功能 | 需要安装 | Tailscale |
| --- | --- | --- | --- |
| **主功能：Windows 电脑手机看板** | 在电脑上实时监控副 iPhone、单独控制、**同步控制**、**从另一台电脑远程控制** | 电脑上安装 **[`iToriBridge-v2.1.5.exe`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.1.5.exe)** | **不需要**（另一台电脑在外部网络时才需要） |
| **可选附加功能 1：iPhone ↔ iPhone** | 在同一 Wi-Fi 下用**主 iPhone** 控制副 iPhone | 主 iPhone 安装 **[`iToriBridge-v2.0.0.ipa`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.0.0.ipa)** | **不需要** |
| **可选附加功能 2：外部 iPhone ↔ 家中/办公室 iPhone** | 在外面（LTE / 5G、其他 Wi-Fi）用**主 iPhone** 控制家中或办公室的副 iPhone | 主 iPhone 安装 **`.ipa`** + 电脑和主 iPhone 安装 **<a href="https://tailscale.com/download">Tailscale</a>** (<https://tailscale.com/download>) | **需要** |

- **只在电脑上使用时，一个 EXE 就够了。** 不必安装 `.ipa` 或 Tailscale。
- 附加功能是**可选的**，需要时再选择使用。

<p align="center">
  <img src="docs/images/04-optional-addons-free-tier.png" alt="主功能电脑手机看板、可选附加功能 1 和 2、注册后全部功能免费、最多 10 台和同步控制、无试用、不会自动转为付费" width="100%">
</p>

---

## 2. 5 秒快速注册 · 为什么要注册？

> ### ✅ 5 秒快速注册
> - **无需邮箱验证。** 点击注册后即可马上使用。
> - **任何邮箱都可以**，临时邮箱（一次性邮箱）也可以。
> - **密码 8 位以上**即可。
> - **无需绑定信用卡。**

### 为什么需要注册？

1. **自动完成设置。** 在另一台电脑或主 iPhone 上用同一账户登录时，电脑的连接地址（IP 和端口）以及已连接的副 iPhone 列表会自动同步。**不需要手动输入 IP 地址。**
2. **您的 iPhone 只属于您的账户。** 已连接的副 iPhone 与您的账户绑定，同一网络中的其他人无法查看或控制它们。

### 费用说明

> - **没有试用模式，也没有 1 台限制。** 只需注册（5 秒，可用临时邮箱），即可**免费使用全部功能：最多连接 10 台 iPhone、同步控制和另一台电脑远程控制。**
> - **不会自动转为付费会员。** 没有隐藏费用，也不会要求信用卡信息。

---

## 3. 主功能：安装 Windows 电脑手机看板

<p align="center">
  <img src="docs/images/03-quick-setup-developer-mode.png" alt="3 步安装与开发者模式顺序说明" width="100%">
</p>

1. 在 [Releases](https://github.com/JensenKim1207/iToriBridge/releases) 页面下载 **[`iToriBridge-v2.1.5.exe`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.1.5.exe)**。
2. 双击运行，无需安装过程。（Windows 10 / 11，64 位）
3. 用 iToriBridge 账户**登录**或**快速注册**。

> ### 💡 首次运行时如果出现“Windows 已保护你的电脑”
> 新程序可能会出现此确认窗口。按以下步骤即可运行：
>
> 1. 点击 **更多信息（More info）**。
> 2. 点击 **仍要运行（Run anyway）**。

---

## 4. 设置副 iPhone（注意开发者模式的顺序！）

> ### ⚠️ 最常见的设置障碍：找不到开发者模式！
> 一开始，iPhone 的 **设置 → 隐私与安全性** 最下方**不会显示开发者模式**。
> 必须先用 USB 连接电脑，并在电脑程序中**先**点击 **[+ 새 폰 페어링]（配对新手机）**，开发者模式选项才会出现。
>
> **顺序：连接 USB → 先在电脑程序中点击 [+ 새 폰 페어링 / 配对新手机] → 打开 iPhone 设置 → 隐私与安全性 → 滚动到最下方 → 开发者模式出现了！→ 打开并重启**

### 4.1 配对副 iPhone（只需一次）

1. 用 **USB 线**将副 iPhone 连接到电脑。请解锁副 iPhone。如果出现**“要信任此电脑吗？”**，请点按**信任**。
2. 在电脑程序中打开 **연결（连接）** 标签，点击 **[+ 새 폰 페어링]（配对新手机）**。← **这一步会让开发者模式出现。**
3. **打开开发者模式**（见下面 4.2）。
4. 副 iPhone 上出现这台电脑后选择它，并输入电脑上显示的 **6 位数字**。
5. 副 iPhone 出现在**副 iPhone 列表**中，并显示实时画面。

配对**只需一次**。之后如果插着线，电脑会通过 USB 自动重新找到手机，否则通过同一 Wi-Fi 自动找到。

> **开发者镜像**：远程控制所需的开发者镜像由 iToriBridge **自动准备**。如果显示正在准备，请稍等并保持副 iPhone 解锁。

#### 🎬 iPhone 详细配对指南（视频教程）

#### ✅ 从安装到首次连接一览（6 步）

1. **安装：** 用上方的下载按钮下载 **`iToriBridge-v2.1.5.exe`** 并运行（无需安装过程）。
2. **登录：** 用 iToriBridge 账户**登录**或快速注册。
3. **新 iPhone 配对（保持打开）：** 用 **USB** 连接副 iPhone，在**连接**标签页点击 **[+ 새 폰 페어링]（新 iPhone 配对）**，并**保持窗口打开，不要关闭。** ← 只有此窗口打开时，iPhone 上才会显示配对项。
4. **iPhone 开发者模式：** 在 iPhone 上打开 **设置 → 隐私与安全性 → 最底部 → 开发者模式**（见下方 4.2）。
5. **6 位数字：** 在 iPhone 的**其他设备**下点 **`Pair with iToriBridge`**，输入电脑上显示的 **6 位数字**。
6. **首次连接：** 副 iPhone 会自动加入列表。之后可通过 **USB** 或**同一 Wi-Fi** 直接连接。

> ### ⚠️ 必看提示：PC 端必须保持「新 iPhone 配对」窗口开启！
> iPhone 的 **设置 → 隐私与安全性 → 开发者模式 → 其他设备** 中的 **`Pair with iToriBridge`** 选项，**只有在 PC 端配对窗口处于打开状态时才会显示**。
> 若关闭 PC 端的配对窗口，该连接项会**立刻消失**；重新打开窗口即可再次出现。

- 🎥 **配对教程视频在本页顶部的 [连接前必做的 2 个步骤](#required-2-steps) 中。**

**详细步骤（前提：已开启 iOS 开发者模式，且连接同一 Wi-Fi 或 USB）：**
1. **先打开 PC 配对窗口：** 在 Windows PC 版 iToriBridge 中点击 **[+ 配对新手机]**，并**保持窗口开启不要关闭**。
2. **打开 iPhone 设置：** 在 iPhone 上打开 **设置** 并向下滚动。
3. **进入开发者模式：** 点击 **隐私与安全性** → 滚动到**最底部** → 点击 **开发者模式**（确保已开启）。
4. **在其他设备中选择 PC：** 保持 PC 配对窗口开启时，**其他设备**下会出现 **`Pair with iToriBridge ...`**，点击它并在弹窗中确认配对。
5. **输入 6 位配对码：** PC 窗口会显示 **6 位数字**，在 iPhone 上输入相同的 6 位代码。
6. **配对完成！** 设备将加入 **已配对设备** 并自动添加到 PC 手机面板，之后可通过 USB 或同一 Wi-Fi 自动连接。

### 4.2 打开开发者模式

1. **先**完成上面的第 1～2 步（USB 连接 → **[+ 새 폰 페어링]**）。
2. 在副 iPhone 上打开 **设置 → 隐私与安全性**，滚动到**最下方**。
3. 点按**开发者模式**并**打开**。
4. iPhone 重启后，解锁并再次点按**打开**。

### 4.3 副 iPhone 推荐设置

请在**每台副 iPhone** 上进行以下设置，让远程控制更稳定、更方便。

| # | 设置 | 位置 | 原因 |
| --- | --- | --- | --- |
| 1 | **开发者模式：打开** | *设置 → 隐私与安全性 → 开发者模式*（按 4.2 的顺序） | 远程控制需要。 |
| 2 | **有线配件：允许** | *设置 → 隐私与安全性 → 有线配件* | 让电脑通过 USB 连接时不必每次询问。 |
| 3 | **辅助触控（AssistiveTouch）：打开** | *设置 → 辅助功能 → 触控 → 辅助触控* | 远程触控和指针操作更方便。**强烈建议打开。** |
| 4 | **自动锁定：永不** | *设置 → 显示与亮度 → 自动锁定 → 永不* | 副 iPhone 锁定后远程连接会断开。请连接充电器。 |
| 5 | **始终显示：打开**（支持的机型） | *设置 → 显示与亮度 → 始终显示* | 让屏幕保持可立即使用的状态。 |
| 6 | **键盘：保留 iPhone 默认键盘** | *设置 → 通用 → 键盘* | iToriBridge 会自动切换虚拟键盘（见下文）。 |

### 键盘说明（自动切换）

副 iPhone 请保留 **iPhone 默认键盘**。iToriBridge 会自动切换，不需要按任何按钮。

- **在电脑上输入时**：虚拟键盘会自动连接。屏幕键盘会收起，可以看到更大的画面。
- **在主 iPhone 上使用时**：虚拟键盘会自动断开。副 iPhone 会显示默认屏幕键盘，可以用触控输入。

---

## 5. 电脑手机看板使用方法

### 5.1 查看方式

- **多台同时查看（网格）**：并排查看多台副 iPhone 进行监控。
- **单台放大查看**：尽量放大显示一台副 iPhone。
- 点击手机画面即可选中该手机，键盘和鼠标输入会发送到选中的手机。
- 最大化窗口可以让手机画面显示得更大。

### 5.2 下方按钮（作用于选中的副 iPhone）

| 按钮 | 作用 |
| --- | --- |
| **소리 크게（调高音量）** | 调高副 iPhone 的音量。 |
| **소리 작게（调低音量）** | 调低副 iPhone 的音量。 |
| **가로 보기（旋转）** | 旋转画面：0° → -90° → +90° → 0°。 |

### 5.3 电脑键盘和鼠标

请先点击副 iPhone 的实时画面，再使用键盘和鼠标。

| 想要做的事 | 方法 |
| --- | --- |
| **点击 / 拖动** | 点击实时画面，或按住并拖动。 |
| **滚动** | 将鼠标指针放在手机画面上，上下滚动**鼠标滚轮**。 |
| **韩文/英文切换** | `Ctrl + Space`、`한/영` 键或 `Caps Lock` |
| **韩文双辅音和英文大写** | 按住 `Shift` 输入。 |
| **全选 / 复制 / 剪切 / 粘贴 / 撤销** | `Ctrl + A` / `Ctrl + C` / `Ctrl + X` / `Ctrl + V` / `Ctrl + Z` |

电脑快捷键会作为 iPhone 上相同功能的 `Command` 快捷键发送。

### 5.4 后台运行

- 最小化窗口或关闭到托盘（时钟旁的小图标区域）后，iToriBridge 仍会继续运行并保持连接。
- 要从**另一台电脑远程控制**或用**主 iPhone** 连接，这台电脑必须开机并运行 iToriBridge。
- 要完全退出，请右键点击托盘图标并选择 **종료（退出）**。

---

## 6. NEW 同步控制（一次操作已勾选的 iPhone）

<p align="center">
  <img src="docs/images/01-hero-phoneboard-multisync.png" alt="已勾选 iPhone 的同步控制" width="100%">
</p>

打开**同步控制**后，在一台已勾选的 iPhone 上点击、滑动或输入时，**所有已勾选的 iPhone 都会在相同位置做相同的操作**。适合在多台手机上同时玩游戏或做重复操作。

1. 在**多台同时查看（网格）** 中，勾选要一起操作的 iPhone 的**复选框**。
2. 打开上方的**同步控制（동시 제어）**。
3. 在其中一台已勾选的 iPhone 上**点击 · 滑动 · 键盘输入**。
4. 所有已勾选的 iPhone 都会在**相同位置**做相同的操作。
5. 用完后关闭**同步控制**。未勾选的 iPhone 不受影响。

> **注意**：所有注册账户都可以免费连接最多 **10 台**副 iPhone 并使用同步控制，没有试用模式。为了让相同操作落在正确位置，已勾选的 iPhone 应显示相同的画面布局（相同的应用和按钮位置）。

---

## 7. NEW 在另一台电脑上登录远程控制

<p align="center">
  <img src="docs/images/02-remote-pc-and-keyboard.png" alt="在另一台电脑上用同一账户登录远程控制，电脑键盘与鼠标滚轮" width="100%">
</p>

如果连接副 iPhone 的**主电脑**处于开机状态并运行着 iToriBridge，您可以在**另一台电脑**上用同一账户登录，查看并控制副 iPhone。

1. 保持**主电脑**（连接副 iPhone 的电脑）开机，运行 iToriBridge 并登录。最小化或放到托盘也可以。
2. 在**另一台电脑**上下载并运行 [`iToriBridge-v2.1.5.exe`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.1.5.exe)。
3. 用与主电脑**相同的 iToriBridge 账户**登录。
4. 连接到主电脑的副 iPhone 会自动出现，不需要手动输入 IP 地址。
5. 在另一台电脑上也可以用鼠标和键盘控制，并使用同步控制。

- 如果另一台电脑与主电脑在**同一网络**（同一家庭或办公室），不需要 Tailscale。
- 如果另一台电脑在**外面**（其他网络），请在主电脑和另一台电脑**两台都**安装 **Tailscale**，并用同一 Tailscale 账户登录。 (<https://tailscale.com/download>)

---

## 8. 可选附加功能 1：iPhone ↔ iPhone（同一 Wi-Fi）

只有想用**主 iPhone** 查看和控制副 iPhone 时才需要。只使用电脑手机看板时不需要。

> **请注意**
> - [`iToriBridge-v2.0.0.ipa`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.0.0.ipa) 是**未签名的应用**，无法直接从 App Store 安装。需要用 **Feather、AltStore、SideStore** 等侧载应用安装。
> - 此 `.ipa` 只能安装在 **iOS 27.0 或更高版本**的 iPhone 上。iOS 26 及以下无法安装。
> - 主电脑必须开机并运行 iToriBridge。

### 8.1 安装 .ipa（侧载）

1. 在**主 iPhone** 上安装侧载应用（例如 **Feather**、**AltStore** 或 **SideStore**）。
2. 在 [Releases](https://github.com/JensenKim1207/iToriBridge/releases) 页面将 [`iToriBridge-v2.0.0.ipa`](https://github.com/JensenKim1207/iToriBridge/releases/download/v2.1.5/iToriBridge-v2.0.0.ipa) 下载到主 iPhone（Safari 或“文件”应用）。
3. 在侧载应用中打开 `.ipa` 并点按**安装**。各侧载应用的界面略有不同，请按该应用的说明完成签名和安装。
4. 如果安装后的应用无法打开，请按侧载应用的说明检查**开发者信任**设置。
5. 首次打开 iToriBridge 时如果询问是否允许使用**本地网络**，请点按**允许**。

### 8.2 从主 iPhone 连接

1. 将主 iPhone 连接到与电脑**相同的 Wi-Fi**。
2. 在主 iPhone 上打开 iToriBridge，用与电脑**相同的账户**登录。
3. 副 iPhone 会自动出现在 **PC에서 페어링된 내 아이폰（在电脑上配对的我的 iPhone）** 下方。点按旁边的 **접속（连接）**。
4. 如果列表中没有电脑，请打开 **고급 · 직접 주소 입력（高级 · 直接输入地址）**，输入电脑上显示的 **아이폰 입력 주소（iPhone 输入地址）**。也可以使用电脑上的 **QR 보기（查看二维码）**。
5. **点按**即触控，**拖动**即滑动。点按右侧的 **≡** 按钮可打开 **返回 · 主屏幕 · 锁定 · 音量 · 旋转 · 键盘输入** 菜单。

主 iPhone 上不需要配对。配对只在电脑上进行。

---

## 9. 可选附加功能 2：外部 iPhone ↔ 家中/办公室 iPhone（LTE / 5G）

只有想在外面（LTE / 5G、其他 Wi-Fi）用主 iPhone 控制家中或办公室的副 iPhone 时才需要。

1. 按[附加功能 1](#8-可选附加功能-1iphone--iphone同一-wi-fi) 在主 iPhone 上安装 **`.ipa`**。
2. 在**主电脑**上安装 Tailscale：<https://tailscale.com/download> → 安装 → 登录 → 确认 **Connected**。
3. 在**主 iPhone** 的 App Store 安装 **Tailscale**，用与电脑**相同的 Tailscale 账户**登录。如果询问是否允许添加 VPN 配置，请允许，并**打开** Tailscale。
4. 在外面时，确认主 iPhone 和电脑都已打开 Tailscale，然后像平时一样用相同的 iToriBridge 账户登录并连接。

- **副 iPhone 不需要 Tailscale。** 副 iPhone 只要连接到电脑（USB 或同一 Wi-Fi）即可。
- 打开 Tailscale 后如果主 iPhone 无法上网，请在 **Tailscale → 账户图标 → DNS Settings** 中关闭 **"Use Tailscale DNS"**。

---

## 10. 故障排除 · 常见问题

| 问题 | 请尝试 |
| --- | --- |
| **设置中没有显示开发者模式** | 用 **USB** 将副 iPhone 连接到电脑，并**先**在电脑程序中点击 **[+ 새 폰 페어링]（配对新手机）**。然后查看 **设置 → 隐私与安全性 → 最下方**。参见[第 4 节](#4-设置副-iphone注意开发者模式的顺序)。 |
| 运行 EXE 时出现“Windows 已保护你的电脑” | 点击 **更多信息** → **仍要运行**。 |
| 配对无法开始 | 首次配对时，请用 **USB** 将副 iPhone 连接到电脑。解锁手机，如有询问请点按**信任**。 |
| 副 iPhone 画面黑屏或卡住 | 解锁副 iPhone。确认**自动锁定**为**永不**。 |
| 只有一台副 iPhone 无法触控 | 确认该副 iPhone 的**开发者模式**和**辅助触控**已打开。 |
| 同步控制在部分手机上点到了其他位置 | 确认已勾选的 iPhone 画面布局和方向（竖屏/横屏）相同。 |
| 另一台电脑上看不到副 iPhone | 确认主电脑已开机、iToriBridge 正在运行并已登录，且另一台电脑用**相同账户**登录。如果在外面，两台电脑都需要打开 Tailscale。 |
| `.ipa` 无法安装 | 确认主 iPhone 为 **iOS 27.0 或更高版本**。它是未签名应用，需要侧载应用。 |
| 在外面主 iPhone 找不到电脑 | 确认电脑和主 iPhone **都**已打开 Tailscale，并且是**相同的 Tailscale 账户**。 |
| “离线 · 电脑程序未运行” | 打开主电脑上的程序并登录。 |
| 手机列表显示超出允许数量 | 注册账户最多可以连接 10 台副 iPhone。如果连接超过 10 台，请断开其中一台。 |
| 韩文/英文切换或 `Shift` 不起作用 | 点击一次实时画面选中手机后再试。 |

---

## 11. 隐私与安全

- 画面和触控数据在您的电脑与设备之间直接传输。账户服务器用于登录和可用数量确认。
- 已连接的副 iPhone 与登录的账户绑定，其他账户的用户无法查看。
- 登录信息在电脑上受保护保存，在主 iPhone 上保存在 iOS 钥匙串中。
- 从外面连接时使用 Tailscale 的加密连接。
- 管理员可以封禁账户。被封禁的账户会被登出，远程连接也会结束。

> 本仓库只包含发布文件和说明文档。

---

## 作者

由 **Jensen Kim** 制作。

Copyright (c) 2026 Jensen Kim. All rights reserved.
