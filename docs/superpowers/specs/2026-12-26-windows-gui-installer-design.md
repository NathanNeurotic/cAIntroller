# cAIntroller Windows GUI, Global CLI, and Installer Design

Date: 2026-12-26
Status: Draft (awaiting review and approval)

## Intent and Why

Today, cAIntroller ships only as a portable zip (`cAIntroller-windows.zip`). Users extract it to a folder, double-click `start.cmd` (which keeps a black console window open), and both users and AI agents must run commands from that folder or type full paths to `caintroller.exe`.

The goal is to make cAIntroller a proper installable Windows program distributed via the GitHub release, with a desktop GUI and system tray matching `PS2-Servers` (minimize to tray, close to tray, single-instance focus) and a global `caintroller` command runnable from any terminal.

## Goals, Non-Goals, and Anti-Goals

### Goals
- Ship a per-user Windows installer (`cAIntroller-setup.exe` + `.sha256`) alongside the portable zip (`cAIntroller-windows.zip` + `.sha256`) in the rolling GitHub release on every push to `main`.
- Install into `%LocalAppData%\cAIntroller` without admin/UAC prompts, add that folder to the user's `PATH`, create Start Menu (and optional Desktop) shortcuts, register in Windows Installed Apps for clean uninstall, and stop any running instance cleanly during upgrade or uninstall.
- Provide a native Windows Forms GUI (`cAIntroller-gui.exe`, zero console window) that runs the bridge in-process and exposes:
  - Live BlueRetro connection status, COM port picker (`Auto` or explicit `COMx`), and connected local controllers with HID/rumble details.
  - Quick actions: `Rumble Test`, `Enable BlueRetro Rumble`, `Update Board`, and `Open Folder`.
  - Live scrollable log viewer with `Copy Log` and `Clear`.
  - Options matching `PS2-Servers`: `Close to tray` (default ON), `Minimize to tray` (default ON), and `Start with Windows` (default OFF).
  - System tray icon (`caintroller.ico`) with left/double-click to restore, live status tooltip, and right-click menu (`Open cAIntroller`, `Rumble Test`, `Quit`).
- Keep `caintroller.exe` as a console CLI on `PATH` so all commands (`status`, `press`, `seq`, `stick`, `release`, `shot`, `rumble-on`, `rumble-test`, `update`, `stop`, `version`, `serve`) work from any directory with clean stdout and exit codes.
- Make bare `caintroller` (no arguments) launch `cAIntroller-gui.exe` detached or restore and focus the already-running GUI window out of the tray. Add `caintroller help` / `-h` / `--help` for usage text.
- Enforce single-instance bridge ownership across both `cAIntroller-gui.exe` and `caintroller.exe serve`.
- Keep local app compilation dependency-free on Windows (`build.ps1` using built-in `.NET Framework 4.x` `csc.exe`).
- Update user and agent documentation (`README.md`, `AGENT-PROMPT.md`, and `docs/`) to feature the installer and global `caintroller` command while preserving portable zip instructions.

### Non-Goals
- Authenticode / EV code signing (existing unsigned-binary documentation remains).
- Linux or macOS desktop GUI or installers (cAIntroller targets Windows 10/11 64-bit).
- Changes to the ESP32 bridge firmware (`bridge/src/main.cpp`) or BlueRetro patches.
- Machine-wide (`Program Files`) elevated installation.

### Anti-Goals
- Flashing or keeping a black console window open when launching cAIntroller from Start Menu or bare `caintroller`.
- Breaking stdout, stderr, or exit codes for any existing CLI command used by AI agents or scripts.
- Trapping a hidden process with no way to restore it (if tray icon creation fails, closing the window must quit instead of hiding).
- Breaking `caintroller update`'s default `firmware\firmware.bin` lookup when invoked outside the install directory.
- Shipping `docs/superpowers/` inside `cAIntroller-windows.zip` or `cAIntroller-setup.exe`.

## Constraints

- Windows 10/11 x64, built with `.NET Framework 4.x` `csc.exe` (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) plus built-in Windows assemblies (`System.Windows.Forms.dll`, `System.Drawing.dll`, `Windows.Foundation.winmd`, `Windows.Devices.winmd`). Zero NuGet or runtime downloads.
- GitHub Actions `package` job runs on `windows-latest` with Inno Setup 6 (`ISCC.exe`).
- `tools/build_docs.py` checks every direct `.md` file in `docs/` against `GROUPS` and validates all markdown links and anchors.
- Named pipe name `caintroller` and all existing command responses/exit codes must remain backward-compatible.

## Approaches Considered

1. **Approach 1 (Picked): Native WinForms GUI + CLI pair + Inno Setup installer (`cAIntroller-setup.exe`)**
   - Two tiny native `.NET Framework 4.x` binaries (`caintroller.exe` console + `cAIntroller-gui.exe` WinForms) sharing core code, packaged with Inno Setup in GitHub Actions alongside the portable zip.
   - Tradeoff: Tiny (~50 KB app, ~1-2 MB installer), zero runtime dependencies, zero console flash, proven Windows install/upgrade/uninstall/PATH handling. Local `.exe` installer builds require installing Inno Setup (free via `winget`), while `build.ps1` still compiles both app binaries locally with zero extra tools.
2. **Approach 2: Same WinForms GUI + CLI pair + custom C# installer**
   - Avoids Inno Setup locally, but forces maintaining custom upgrade, locked-file, rollback, shortcut, uninstall, and `PATH` broadcast logic by hand.
3. **Approach 3: Python + Tk GUI (like `PS2-Servers`) bundled with Nuitka**
   - Reuses `PS2-Servers` Tk code, but turns a ~50 KB zero-dependency tool into a ~20 MB bundle, slows CI builds to ~10 minutes, and increases AV false positives.

**Decision:** User approved **Approach 1**.

## Architecture and Decisions

### 1. Executables and Shared Core

`build.ps1` compiles two executables from shared C# source files into the output directory, embedding `assets/caintroller.ico` (`/win32icon:`):

- **Shared core** (e.g., `caintroller-core.cs`):
  - Contains `BridgeCore` (serial `BoardLoop`, `Pump`, `Merged`, `Handle`, named-pipe server, `RumbleOn`, `Neutral`, `timeBeginPeriod(1)` / `timeEndPeriod(1)`), `LocalPads` (DualSense USB/Bluetooth HID + Xbox XInput), `BoardUpdater` (firmware OTA over USB with progress callback), `ScreenShot` (OBS `PrintWindow`), `PipeClient`, and `AppSettings`.
  - Exposes thread-safe lifecycle methods (`Start(string comPort)`, `Reconnect(string comPort)`, `PauseBoard()`, `ResumeBoard()`, `Stop()`) and event/callback hooks (`OnLog`, `OnStateChanged`, `OnShowRequested`, `OnStopRequested`).
  - Uses a single-instance mutex `Local\cAIntroller-Bridge` acquired while the bridge server is running (shared by both `cAIntroller-gui.exe` and `caintroller.exe serve`).

- **Console CLI (`caintroller.exe`, `/target:exe`)**:
  - `caintroller` (no args):
    1. Attempts to send `show` over the `caintroller` named pipe (short timeout, ~500 ms).
    2. If the pipe replies `OK`, exits `0` (existing GUI window is now restored/focused). If a headless `serve` replies `OK headless`, prints a short message noting the headless bridge is already running and exits `0`.
    3. If no bridge is running, starts `cAIntroller-gui.exe` from `AppDomain.CurrentDomain.BaseDirectory` detached (`UseShellExecute = false`) and exits `0`. If `cAIntroller-gui.exe` is missing next to `caintroller.exe`, prints usage and exits `2`.
  - `caintroller help` / `-h` / `--help`: prints command list and exits `0`.
  - `caintroller gui [--tray] [COMx]`: launches or focuses `cAIntroller-gui.exe`, forwarding optional flags.
  - `caintroller serve [COMx]`: runs the headless console bridge (for scripts, agents, and `start.cmd`). If `Local\cAIntroller-Bridge` is already held, prints `ERROR cAIntroller is already running` and exits `1`.
  - `caintroller stop`: sends `stop` over the named pipe. Both headless `serve` and `cAIntroller-gui.exe` release buttons (`Neutral()`), stop cleanly, and exit.
  - `caintroller status`, `press`, `seq`, `stick`, `release`, `shot`, `rumble-test`, `rumble-on`, `update`, `version`: unchanged CLI behavior, stdout format, and exit codes. `update` continues resolving default firmware from `Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "firmware", "firmware.bin")`.

- **Desktop GUI (`cAIntroller-gui.exe`, `/target:winexe`)**:
  - Startup:
    - Accepts optional `--tray` (start hidden in system tray without flashing the window) and optional `COMx` (overrides saved COM port for this session).
    - Checks `Local\cAIntroller-Bridge`. If another instance already holds it, sends `show` over the `caintroller` pipe and exits `0` immediately.
    - Loads settings from `%LocalAppData%\cAIntroller\settings.ini` (`CloseToTray=true`, `MinimizeToTray=true`, `ComPort=Auto`).
    - Starts `BridgeCore` directly inside the GUI process (no child console window).
  - Window contents:
    - **Status header**: BlueRetro link state (`CONNECTED`, `WAITING`, `PAIRING`, `NO BOARD`), active COM port, and connected local controllers (`LocalPads.Names()`).
    - **Port selector**: `Auto` plus currently detected `COMx` ports and a `Refresh` button; selecting a different port reconnects `BoardLoop` cleanly without restarting the app.
    - **Action buttons**:
      - `Rumble Test`: runs `LocalPads.TestRumble()` off the UI thread and displays/logs the result.
      - `Enable BlueRetro Rumble`: enabled when `CONNECTED`; runs `RumbleOn()` off the UI thread and displays/logs the result.
      - `Update Board`: opens a confirmation/file choice defaulting to bundled `firmware\firmware.bin` (with option to browse for a `.bin`), pauses `BoardLoop` so the COM port is released, streams progress lines into the live log, and resumes `BoardLoop` afterwards.
      - `Open Folder`: opens `AppDomain.CurrentDomain.BaseDirectory` in Windows Explorer.
    - **Options**:
      - `Close to tray` (default ON; saved to `settings.ini`).
      - `Minimize to tray` (default ON; saved to `settings.ini`).
      - `Start with Windows` (default OFF; reads/writes `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\cAIntroller` = `"<exePath>" --tray` directly; builder/designer call for user review).
    - **Live log**: read-only monospace multiline textbox with auto-scroll, capped buffer, `Copy Log`, and `Clear`.
    - **Footer**: version string and explicit `Quit` button (always exits cleanly regardless of `Close to tray`).
  - System tray (`NotifyIcon`):
    - Embedded `caintroller.ico` icon and live status tooltip (e.g., `cAIntroller - CONNECTED`).
    - Left-click or double-click restores and focuses the window.
    - Right-click menu: status label (disabled), `Open cAIntroller` (default/bold), `Rumble Test`, separator, `Quit`.
    - Safety fallback: if `NotifyIcon` initialization fails, disable close/minimize-to-tray so closing `X` quits cleanly and never traps a hidden window.
    - Pipe `show` command restores and activates the window on the UI thread; pipe `stop` command triggers clean shutdown and exits.

### 2. Application Icon

- Generate a multi-resolution `assets/caintroller.ico` (16, 24, 32, 48, 64, 256 px) from `site/assets/favicon.svg` and commit it in the repository.
- Used as `/win32icon:` for both `caintroller.exe` and `cAIntroller-gui.exe`, as the WinForms window and `NotifyIcon` icon (loaded via `Icon.ExtractAssociatedIcon` or embedded resource), and as the Inno Setup `SetupIconFile` and `UninstallDisplayIcon`.

### 3. Windows Installer (`installer/cAIntroller.iss`)

- **Tool**: Inno Setup 6 (`ISCC.exe`).
- **Scope**: Per-user (`PrivilegesRequired=lowest`), default `{localappdata}\cAIntroller`, `ArchitecturesAllowed=x64compatible`, `ArchitecturesInstallIn64BitMode=x64compatible`.
- **Files installed**: `caintroller.exe`, `cAIntroller-gui.exe`, `start.cmd`, `README.md`, `AGENT-PROMPT.md`, `LICENSE`, `install.py`, `watch.py`, `firmware\*`, `blueretro\*`, `docs\*.md`, `docs\screen.png` (explicitly excluding `docs\superpowers\`).
- **Shortcuts**: Start Menu shortcut `cAIntroller` -> `cAIntroller-gui.exe`; optional Desktop shortcut checkbox (unchecked by default; designer call for user review).
- **PATH integration**:
  - Adds `{app}` to `HKCU\Environment\Path` on install (case-insensitive deduplication, preserves `REG_EXPAND_SZ` / existing entries, sets `ChangesEnvironment=yes` so Windows broadcasts `WM_SETTINGCHANGE`).
  - Removes `{app}` from `HKCU\Environment\Path` on uninstall.
- **Upgrade & Uninstall safety**:
  - Before installing/upgrading or uninstalling, if `caintroller.exe` exists in `{app}` and `Local\cAIntroller-Bridge` is active, runs `caintroller.exe stop` silently and waits briefly for exit so files are unlocked without reboot prompts.
  - Uninstall removes `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\cAIntroller` if present.
- **Post-install**: Optional checked `[x] Launch cAIntroller` checkbox on the finish page launching `cAIntroller-gui.exe`.
- **Output**: `cAIntroller-setup.exe` and `cAIntroller-setup.exe.sha256`.

### 4. Build and GitHub Release Workflow

- **`build.ps1`**:
  - Keeps `-Out` and `-Version` parameters backward-compatible (`$Out` defaults to `$PSScriptRoot\caintroller.exe`), adds optional `-GuiOut` (defaults to `cAIntroller-gui.exe` in the same folder as `$Out`) and optional `-BuildInstaller` switch (invokes `ISCC.exe` if installed).
  - Builds both `caintroller.exe` and `cAIntroller-gui.exe` using Windows' built-in `csc.exe`.
- **`.github/workflows/release.yml`**:
  - `package` job on `windows-latest`:
    - Builds both executables via `./build.ps1`.
    - Smoke-tests `caintroller.exe version` and `caintroller.exe --help`.
    - Stages `pkg/cAIntroller` (copying `docs/*.md` and `docs/screen.png`, excluding `docs/superpowers/`).
    - Builds `cAIntroller-windows.zip` + `.sha256` (kept for portable users; includes `cAIntroller-gui.exe` as well as `caintroller.exe` and `start.cmd`).
    - Runs Inno Setup `ISCC.exe` on `installer/cAIntroller.iss` to produce `cAIntroller-setup.exe` + `.sha256`.
    - Uploads all four files (`cAIntroller-setup.exe*`, `cAIntroller-windows.zip*`) in the `package` artifact.
  - `release` job on `ubuntu-24.04`:
    - Verifies both `.sha256` checksum files (`cAIntroller-setup.exe.sha256` and `cAIntroller-windows.zip.sha256`) before uploading `package/*` to the `rolling` release.

### 5. Documentation Updates

- `README.md`, `docs/Downloads.md`, `docs/Getting-started.md`: present `cAIntroller-setup.exe` as the primary Windows download (with `cAIntroller-windows.zip` right beside it for portable use), and show launching cAIntroller from Start Menu or typing `caintroller` from any terminal.
- `docs/Commands.md`, `docs/Using-with-agents.md`, `AGENT-PROMPT.md`: show global `caintroller` commands (`caintroller status`, `caintroller press cross`, etc.) alongside portable `.\caintroller.exe` notes, plus bare `caintroller` and `caintroller --help`.
- `docs/Troubleshooting.md`, `docs/How-it-works.md`: mention the GUI tray icon, `Update Board` button, and updated local build steps.
- Keep `tools/build_docs.py` passing with zero broken links or unlisted top-level `docs/*.md` files.

## What Is Left to the Builder

- Exact WinForms control sizing, padding, typography, and visual styling (clean native Windows look).
- Exact C# source file organization (e.g., `caintroller-core.cs` + `caintroller.cs` + `caintroller-gui.cs`) provided `build.ps1` compiles cleanly with built-in `csc.exe`.
- Exact Inno Setup Pascal script implementation for safe `HKCU\Environment\Path` add/remove.
- Log buffer cap (e.g., 500-1000 lines) and UI-thread log batching details.

## Designer Calls (For User Review)

- **Start with Windows**: included as an opt-in checkbox (default OFF) writing to `HKCU\...\Run` with `--tray`.
- **Portable zip preserved**: `cAIntroller-windows.zip` remains in the GitHub release alongside `cAIntroller-setup.exe`, and includes `cAIntroller-gui.exe` as well.
- **Per-user install**: installs to `%LocalAppData%\cAIntroller` with no UAC/admin prompt.
- **Desktop shortcut**: optional installer checkbox, unchecked by default (Start Menu shortcut always created).
