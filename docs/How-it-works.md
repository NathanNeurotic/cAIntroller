# How it works

```
agent or script -> caintroller.exe -> USB -> ESP32 -> Bluetooth -> BlueRetro -> PS2
                                                                                 |
agent or script <- caintroller shot <- OBS <- capture card <---------------------+
DualSense vibration <- Windows <- USB serial <- ESP32 <- BLE HID output <- BlueRetro <- PS2
```

- **`cAIntroller-gui.exe` and `caintroller.exe`** share the same bridge core: they combine the agent's commands with your own controller and send the result to the board over USB, and read BlueRetro's rumble output to forward it to the DualSense using Windows HID output reports. `cAIntroller-gui.exe` hosts the desktop window and system tray; `caintroller.exe` is the CLI added to your `PATH`.
- **The ESP32 board** acts as an ordinary Bluetooth Low Energy gamepad and exposes the PID rumble output report that BlueRetro writes.
- **BlueRetro** pairs with it like any other controller. Its rumble output travels back through the board to Windows, which sends the DualSense USB or Bluetooth output report through the HID interrupt path. Bluetooth controllers are initialized into enhanced report mode first. We also have a [version with a bug fixed](Fixed-BlueRetro.md).
- **OBS** shows the capture card, and `shot` saves a picture of its window.

The PC repeats the controller state about 10 times a second. If the board hears nothing for half a second, it lets go of every button.

## Build it yourself

The PC programs (`caintroller.exe` and `cAIntroller-gui.exe`) use the C# compiler that comes with Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

To also build `cAIntroller-setup.exe` locally, install Inno Setup 6 (`winget install JRSoftware.InnoSetup`) and run:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -BuildInstaller
```

The firmware uses [PlatformIO](https://platformio.org/install/cli):

```powershell
pio run -d bridge
pip install esptool==4.8.1
python bridge/install.py COM5 600
```

## Changing the firmware

The D-pad must stay first in the HID report. BlueRetro v1.7.3 guesses the controller type from the order of its inputs. With the sticks first it takes the board for a PS4 pad, and then "nothing pressed" reads as Up.

The board normally uses its own Bluetooth address and saves the pairing, so BlueRetro recognizes it. If that does not connect, it also tries a new address now and then, because BlueRetro can ignore an address after a failed pairing until it restarts. The board saves nothing for those, because BlueRetro only has room for 16 saved Bluetooth LE controllers.

BlueRetro v1.7.3 does nothing more after a failed pairing, so the board disconnects and tries again.

The board turns on rumble by writing to BlueRetro's own settings over the controller's connection. It only does this when asked, because BlueRetro v1.7.3 does not answer there and the connection then drops after 30 seconds.

## Serial protocol

115200 baud, one line at a time. Leave DTR and RTS off, because they can reset the board.

| Line | Direction | Meaning |
|---|---|---|
| `R` + 14 hex digits | to board | Left X, left Y, right X, right Y, D-pad, buttons low, buttons high |
| `?` | to board | Ask for the status |
| `V` | to board | Ask for the firmware version. It answers `V` and the version |
| `A` | to board | Turn on rumble for BlueRetro's first output. It answers `A WAIT`, then `A ON`, `A ALREADY` or `A FAILED` and a reason |
| `U` + size + MD5 | to board | Start a firmware update. It answers `U READY`, then `K` after each 1 KB block, then `U DONE` or `U FAILED` |
| `S WAITING`, `S PAIRING`, `S CONNECTED` | from board | Status |
| `F` + four hex digits | from board | Large/low-frequency then small/high-frequency rumble levels |
| `I ...` | from board | Information for people |

Sticks are centred at 128. The D-pad is 0 when released, then 1 to 8 clockwise from up.

## Releases and docs

Every push to `main` rebuilds the program and firmware, replaces the [rolling release](https://github.com/NathanNeurotic/cAIntroller/releases/latest), and updates the website and wiki. The guides on both are made from the `docs` folder, so edit that instead of the wiki.
