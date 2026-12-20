# Troubleshooting

Start with `caintroller.exe status`.

| It says | What to do |
|---|---|
| `'caintroller serve' is not running` | Open `start.cmd` and leave it open |
| `NO BOARD` | Check the USB cable, and close anything else using the port. The `start.cmd` window says more |
| `WAITING` | The board is ready, but the PS2's BlueRetro has not found it. See below |
| `PAIRING` for over a minute | Unplug the BlueRetro from the PS2, wait 5 seconds, and plug it back in |
| `CONNECTED` | The controller side is working |

## It stays on WAITING

1. Make sure the PS2 is on.
2. Turn off other controllers paired to the BlueRetro.
3. Unplug the BlueRetro from the PS2, wait 5 seconds, and plug it back in.

## Several serial ports

If the `start.cmd` window lists several ports, start it with the board's port:

```powershell
.\start.cmd COM5
```

Device Manager lists ports under "Ports (COM & LPT)". Unplug the board to see which one disappears.

## Pictures fail

`shot` captures the OBS window. OBS must be open and not minimized. Other windows may cover it.

## A direction is stuck, or buttons are wrong

Make sure nothing is pressing on your own controller. Then unplug the BlueRetro and plug it back in, so it forgets what kind of controller it last saw.

## See what the board is doing

Close `start.cmd`, then run this in the download folder:

```powershell
pip install esptool==4.8.1
python watch.py COM5 20
```

Still stuck? [Open an issue](https://github.com/NathanNeurotic/cAIntroller/issues/new/choose) and include that output.
