<div align="center">

# LumaDock for Windows 11

**A macOS-style Dock, glass menu bar and system tray for Windows 11 x64**

**在 Windows 11 上，用一条 Dock 切换窗口，用一条顶栏掌握桌面。**

[**Download for Windows x64 · 下载便携版**](https://github.com/kahomesl/LumaDock/releases/latest/download/LumaDock-Win11-x64.zip)　·　[Releases · 版本与校验](https://github.com/kahomesl/LumaDock/releases)　·　[English](#english)　·　[中文](#中文)

![Illustration of the LumaDock Windows 11 desktop with a translucent top bar, magnifying Dock, unread badges and a sample notification](demo.png)

<sub>Illustration with fictional apps and messages. The current interface is in Simplified Chinese.　演示图中的应用和消息为虚构示例，程序当前使用简体中文。</sub>

</div>

## English

When you close a chat window to the tray, it can disappear from your workspace even though the app is still running. LumaDock keeps a running indicator under supported apps and puts the tray next to the clock. Click a Dock icon to return to an existing window, or hover to choose between windows.

### What changes on your desktop

| Where | What you can do |
| --- | --- |
| **Dock** | Glide across icons to magnify them. Drag to reorder, pin favorites and preview open windows. In always-visible mode, maximized windows leave room for the Dock. |
| **Top menu bar** | Reach the app library, search, sound output, Wi-Fi, Bluetooth and the system tray. Open **•••** next to the bell to find background apps. |
| **Glass surfaces** | See the background blur through rounded translucent panels. Windows composition, high contrast and display settings determine the effect. |
| **Notifications** | Supported Windows banners move to the upper right and retain their original actions. When an app only flashes its taskbar button, LumaDock can show a compact fallback card. |
| **Unread badges** | Supported chat and email apps show a numeric badge when their window title exposes a reliable count. A red dot indicates attention when the number is unknown. A white dot means the app is running. |
| **Local AI usage** | Hover over the cloud to see available Codex plan and usage-limit snapshots alongside local Codex and Claude Code token totals. Availability depends on local records. |

### First launch

1. Download **LumaDock-Win11-x64.zip** from [Releases](https://github.com/kahomesl/LumaDock/releases/latest). GitHub's automatically generated source archives contain the documentation and demo image only.
2. Extract all three files into one folder. Keep **LumaDock.Recovery.exe** next to **LumaDock.exe** and start **LumaDock.exe** as a standard user. This is an unsigned desktop build for Windows 11 x64 with .NET Framework 4.8.
3. The primary Windows taskbar is hidden while LumaDock runs by default. To keep it visible, click the blue icon at the top left and turn off **隐藏 Windows 任务栏**. Enable **登录时自动启动** in that menu for startup at sign-in.

**Exit and restore** — Choose **退出 LumaDock** from the top-left blue icon. If the top bar is hidden, right-click empty Dock space, choose **桌面与启动设置** and enable **显示顶部菜单栏**. To uninstall, disable startup first, exit and remove the extracted folder. The companion process helps restore the taskbar after unexpected exits.

### Message previews and compatibility

- **WeChat previews are experimental and off by default.** Open the bell menu and enable **右上角通知** and **微信消息预览**. Keep the desktop client signed in on the Chats page. **已连接** means the conversation list was available. **等待会话** means it was unavailable at the last check.
- Where Windows accessibility exposes a unique conversation and its new unread state, the card can show the conversation name and latest summary. A labeled, unobscured avatar can appear beside it. Otherwise the card uses an initial or the app icon. Clicking tries to select the same conversation only when the original window, ID and name still match and the client supports selection.
- Some WeChat builds stop exposing conversations when minimized or closed to the tray. We observed this in the tray with version 4.2.2.14. In this case a generic alert depends on the client requesting attention. Muted conversations, multiple accounts, custom popups and web tabs may behave differently.
- Numeric badges use explicit totals from supported titles or the WeChat chat tab. The app never uses flash frequency or the sum of visible chat rows to estimate an unread total. Other apps control their own native notification text, avatars and click destinations.
- **Privacy** — Preview processing stays on this PC. LumaDock does not save chat summaries or avatars to files, open chat databases or inject code into chat clients. Disable previews before screen sharing. Layout, pinned paths and a local usage index are stored under **%LOCALAPPDATA%\LumaDock**. Keep that folder private.

## 中文

**LumaDock 是一个适用于 Windows 11 的 macOS 风格桌面工具。** 用鼠标划过 Dock，图标随指针连续放大。微信缩回托盘后，可以从顶栏找到它。想换耳机，在顶栏点音量就能选输出设备。退出后，原来的 Windows 任务栏重新出现。

### 上手只需三步

1. 下载 [Windows 11 x64 便携版](https://github.com/kahomesl/LumaDock/releases/latest/download/LumaDock-Win11-x64.zip)。请选择发行页中的这个 ZIP，GitHub 自动生成的源码归档只含介绍和演示图。
2. 把三个文件完整解压到固定文件夹，保留同目录下的 **LumaDock.Recovery.exe**，双击 **LumaDock.exe**。程序依赖 .NET Framework 4.8，使用普通用户权限即可。当前版本未做代码签名。
3. 点击顶栏左上角的蓝色图标，可开启「登录时自动启动」。程序运行时默认隐藏主屏 Windows 任务栏，需要同时显示时取消「隐藏 Windows 任务栏」。

### 桌面上的常用操作

| 想做什么 | 操作 |
| --- | --- |
| 回到刚才的窗口 | 点击程序图标。多个窗口可悬停查看预览。图标下白点表示正在运行。 |
| 固定和整理应用 | 拖动图标调整顺序，右键管理固定项。常驻模式会为最大化窗口预留空间。 |
| 找回原右下角的后台应用 | 点顶栏铃铛旁的 **•••**。第三方托盘菜单不兼容时，点「原生托盘」临时显示原任务栏。 |
| 切换网络和音频 | 从顶栏选择 Wi-Fi、蓝牙设备或音频输出。设备权限、驱动和配对状态会影响可用操作。 |
| 查看 AI 用量 | 悬停云朵，查看本机 Codex 和 Claude Code 用量。套餐、额度和重置时间取决于 Codex 最近一次本地记录。 |
| 恢复原桌面 | 左上角蓝色图标 →「退出 LumaDock」。若顶栏已隐藏，右键 Dock 空白处 →「桌面与启动设置」→「显示顶部菜单栏」。 |

顶栏、Dock 和菜单使用 Windows 合成器绘制圆角毛玻璃。高对比度或系统合成能力受限时会使用较深的半透明背景。主屏分辨率或缩放变化后自动重新布局。

### 微信通知与未读数

**微信预览默认关闭。** 在铃铛菜单开启「右上角通知」和「微信消息预览」，将微信打开到聊天页。「已连接」表示最近一次能识别会话列表。「等待会话」表示客户端暂时没有公开可用的列表。

- 有明确的新未读会话时，显示会话名称和最新消息摘要。群聊沿用微信提供的摘要。仅在头像控件明确且无遮挡时读取该小块图像，否则使用首字或应用图标。
- 点击后会先尝试唤回原窗口。只有进程、会话标识和名称仍匹配，客户端也支持选择时，才尝试进入会话。不会靠猜测坐标点击同名联系人。
- 微信版本和窗口状态会影响结果。本机微信 4.2.2.14 在缩到托盘时没有提供会话列表和总未读数。这时只有客户端发出系统提醒信号，才可能显示普通提示。
- QQ、企业微信、飞书、钉钉、Telegram、Discord、Slack、Teams 和部分邮件客户端可识别特定窗口标题格式。数字取决于客户端是否提供可信计数。没有准确数字时使用提醒红点，不拿闪动次数或可见行数凑总数。
- Windows 标准横幅保留应用提供的内容和操作。第三方自绘弹窗、浏览器标签页和仅改变托盘图标的程序可能无法适配。

### 隐私与卸载

微信预览使用 Windows 无障碍接口在本机处理，不保存消息摘要或头像文件，不打开聊天数据库，不向微信注入代码。共享屏幕前建议关闭消息预览。AI 统计使用本机已有的会话记录，布局、固定路径和用量索引存放在 **%LOCALAPPDATA%\LumaDock**，请勿公开该目录。

卸载时先取消「登录时自动启动」，再正常退出并删除解压目录。想保留个人布局，可以留下本地配置。任务栏恢复程序用于主程序意外退出时恢复原任务栏。

---

**Distribution** · This repository publishes ready-to-run binaries, documentation and a demo illustration. The application source is private. Windows, macOS, WeChat and other product names belong to their respective owners.

**反馈问题** · [Open an issue / 提交反馈](https://github.com/kahomesl/LumaDock/issues)。请注明 Windows 版本、缩放比例、应用版本和复现步骤。请勿附上聊天内容、访问密钥、账号信息或本地配置文件。
