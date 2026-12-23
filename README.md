# Lumen Debloat

[![ci](https://github.com/deadloxt1337/LumenDebloat/actions/workflows/ci.yml/badge.svg)](https://github.com/deadloxt1337/LumenDebloat/actions/workflows/ci.yml)
[![license](https://img.shields.io/github/license/deadloxt1337/LumenDebloat)](LICENSE)

A clean, reversible debloat and tuning tool for Windows 10 and Windows 11, with a custom dark interface and a local backup before every change.

Lumen Debloat is a single portable executable (`LumenDebloat.exe`). It needs no installer, no account, no telemetry and no network connection.

## Download

Grab `LumenDebloat.exe` from the [latest release](https://github.com/deadloxt1337/LumenDebloat/releases/latest) and run it. To build it yourself, see [Build from source](#build-from-source).

## What it does

- **Animated, fully custom UI** — pages slide and fade in the direction you navigate, the sidebar highlight glides between items, the overview gauge, plan bars and counts tween to your plan, presets and group toggles animate in a quick stagger, dialogs fade in with a springy icon, the apply progress bar has a live shimmer and percentage counter, cleanup totals count up, and small toasts confirm actions. Keyboard shortcuts: `Ctrl+Tab` / `Ctrl+Shift+Tab` to cycle pages, `Ctrl+1`–`Ctrl+8` to jump straight to one.
- **System status** — a live dashboard with animated CPU and memory gauges, a CPU activity sparkline, per-drive free space bars, this-PC details (processor, Windows build, architecture, uptime, power source) and the top memory-using processes with tweening bars. Readings refresh while the page is open and never leave the PC.
- **Memory boost** — *Free up memory* on the Status page (or *Free up RAM* on Tools) trims process working sets and clears cached standby memory, then reports how much was freed and animates the memory gauge down. No apps are closed and nothing is written to disk or the registry; run as administrator to also clear the standby cache.
- **Presets** — start from *Clean Start*, *Balanced* (recommended) or *Deep Trim*, or pick individual items. Each page's header has an *All on* / *All off* switch for its whole group.
- **Privacy & telemetry** — 17 tweaks covering diagnostic data, telemetry services and scheduled tasks, advertising ID, app launch tracking, tailored experiences, feedback prompts, activity history, clipboard history and sync, location, error reporting, Recall (Windows 11 24H2+), consumer features, Windows tips and suggestions, delivery optimization, search highlights, typing and inking personalization, and recent files in File Explorer.
- **Performance & responsiveness** — 17 tweaks covering Game DVR, foreground priority, mouse acceleration, menu and startup delays, window and taskbar animations, background Store apps, taskbar widgets, transparency, legacy services, hibernation, EcoQoS power throttling, closing hung apps and faster shutdown, and the High Performance power plan. Tweaks that need a newer Windows build are shown greyed out and skipped automatically.
- **Apps** — remove up to 34 bundled consumer apps (News, Weather, Solitaire, Clipchamp, Teams consumer, Skype, Cortana, Xbox apps, Voice Recorder, Sticky Notes, Whiteboard, Power Automate, MSN Money, MSN Sports, Alarms & Clock, Microsoft To Do, etc.). Detection scans packages for the current user and provisioned packages for all users. Removed apps can be reinstalled from the Microsoft Store at any time.
- **Cleanup** — reclaim disk space from temporary files, Windows Temp, crash dumps, thumbnail/icon cache and the Recycle Bin (off by default). Sizes are scanned first and nothing is deleted without confirmation.
- **Tools** — 14 quick maintenance shortcuts: restart Windows Explorer (with confirmation), flush the DNS cache, free up RAM, save a system report, open Startup apps, the Temp folder, Services, Task Scheduler, System Restore, Windows Update, Task Manager, Device Manager, Power options and Disk Management.
- **System report** — exports a plain-text snapshot (OS, hardware, memory, drives, selected tweaks, queued apps, detected catalog apps and backups) to `%LOCALAPPDATA%\LumenDebloat\Reports` and offers to open it. Nothing is uploaded.
- **Backup & restore** — every apply saves a timestamped XML backup under `%LOCALAPPDATA%\LumenDebloat\Backups` before writing anything. One click restores registry values, service start types, scheduled tasks and the active power plan. Activity history and a backup list live on the same page.

## Safety

- **Backup first.** Registry values, service configurations, scheduled task states and power plans are recorded in a backup session before any change. If the backup cannot be written, the plan stops.
- **Undo is real.** *Backup & restore → Undo last apply* puts back the saved values and reports exactly what was restored. Removed apps are not reinstalled automatically — reinstall them from the Microsoft Store if you want them back.
- **Never touched:** Windows Security / Defender, Windows Update, Microsoft Store, Edge, servicing and security services, user documents, browser data and installed desktop programs.
- **Optional System Restore point.** The review dialog offers to create a System Restore point before applying (skipped automatically when System Protection is off).
- **Administrator gating.** Applying changes, undoing and creating a restore point require elevation. Lumen asks to restart itself as administrator and remembers your selections. You can still browse every page and scan cleanup sizes without admin rights.

## Requirements

- Windows 10 (1809 or newer) or Windows 11, 64-bit.
- .NET Framework 4.8 (included in Windows 10 1903+ and all Windows 11 releases).
- Administrator rights to apply, undo, or create restore points.

## Usage

1. Run `LumenDebloat.exe` (from the release, or `dist\LumenDebloat.exe` after building). Accept the elevation prompt (or pass `--no-elevate` to browse without admin rights).
2. Choose a preset on **Overview** or switch individual items on **Privacy**, **Performance** and **Apps**. Use **Tools** for quick maintenance actions like restarting Explorer or flushing the DNS cache.
3. Select **Review & apply** to see exactly what will change, optionally tick *Create a System Restore point first*, and apply.
4. If anything feels wrong, open **Backup & restore** and select **Undo last apply**.

Command-line switches:

| Switch | Effect |
| --- | --- |
| `--page=<overview\|system\|privacy\|performance\|apps\|cleanup\|tools\|restore>` | Open a specific page on start. |
| `--no-elevate` | Never try to restart as administrator. |

Keyboard shortcuts:

| Keys | Action |
| --- | --- |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Next / previous page. |
| `Ctrl+1` … `Ctrl+8` | Jump to Overview, Status, Privacy, Performance, Apps, Cleanup, Tools, Backup & restore. |

Data written by Lumen Debloat (nothing is written elsewhere):

- `%LOCALAPPDATA%\LumenDebloat\settings.xml` — your current selection and preset.
- `%LOCALAPPDATA%\LumenDebloat\Backups\backup-YYYYMMDD-HHmmss.xml` — local backups for undo.
- `%LOCALAPPDATA%\LumenDebloat\activity.log` — recent activity shown on the Backup & restore page.
- `%LOCALAPPDATA%\LumenDebloat\Reports\lumen-report-YYYYMMDD-HHmmss.txt` — system reports you choose to save.

## Build from source

The project uses only the C# 5 compiler that ships with the .NET Framework (no SDK, no NuGet packages, no external dependencies).

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1          # build UI + tests
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 -Test    # build and run tests
```

Outputs:

- `dist\LumenDebloat.exe` — the application (AnyCPU, works on x64 Windows).
- `build\LumenDebloat.Tests.exe` — engine test suite (catalog, presets, value codec, backup XML, HKCU apply/revert, cleanup, app-removal script safety, app detection).

The application icon is generated by `tools\make-icon.ps1` into `assets\lumen.ico` if it is missing.

Or use the built-in PowerShell script:

```powershell
.\build.ps1          # build UI + tests
.\build.ps1 -Test    # build and run tests
.\build.ps1 -Run     # build and launch without elevation
```

Releases are automated: pushing a `v*` tag (for example `git tag v1.0.0 && git push origin v1.0.0`) builds, tests and attaches `LumenDebloat.exe` to a GitHub release. Every push and pull request runs the test suite via [`.github/workflows/ci.yml`](.github/workflows/ci.yml).

### Project layout

| Path | Purpose |
| --- | --- |
| `src\Engine.cs` | Catalog models, OS detection, registry/service/task/power helpers, backup format, apply/revert engine, app removal, cleanup, memory optimizer, system report, activity log. |
| `src\Catalog.cs` | The 34 tweaks, 34 apps, presets and grouping metadata. |
| `src\UiKit.cs` | Drawing helpers, theme, icons, easing, custom controls (animated sidebar, title bar, toasts, scrollable page base with directional transitions). |
| `src\Pages.cs` | Overview, Status, Privacy, Performance, Apps, Cleanup, Tools and Backup & restore pages. |
| `src\Dialogs.cs` | Review/Progress/Complete apply dialog, message dialog, busy dialog. |
| `src\MainForm.cs` | Window shell, state, settings persistence, page navigation and actions. |
| `src\Program.cs` | Entry point, elevation handling, assembly metadata. |
| `src\app.manifest` | System DPI awareness, supported OS list, `asInvoker` manifest. |
| `tests\EngineTests.cs` | Self-contained test runner for the engine. |

## Notes and limitations

- App removal uses `Remove-AppxPackage` / `Remove-AppxProvisionedPackage` for the current user; preinstalled packages that Windows re-provisions for new user accounts are removed for the provisioned set as well where permitted.
- Tweaks tied to newer builds (for example Windows 11 taskbar options) are filtered or skipped on unsupported builds rather than forced.
- Undo restores the values captured in the backup. If another tool changes the same setting afterwards, the restore overwrites it with the backed-up value.
- Cleanup skips files in use and never touches Downloads, Documents, browser data or installed programs.
- Some tweaks (for example disabling mouse acceleration or power plan changes) take effect after signing out or restarting.

## License

[MIT](LICENSE) © 2026 Lumen
