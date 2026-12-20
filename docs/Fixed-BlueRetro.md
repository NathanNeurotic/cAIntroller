# Fixed BlueRetro for the PS2

BlueRetro's own project closed in December 2025, and it has a bug that can stop the board from reconnecting. This is BlueRetro v25.04 with that one bug fixed. It goes on the **BlueRetro in your PS2**, not on the board plugged into your PC.

You only need it if the board sometimes stays on `WAITING` until you restart the PS2.

> **Only for plug-in BlueRetro adapters**
>
> We tested it on one plug-in (HW1) PS1/PS2 adapter. The download also has files for boards installed inside a console (HW2), but nobody has tried those yet. Do not install the HW1 files on an HW2 board, or on an adapter for another console.

## What it fixes

BlueRetro can mix up the board with another Bluetooth device nearby that is in pairing mode, such as a remote, keyboard or TV. Pairing then fails, and BlueRetro stops looking until it restarts. With the fix, the board reconnected after all 12 restarts we tried, in 3 to 4 seconds, with such a device nearby.

## Before you start

1. Turn the PS2 off and take the BlueRetro out of it.
2. Connect the BlueRetro to the PC with a USB data cable. Unplug the cAIntroller board, so you do not install this on the wrong one.
3. If you want to be able to undo this, [back up the BlueRetro](Install-firmware.md#back-up-the-board-first).

## From your browser

<!-- blueretro installer -->

Use Chrome or Edge on a PC. We have not tried this way yet.

1. Press **Install BlueRetro** and pick the port.
2. If it cannot connect, hold the BlueRetro's **BOOT** button, try again, and let go once the install starts.
3. If it asks about erasing, say no. That keeps your settings and paired controllers.

## With Python

Run this in the folder from [cAIntroller-windows.zip](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-windows.zip), with the BlueRetro's port instead of `COM5`:

```powershell
pip install esptool==4.8.1
python install.py COM5 600 blueretro/hw1
```

Hold **BOOT** until the long beep, then let go. Three short beeps mean it is installed. Your settings and paired controllers are kept.

## Afterwards

Put the BlueRetro back in the PS2 and turn it on. The board connects by itself.

[See the change and how it is built](https://github.com/NathanNeurotic/cAIntroller/tree/main/blueretro). BlueRetro is by Jacques Gagnon, under the Apache License 2.0. This is not an official BlueRetro release, so please report problems with it [to us](https://github.com/NathanNeurotic/cAIntroller/issues/new/choose).
