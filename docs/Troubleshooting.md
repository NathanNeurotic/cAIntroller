# Troubleshooting

Start with `caintroller status` (or check the **cAIntroller** window).

| It says | What to do |
|---|---|
| `'caintroller serve' is not running` | Run `caintroller` or open **cAIntroller** from the Start Menu |
| `NO BOARD` | Check the USB cable, and close anything else using the port. The log in the cAIntroller window says more |
| `WAITING` | The board is ready, but the PS2's BlueRetro has not found it. See below |
| `PAIRING` for over a minute | Restart the BlueRetro. See below |
| `CONNECTED` | The controller side is working |

## It stays on WAITING

1. Make sure the PS2 is on.
2. Turn off other controllers paired to the BlueRetro.
3. Restart the BlueRetro: turn the PS2 fully off, wait 10 seconds, and turn it on. If the BlueRetro's light stays on while the PS2 is off, unplug it too.

After turning on the PS2, it should connect by itself. You do not need to touch the PC or the board.

## It stops connecting after the board restarts

If the board restarts while the PS2 is on, for example after a firmware update or when its USB cable is unplugged, BlueRetro may not reconnect. Restart the BlueRetro as above.

This is a bug in BlueRetro. It can mix up the board with another Bluetooth device nearby that is in pairing mode. Any of these solves it:

- **Install our [fixed BlueRetro](Fixed-BlueRetro.md).** This is the lasting fix.
- **Turn off pairing mode** on keyboards, remotes, controllers and TVs nearby.
- **Set BlueRetro to Manual pairing,** as below.

### Manual pairing

BlueRetro then only connects to controllers it has saved.

1. [Update the board](Install-firmware.md#update-later-without-the-button) to the latest firmware.
2. Connect it once, so BlueRetro saves it.
3. In [BlueRetro's web config](https://blueretro.io), set the inquiry mode to **Manual**.

To pair a new controller on a plug-in (HW1) BlueRetro, turn the PS2 on, hold the BlueRetro's BOOT button for 2 seconds, then let go.

**Do not hold it for more than 3 seconds.** In v25.04 that erases the BlueRetro's settings and saved controllers. Boards installed inside a console (HW2) use different times, and [may keep looking even when set to Manual](https://github.com/darthcloud/BlueRetro/issues/1213).

With BlueRetro v25.04 set to Manual, the board reconnected after all 8 restarts we tried. We changed the setting over USB, not with the web config.

## My controller does nothing on the PS2

Look at **Controllers** in the cAIntroller window. It must be ticked, and **Disable my controllers** must not be.

## Buttons work, but the DualSense does not vibrate

With cAIntroller running, use the buttons in the cAIntroller window or any terminal (use `.\caintroller.exe` if you are running from the portable zip).

1. Click **Rumble Test** (or run `caintroller rumble-test`). The controller should pulse three times. If it does not, the problem is between the PC and the controller. Send us the lines the cAIntroller log shows about the DualSense.
2. If that works, click **Enable BlueRetro Rumble** (or run `caintroller rumble-on`). BlueRetro starts with rumble turned off, and then ignores the PS2's vibration. This turns it on and BlueRetro remembers it.
3. If it says the board needs newer firmware, [update the board](Install-firmware.md#update-later-without-the-button), then try again.
4. If it says the BlueRetro does not answer, open [BlueRetro's web config](https://blueretro.io), select the first output, set **Accessories** to **Rumble** and save. BlueRetro v1.7.3 needs this. The controller may disconnect once and come back.
5. Play a game with vibration turned on in its own settings. The cAIntroller log should show `PS2 rumble request`. The PS2's own menu does not vibrate.

If your BlueRetro uses separate settings for each game, run `rumble-on` with that game running.

For Bluetooth, startup should report **Bluetooth enhanced mode enabled** and normally an output-report length of **547 bytes**. The application reads the controller's feature reports to enable enhanced mode and selects the correct legacy or V2 rumble flags automatically. Windows HID output is padded to the collection's reported output length.

## Several serial ports

In the cAIntroller window, pick the board's port from the **Board port** dropdown. If you are running the headless console bridge instead, stop it first and then restart with the chosen port:

```powershell
caintroller stop
caintroller serve COM5
```

(Portable zip: run `.\caintroller.exe stop` and `.\caintroller.exe serve COM5` from the extracted folder.)

Device Manager lists ports under "Ports (COM & LPT)". Unplug the board to see which one disappears.

## Pictures fail

`shot` captures the OBS window. OBS must be open and not minimized. If it is hidden near the clock, click its icon there to show the window. Other windows may cover it.

## A direction is stuck, or buttons are wrong

Make sure nothing is pressing on your own controller. Then unplug the BlueRetro and plug it back in, so it forgets what kind of controller it last saw.

## See what the board is doing

Quit cAIntroller (click **Quit**, run `caintroller stop`, or run `.\caintroller.exe stop` in a portable zip folder), then run this in the cAIntroller folder:

```powershell
pip install esptool==4.8.1
python watch.py COM5 20
```

Still stuck? [Open an issue](https://github.com/NathanNeurotic/cAIntroller/issues/new/choose) and include that output.
