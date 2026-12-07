# Runtime Limits & Concurrency Hazards
Sources: `build.ps1`, `src/Config.cs`, `src/WpnSqliteReader.cs`, `src/ChromeToastBridge.cs`, `src/Win32Focus.cs`, `src/SoundEngine.cs`, `src/PingEngine.cs`, `src/PopupForm.cs`, `src/TrayApp.cs`, `src/Program.cs`

## 1. Compiler & Platform Ceiling
- **Compiler:** Windows built-in `csc.exe` v4.0.30319 (`Framework64` with `Framework` fallback) compiled with `/platform:anycpu` (`MSIL`), `/warn:4`, `/warnaserror+`.
- **Syntax ceiling:** Strict **C# 5** only — NO `$""` interpolation, `nameof`, `?.`, expression-bodied members, or `out var`.
- **Forbidden `.NET 4.5+` APIs:** NO `Console.IsOutputRedirected`, NO `DataContractJsonSerializerSettings`, NO 5-arg `JsonReaderWriterFactory.CreateJsonWriter`. Use Win32 `IsStdoutRedirected` and `ConfigStore.FormatJson`.
- **OS floor:** Requires **Windows 10 (1803+) or Windows 11** (`OSVersion.Version.Major >= 10`) for built-in `winsqlite3.dll` and Windows Push Notifications (`wpndatabase.db`). Enforced by `WpnSqliteReader.CheckCompatibility`.

## 2. Hard Limits & ABI / SQLite Traps
| Domain | Rule / Limit | Hazard if Violated | Ref |
|---|---|---|---|
| `winsqlite3.dll` P/Invoke | `CallingConvention.Winapi` + UTF-8 `byte[]` | Wrong convention breaks 32-bit x86 stack; ANSI mangles Unicode | `src/WpnSqliteReader.cs` |
| WPN DB connection lifetime | Fresh `SQLITE_OPEN_READONLY` + `sqlite3_busy_timeout(250)` + close in `finally` | Persistent connection blocks `WpnUserService` WAL checkpoints | `src/WpnSqliteReader.cs` |
| WPN DB row ordering | Never filter by `Order > lastOrder`; dedupe `(Id, ArrivalTime, DataVersion, Fnv1a(Payload))` | SQLite `INTEGER PRIMARY KEY` reuses `Order=1` when Action Center empties | `src/WpnSqliteReader.cs`, `src/PingEngine.cs` |
| Toast XML parsing | `XmlDocument` with `XmlResolver = null` + strip BOM & trailing `\0` | External DTD/XXE risk or parse failure on null-padded BLOBs | `src/WpnSqliteReader.cs` |
| Popup non-activation | `ShowWithoutActivation => true`, `WS_EX_NOACTIVATE \| WS_EX_TOPMOST \| WS_EX_TOOLWINDOW`, `WM_MOUSEACTIVATE => MA_NOACTIVATE (3)` | Clicking Snooze/Dismiss steals focus from active editor/browser | `src/PopupForm.cs` |
| WinRT `IInspectable` COM | Declare 3 `IInspectable` slots (`GetIids`, `GetRuntimeClassName`, `GetTrustLevel`) first | Calling `get_History` / `IToastNotificationHistory` crashes or shifts vtable under `.NET 4.0` | `src/ChromeToastBridge.cs` |
| WinRT `RoInitialize` | Accept `S_OK`, `S_FALSE` (`RoUninitialize`), and `RPC_E_CHANGED_MODE` (skip uninit) | STA WinForms vs MTA worker calls fail or uninitialize foreign apartment | `src/ChromeToastBridge.cs` |
| 64-bit CLSID from x86 | Read `RegistryView.Registry64` & `Registry32`; retry `CLSCTX_ACTIVATE_64_BIT_SERVER` | 32-bit WOW64 build misses 64-bit Chrome `LocalServer32` | `src/ChromeToastBridge.cs` |
| Tray tooltip `NotifyIcon.Text` | Hard max `63` chars | Truncate before assign or WinForms throws `ArgumentOutOfRangeException` | `src/TrayApp.cs` |
| `events.log` rotation | Max `262144` B (`MaxLogBytes`), keep `300` lines under `_logSync` | Multi-thread append/truncate race | `src/PingEngine.cs` |

## 3. Concurrency, Audio & GDI Rules
- **Idle poll gating:** `ScanDatabase(false)` compares `(LastWriteTimeUtc.Ticks, Length)` of `wpndatabase.db` and `-wal` and skips SQLite opens on unchanged metadata for 2 of 3 ticks (`~3s` NTFS lazy-flush safety net); `FileSystemWatcher` debounced ticks (`120 ms`) always force-query. Do not call `_config.Clone()` on idle poll/maint ticks.
- **Keep `SoundPlayer` + `MemoryStream` alive:** `SoundPlayer.Play()` streams asynchronously; store `_activePlayer` and `_activeStream` under `_sync` and dispose only on next play or `Dispose()`. Cache last synthesized preset WAV bytes under `_sync`.
- **Dispose timers outside locks:** In `PingEngine.Dispose()`, swap `_debounceTimer`, `_pollTimer`, `_maintTimer`, and `_watcher` to `null` under `_sync`, then call `Dispose()` and clear `FlashTaskbar` outside `_sync`.
- **GDI handles:** Always call `DestroyIcon(hIcon)` after `Icon.FromHandle(bmp.GetHicon()).Clone()`, and dispose all custom `Icon`, `Font`, and `Timer` objects in `Dispose(bool)` / `ExitThreadCore()`.

## 4. Privilege, Privacy & Windows Session Safety
- **Offline-only posture:** Keep `PingGuard.exe` 100% local/offline (`0` HTTP/sockets).
- **Session 0 vs Desktop Session 1:** Never launch the GUI tray from a Session-0 agent shell; run only non-destructive CLI flags (`--help`, `--version`, `--status`, `--self-test`, `--list-recent`, and `--check-config` inside isolated `%TEMP%` `APPDATA`).
