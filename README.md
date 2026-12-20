# cAIntroller

Let an AI agent, or any script, see and control a real PlayStation 2 from a Windows PC. You can keep your own controller in hand and play at the same time.

![A PS2 menu, captured through OBS by caintroller](docs/screen.png)

```
agent or script -> caintroller.exe -> USB -> ESP32 -> Bluetooth -> BlueRetro -> PS2
                                                                                 |
agent or script <- caintroller shot <- OBS <- capture card <---------------------+
```

The ESP32 pretends to be an ordinary Bluetooth gamepad, so the BlueRetro in the console needs no changes. A separate board is used because Windows does not let programs advertise themselves as a gamepad.

## What you need

- A PS2 with a [BlueRetro](https://github.com/darthcloud/BlueRetro) adapter in the controller port
- A second ESP32 board with USB. It must be an original ESP32 (a common "ESP32 DevKit"); other ESP32 types need a different `board` in `bridge/platformio.ini` and are untested
- A video capture device, shown in [OBS Studio](https://obsproject.com/)
- Windows 10 or 11, and [PlatformIO](https://platformio.org/install/cli)
- Optional: a DualSense or Xbox controller connected to the PC

## Setup

**1. Build the PC tool.** It uses the C# compiler that comes with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

**2. Put the firmware on the ESP32.** This replaces whatever is on the board. If it is a BlueRetro or anything else you want to keep, [back it up first](#backing-up-a-board). Replace `COM5` with your board's port.

```powershell
pio run -d bridge -t upload --upload-port COM5
```

If it cannot connect, hold the board's BOOT button while it tries. If that is still awkward, this script keeps trying for 10 minutes and beeps when it catches the button:

```powershell
pip install esptool==4.8.1
python bridge/install.py COM5 600
```

**3. Run it.** Turn off other controllers paired to the BlueRetro so that it is searching, then leave this running:

```powershell
.\caintroller.exe serve COM5
```

**4. Try it** from a second window. OBS must be open and not minimized.

```powershell
.\caintroller.exe status
.\caintroller.exe press down
.\caintroller.exe shot screen.png
```

## Using it with an agent

Give your agent [AGENT-PROMPT.md](AGENT-PROMPT.md). Any agent that can run commands and look at images on the PC should be able to follow it.

An agent can press anything you can, including "format" and "delete". Keep an eye on it, and back up memory cards you care about.

## Commands

| Command | What it does |
|---|---|
| `status` | Shows the connection and your own controllers |
| `press BUTTON[+BUTTON] [MS]` | Presses buttons, 100 ms unless you give a time |
| `seq BUTTON BUTTON ...` | Presses several in order |
| `stick l\|r X Y MS` | Tilts a stick, -100 to 100, negative Y is up |
| `release` | Lets go of everything |
| `shot FILE.png` | Saves a picture of the OBS window |
| `serve [COMx]` / `stop` | Starts or stops the controller |

Buttons: `up down left right cross circle square triangle l1 r1 l2 r2 l3 r3 select start`

If the PC stops talking to the board, it lets go of every button after half a second.

## What has been tested

Tested on one real PS2 with BlueRetro v1.7.3 (`psx_external`):

- Agent commands: the whole D-pad, L1, R1, cross, circle and screenshots
- Sharing control with a DualSense connected by USB, including its buttons and analog sticks

Not yet confirmed on a console: the `stick` command, a DualSense over Bluetooth, and Xbox controllers. Newer BlueRetro versions should work, going by their source, but have not been tried. Reports are welcome.

## Problems

- **`NO BOARD`**: wrong COM port, or another program has it open.
- **Stuck on `WAITING` or `PAIRING`**: unplug the BlueRetro and plug it back in.
- **Pictures fail**: OBS is closed or minimized.
- **See what the board is doing**: stop `serve`, then run `python bridge/watch.py COM5 20` (needs the esptool install above).

## Backing up a board

Hold BOOT while it connects. This example is for a 4 MB board.

```powershell
python -m esptool --chip esp32 --port COM5 read_flash 0 0x400000 backup.bin
python -m esptool --chip esp32 --port COM5 write_flash 0 backup.bin   # puts it back
```

Do not share that file. A BlueRetro backup can contain Bluetooth pairing keys.

## A note for anyone changing the firmware

The D-pad must stay first in the HID report. BlueRetro v1.7.3 guesses the controller type from the order of its inputs. With sticks first it takes the board for a PS4 pad, and then "nothing pressed" reads as Up.

## Credits

[BlueRetro](https://github.com/darthcloud/BlueRetro) by Jacques Gagnon does the hard part on the console side. The bridge uses [NimBLE-Arduino](https://github.com/h2zero/NimBLE-Arduino). This project is not affiliated with either, or with Sony.

[MIT license](LICENSE)
