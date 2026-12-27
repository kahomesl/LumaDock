<div align="center">

# LumaDock

**A macOS-style Dock and glass menu bar for Windows 11**

[简体中文](README.md)　·　English

[**Windows 11 x64 installer (EXE)**](https://github.com/kahomesl/LumaDock/releases/latest/download/LumaDock-Setup-Win11-x64.exe)　·　[Portable ZIP](https://github.com/kahomesl/LumaDock/releases/latest/download/LumaDock-Win11-x64.zip)　·　[Releases and checksums](https://github.com/kahomesl/LumaDock/releases)　·　[Report an issue](https://github.com/kahomesl/LumaDock/issues)

![Illustration of the Dock with unread badges, a glass menu bar and a message preview](demo.png)

<sub>Illustration with fictional apps, messages, avatars and usage data.</sub>

</div>

When you close a chat window to the tray, it can disappear from your workspace even though the app is still running. LumaDock keeps a running indicator under supported apps and puts the tray next to the clock. Click a Dock icon to return to an existing window, or hover to choose between windows.

## v1.0.4 · Public IP refresh after switching FlClash nodes

LumaDock typically starts a lookup about a second after it detects a change to the FlClash database file. It groups rapid changes into a single check. Network conditions affect how soon the result appears. Hover over the address in the menu bar to see **a flag beside your public IP and a computer icon beside your local IP**. Click the address to refresh without changing your proxy settings. This release also refines icon sizes, spacing and hover and press animations in the menu bar.

## In-app updates

1. **See what changed.** Click the update notification at the top right, or choose **View Update** when a dot appears on the blue icon at the top left. Scroll through the release notes in the glass panel.
2. **Choose when to install.** Click **Update & Restart** to start the download. The panel shows the percentage and the amount downloaded out of the total, followed by verification and restart status. Click outside the panel to hide it. The download continues, and you can reopen the same menu to check progress.
3. **Keep your layout.** LumaDock replaces only the app, taskbar recovery tool and guide in the original folder, then restarts. Your pinned apps stay in order, and your preferences and startup settings stay intact.

- To check right away, open the blue icon menu and choose **Check for Updates…**. If the menu bar is hidden, right-click empty Dock space and open **Desktop & Startup**.
- LumaDock checks GitHub for stable releases about 45 seconds after launch, then every 12 hours. If a check fails, it retries in about an hour.
- Both editions use the ZIP for in-place updates. Your account needs write access to the app folder. LumaDock won't request administrator privileges.

**Using [v1.0.2](https://github.com/kahomesl/LumaDock/releases/tag/v1.0.2)?** Choose **Update & Restart** in the existing menu. You'll see the previous interface during this upgrade. The new panel will show release notes and download progress the next time an update is available.

**Using [v1.0.1](https://github.com/kahomesl/LumaDock/releases/tag/v1.0.1) or [v1.0.0](https://github.com/kahomesl/LumaDock/releases/tag/v1.0.0)?** You'll need one manual upgrade. Quit LumaDock from the top-left menu, extract the [latest ZIP](https://github.com/kahomesl/LumaDock/releases/latest/download/LumaDock-Win11-x64.zip) into the original folder, replace the old files and start **LumaDock.exe**. Future updates are available inside the app.

## What changes on your desktop

| Where | What you can do |
| --- | --- |
| **Dock** | Glide across icons to magnify them. Drag to reorder, pin favorites and preview open windows. In always-visible mode, maximized windows leave room for the Dock. |
| **Top menu bar** | Reach the app library, search, sound output, Wi-Fi, Bluetooth and the system tray. Open **•••** next to the bell to find background apps. |
| **Public IP** | The menu bar shows a country flag and the full public IP address. Hover over the address to see your local IP and the status of the system proxy, proxy auto-configuration (PAC) and TUN. Click the address to refresh. |
| **Glass surfaces** | See the background blur through rounded translucent panels. Windows composition, high contrast and display settings determine the effect. |
| **Notifications** | Supported Windows banners move to the upper right and retain their original actions. When an app only flashes its taskbar button, LumaDock can show a compact fallback card. |
| **Unread badges** | Supported chat and email apps show a numeric badge when their window title exposes a reliable count. A red dot indicates attention when the number is unknown. A white dot means the app is running. |
| **Local AI usage** | Hover over the cloud to see available Codex plan and usage-limit snapshots alongside local Codex and Claude Code token totals. Availability depends on local records. |
| **Display settings** | The Dock and menu bar adjust their size and position when you change the resolution or scaling, wake your PC or leave a full-screen app. |

## Installation and first launch

- **Installer (recommended)** — Run [LumaDock-Setup-Win11-x64.exe](https://github.com/kahomesl/LumaDock/releases/latest/download/LumaDock-Setup-Win11-x64.exe), then launch LumaDock from the Start menu. The installer uses `%LOCALAPPDATA%\Programs\LumaDock` for your account only. No administrator privileges are required.
- **Portable ZIP** — Extract all three files from [LumaDock-Win11-x64.zip](https://github.com/kahomesl/LumaDock/releases/latest/download/LumaDock-Win11-x64.zip) into one folder and start **LumaDock.exe**. Keep **LumaDock.Recovery.exe** next to it. GitHub's automatically generated source archives contain the documentation and demo images only.

**Already using the portable edition?** Use in-app updates or quit and extract the latest ZIP into the same folder. To switch to the installer, turn off **Launch at Sign-in** in the portable copy and quit it first. Run the installer, then re-enable startup if desired so Windows launches the new copy. Your preferences are preserved.

The primary Windows taskbar is hidden while LumaDock runs by default. To keep it visible, click the blue icon at the top left and turn off **Hide Windows Taskbar**. Enable **Launch at Sign-in** in that menu for startup at sign-in.

This unsigned build requires .NET Framework 4.8. LumaDock follows your Windows display language. It supports English, Simplified Chinese and Traditional Chinese. Other languages fall back to English. Switching keyboards leaves the interface unchanged.

**Public IP lookup** — At startup, LumaDock automatically requests `www.cloudflare.com/cdn-cgi/trace` over HTTPS. After a successful lookup, it checks again about every 2 minutes if it detects a system proxy, PAC script or TUN adapter, and about every 10 minutes otherwise. Cloudflare sees the public IP used for that request. LumaDock keeps the result in memory only. If you use split routing, the flag and address reflect only the route to Cloudflare. Other apps may use a different public IP. Hide the address before sharing screenshots.

**Earlier checks** — LumaDock watches for database file changes in the default FlClash folder without reading the database. Interacting with a Clash window, switching away from it, or changing network or proxy settings can also trigger a check.

**Update privacy** — LumaDock checks [this project's GitHub releases](https://github.com/kahomesl/LumaDock/releases) over HTTPS. It doesn't send your pins, settings, messages or AI usage. Before installing, it checks the version and archive contents and uses the SHA-256 digest supplied by GitHub to verify that the download matches the published file.

**Exit and restore** — Choose **Quit LumaDock** from the top-left blue icon. If the top bar is hidden, right-click empty Dock space, choose **Desktop & Startup** and enable **Show Menu Bar**. The companion process helps restore the taskbar after unexpected exits.

**Uninstall** — Disable startup and quit LumaDock. Remove the installed edition from **Windows Settings → Apps → Installed apps**, or delete the extracted folder for the portable edition. Your personal settings are preserved.

## Message previews and compatibility

- **WeChat previews are experimental and off by default.** Open the bell menu and enable **Top-Right Banners** and **WeChat Previews**. Keep the desktop client signed in on the Chats page. **Connected** means the conversation list was available. **Waiting for Chats** means it was unavailable at the last check.
- Where Windows accessibility exposes a unique conversation and its new unread state, the card can show the conversation name and latest summary. A labeled, unobscured avatar can appear beside it. Otherwise the card uses an initial or the app icon. Clicking tries to select the same conversation only when the original window, ID and name still match and the client supports selection.
- Some WeChat builds stop exposing conversations when minimized or closed to the tray. We observed this in the tray with version 4.2.2.14. In this case a generic alert depends on the client requesting attention. Muted conversations, multiple accounts, custom popups and web tabs may behave differently.
- Numeric badges use explicit totals from supported titles or the WeChat chat tab. The app never uses flash frequency or the sum of visible chat rows to estimate an unread total. Other apps control their own native notification text, avatars and click destinations.
- **Privacy** — Preview processing stays on this PC. LumaDock does not save chat summaries or avatars to files, open chat databases or inject code into chat clients. Disable previews before screen sharing. Layout, pinned paths and a local usage index are stored under **%LOCALAPPDATA%\LumaDock**. Keep that folder private.

## Feedback

[Open an issue](https://github.com/kahomesl/LumaDock/issues) with your Windows version, display language, scaling level and steps to reproduce the problem. Please remove account information, chat content, tokens and local configuration files before posting.

This repository distributes ready-to-run binaries, documentation and demo illustrations. Application source code is private. Product names and trademarks belong to their respective owners.
