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

**2. Install cAIntroller.** Run [cAIntroller-setup.exe](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-setup.exe). It installs for your user account (no admin prompt), adds `caintroller` to your `PATH`, and adds **cAIntroller** to the Start Menu. (If you prefer a portable folder, extract [cAIntroller-windows.zip](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-windows.zip) instead.)

**3. Turn on the PS2.** Switch off other controllers paired to its BlueRetro, so it is looking for a new one.

**4. Start cAIntroller.** Open **cAIntroller** from the Start Menu, or type `caintroller` in any terminal (if you extracted the portable zip instead, open `cAIntroller-gui.exe` or run `.\caintroller.exe` from that folder). Within about 30 seconds the status should show `CONNECTED`. You can minimize or close the window to the system tray and it will keep running in the background.

Windows may warn that the program is from an unknown publisher, because it is not signed. If you would rather not trust the download, you can [build it yourself](How-it-works.md#build-it-yourself).

**5. Open OBS** so it shows the PS2. Keep it open and not minimized.

**6. Try it.** Open any terminal:

```powershell
caintroller status
caintroller press down
caintroller shot screen.png
```

The menu on the PS2 should move, and `screen.png` should show your OBS window. (If you used the portable zip without installing, run `.\caintroller.exe` from the extracted folder.)

**7. Turn on vibration,** if you use a DualSense. BlueRetro ignores the PS2's vibration until this is set. You only need to do it once: click **Enable BlueRetro Rumble** in the cAIntroller window, or run:

```powershell
caintroller rumble-on
```

Vibration must also be on in the game. If it does not work, see [Troubleshooting](Troubleshooting.md#buttons-work-but-the-dualsense-does-not-vibrate).

Next: [give it to your agent](Using-with-agents.md).

## Updating

Release builds check GitHub in the background on startup. When **Check for Updates** changes to **Update to build N**, click it to upgrade and relaunch cAIntroller. The installer must match both the published SHA-256 checksum and the digest of the build you selected. If the release changed while the app was open, check again.

You can also check first and then start the installer from a terminal.

```powershell
caintroller self-update --check
caintroller self-update
```

For a portable update, quit cAIntroller, download the zip again and replace the old files. Choosing the installer in the portable app or using `self-update --force` installs the rolling build separately and leaves the zip copy unchanged. The force option also permits a reinstall or downgrade. Run `caintroller version` to see which copy is on your PATH.

If you run the bridge in a console, restart `caintroller serve` after installation. Finish any board update before installing. The board only needs new firmware when the release notes say so.
