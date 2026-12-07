# AGENTS.md — PingGuard

Lightweight **Windows-only** native `.NET 4.0` `AnyCPU` tray utility + CLI monitoring Chrome notifications via `%LOCALAPPDATA%\Microsoft\Windows\Notifications\wpndatabase.db` and built-in `winsqlite3.dll`.

---

## 1. Token-Efficiency & Reuse Rules (PRIORITY #1)

1. **Read `.cache/` FIRST**: Open `.cache/codebase_index.md` before scanning `src/` or build scripts.
2. **Scope searches strictly**: Search only inside `src/`, `.cache/`, `tools/`, `build.ps1`, and `test.ps1`. `.ignore` excludes `dist/` and `docs/*.jpg`/`*.png` from blind scans.
3. **Read targeted line ranges**: Use exact `sym:Line` slices from `.cache/codebase_index.md` or `rg` hits; skip full-file reads unless `< 200` lines.
4. **Reuse Before Creating**: Check **Shared Helpers** in `.cache/codebase_index.md` (`Config`, `WpnSqliteReader`, `ChromeToastBridge`, `Win32Focus`, `SoundEngine`) before adding helpers. Reuse `AppConfig.CleanOriginEntry`, `ConfigStore.LoadOrCreate`/`Save`, `WpnSqliteReader.ReadChromeToasts`/`CheckCompatibility`, `ChromeToastParser.Parse`, `ChromeToastBridge.ActivateChromeNotification`/`RemoveWindowsToast`/`ClearAppToasts`, `Win32Focus.FindBestChromeWindow`/`IsChromeActivelyFocused`, and `SoundEngine.BuildPresetWavBytes`.
5. **Batch parallel calls**: Group independent reads, searches, and edits in one turn; never repeat unchanged reads.
6. **Refresh cache after source edits**: Run `node tools/refresh_cache.mjs`. Update `.cache/runtime_limits.md` when SQLite, Win32, threading, or compiler rules change.

## 2. Cache Index

| Cache File | Purpose | Open When |
|---|---|---|
| `.cache/codebase_index.md` | Module map, exports (`sym:Line`), **Shared Helpers**, **Duplicate Radar** | **Start of every code/audit task** |
| `.cache/runtime_limits.md` | C# 5 / `.NET 4.0` ceiling, `winsqlite3` ABI, WPN dedupe, non-activating popup, GDI & Session-0 rules | Editing WPN reader, engine timers, audio, Win32 focus, or UI |

## 3. Build, Test & Hard Invariants

- **Test (non-destructive 64-bit AnyCPU + 32-bit WOW64):** `.\test.ps1`
- **Build & Install:** `.\build.ps1 -Install` (writes `%USERPROFILE%\.local\bin\PingGuard.exe`; stop Session-1 tray before overwriting)
- **Refresh Cache:** `node tools/refresh_cache.mjs`
- **Hard Invariants:**
  - Strict **C# 5** syntax + **`.NET Framework 4.0`** APIs only under `/warn:4 /warnaserror+ /platform:anycpu` (`OS >= Windows 10 1803+`).
  - Keep `PingGuard.exe` **100% offline** with atomic `config.json` writes, non-blocking read-only `winsqlite3.dll` scans, and zero personal/work identifiers in source defaults.
  - Keep `test.ps1` non-destructive (isolated `%TEMP%` `APPDATA` for `--check-config`, never calling `--silence-chrome`/`--restore-chrome` or launching GUI from Session 0).
