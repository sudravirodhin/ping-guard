# PingGuard

Lightweight **Windows-only** native tray utility + CLI that hooks into Google Chrome's Windows Push Notifications (`wpndatabase.db`) to give you calm, coalesced, focus-aware chimes, taskbar flashing, and persistent non-focus-stealing mini popup cards.

## Platform Support & Compatibility

> **Note:** PingGuard is a **Windows-only** application built directly on Windows Push Notifications (`wpndatabase.db`) and Windows' built-in `winsqlite3.dll`.

- **Windows 11 (64-bit):** **Tested and verified** (WPN live read-only monitoring, Chrome banner/sound handoff, non-activating popup card, and taskbar flashing).
- **Windows 10 (1803+, 32-bit & 64-bit) — Untested (YMMV):**
  - PingGuard is compiled as an **`AnyCPU` (32-bit & 64-bit)** `.NET Framework 4.0+` executable using Windows' built-in `winsqlite3.dll` (present since Windows 10 version 1803) and the Windows Push Notifications database.
  - It **should work** on Windows 10 (1803+), though it has not been verified on Windows 10 yet—so **your mileage may vary**.
  - **Internal Schema Caveat:** `wpndatabase.db` is an internal Windows SQLite database maintained by `WpnUserService`. PingGuard opens it strictly read-only (`SQLITE_OPEN_READONLY`) with a short busy timeout so it never interferes with Windows, and future Windows updates could change its schema.
  - **v1.0 Scope:** Watches **Google Chrome** desktop and Chrome PWA (`Chrome._crx_*`) toast notifications. Other Chromium browsers (Edge, Brave) are not included in v1.0.
- **Windows 8.1 / 8 / 7 / XP / macOS / Linux:** **Not supported.** PingGuard checks OS and `winsqlite3.dll` compatibility on startup and exits cleanly with an explanatory message if unsupported.

## Why PingGuard?

1. **Default Windows toast banners vanish in seconds:** Long-running AI chats, code agents, CI dashboards, and web tools easily get missed behind full-screen windows or Do Not Disturb / Focus Assist.
2. **Distinguishes Prompts from Updates:** Scans notification titles and bodies for configurable keywords (`approval`, `needs input`, `confirm`, `plan ready`, etc.) so prompts requiring your decision play a distinct chime (`Rise`) and optionally repeat gently until acknowledged, while routine updates stay calm (`SoftChime`).
3. **Never steals keyboard focus or interrupts when you're already in Chrome:** Suppresses pings when Chrome is actively focused (with recent input), auto-dismisses pending alerts when you switch back to Chrome, and uses a `WS_EX_NOACTIVATE` mini popup card so clicking **Snooze** or **Dismiss** never steals focus from what you are typing.
4. **Zero bloat (`~100 KB` single-file native `.exe`):** Built with Windows' built-in `.NET Framework 4.0` `csc.exe` and `winsqlite3.dll`—100% offline, zero Electron, zero Node/Python runtime, zero MSIX packaging.

## Features

- **Per-site Allowlist / Mutelist & Watch-All Mode:** Watches all Chrome-permitted notification origins by default (disable **Watch ALL Chrome sites** in Settings to restrict to an explicit allowlist, with wildcard `*.domain` support, plus `MutedOrigins`).
- **Native Click-Through to Exact Conversation & Profile:** Clicking a notification row (or **Open Chrome**) invokes Chrome's `INotificationActivationCallback` COM handler (`notification_helper.exe`, with `chrome.exe --notification-launch-id` fallback) using the toast's launch payload—switching to the right Chrome profile, tab, and conversation.
- **Per-Conversation Coalescing & Escalation:** Merges rapid bursts from the same site/profile/title within `CoalesceWindowSec` (`10s` default) while keeping distinct conversations separately clickable, and immediately escalates if an update turns into a prompt.
- **Auto-Clear Windows Notification Center:** Automatically removes handled Chrome toasts from Windows Notification Center via `ToastNotificationManager.History` (`AutoClearWindowsNotification`, enabled by default) so alerts don't stack up in the Windows tray, plus a **Clear Chrome Notification Tray** menu command.
- **Built-in Synthesized Chimes + Custom `.wav`:** Volume-scaled 16-bit 44.1 kHz PCM chimes (`Rise`, `SoftChime`, `DoublePing`, `GentleTap`) or custom `.wav` files.
- **Gentle Repeat Reminders & Snooze:** Configurable repeat intervals (`90s` up to `10x` for Prompts, off by default for Updates) and 5/15/30-minute snoozing from the popup or tray menu.
- **4-State System Tray Bell Icon:** Sky-blue (watching), amber (pending update), coral-red (pending prompt), slate-gray (paused or snoozed), plus optional Chrome taskbar flashing (`FlashWindowEx`).

## Windows Silent-Handoff Setup (Recommended)

To let PingGuard completely replace Chrome's default Windows toast banners and sounds without missing notifications:

```powershell
# Automated registry handoff (sets banners OFF, sound OFF, Notification Center ON for Chrome)
PingGuard.exe --silence-chrome

# Revert Chrome's Windows banner & sound settings back to Windows defaults
PingGuard.exe --restore-chrome
```

Or manually via the UI:
1. Open **Windows Settings → System → Notifications → Google Chrome**.
2. Turn **OFF** *Show notification banners* and *Play a sound when a notification arrives*.
3. Keep **Show notifications in notification center** **ON**.

Windows continues recording every Chrome toast silently into `wpndatabase.db` (even under Do Not Disturb / Focus Assist) while PingGuard handles sounds, coalescing, repeat nudges, and the mini popup card.

## Build, Test & Install

Requires Windows 10 (1803+) or Windows 11 with `.NET Framework 4.x` (`csc.exe` auto-detected under `Framework64\v4.0.30319\` or 32-bit `Framework\v4.0.30319\`):

```powershell
# Compile dist\PingGuard.exe (AnyCPU: runs natively on 32-bit & 64-bit Windows)
.\build.ps1

# Compile and install to %USERPROFILE%\.local\bin\PingGuard.exe
.\build.ps1 -Install

# Run build + non-destructive CLI + 32-bit WOW64 smoke tests
.\test.ps1
```

## CLI Usage

```powershell
PingGuard.exe                      # Start system tray watcher (single-instance)
PingGuard.exe --settings           # Start tray watcher and open Settings window
PingGuard.exe --status             # Check winsqlite3, wpndatabase.db, Chrome handlers & config
PingGuard.exe --list-recent        # List active Chrome toasts currently in wpndatabase.db
PingGuard.exe --check-config       # Validate, save, and summarize config.json
PingGuard.exe --silence-chrome     # Disable Chrome Windows banners & sounds (keeps Notification Center ON)
PingGuard.exe --restore-chrome     # Restore default Chrome Windows banner & sound settings
PingGuard.exe --clear-chrome-tray  # Clear stacked Chrome notifications from Windows Notification Center
PingGuard.exe --self-test          # Run non-destructive parser/filter/audio/SQLite/COM checks
PingGuard.exe --test-sound prompt  # Play configured prompt/update/repeat chime and exit
PingGuard.exe --version            # Show version, architecture, Windows NT, and CLR details
PingGuard.exe --help               # Show CLI options
```

## Configuration

Settings and event history are stored under `%APPDATA%\PingGuard\`:
- `config.json` — site allow/mute rules (`AllowAllChromeSites`, `AllowedOrigins`, `MutedOrigins` supporting `*.domain` and subdomains for web chats, AI tools, CI/monitoring dashboards), `PromptKeywords`, chime presets/custom `.wav` paths, `SoundVolumePercent`, repeat intervals, `CoalesceWindowSec`, `AutoClearWindowsNotification`, focus suppression/auto-acknowledge, and popup corner.
- `events.log` — compact log of captured, coalesced, suppressed, and acknowledged alerts (automatically rotated above 256 KB).

---

## Development Methodology & AI Disclosure

> **Disclosure — AI-Assisted Development:**  
> AI / LLMs were used in the development of this tool. I'm a developer by trade and worked on this with an LLM in my free time alongside testing and polish. Included here for transparency — the full source, build script, and tests are open to inspect.
