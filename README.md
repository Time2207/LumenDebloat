# Lumen Debloat

[![ci](https://github.com/Time2207/LumenDebloat/actions/workflows/ci.yml/badge.svg)](https://github.com/Time2207/LumenDebloat/actions/workflows/ci.yml)
[![license](https://img.shields.io/github/license/Time2207/LumenDebloat)](LICENSE)

A debloat and tuning tool for Windows 10 and 11. It keeps a backup of every change it makes, so you can put things back when something breaks.

It's one portable exe. There's no installer, no account and no telemetry. It works offline; the only time it touches the network is when you click **Check for updates**.

## Download

Get `LumenDebloat.exe` from the [latest release](https://github.com/Time2207/LumenDebloat/releases/latest) and run it. To build it yourself, see [Build from source](#build-from-source).

## Usage

1. Run `LumenDebloat.exe` and accept the admin prompt. You can pass `--no-elevate` to browse without admin rights.
2. Pick a preset on **Overview**, or turn individual tweaks and apps on yourself. `Ctrl+F` searches on the tweak and app pages.
3. Hit **Review & apply**. You can tick *Create a System Restore point first* there. Then apply.
4. If something goes wrong, open **Backup & restore**. *Undo last apply* puts the latest backup back, and clicking any backup in the list lets you see what's in it, restore it, or delete it.

## What's in it

**Tweaks (53 total)**

- **Privacy**, 25 tweaks: diagnostic data, telemetry services and tasks, ad ID, app launch tracking, tailored experiences, feedback prompts, activity history, clipboard history and sync, location, error reporting, Recall (Windows 11 24H2+), consumer features, tips and suggestions, delivery optimization, search highlights, typing/inking personalization, recent files in Explorer.
- **Performance**, 23 tweaks: Game DVR, foreground priority, mouse acceleration, menu and startup delays, window and taskbar animations, background Store apps, taskbar widgets, transparency, legacy services, hibernation, EcoQoS power throttling, closing hung apps, faster shutdown, High Performance power plan.
- **Gaming**, 5 tweaks: Game Mode, Game DVR and background capture, GPU scheduling (HAGS), fullscreen optimizations, Xbox background services.

Tweaks that need a newer Windows build are greyed out on older builds instead of being forced.

**Presets**

- **Clean Start**: safe defaults.
- **Balanced**: the recommended one.
- **Deep Trim**: everything that applies to your build.
- **Gaming**: Game Mode, GPU scheduling, fullscreen optimizations, lower input and menu delays, High Performance power plan; Xbox services stay off by default.

You can still mix and match; the preset label just becomes Custom.

**Apps**

43 bundled consumer apps can be removed, including News, Weather, Solitaire, Clipchamp, Teams consumer, Copilot, Quick Assist, Xbox apps, Voice Recorder, Sticky Notes, Whiteboard, Power Automate, Print 3D, Bing Translator, Power BI, Journal, Wallet, Family and Network Speed Test.

Detection checks installed packages for the current user and provisioned packages. Removed apps aren't touched anywhere else, and you can reinstall them from the Store.

**Cleanup**

9 locations, sizes scanned before anything is deleted: user temp, Windows Temp, crash dumps, thumbnail/icon cache, Recycle Bin (off by default), DirectX shader cache, Windows Error Reporting files, Delivery Optimization cache, Windows Update download cache (off by default). Files in use are skipped.

**Status**

Live CPU and memory gauges, CPU sparkline, drive usage, top memory processes. Plus network adapters, startup entries from Run keys and Startup folders, GPU name, and whether Windows is waiting for a restart. The memory boost button trims working sets and clears standby cache; it doesn't close apps.

**Tools**

27 shortcuts, grouped:

- Maintenance: Restart Explorer, Flush DNS, Temp folder, Startup apps, Startup folder
- Optimize: Free up RAM, Battery report, System report, Export profile, Import profile
- Windows tools: Services, Task Scheduler, System Restore, Windows Update, Programs & features, Event Viewer, Resource Monitor, System Information
- System: Task Manager, Device Manager, Power options, Disk Management, Microsoft Store, Lumen data folder
- Lumen: Check for updates, What's new, Reset selection

**The rest**

- **Profiles**: export your tweaks, app queue and cleanup picks to an XML file and import it on another PC.
- **Apply log**: after a plan finishes you can save the step-by-step log to `Reports`.
- **Accent color**: Mint, Sky, Violet, Amber, Rose or Lime, picked in Tools.
- **What's new**: shows once after updating to a new version.

## Safety

- Backups are written before any change. If the backup can't be saved, the apply stops.
- Undo restores registry values, service start types, scheduled tasks and the power plan. Removed apps are not reinstalled; grab them from the Store if you want them back.
- Lumen never touches Defender, Windows Update, the Store, Edge, servicing/security services, your documents, browser data or installed desktop programs.
- Applying, undoing and creating restore points need admin rights. Lumen asks to relaunch itself elevated and keeps your selection.
- Check for updates does one GET to the GitHub releases API for `Time2207/LumenDebloat`. It never downloads or runs anything; it only offers to open the release page in your browser.

## Requirements

- Windows 10 1809+ or Windows 11, 64-bit
- .NET Framework 4.8 (already present on Windows 10 1903+ and all Windows 11 installs)
- Admin rights to apply, undo, or create restore points

## Command line and shortcuts

| Switch | Effect |
| --- | --- |
| `--page=<overview\|system\|privacy\|performance\|gaming\|apps\|cleanup\|tools\|restore>` | Open a page on start |
| `--no-elevate` | Don't try to relaunch as administrator |

| Keys | Action |
| --- | --- |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Next / previous page |
| `Ctrl+1` … `Ctrl+9` | Jump to Overview, Status, Privacy, Performance, Gaming, Apps, Cleanup, Tools, Backup & restore |
| `Ctrl+F` | Search on tweak or app pages (`Esc` clears or leaves the box) |

## Files Lumen writes

Everything stays under `%LOCALAPPDATA%\LumenDebloat`:

- `settings.xml`: selection, preset, accent, last-seen version
- `Backups\backup-YYYYMMDD-HHmmss.xml`: one per apply, used for undo
- `activity.log`: recent activity for the Backup & restore page
- `Reports\lumen-report-*.txt`: system reports you save
- `Reports\battery-report-*.html`: battery reports you create
- `Reports\apply-log-*.txt`: apply logs you save

## Build from source

It builds with the C# 5 compiler that ships with .NET Framework. No SDK, no NuGet, no other dependencies.

```powershell
.\build.ps1          # build UI + tests
.\build.ps1 -Test    # build and run tests
.\build.ps1 -Run     # build and launch without elevation
```

Outputs:

- `dist\LumenDebloat.exe`: the app (AnyCPU)
- `build\LumenDebloat.Tests.exe`: engine tests

`tools\make-icon.ps1` generates `assets\lumen.ico` if it's missing.

Pushing a `v*` tag (like `git tag v1.1.0 && git push origin v1.1.0`) builds, tests and attaches the exe to a GitHub release. Pushes and PRs run the tests via [`.github/workflows/ci.yml`](.github/workflows/ci.yml).

### Project layout

| Path | What's in it |
| --- | --- |
| `src\Engine.cs` | Models, OS detection, registry/service/task/power helpers, backup format, apply and revert, app removal, cleanup, memory optimizer, profiles, startup/network inspectors, update checker, report, activity log |
| `src\Catalog.cs` | 53 tweaks, 43 apps, presets, groups |
| `src\UiKit.cs` | Drawing helpers, theme and accents, icons, easing, sidebar, title bar, toasts, page base class |
| `src\Pages.cs` | Overview, Status, Privacy, Performance, Gaming, Apps, Cleanup, Tools, Backup & restore |
| `src\Dialogs.cs` | Apply dialog, message/busy dialogs, What's new, backup details |
| `src\MainForm.cs` | Window shell, state, settings, navigation, actions |
| `src\Program.cs` | Entry point, elevation, assembly metadata |
| `src\app.manifest` | DPI awareness, supported OS list, `asInvoker` |
| `tests\EngineTests.cs` | Engine test runner |

## Notes

- App removal uses `Remove-AppxPackage` / `Remove-AppxProvisionedPackage`. Provisioned copies are removed too where Windows allows it.
- Undo writes back the values from the backup. If something else changed the same setting since, the backup wins.
- Cleanup skips locked files and never touches Downloads, Documents, browser data or installed programs.
- A few tweaks (mouse acceleration, power plan) only take effect after signing out or a restart.

## License

[MIT](LICENSE) © 2026 Lumen
