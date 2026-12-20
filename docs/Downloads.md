# Downloads

Every merge to `main` builds cAIntroller from source on GitHub and replaces this download, so the link always has the newest build.

> **For Windows 10 and 11, 64-bit**
>
> **[Download cAIntroller-windows.zip](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-windows.zip)**

[Release notes](https://github.com/NathanNeurotic/cAIntroller/releases/latest) list what changed, and say when the board needs new firmware too.

## What is inside

| File | What it is for |
|---|---|
| `start.cmd` | Runs the controller. Open this first |
| `caintroller.exe` | The program that agents and scripts use |
| `AGENT-PROMPT.md` | The instructions to give your agent |
| `firmware` folder, `install.py` | The board firmware, if you cannot [install it from your browser](Install-firmware.md) |
| `blueretro` folder | Our [fixed BlueRetro](Fixed-BlueRetro.md) for the PS2 side, if the board has trouble reconnecting |
| `watch.py` | Shows what the board is doing, for [troubleshooting](Troubleshooting.md) |
| `docs` folder | These pages, for reading offline |

## Unknown publisher warning

The program is not signed, so Windows may warn about an unknown publisher. You can check the download against the [SHA-256 file](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-windows.zip.sha256):

```powershell
Get-FileHash cAIntroller-windows.zip
```

You can also [build it yourself](How-it-works.md#build-it-yourself).
