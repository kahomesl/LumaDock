<div align="center">

# LumaDock

**A macOS-style Dock, desktop stacks and glass menu bar for Windows 11**

[简体中文](README.md)　·　English

[**Windows 11 x64 installer (EXE)**](https://github.com/kahomesl/LumaDock/releases/latest/download/LumaDock-Setup-Win11-x64.exe)　·　[Portable ZIP](https://github.com/kahomesl/LumaDock/releases/latest/download/LumaDock-Win11-x64.zip)　·　[Releases and checksums](https://github.com/kahomesl/LumaDock/releases)　·　[Report an issue](https://github.com/kahomesl/LumaDock/issues)

![Desktop stacks, the System stack and a Weekend trip zone in LumaDock](stacks.png)

<sub>Illustrated with LumaDock controls and fictional trip files.</sub>

</div>

**Group files by project and keep them in their original folders.** Create a Weekend trip zone and drag in an itinerary, a budget and a few photos. Remove the zone after the trip and everything stays where you saved it. Pin a folder to the Dock to browse its contents without opening another window.

## v1.1.1 · Desktop stacks and zones

**Where did my desktop icons go?** Stacks are on by default. LumaDock temporarily hides the Windows desktop icons and groups visible items from your personal and public desktops along the right side of the primary display. Your files stay in place. To switch back, open the blue icon at the top left and choose **Desktop Stacks → Restore Windows Desktop**.

**Change resolution without restarting.** The shelf adds columns when it runs out of vertical space. When you switch back or change display scaling, LumaDock fits stacks and zones to the available space and realigns the glass layers. On multi-monitor setups, stacks and zones stay on the primary display. [Read the v1.1.1 release notes](https://github.com/kahomesl/LumaDock/releases/tag/v1.1.1#english)

| Task | How it works |
| --- | --- |
| Find This PC and the Recycle Bin | **System** appears first by default. It also includes Network, Control Panel, Settings, Home and Windows Tools. These seven entries create no shortcuts on disk. |
| Preview a stack | Hover over a desktop stack or Dock folder. Move into the panel to browse, move away to close it or click to keep it open. The icon follows your pointer as you drag. |
| Change a category | Open a stack, hold the left mouse button and drag an item onto another visible stack. Release when the target lights up. Right-click the item and choose **Restore Auto Grouping** to undo. Rules follow paths, so renaming or moving an item can reset its category. |
| Remove or restore stacks | Right-click a stack icon or the title of an open stack and choose **Remove Stack, Keep Files**. Its items appear in **Unsorted**, which cannot be removed. Choose **… → Restore Removed Stacks** to bring back all categories and clear manual assignments to Unsorted. |
| Find recent files | **Recent** shows items created in the last seven days. They also appear in their usual stacks. This time filter does not accept drops. Toggle it separately with **Show Recently Added**. |
| Collect related files | Click **+** to create a zone and drag in files or folders. Drag the header to move it, drag the lower-right corner to resize it or double-click the header to collapse it. Drop one folder onto the shelf to show its top-level contents as they change. |
| Browse a Dock folder | Drag a folder to the Dock. Each pinned folder remembers your choice of Fan, Grid or List. Scroll to turn pages, press Backspace to go back and Esc to close. |
| Bring back Windows icons | Turn off **Use Stacks** to keep your zones visible. **Restore Windows Desktop** hides zones too. The Dock and menu bar keep running. Choose **Restore Zones** to bring back a saved layout. |

**Before you remove an item**, check the menu label. **Remove from Zone** removes the reference only. **Move to Recycle Bin** shows the original name and location before it recycles the file or the entire folder and its contents. Recycling a shortcut leaves its target alone. Built-in system entries cannot be recycled. LumaDock rejects protected directories, network locations and items it cannot recycle safely.

## Dock and glass menu bar

![Illustration of the Dock with unread badges, a glass menu bar and a message preview](demo.png)

<sub>Illustration with fictional apps, messages, avatars and usage data.</sub>

When a chat window closes to the tray, LumaDock keeps a running indicator under supported apps and puts the tray next to the clock. Click a Dock icon to return to an existing window, or hover to choose between windows.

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
| **Dock** | Glide across icons to magnify them and preview open windows. Drag to reorder pins. Press Esc or right-click to cancel a drag. Enable both **Always Show Dock** and **Hide Windows Taskbar** to leave room for the Dock below maximized windows. |
| **Top menu bar** | Reach the app library, search, sound output, Wi-Fi, Bluetooth and the system tray. Open **•••** next to the bell to find background apps. |
| **Public IP** | The menu bar shows a country flag and the full public IP address. Hover over the address to see your local IP and the status of the system proxy, proxy auto-configuration (PAC) and TUN. Click the address to refresh. |
| **Glass surfaces** | See the background blur through rounded translucent panels. Windows composition, high contrast and display settings determine the effect. |
| **Notifications** | Supported Windows banners move to the upper right and retain their original actions. When an app only flashes its taskbar button, LumaDock can show a compact fallback card. |
| **Unread badges** | Supported chat and email apps show a numeric badge when their window title exposes a reliable count. A red dot indicates attention when the number is unknown. A white dot means the app is running. |
| **Local AI usage** | Hover over the cloud to see available Codex plan and usage-limit snapshots alongside local Codex and Claude Code token totals. Availability depends on local records. |
| **Display settings** | The Dock and menu bar adjust their size and position when you change the resolution or scaling, wake your PC or leave a full-screen app. |

## Installation and first launch

- **Installer (recommended)** — Run [LumaDock-Setup-Win11-x64.exe](https://github.com/kahomesl/LumaDock/releases/latest/download/LumaDock-Setup-Win11-x64.exe), then launch LumaDock from the Start menu. The installer uses `%LOCALAPPDATA%\Programs\LumaDock` for your account only. No administrator privileges are required.
- **Portable ZIP** — Extract all three files from [LumaDock-Win11-x64.zip](https://github.com/kahomesl/LumaDock/releases/latest/download/LumaDock-Win11-x64.zip) into one folder and start **LumaDock.exe**. Keep **LumaDock.Recovery.exe** next to it. Use the portable ZIP from Releases to run the app without compiling it.

**Already using the portable edition?** Use in-app updates or quit and extract the latest ZIP into the same folder. To switch to the installer, turn off **Launch at Sign-in** in the portable copy and quit it first. Run the installer, then re-enable startup if desired so Windows launches the new copy. Your preferences are preserved.

The primary Windows taskbar is hidden while LumaDock runs by default. To keep it visible, click the blue icon at the top left and turn off **Hide Windows Taskbar**. Enable **Launch at Sign-in** in that menu for startup at sign-in.

This unsigned build requires .NET Framework 4.8. LumaDock follows your Windows display language. It supports English, Simplified Chinese and Traditional Chinese. Other languages fall back to English. Switching keyboards leaves the interface unchanged.

## Privacy and removal

**Desktop layout** — Zones, saved paths and manual assignments stay in `%LOCALAPPDATA%\LumaDock\desktop-stacks.json`. Automatic grouping changes the view only. Thumbnails load on demand. Keep the configuration file private.

**Public IP lookup** — At startup, LumaDock automatically requests `www.cloudflare.com/cdn-cgi/trace` over HTTPS. After a successful lookup, it checks again about every 2 minutes if it detects a system proxy, PAC script or TUN adapter, and about every 10 minutes otherwise. Cloudflare sees the public IP used for that request. LumaDock keeps the result in memory only. If you use split routing, the flag and address reflect only the route to Cloudflare. Other apps may use a different public IP. Hide the address before sharing screenshots.

**Earlier checks** — LumaDock watches for database file changes in the default FlClash folder without reading the database. Interacting with a Clash window, switching away from it, or changing network or proxy settings can also trigger a check.

**Update privacy** — LumaDock checks [this project's GitHub releases](https://github.com/kahomesl/LumaDock/releases) over HTTPS. It doesn't send your pins, settings, messages or AI usage. Before installing, it checks the version and archive contents and uses the SHA-256 digest supplied by GitHub to verify that the download matches the published file.

**Exit and restore** — Choose **Quit LumaDock** from the top-left blue icon. If the top bar is hidden, right-click empty Dock space, choose **Desktop & Startup** and enable **Show Menu Bar**. If LumaDock exits unexpectedly, the recovery process can attempt to restore the taskbar and desktop icons that LumaDock hid.

**Uninstall** — Disable startup and quit LumaDock. Remove the installed edition from **Windows Settings → Apps → Installed apps**, or delete the extracted folder for the portable edition. Your personal settings are preserved.

## Message previews and compatibility

- **WeChat previews are experimental and off by default.** Open the bell menu and enable **Top-Right Banners** and **WeChat Previews**. Keep the desktop client signed in on the Chats page. **Connected** means the conversation list was available. **Waiting for Chats** means LumaDock is looking for the window or checking it. **Alerts Only** means the client did not expose a usable conversation list.
- When Windows accessibility identifies a single conversation with new unread messages, the card can show its name and latest summary. If LumaDock can identify an unobscured avatar, it captures just that area of the WeChat window in memory. Otherwise the card uses an initial or the app icon. Clicking tries to select the same conversation only when the original window, ID and name still match and the client supports selection.
- Some WeChat builds do not expose conversations, even with the window open. We observed this with version 4.2.2.14 both in the tray and with the window visible. In this case a generic alert depends on the client requesting attention. Muted conversations, multiple accounts, custom popups and web tabs may behave differently.
- Numeric badges use explicit totals from supported titles or the WeChat chat tab. The app never uses flash frequency or the sum of visible chat rows to estimate an unread total. Other apps control their own native notification text, avatars and click destinations.
- **Privacy** — Preview processing stays on this PC. LumaDock does not save chat summaries or avatars to files, open chat databases or inject code into chat clients. Disable previews before screen sharing. Layout, pinned paths and a local usage index are stored under **%LOCALAPPDATA%\LumaDock**. Keep that folder private.

## Build from source

The main branch contains the 1.1.1.8 development source. Published installers and portable packages remain tied to their release tags and may differ from main.

On Windows 11 x64, run `.\build.cmd` from the repository root. It uses the system .NET Framework 4.x compiler, WPF and Windows metadata to produce `bin\LumaDock.exe`.

- For the native recovery helper, put Zig 0.13.0 on PATH or set `ZIG_EXE` to the path of zig.exe before building. A clean checkout without Zig uses the built-in .NET recovery process.
- To make an installer, build both executables first, then run `makensis setup.nsi` with NSIS 3.
- [src](src) contains the application, [assets](assets) includes resources and attribution, and [tests](tests) contains standalone test entry points. Some tests interact with the Windows desktop. Run them individually in a test environment.

## Feedback

[Open an issue](https://github.com/kahomesl/LumaDock/issues) with your Windows version, display language, scaling level and steps to reproduce the problem. Please remove account information, chat content, tokens and local configuration files before posting.

Product names and trademarks belong to their respective owners.
