# Troubleshooting

Start with `caintroller.exe status`.

| It says | What to do |
|---|---|
| `'caintroller serve' is not running` | Open `start.cmd` and leave it open |
| `NO BOARD` | Check the USB cable, and close anything else using the port. The `start.cmd` window says more |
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

## Buttons work, but the DualSense does not vibrate

1. In [BlueRetro's web config](https://blueretro.io), select the PS2 output used by the adapter. Set **Mode** to **GamePad** and **Accessories** to **Rumble**, then save.
2. Download the newest `cAIntroller-windows.zip` and replace the Windows application. This fix changes the PC application only; if you already installed firmware version 6 from the previous rumble update, you do not need to reflash the ESP32.
3. While `start.cmd` is running, open another terminal in the cAIntroller folder and run `.\caIntroller.exe rumble-test`. This tests the DualSense directly without relying on PS2 or BlueRetro vibration.
4. If the direct test works but PS2 vibration does not, watch the cAIntroller window for `PS2 rumble request`. If that message never appears, the problem is upstream of Windows output.
5. If the direct test does not work, provide the startup lines showing the DualSense transport, HID output length, rumble version, and any output errors.

For Bluetooth, startup should report **Bluetooth enhanced mode enabled** and normally an output-report length of **547 bytes**. The application reads the controller's feature reports to enable enhanced mode and selects the correct legacy or V2 rumble flags automatically. Windows HID output is padded to the collection's reported output length.

## Several serial ports

If the `start.cmd` window lists several ports, start it with the board's port:

```powershell
.\start.cmd COM5
```

Device Manager lists ports under "Ports (COM & LPT)". Unplug the board to see which one disappears.

## Pictures fail

`shot` captures the OBS window. OBS must be open and not minimized. If it is hidden near the clock, click its icon there to show the window. Other windows may cover it.

## A direction is stuck, or buttons are wrong

Make sure nothing is pressing on your own controller. Then unplug the BlueRetro and plug it back in, so it forgets what kind of controller it last saw.

## See what the board is doing

Close `start.cmd`, then run this in the download folder:

```powershell
pip install esptool==4.8.1
python watch.py COM5 20
```

Still stuck? [Open an issue](https://github.com/NathanNeurotic/cAIntroller/issues/new/choose) and include that output.
