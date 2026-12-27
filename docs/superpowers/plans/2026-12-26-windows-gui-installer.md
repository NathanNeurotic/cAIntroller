# cAIntroller Windows GUI, Global CLI, and Installer Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn cAIntroller into an installable Windows desktop application (`cAIntroller-setup.exe` in GitHub releases) with a native WinForms GUI and system tray matching `PS2-Servers`, plus a global `caintroller` CLI runnable from any directory.

**Architecture:** Split `caintroller.cs` into a shared zero-dependency C# core (`caintroller-core.cs`) compiled into both `caintroller.exe` (console CLI, `/target:exe`) and `cAIntroller-gui.exe` (WinForms GUI + `NotifyIcon` tray, `/target:winexe`) via Windows' built-in `.NET Framework 4.x` `csc.exe`. Both share one single-instance mutex (`Local\cAIntroller-Bridge`) and named pipe (`caintroller`), and GitHub Actions packages both binaries alongside `firmware/` and `blueretro/` into `cAIntroller-setup.exe` (Inno Setup 6) and `cAIntroller-windows.zip`.

**Tech Stack:** C# / `.NET Framework 4.x` (`csc.exe`, `System.Windows.Forms`, `System.Drawing`, WinRT `Windows.Devices.Enumeration`), PowerShell 5.1 (`build.ps1`), Inno Setup 6 (`installer/cAIntroller.iss`), ImageMagick (`assets/caintroller.ico`), GitHub Actions (`.github/workflows/release.yml`), Python (`tools/build_docs.py`).

**Spec:** `docs/superpowers/specs/2026-12-26-windows-gui-installer-design.md`

## Global Constraints

- Windows 10/11 x64, compiled with built-in `.NET Framework 4.x` `csc.exe` (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`); zero external SDKs, NuGet packages, or bundled runtimes.
- Per-user installation to `%LocalAppData%\cAIntroller` (`PrivilegesRequired=lowest`, no admin/UAC prompt).
- Zero console window flash when launching `cAIntroller-gui.exe` from Start Menu or bare `caintroller`.
- Backward-compatible `caintroller` named pipe protocol and exact stdout/exit-code behavior for all existing CLI commands (`status`, `press`, `seq`, `stick`, `release`, `shot`, `rumble-test`, `rumble-on`, `update`, `stop`, `version`, `serve`).
- If `NotifyIcon` creation fails, disable close/minimize-to-tray so closing `X` quits cleanly and never traps a hidden window.
- Default `firmware\firmware.bin` lookup in `update` must resolve via `AppDomain.CurrentDomain.BaseDirectory` regardless of caller CWD.
- Never ship `docs/superpowers/` inside `cAIntroller-windows.zip` or `cAIntroller-setup.exe`.
- `tools/build_docs.py` must pass with zero broken links or unlisted top-level `docs/*.md` files.

## Review Focus

1. **Single-instance mutex contention and `AbandonedMutexException` recovery:** Starting a second bridge (`serve` or GUI) must refuse cleanly or focus the running GUI, and an abandoned mutex from a killed process must be recovered cleanly instead of crashing startup. (Pinned in Task 2 and Task 3)
2. **Missing, empty, or malformed `settings.ini`:** Missing file, blank lines, unknown keys, or invalid booleans must fall back to defaults (`CloseToTray=true`, `MinimizeToTray=true`, `ComPort=Auto`) without throwing. (Pinned in Task 2)
3. **Bare `caintroller` edge cases:** When headless `caintroller serve` is running, bare `caintroller` must print a clear status line and exit `0`; when `cAIntroller-gui.exe` is missing beside `caintroller.exe`, bare `caintroller` must print usage and exit `2` instead of throwing `Win32Exception`. (Pinned in Task 3)
4. **`Update Board` serial port pause/resume race:** Pausing the board for OTA firmware update must cleanly dispose the open `SerialPort` and prevent `BoardLoop` from reopening it until `ResumeBoard()` is called. (Pinned in Task 2)
5. **User `PATH` add/remove edge cases in Inno Setup:** Matching `{app}` in `HKCU\Environment\Path` must compare complete semicolon-delimited entries case-insensitively with trailing backslashes normalized, so it never duplicates `{app}` and never strips a prefix match like `%LocalAppData%\cAIntroller-old`. (Pinned in Task 5)

---

### Task 1: Generate Application Icon and C# Test Harness Scaffold

**Files:**
- Create: `assets/caintroller.ico`
- Create: `tests/run-tests.ps1`
- Create: `tests/caintroller-tests.cs`
- Modify: `.gitignore` (ensure `tests/*.exe` is ignored)

**Interfaces:**
- Produces: `assets/caintroller.ico` (multi-size icon containing 16, 24, 32, 48, 64, 256 px frames), `tests/run-tests.ps1` (compiles `caintroller-core.cs` + `tests/caintroller-tests.cs` with `csc.exe` and runs `tests/caintroller-tests.exe`, returning its exit code).

- [ ] **Step 1: Generate `assets/caintroller.ico` from `site/assets/favicon.svg`**

Run:
```powershell
New-Item -ItemType Directory -Force -Path assets | Out-Null
magick -background none site/assets/favicon.svg -define icon:auto-resize=256,64,48,32,24,16 assets/caintroller.ico
```

- [ ] **Step 2: Verify all six icon resolutions exist and are non-empty**

Run:
```powershell
magick identify assets/caintroller.ico
```
Expected: 6 lines showing `256x256`, `64x64`, `48x48`, `32x32`, `24x24`, `16x16`.

- [ ] **Step 3: Create the zero-dependency C# test runner `tests/run-tests.ps1` and initial `tests/caintroller-tests.cs`**

`tests/run-tests.ps1` compiles `tests/caintroller-tests.cs` (plus `caintroller-core.cs` when present) using the same `.NET Framework 4.x` `csc.exe` references as `build.ps1` (plus `System.Windows.Forms.dll`), executes the test binary, and exits with its exit code. `tests/caintroller-tests.cs` provides minimal `Assert(bool cond, string msg)` and `AssertEqual<T>(T expected, T actual, string msg)` helpers and a test registry loop printing `PASS <name>` / `FAIL <name>: <msg>`.

- [ ] **Step 4: Run test runner to verify scaffold works**

Run: `powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1`
Expected: `0 failed` and exit code `0`.

- [ ] **Step 5: Commit**

```powershell
git add assets/caintroller.ico tests/run-tests.ps1 tests/caintroller-tests.cs
git commit -m "build: add application icon and C# test harness"
```

---

### Task 2: Extract Shared Core (`caintroller-core.cs`) with Lifecycle, Settings, Startup Registry, and Mutex

**Files:**
- Create: `caintroller-core.cs`
- Modify: `caintroller.cs` (switch to consuming `caintroller-core.cs`)
- Modify: `build.ps1` (compile `caintroller-core.cs` together with `caintroller.cs`)
- Modify: `tests/caintroller-tests.cs`

**Interfaces:**
- Produces in `caintroller-core.cs`:
  - `public static class AppMeta`: `public static string Version()`, `public static string InstallDir()`, `public static string DefaultFirmwarePath()`
  - `public class AppSettings`: properties `bool CloseToTray` (default `true`), `bool MinimizeToTray` (default `true`), `string ComPort` (default `"Auto"`). Static methods `AppSettings Load(string path = null)` and `void Save(string path = null)` (default path `%LocalAppData%\cAIntroller\settings.ini`).
  - `public static class StartupRegistry`: `bool IsEnabled(string subKey = DefaultRunKey, string valueName = "cAIntroller")`, `void SetEnabled(bool enabled, string exePath, string subKey = DefaultRunKey, string valueName = "cAIntroller")` (writes `"\"<exePath>\" --tray"` when enabled, deletes value when disabled).
  - `public static class PipeClient`: `int Send(string line, string pipeName = BridgeCore.DefaultPipeName, int timeoutMs = 3000, out string response)` (returns `0` on non-ERROR reply, `1` on ERROR or timeout).
  - `public static class ScreenShot`: `int CaptureObs(string file)`
  - `public static class BoardUpdater`: `void Update(string comPort, string firmwarePath, Action<string> progress)`
  - `public class BridgeCore : IDisposable`:
    - Constants: `DefaultPipeName = "caintroller"`, `DefaultMutexName = @"Local\cAIntroller-Bridge"`.
    - Constructor: `BridgeCore(string pipeName = DefaultPipeName, string mutexName = DefaultMutexName, bool headless = true, bool enableLocalPads = true)`
    - Events/callbacks: `Action<string> OnLog`, `Action OnStateChanged`, `Action OnShowRequested`, `Action OnStopRequested`.
    - Properties: `string Link`, `string ActivePort`, `string RequestedPort`, `bool IsBoardPaused`.
    - Methods: `bool TryAcquireSingleInstance()`, `void Start(string comPort)`, `void Reconnect(string comPort)`, `void PauseBoard()`, `void ResumeBoard()`, `void Stop()`, `string HandleCommand(string line)`, `string RunRumbleTest()`, `string RunRumbleOn()`, `void Neutral()`, `static byte DirsToHat(int d)`.
  - `public static class LocalPads`: existing DualSense USB/BT + Xbox XInput implementation, updated to call `BridgeCore.NotifyInputChanged()` and fire `Action OnPadsChanged` when pads appear/disappear.

- [ ] **Step 1: Write failing unit and pipe tests in `tests/caintroller-tests.cs`**

Add tests pinning:
- `TestSettingsDefaultsWhenMissing`: loading from a nonexistent temp file returns `CloseToTray == true`, `MinimizeToTray == true`, `ComPort == "Auto"`.
- `TestSettingsRoundTripAndMalformedInput`: saving and reloading preserves custom values; malformed lines (`garbage`, `CloseToTray=notabool`, blank lines) fall back to defaults without throwing.
- `TestStartupRegistryRoundTrip`: using a temporary test subkey `Software\cAIntrollerTest-<guid>`, `SetEnabled(true, @"C:\App\cAIntroller-gui.exe", key)` sets `"\"C:\App\cAIntroller-gui.exe\" --tray"` and `IsEnabled(..., key)` returns `true`; `SetEnabled(false, ..., key)` removes it and cleans up the test key.
- `TestBridgeMutexAndAbandonedRecovery`: first `BridgeCore` acquires unique test mutex; second `BridgeCore` on same mutex returns `false` from `TryAcquireSingleInstance()`; a thread that acquires a mutex and exits without releasing triggers `AbandonedMutexException`, which `TryAcquireSingleInstance()` catches and treats as acquired (`true`).
- `TestPipeShowStopAndStatus`: start `BridgeCore` on unique test pipe/mutex with `headless: false`, `enableLocalPads: false`; send `status` (starts with `NO BOARD`), send `show` (returns `OK` and sets `showFired = true`), send `stop` (returns `OK` and sets `stopFired = true`). Repeat with `headless: true` and assert `show` returns `OK headless`.
- `TestPauseBoardPreventsReopen`: calling `PauseBoard()` sets `IsBoardPaused == true` and `Link == "PAUSED"` (or `"NO BOARD"` while paused), and `ResumeBoard()` clears `IsBoardPaused == false`.

- [ ] **Step 2: Run test runner to confirm failure**

Run: `powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1`
Expected: FAIL (missing `caintroller-core.cs` types).

- [ ] **Step 3: Implement `caintroller-core.cs` and update `caintroller.cs` + `build.ps1`**

Move all shared bridge/serial/HID/screenshot/update logic out of `caintroller.cs` into `caintroller-core.cs`, keeping every existing command response and HID rumble detail identical.
- In `BridgeCore.Start`, call `timeBeginPeriod(1)` and track a flag so `Stop()` calls `timeEndPeriod(1)` once.
- In `BridgeCore.BoardLoop`, check a `ManualResetEventSlim boardAllowed` (reset by `PauseBoard()`, set by `ResumeBoard()`), dispose the open `SerialPort` inside `PauseBoard()` so `ReadLine()` unblocks promptly, and wait on `boardAllowed` before reopening so `BoardUpdater.Update` has exclusive COM port access.
- In `BridgeCore.ServePipe`, stop cleanly when `stopRequested` is set (and connect a dummy client in `Stop()` to unblock `WaitForConnection()` cleanly).
- Update `build.ps1` to pass `caintroller-core.cs` and `caintroller.cs` to `csc.exe`, plus `/win32icon:$PSScriptRoot\assets\caintroller.ico`.

- [ ] **Step 4: Run tests and verify `build.ps1` compiles cleanly**

Run:
```powershell
powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1
powershell -ExecutionPolicy Bypass -File build.ps1 -Out "$env:TEMP\caintroller-t2.exe" -Version "test build"
& "$env:TEMP\caintroller-t2.exe" version
Remove-Item "$env:TEMP\caintroller-t2.exe"
```
Expected: All unit/pipe tests PASS; `caintroller-t2.exe version` prints `cAIntroller test build`.

- [ ] **Step 5: Commit**

```powershell
git add caintroller-core.cs caintroller.cs build.ps1 tests/caintroller-tests.cs
git commit -m "refactor: extract shared bridge core, settings, and single-instance mutex"
```

---

### Task 3: Update Console CLI (`caintroller.cs`) for Global Launch, `--help`, `gui`, and Single-Instance `serve`

**Files:**
- Modify: `caintroller.cs`
- Modify: `tests/caintroller-tests.cs`

**Interfaces:**
- Consumes: `BridgeCore`, `PipeClient`, `BoardUpdater`, `ScreenShot`, `AppMeta` from `caintroller-core.cs`.
- Produces in `caintroller.cs`:
  - `Program.Main(string[] args)`:
    - `args.Length == 0` (bare `caintroller`): sends `show` via `PipeClient.Send("show", timeoutMs: 500)`. If `OK`, exits `0`. If `OK headless`, prints `cAIntroller is already running in console mode.` and exits `0`. Otherwise looks for `cAIntroller-gui.exe` in `AppMeta.InstallDir()`; if found, starts it detached (`UseShellExecute = false`) and exits `0`; if missing, prints usage and exits `2`.
    - `help`, `-h`, `--help`: prints updated usage (including bare `caintroller`, `gui`, `help`) and exits `0`.
    - `gui [--tray] [COMx]`: sends `show` first (unless `--tray` is passed); if already running as GUI, exits `0`; otherwise starts `cAIntroller-gui.exe` with forwarded args and exits `0` (or prints `ERROR cAIntroller-gui.exe not found` and exits `1`).
    - `serve [COMx]`: calls `TryAcquireSingleInstance()`; if false, prints `ERROR cAIntroller is already running` to stderr/stdout and exits `1`.
    - All other commands (`status`, `press`, `seq`, `stick`, `release`, `shot`, `rumble-test`, `rumble-on`, `update`, `stop`, `version`): identical behavior and exit codes.
  - Also supports optional env vars `CAINTROLLER_PIPE` and `CAINTROLLER_MUTEX` (defaulting to `BridgeCore.DefaultPipeName` / `BridgeCore.DefaultMutexName`) so integration tests can exercise the real compiled `.exe` binaries in complete isolation from the user's running session.

- [ ] **Step 1: Write failing CLI integration tests in `tests/caintroller-tests.cs`**

Add tests executing a freshly compiled test copy of `caintroller.exe` in a temp directory with isolated `CAINTROLLER_PIPE` / `CAINTROLLER_MUTEX`:
- `TestCliHelpExitZero`: `--help`, `-h`, and `help` all exit `0` and stdout includes `caintroller status` and `caintroller rumble-on`.
- `TestCliBareWithoutGuiFallsBackToUsage`: running bare `caintroller.exe` in a temp folder with no `cAIntroller-gui.exe` and no running pipe exits `2` and prints usage.
- `TestCliBareWithRunningHeadlessPrintsMessage`: with an in-process `BridgeCore(testPipe, testMutex, headless: true, enableLocalPads: false)` running, bare `caintroller.exe` exits `0` and prints `already running in console mode`.
- `TestCliBareWithRunningGuiSendsShow`: with an in-process `BridgeCore(testPipe, testMutex, headless: false, enableLocalPads: false)` running, bare `caintroller.exe` exits `0` and fires `OnShowRequested`.
- `TestCliServeRejectsSecondInstance`: with `testMutex` already held, `caintroller.exe serve` exits `1` and outputs `ERROR cAIntroller is already running`.

- [ ] **Step 2: Run tests to verify failure**

Run: `powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1`
Expected: FAIL on the new CLI tests.

- [ ] **Step 3: Implement updated CLI routing in `caintroller.cs`**

Add `CAINTROLLER_PIPE` / `CAINTROLLER_MUTEX` lookup helper, bare-command launch/focus logic, `help`/`-h`/`--help`, `gui`, and single-instance check in `serve`.

- [ ] **Step 4: Run tests to verify all pass**

Run: `powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1`
Expected: All tests PASS, exit code `0`.

- [ ] **Step 5: Commit**

```powershell
git add caintroller.cs tests/caintroller-tests.cs
git commit -m "feat: launch or focus GUI on bare caintroller and add --help"
```

---

### Task 4: Implement Native WinForms GUI and System Tray (`caintroller-gui.cs`)

**Files:**
- Create: `caintroller-gui.cs`
- Modify: `build.ps1` (compile `cAIntroller-gui.exe` with `/target:winexe`, `/r:System.Windows.Forms.dll`, `/win32icon:assets/caintroller.ico`, optional `-GuiOut` parameter)
- Modify: `tests/caintroller-tests.cs`

**Interfaces:**
- Consumes: `BridgeCore`, `LocalPads`, `BoardUpdater`, `PipeClient`, `AppSettings`, `StartupRegistry`, `AppMeta` from `caintroller-core.cs`.
- Produces: `cAIntroller-gui.exe` (`/target:winexe`):
  - CLI args: `--tray` (start hidden in tray without showing form), optional `COMx` (override port for this session).
  - Respects `CAINTROLLER_PIPE`, `CAINTROLLER_MUTEX`, and `CAINTROLLER_SETTINGS` env vars for isolated automated testing.
  - Exposes pipe `show` (restores/activates main window) and `stop` (graceful shutdown, removes tray icon, exits `0`).

- [ ] **Step 1: Write failing GUI end-to-end smoke test in `tests/caintroller-tests.cs`**

Add `TestGuiTrayLifecycleAndSingleInstance`:
- Launches compiled `cAIntroller-gui.exe --tray` with unique `CAINTROLLER_PIPE`, `CAINTROLLER_MUTEX`, and temp `CAINTROLLER_SETTINGS`.
- Polls `PipeClient.Send("status", testPipe)` up to 5 seconds until response starts with `NO BOARD` (or `WAITING`/`CONNECTED`) — proving GUI booted cleanly and owns the pipe.
- Launches a second `cAIntroller-gui.exe` with the same env vars and asserts it exits within 3 seconds with exit code `0` (single-instance focus handoff, did not stay running).
- Sends `stop` via `PipeClient.Send("stop", testPipe)` and asserts the first GUI process exits cleanly within 5 seconds with exit code `0`.

- [ ] **Step 2: Run tests to verify failure**

Run: `powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1`
Expected: FAIL (`cAIntroller-gui.exe` does not exist yet).

- [ ] **Step 3: Implement `caintroller-gui.cs` and update `build.ps1`**

Implement `MainForm : Form` and `GuiProgram.Main(string[] args)`:
- Call `SetProcessDPIAware()`, `Application.EnableVisualStyles()`, `Application.SetCompatibleTextRenderingDefault(false)`.
- Single-instance check via `bridge.TryAcquireSingleInstance()`: if false, send `show` over pipe and exit `0`.
- Load `AppSettings.Load(settingsPath)`. Start `bridge.Start(effectiveComPort)` (where `Auto` passes `null`).
- Window UI:
  - Title: `cAIntroller`, embedded app icon via `Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location)`.
  - Status group: BlueRetro link status label (`CONNECTED`, `WAITING`, `PAIRING`, `NO BOARD`, `PAUSED`), active COM port label, local controllers label (`LocalPads.Names()`).
  - Port row: `ComboBox` (`Auto` + `SerialPort.GetPortNames()`) + `Refresh` button; selecting a port saves `settings.ComPort` and calls `bridge.Reconnect(...)`.
  - Action buttons:
    - `Rumble Test`: runs `bridge.RunRumbleTest()` on a background thread, logs and shows brief status feedback.
    - `Enable BlueRetro Rumble`: enabled only when `bridge.Link == "CONNECTED"`; runs `bridge.RunRumbleOn()` on a background thread.
    - `Update Board`: prompts with `OpenFileDialog` or confirmation defaulting to `AppMeta.DefaultFirmwarePath()` (if bundled file exists, ask Yes/No to use it or browse; if missing, open file picker), calls `bridge.PauseBoard()`, runs `BoardUpdater.Update(...)` on a background thread streaming progress lines to the live log, then always calls `bridge.ResumeBoard()` in `finally`.
    - `Open Folder`: `Process.Start("explorer.exe", AppMeta.InstallDir())`.
  - Options row: `Close to tray` checkbox (default ON), `Minimize to tray` checkbox (default ON), `Start with Windows` checkbox (reads/writes `StartupRegistry.IsEnabled()` / `SetEnabled(..., exePath)`).
  - Live log: read-only multiline monospace `TextBox` (`ScrollBars.Vertical`), capped at 500 lines, drained on a 100 ms WinForms timer from a thread-safe `ConcurrentQueue<string>`, plus `Copy Log` and `Clear` buttons.
  - Footer: version label (`cAIntroller <version>`) and `Quit` button (sets `allowClose = true` and closes).
- System tray (`NotifyIcon`):
  - Wrap initialization in `try/catch`; if it fails, set `trayAvailable = false`, uncheck/disable the two tray checkboxes, so closing `X` always exits cleanly.
  - Tooltip updates on state change (`"cAIntroller - " + link`, truncated to 63 chars for WinForms `NotifyIcon.Text` limit).
  - Left-click / double-click restores window (`Show()`, `ShowInTaskbar = true`, `WindowState = Normal`, `Activate()`).
  - Right-click `ContextMenuStrip`: disabled status header, bold `Open cAIntroller`, `Rumble Test`, separator, `Quit`.
  - `FormClosing`: if `!allowClose && closeToTray && trayAvailable && e.CloseReason == CloseReason.UserClosing`, set `e.Cancel = true`, hide window, `ShowInTaskbar = false`.
  - `Resize`: if `WindowState == FormWindowState.Minimized && minimizeToTray && trayAvailable`, hide window, `ShowInTaskbar = false`.
  - `--tray`: override `SetVisibleCore(bool value)` so initial startup with `--tray` never flashes the window on screen until `ShowFromTray()` is called.
  - `bridge.OnShowRequested` -> `BeginInvoke(ShowFromTray)`; `bridge.OnStopRequested` -> `BeginInvoke(QuitCleanly)`.
  - On exit: `notifyIcon.Visible = false`, `notifyIcon.Dispose()`, `bridge.Dispose()`.
- Update `build.ps1` to compile both `$Out` (`caintroller.exe`) and `$GuiOut` (default `cAIntroller-gui.exe` in the same directory as `$Out`).

- [ ] **Step 4: Run full test suite and verify both binaries build cleanly**

Run:
```powershell
powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1
```
Expected: All tests including `TestGuiTrayLifecycleAndSingleInstance` PASS, exit code `0`.

- [ ] **Step 5: Commit**

```powershell
git add caintroller-gui.cs build.ps1 tests/caintroller-tests.cs
git commit -m "feat: add WinForms GUI with system tray and single-instance support"
```

---

### Task 5: Create Inno Setup Installer (`installer/cAIntroller.iss`) and Update Release Workflow

**Files:**
- Create: `installer/cAIntroller.iss`
- Modify: `build.ps1` (add optional `-BuildInstaller` switch calling `ISCC.exe`)
- Modify: `.github/workflows/release.yml`
- Create: `tests/test-installer-config.py`

**Interfaces:**
- Consumes: built `caintroller.exe`, `cAIntroller-gui.exe`, `assets/caintroller.ico`, staged `pkg/cAIntroller` folder.
- Produces: `cAIntroller-setup.exe` and `cAIntroller-setup.exe.sha256` alongside `cAIntroller-windows.zip` and `cAIntroller-windows.zip.sha256` in the GitHub release.

- [ ] **Step 1: Write failing validation tests in `tests/test-installer-config.py`**

Tests check:
- `installer/cAIntroller.iss` exists and contains `PrivilegesRequired=lowest`, `DefaultDirName={localappdata}\cAIntroller`, `ChangesEnvironment=yes`, `ArchitecturesAllowed=x64compatible`, `cAIntroller-gui.exe`, `caintroller.exe`, `stop` hook for upgrades/uninstall, `Run` key cleanup on uninstall, and `HKCU\Environment\Path` add/remove Pascal code.
- Pure-logic verification of the exact semicolon-delimited PATH add/remove algorithm (porting/mirroring the normalization rules: case-insensitive, trailing `\` stripped, handles empty PATH, avoids duplicates, never strips `cAIntroller-old` when removing `cAIntroller`).
- `.github/workflows/release.yml` parses cleanly as valid YAML, builds `cAIntroller-setup.exe` + `.sha256`, excludes `docs/superpowers` from staged `docs/`, uploads both setup and zip artifacts, and verifies both `.sha256` files in the `release` job.

- [ ] **Step 2: Run validation script to verify failure**

Run: `python tests/test-installer-config.py`
Expected: FAIL (`installer/cAIntroller.iss` missing).

- [ ] **Step 3: Write `installer/cAIntroller.iss`, update `build.ps1`, and update `.github/workflows/release.yml`**

- `installer/cAIntroller.iss`:
  - Accepts `/DAppVersion=...`, `/DSourceDir=...`, `/DOutputDir=...` preprocessor defines (with sensible defaults for local builds).
  - `[Setup]`: stable `AppId={{E6F4E7B2-7C8A-4D59-9B61-3C41C6D58F12}}`, `AppName=cAIntroller`, `AppVersion={#AppVersion}`, `AppPublisher=NathanNeurotic`, `AppPublisherURL=https://github.com/NathanNeurotic/cAIntroller`, `DefaultDirName={localappdata}\cAIntroller`, `DisableProgramGroupPage=yes`, `PrivilegesRequired=lowest`, `ArchitecturesAllowed=x64compatible`, `ArchitecturesInstallIn64BitMode=x64compatible`, `ChangesEnvironment=yes`, `SetupIconFile=..\assets\caintroller.ico`, `UninstallDisplayIcon={app}\cAIntroller-gui.exe`, `OutputBaseFilename=cAIntroller-setup`, `Compression=lzma2`, `SolidCompression=yes`, `WizardStyle=modern`.
  - `[Tasks]`: `desktopicon` (`Flags: unchecked`, Description: `Create a &desktop shortcut`).
  - `[Files]`: `Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs` (where staging directory excludes `docs\superpowers`).
  - `[Icons]`: Start Menu `{autoprograms}\cAIntroller` -> `{app}\cAIntroller-gui.exe`; Desktop `{autodesktop}\cAIntroller` -> `{app}\cAIntroller-gui.exe` (`Tasks: desktopicon`).
  - `[Run]`: `{app}\cAIntroller-gui.exe` (`Description: "Launch cAIntroller"; Flags: nowait postinstall skipifsilent`).
  - `[Code]`:
    - `NormalizePathEntry(S)`: trims whitespace and trailing `\`, lowercases.
    - `AddDirToUserPath(Dir)` / `RemoveDirFromUserPath(Dir)`: reads `HKCU\Environment\Path` with `RegQueryStringValue`, splits on `;`, skips empty segments, deduplicates / filters using `NormalizePathEntry`, writes back with `RegWriteExpandStringValue` (preserving `%USERPROFILE%` etc.). Called in `CurStepChanged(ssPostInstall)` and `CurUninstallStepChanged(usPostUninstall)`.
    - `StopRunningInstance(Dir)`: if `Dir + '\caintroller.exe'` exists, runs `Exec(Dir + '\caintroller.exe', 'stop', Dir, SW_HIDE, ewWaitUntilTerminated, ResultCode)` and sleeps 400 ms so files are unlocked. Called in `PrepareToInstall` and `InitializeUninstall`.
    - `CurUninstallStepChanged(usPostUninstall)`: also deletes `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\cAIntroller` if present.
- `.github/workflows/release.yml`:
  - In `package` job:
    - Run `./build.ps1 -Out "$PWD/$d/caintroller.exe" -Version "$env:VERSION ($($env:GITHUB_SHA.Substring(0,7)))"`.
    - Verify both `$d/caintroller.exe` (`version`, `--help`) and `$d/cAIntroller-gui.exe` exist.
    - Copy only `docs/*.md` and `docs/screen.png` into `$d/docs` (explicitly excluding `docs/superpowers`).
    - Build `cAIntroller-windows.zip` + `.sha256`.
    - Locate `ISCC.exe` (`C:\Program Files (x86)\Inno Setup 6\ISCC.exe` or on `PATH`), run `ISCC.exe /DAppVersion="$env:VERSION" /DSourceDir="$PWD/$d" /DOutputDir="$PWD" installer/cAIntroller.iss`, generate `cAIntroller-setup.exe.sha256`.
    - Upload `cAIntroller-windows.zip*` and `cAIntroller-setup.exe*` in the `package` artifact.
  - In `release` job:
    - Verify both `cAIntroller-windows.zip.sha256` and `cAIntroller-setup.exe.sha256`.
- `build.ps1`: add optional `-BuildInstaller` switch that stages files and runs `ISCC.exe` if found (exiting with a clear install hint if `ISCC.exe` is not installed).

- [ ] **Step 4: Run validation tests (and compile with `ISCC.exe` if available locally)**

Run: `python tests/test-installer-config.py`
Expected: PASS, exit code `0`.

- [ ] **Step 5: Commit**

```powershell
git add installer/cAIntroller.iss build.ps1 .github/workflows/release.yml tests/test-installer-config.py
git commit -m "build: add Inno Setup Windows installer and publish in GitHub release"
```

---

### Task 6: Update Documentation and Agent Prompt, Verify Full Build and Docs Pipeline

**Files:**
- Modify: `README.md`
- Modify: `AGENT-PROMPT.md`
- Modify: `docs/Downloads.md`
- Modify: `docs/Getting-started.md`
- Modify: `docs/Commands.md`
- Modify: `docs/Using-with-agents.md`
- Modify: `docs/Troubleshooting.md`
- Modify: `docs/How-it-works.md`
- Modify: `docs/Home.md`

**Interfaces:**
- Consumes: final CLI commands, GUI tray features, and GitHub release artifact filenames (`cAIntroller-setup.exe`, `cAIntroller-windows.zip`) from Tasks 3-5.

- [ ] **Step 1: Update user docs, README, and `AGENT-PROMPT.md`**

- `README.md`, `docs/Downloads.md`, `docs/Getting-started.md`: lead with `cAIntroller-setup.exe` (`https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-setup.exe`) as the recommended Windows installer, keep `cAIntroller-windows.zip` right below it as the portable option, explain launching from Start Menu or typing `caintroller` from any terminal, and explain minimizing/closing to the system tray.
- `docs/Commands.md`, `docs/Using-with-agents.md`, `AGENT-PROMPT.md`: show global `caintroller` commands (`caintroller`, `caintroller status`, `caintroller press cross`, `caintroller --help`) first, with a short note for portable zip users (`.\caintroller.exe`). Update `AGENT-PROMPT.md` so agents can run `caintroller status` from anywhere if installed (and fall back to the folder's `caintroller.exe` if portable).
- `docs/Troubleshooting.md`, `docs/How-it-works.md`, `docs/Home.md`: mention the GUI window, tray icon, `Update Board` button, `cAIntroller-gui.exe`, and updated `build.ps1` output.

- [ ] **Step 2: Run `tools/build_docs.py` and verify zero broken links or unlisted pages**

Run:
```powershell
python tools/build_docs.py "$env:TEMP\caintroller-site-test" "$env:TEMP\caintroller-wiki-test" "test build"
Remove-Item -Recurse -Force "$env:TEMP\caintroller-site-test", "$env:TEMP\caintroller-wiki-test"
```
Expected: prints `built 11 pages` and exits `0`.

- [ ] **Step 3: Run full test suite and rebuild local binaries**

Run:
```powershell
powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1
python tests/test-installer-config.py
```
Expected: All tests PASS with exit code `0`.

- [ ] **Step 4: Commit**

```powershell
git add README.md AGENT-PROMPT.md docs/Downloads.md docs/Getting-started.md docs/Commands.md docs/Using-with-agents.md docs/Troubleshooting.md docs/How-it-works.md docs/Home.md
git commit -m "docs: document Windows installer, GUI tray app, and global CLI"
```
