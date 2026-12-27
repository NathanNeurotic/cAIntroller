# Installing the board firmware

This is for the **second ESP32 board**, the one plugged into your PC. The BlueRetro in your PS2 normally needs no changes. If the board has trouble reconnecting, see the [fixed BlueRetro](Fixed-BlueRetro.md).

> **This replaces everything on the board**
>
> If it is a BlueRetro or anything else you want back later, [back it up first](#back-up-the-board-first).

## From your browser

<!-- installer -->

Use Chrome or Edge on a PC.

1. Plug the board in, and quit cAIntroller if it is running.
2. Press **Install**, then pick the board's port. It is usually called CH340, CP210x or USB Serial.
3. If it cannot connect, hold the board's **BOOT** button, try again, and let go once the install starts.
4. When it asks about erasing the board, say yes.

If no port is listed, try another USB cable, since some only carry power. You may also need your board's CH340 or CP210x driver.

## Update later, without the button

Once the board has firmware version 2 or newer, you can update it over USB. In the cAIntroller window, click **Update Board...** (it pauses the board connection, installs the bundled firmware, and reconnects automatically).

Or from a terminal, quit cAIntroller and run the updater:

```powershell
caintroller stop
caintroller update
```

(If you use the portable zip, run `.\caintroller.exe stop` and `.\caintroller.exe update` from the extracted folder.) Add the port, such as `COM5`, if you have several. It takes about a minute. If it is interrupted, the board keeps its old firmware. Afterwards, [restart the BlueRetro](Troubleshooting.md#it-stays-on-waiting) if it does not reconnect.

## With Python

Use this if the browser cannot catch your board. It keeps trying for 10 minutes and beeps when it succeeds, so the timing of the button does not matter.

Run it in the folder from [cAIntroller-windows.zip](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-windows.zip), with your board's port instead of `COM5`:

```powershell
pip install esptool==4.8.1
python install.py COM5 600
```

Hold **BOOT** until the long beep, then let go. Three short beeps mean it is installed.

## Back up the board first

Hold **BOOT** while it connects. This example is for a 4 MB board, the most common size.

```powershell
pip install esptool==4.8.1
python -m esptool --chip esp32 --port COM5 read_flash 0 0x400000 backup.bin
```

To put it back later:

```powershell
python -m esptool --chip esp32 --port COM5 write_flash 0 backup.bin
```

Keep that file to yourself. A BlueRetro backup can contain Bluetooth pairing keys.
