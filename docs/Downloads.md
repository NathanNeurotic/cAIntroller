# Downloads

Every merge to `main` builds cAIntroller from source on GitHub and replaces these downloads, so the links always have the newest build.

> **For Windows 10 and 11, 64-bit**
>
> **[Download cAIntroller-setup.exe (Windows Installer)](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-setup.exe)**
>
> Installs to `%LocalAppData%\cAIntroller` (no admin prompt), adds `caintroller` to your `PATH`, creates a Start Menu shortcut, registers cleanly in Windows Installed Apps, and supports one-click self-updates from the app or `caintroller self-update`.

Prefer a portable folder without installing? **[Download cAIntroller-windows.zip](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-windows.zip)**.

[Release notes](https://github.com/NathanNeurotic/cAIntroller/releases/latest) list what changed, and say when the board needs new firmware too.

## What is inside

| File | What it is for |
|---|---|
| `cAIntroller-gui.exe` | The desktop app with status, controls, live log, and system tray |
| `caintroller.exe` | The CLI program that agents, scripts, and your terminal use (`caintroller` opens the GUI when run with no arguments) |
| `start.cmd` | Runs the console bridge directly if you prefer a plain terminal window |
| `AGENT-PROMPT.md` | The instructions to give your agent |
| `firmware` folder, `install.py` | The board firmware, if you cannot [install it from your browser](Install-firmware.md) |
| `blueretro` folder | Our [fixed BlueRetro](Fixed-BlueRetro.md) for the PS2 side, if the board has trouble reconnecting |
| `watch.py` | Shows what the board is doing, for [troubleshooting](Troubleshooting.md) |
| `docs` folder | These pages, for reading offline |

## Unknown publisher warning

The program is not signed, so Windows may warn about an unknown publisher. You can check the download against the SHA-256 checksum files ([cAIntroller-setup.exe.sha256](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-setup.exe.sha256) or [cAIntroller-windows.zip.sha256](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-windows.zip.sha256)):

```powershell
Get-FileHash cAIntroller-setup.exe
```

You can also [build it yourself](How-it-works.md#build-it-yourself).
