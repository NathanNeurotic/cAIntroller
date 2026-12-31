# Commands

When installed with `cAIntroller-setup.exe`, run these from any terminal while cAIntroller is running (in its window, in the system tray, or via `caintroller serve`).

| Command | What it does |
|---|---|
| `caintroller` | Opens the cAIntroller window, or restores it from the system tray |
| `caintroller gui [--tray] [COM5]` | Opens the cAIntroller window (`--tray` starts it minimized to the tray) |
| `caintroller status` | Shows the connection and your own controllers |
| `caintroller pads off` | Turns off your own controllers, so that only the agent plays. `pads on` turns them on again |
| `caintroller press BUTTON [MS]` | Presses a button, for 100 ms unless you give a time |
| `caintroller seq BUTTON BUTTON ...` | Presses several in order |
| `caintroller stick l X Y MS` | Tilts the left stick. Use `r` for the right one |
| `caintroller release` | Lets go of everything |
| `caintroller shot FILE.png` | Saves a picture of the OBS window |
| `caintroller rumble-on` | Turns on vibration in the BlueRetro. Only needed once |
| `caintroller rumble-test` | Tests the DualSense's motors without the PS2 |
| `caintroller serve [COM5]` | Runs the controller in the current console without a GUI |
| `caintroller stop` | Stops the running cAIntroller app or `serve` |
| `caintroller update [COM5] [FILE.bin]` | Updates the ESP32 board over USB |
| `caintroller self-update [--check\|--force]` | Starts the installer for a newer build. Use `--check` to query only or `--force` to install the current rolling build even from a local or portable copy. |
| `caintroller version` | Shows which build you have |
| `caintroller --help` | Prints this command list |

If you use the portable zip instead of the installer, run `.\caintroller.exe` from the extracted folder.

## Buttons

`up` `down` `left` `right` `cross` `circle` `square` `triangle` `l1` `r1` `l2` `r2` `l3` `r3` `select` `start`

Join buttons with `+` to press them together, such as `press l1+r1`.

## Sticks

X and Y go from -100 to 100. Negative X is left and negative Y is up. This pushes the left stick fully up for half a second:

```powershell
caintroller stick l 0 -100 500
```

## In scripts

Commands print `OK` or a line starting with `ERROR`, and the exit code is 0 only if they worked. `OK` means the press was sent. To see what it did, take a `shot`.

Holds last from 20 ms to 10 seconds.
