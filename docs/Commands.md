# Commands

Run these in the cAIntroller folder while `start.cmd` is open.

| Command | What it does |
|---|---|
| `caintroller status` | Shows the connection and your own controllers |
| `caintroller press BUTTON [MS]` | Presses a button, for 100 ms unless you give a time |
| `caintroller seq BUTTON BUTTON ...` | Presses several in order |
| `caintroller stick l X Y MS` | Tilts the left stick. Use `r` for the right one |
| `caintroller release` | Lets go of everything |
| `caintroller shot FILE.png` | Saves a picture of the OBS window |
| `caintroller rumble-on` | Turns on vibration in the BlueRetro. Only needed once |
| `caintroller rumble-test` | Tests the DualSense's motors without the PS2 |
| `caintroller serve [COM5]` | Runs the controller. `start.cmd` does this for you |
| `caintroller stop` | Ends `serve` |
| `caintroller version` | Shows which build you have |

In PowerShell, type `.\caintroller.exe` instead of `caintroller`.

## Buttons

`up` `down` `left` `right` `cross` `circle` `square` `triangle` `l1` `r1` `l2` `r2` `l3` `r3` `select` `start`

Join buttons with `+` to press them together, such as `press l1+r1`.

## Sticks

X and Y go from -100 to 100. Negative X is left and negative Y is up. This pushes the left stick fully up for half a second:

```powershell
.\caintroller.exe stick l 0 -100 500
```

## In scripts

Commands print `OK` or a line starting with `ERROR`, and the exit code is 0 only if they worked. `OK` means the press was sent. To see what it did, take a `shot`.

Holds last from 20 ms to 10 seconds.
