# Getting started

## What you need

- **A PS2 with a [BlueRetro](https://github.com/darthcloud/BlueRetro) adapter** in the first controller port.
- **A second ESP32 board with USB.** It must be an original ESP32, such as a common "ESP32 DevKit". A spare BlueRetro built on one works too. ESP32-S2, S3 and C3 boards will not work with the ready-made firmware.
- **A video capture device**, shown in [OBS Studio](https://obsproject.com/).
- **Windows 10 or 11**, 64-bit.
- Optional: a DualSense or Xbox controller connected to the PC, so you can play too.

The second board is needed because Windows does not let programs advertise themselves as a Bluetooth gamepad.

## Set it up

**1. Install the firmware on the second board.** Plug it into the PC and follow [Installing the board firmware](Install-firmware.md). This replaces whatever is on the board.

**2. Download cAIntroller.** Get [cAIntroller-windows.zip](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-windows.zip) and extract it to a folder you will keep.

**3. Turn on the PS2.** Switch off other controllers paired to its BlueRetro, so it is looking for a new one.

**4. Open `start.cmd`.** Leave its window open. Within about 30 seconds it should say:

```
bluetooth: CONNECTED
```

Windows may warn that the program is from an unknown publisher, because it is not signed. If you would rather not trust the download, you can [build it yourself](How-it-works.md#build-it-yourself).

**5. Open OBS** so it shows the PS2. Keep it open and not minimized.

**6. Try it.** Open a terminal in the same folder:

```powershell
.\caintroller.exe status
.\caintroller.exe press down
.\caintroller.exe shot screen.png
```

The menu on the PS2 should move, and `screen.png` should show your OBS window.

**7. Turn on vibration,** if you use a DualSense. BlueRetro ignores the PS2's vibration until this is set. You only need to do it once:

```powershell
.\caintroller.exe rumble-on
```

Vibration must also be on in the game. If it does not work, see [Troubleshooting](Troubleshooting.md#buttons-work-but-the-dualsense-does-not-vibrate).

Next: [give it to your agent](Using-with-agents.md).

## Updating

Close the `start.cmd` window, download the zip again, and replace the old files. The link always has the newest build. `caintroller.exe version` shows which one you have.

The board only needs new firmware when the release notes say so.
