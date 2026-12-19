# QQ Yangyu Integrated Console

[简体中文](README.md) | **English**

> **QQ Yangyu Integrated Console** (QQ bot × speech synthesis × bridge all-in-one launcher; formerly “SnowLuma Console” / “Saber Console”): brings the start, stop, self-check and logs of five local services—SnowLuma / OneBot, GPT-SoVITS, voxd, SurfCore and DeepSeek Harness—into a single Windows window.

![Main window](assets/shot-main.png)

## What is this?

SnowLuma (QQ protocol endpoint), GPT-SoVITS (speech synthesis), voxd (speech frontend), SurfCore (bridge) and DeepSeek Harness (DSH) each normally require opening a terminal, waiting for ports, reading logs and cleaning up stale lock files by hand. This console combines them into a native WinForms utility:

- **Start all** launches the services in dependency order and waits for each port to become ready before continuing.
- **Stop all** safely stops them.
- **Self-check** tells you what is wrong when something fails.

- Language / platform: C# (.NET Framework 4.x WinForms), Windows 10 / 11 x64 only; PerMonitorV2 high DPI; primary controls expose keyboard navigation and accessibility names / roles.
- Requirements: the built-in .NET Framework 4.x (`csc.exe`, no .NET SDK installation needed).
- Size: a single exe (~220 KB), no third-party NuGet dependencies. It normally only connects to `127.0.0.1`; it contacts official URLs from the component manifest only when you explicitly use **Getting started / External components**, **Check for updates…**, or `获取外部组件.cmd`.

## Features

- **Start all / Stop all / Restart backend**: starts in the order SnowLuma → GPT-SoVITS → voxd → bridge, polling each port until it is actually ready instead of using fixed `timeout /t 8` waits.
- **Safe stopping**: before stopping the bridge it verifies the process using “port → PID → process name + command line containing `bridge.js`”; stops the guard `cmd` first and then the process tree; removes `bridge.lock` only after confirming the port is released. If verification fails it refuses to terminate the process and explains why.
- **Single instance**: launching the shortcut again brings the existing window (including one hidden in the tray) to the foreground.
- **14 self-check items**: Node.js version, component files, all five service ports, bridge lock, DSH probe, disk space, old scripts, directory writability, etc. Fixable items have action buttons (sync DSH, clean stale locks, archive old scripts; missing components show **Get**).
- **On-demand external components on first run**: one screen lists the status of five external components (Ready / Not installed / Manual). Select components and choose **Download selected** or **Download all**; disk space is checked before downloading, files are verified with SHA-256 / SHA-512, temporary files live only in `%TEMP%\snowluma-setup` and are cleaned up automatically, and existing configuration files are never overwritten. The repository bundles no components and only links official release locations. You can also run `获取外部组件.cmd` without opening the UI.
- **Data directory and portable mode**: `settings.json`, logs, archives and manifest cache default to `%LOCALAPPDATA%\SnowLumaConsole`, so settings can still be saved when the exe is placed in a read-only directory. On first run an old `settings.json` in the program directory is migrated automatically (the original is kept). For portable use pass `--portable` or place `portable.txt` beside the exe; `SNOWLUMA_DATA_DIR` overrides the data directory temporarily.
- **More reliable DSH port sync**: scans `127.0.0.1` listening ports and ranks evidence (`/api/status` signature confirmation, 401 + process name confirmation, port response only = pending confirmation). The current URL is kept if it still works; only a **single confirmed** candidate is written automatically to `surfcore\config.json` (backed up as `config.json.bak`). When multiple confirmed instances or only pending candidates are found, a picker is shown and the console never silently switches to another instance (`--sync-dsh` returns exit code 3).
- **Manifest refresh and update check**: **Menu → Check for updates…** checks the latest GitHub release and can refresh the external component manifest (validating format and checksums, rejecting downgrades, caching to the data directory). Broken links can be caught proactively by the scheduled [.github/workflows/link-check.yml](.github/workflows/link-check.yml) link check. Nothing is downloaded or installed automatically.
- **High DPI and accessibility**: PerMonitorV2 manifest plus WinForms DPI layout, no clipping at 125% / 150%; buttons, cards and status pills support Tab focus, Enter / Space activation, AccessibleName / AccessibleRole and focus states. Full screen-reader UIA support for custom-drawn controls is still being improved.
- **Log viewer**: five sources—app / bridge / SnowLuma / GPT-SoVITS / voxd—reads the last 240 lines in read-only mode, with refresh and open-folder buttons.
- **Tray and window**: close-to-exit (default) or minimize-to-tray, switchable in Settings; a **Reset window position** action recovers a lost window.
- **Saber mascot interaction** (optional): background illustration, click the avatar at top-left to pat (bond value is persisted), and contextual chat lines.

| Settings | Self-check |
| --- | --- |
| ![Settings](assets/shot-settings.png) | ![Self-check](assets/shot-check.png) |

## External components (not included in this repository)

This program handles **local process management** only and does not bundle or redistribute the external components below. They can be fetched on first launch, through the script, or downloaded manually. Each component follows its own license.

| Component | Role | Official release | How to get it | Default ports |
| --- | --- | --- | --- | --- |
| [SnowLuma](https://github.com/TomyJan/SnowLuma/releases/tag/v2.4.2) | QQ protocol endpoint (OneBot) | TomyJan/SnowLuma v2.4.2 | Automatic (~41 MB) | 3000 / 3001 (WebUI 5099) |
| [SurfCore](https://github.com/Mieksido/surfcore/tree/v0.8.9) | QQ / Bilibili bridge (`bridge.js`) | Mieksido/surfcore v0.8.9 | Automatic (~13 MB; upstream declares no license, checksum recorded by the maintainer) | 3100 |
| [DeepSeek Harness (DSH)](https://github.com/deepseek-ai/deepseek-harness/releases) | Local Agent runtime (desktop) | DeepSeek official CDN installer 0.3.0-rc.4 | Automatic installer download (~298 MB); verified then opens the installer | auto-discovered |
| [Node.js](https://nodejs.org/dist/v22.24.0/) | JS runtime (SurfCore requires ≥ 22.13) | nodejs.org v22.24.0 | Automatic (~34 MB) | — |
| [SurfVoiceLocal voice pack](https://github.com/Mieksido/surfvoicelocal/releases/tag/v0.1.0) | voxd + GPT-SoVITS + models | Mieksido/surfvoicelocal v0.1.0 | Manual (~7.3 GB) | 9880 / 8765 |

Default paths are in `settings.example.json`; after the first run you can change them in **Settings**. Download details, install locations, checksums and FAQ are in [docs/首次使用.md](docs/首次使用.md); the complete guide (Chinese) is [使用说明.md](使用说明.md).

## Quick start

1. Download `SnowLumaConsole-v1.5.0.exe` from the [Releases](https://github.com/laiiv-art/qq-yangyu-console/releases) page, or build it yourself (see below).
2. Run it. On first launch the **External components** screen shows which components are ready; select the missing automatic items and download them. The voice pack (~7.3 GB) is installed manually following [docs/首次使用.md](docs/首次使用.md).
3. Check the paths under **Settings** if auto-detection does not find your installations.
4. Click **Start all** and watch the log panel. Open QQ WebUI (`http://127.0.0.1:5099`) to log in to QQ if needed; DSH can be synchronized from the self-check screen.

## Build and run

```bat
build.bat
```

Requires the Windows-bundled `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe` (.NET Framework 4.x). The build output is `SnowLumaConsole.exe`; double-click it to run. The source can also be compiled with any C# compiler that supports .NET Framework 4.x (entry point `src\Program.cs`).

> Tip: since v1.4.0 settings and logs are written to `%LOCALAPPDATA%\SnowLumaConsole` by default, so the exe works from restricted directories. To keep data next to the exe, pass `--portable` or place `portable.txt` beside it.

The first run creates `settings.json` in the data directory (field reference: `settings.example.json`); an older `settings.json` in the program directory is copied there automatically.

### Command line

| Argument | Purpose |
| --- | --- |
| `--selftest` | Run the self-check and write results to `logs\selftest.txt` |
| `--selftest --dump` | Same, plus a control layout tree (debugging) |
| `--sync-dsh` | Run DSH port discovery once and write the result back; log at data directory `logs\sync-dsh.log` (exit 0 success / already usable, 2 failure, 3 multiple candidates or pending candidates only so nothing was written) |
| `--refresh-catalog` | Refresh the external component manifest into the data directory cache (0 success, 2 failure) |
| `--update-check` | Check the latest GitHub release; log at data directory `logs\update-check.log` (0 success, 2 failure) |
| `--shot <path>` / `--shot-demo` / `--shot-settings` / `--shot-check` / `--shot-components` / `--shot-update` | Save screenshots for documentation |
| `--components-run <plan>` `--components-out <file>` | Run a component fetch plan headlessly (e.g. `all`, `only:node,snowluma`) and write the result |
| `--version` | Print the version number |

Maintenance and testing: the manifest can be overridden temporarily with `SNOWLUMA_COMPONENTS_JSON=<path>` (the legacy `SABER_COMPONENTS_JSON` is also accepted; no code or built-in manifest changes needed); `SNOWLUMA_UPDATE_API` points update checking to a test endpoint; `SNOWLUMA_DATA_DIR` sets the data directory; `--portable` / `portable.txt` enables portable mode. `scripts/check-links.mjs` checks manifest links locally, and GitHub Actions runs the check weekly and on manual dispatch.

## Project layout

```
SnowLumaConsole\
├─ SnowLumaConsole.exe         Main executable
├─ SnowLumaConsole.exe.config  Runtime config (high DPI, ships with the exe)
├─ app.manifest / app.config   DPI awareness and runtime manifest sources
├─ build.bat                   One-click build (system csc)
├─ components.json             External component manifest (embedded in exe, shared with scripts)
├─ 获取外部组件.cmd              CLI component fetcher (calls scripts\setup-components.ps1)
├─ scripts\                    Component setup script and check-links.mjs
├─ .github\workflows\          GitHub Actions (weekly manifest link check)
├─ docs\首次使用.md             External component guide (install paths, checksums, FAQ)
├─ src\                        C# sources: Core / Widgets / MainForm / Dialogs / Setup / Program
├─ assets\                     Icons, avatar, background illustration and screenshots
├─ 使用说明.md                  Complete user guide (Chinese)
├─ 审查报告.md                  Legacy .bat script review (Chinese)
├─ settings.example.json       Example settings
└─ logs\                       Legacy log directory (since v1.4.0 logs live in the data directory)
```

The default data directory is `%LOCALAPPDATA%\SnowLumaConsole` (`settings.json`, `logs`, `archive`, `cache`); to uninstall, delete the program directory and this data directory.

## Known limitations

- Windows only. The UI uses custom-drawn WinForms controls; primary controls provide AccessibleName / AccessibleRole and keyboard operation, but complex UI automation is still less complete than with native controls.
- Some process information requires running as administrator; when it cannot be read, stop operations refuse honestly instead of killing blindly.
- The character avatar and background illustrations (`assets\saber*.png/jpg`) remain copyright of their original authors and are for personal desktop use only. Disable them in **Settings → Appearance & interaction** or replace them with your own images.
- External component downloads start only when the user clicks or runs the script; there are no background update checks or installations. **Check for updates…** and manifest refresh touch the network only on explicit user action (or CLI `--update-check` / `--refresh-catalog`). The voice pack is about 7.3 GB and needs Python virtual environments, so it stays manual. SurfCore upstream declares no license—review it before downloading its source archive.
- Manifest versions reflect the state at the time of writing; after component releases use **Check for updates…** to refresh the cached manifest, run the script with `-RefreshManifest`, or update `components.json` and rebuild. Stale links are reported accurately and do not affect existing components.

The Chinese documents ([使用说明.md](使用说明.md) and [docs/首次使用.md](docs/首次使用.md)) contain the complete step-by-step guides; this README summarizes the full feature set and usage.

## License

Code is released under the [MIT License](LICENSE). External components (SnowLuma, SurfCore, DSH, GPT-SoVITS, etc.) follow their respective licenses; this repository does not contain their code or models.
