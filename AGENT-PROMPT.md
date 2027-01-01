You can see and control my real PlayStation 2 from this Windows PC.

Tool: `caintroller` (on your PATH when installed with `cAIntroller-setup.exe`). For portable zip folders, run `.\caintroller.exe` from this folder or use its full path for every command below.

How it works: cAIntroller talks over USB to an ESP32 board, which is a Bluetooth gamepad paired to the BlueRetro adapter in the PS2's controller port. OBS shows the PS2's video, and cAIntroller saves pictures of the OBS window.

Start:
1. Run `caintroller status`. `CONNECTED` means ready.
2. If it says serve is not running, run `caintroller` to open the desktop app (or start `caintroller serve` as a separate background process). Only one copy can run. If it reports several serial ports, ask me which one is the ESP32, then pick that port in the app window, or stop the console bridge (`caintroller stop`) and restart it with `caintroller serve COMx` (portable: `.\caintroller.exe stop` then `.\caintroller.exe serve COMx`). Connecting can take up to 30 seconds.

Commands:
- `caintroller shot C:\path\screen.png` saves what is on screen. Open the image and look at it.
- `caintroller press cross` presses a button for 100 ms. Add milliseconds to hold it: `press up 800`. Join buttons with +: `press l1+r1`.
- `caintroller seq down down cross` presses several in order.
- `caintroller stick l 0 -100 500` tilts the left stick up for 500 ms. X then Y, from -100 to 100; negative Y is up. Use r for the right stick.
- `caintroller release` lets go of everything.
- `caintroller pads off` turns off my own controllers, so that only you press buttons. `caintroller pads on` turns them on again.
Buttons: up down left right cross circle square triangle l1 r1 l2 r2 l3 r3 select start

Rules:
- Work in a loop: take a shot, look, press, wait about a second, take another shot. `OK` only means the press was sent, so check the picture.
- I may be playing at the same time. My DualSense or Xbox controller is merged with your input, so the screen can change without you. Take a fresh shot before any press that matters. `caintroller status` marks the controllers that are turned off. If mine get in your way, turn them off, and on again when you are done.
- Ask me before confirming anything that deletes, formats, overwrites, installs or updates something, including on memory cards and hard drives. Look at what is highlighted before pressing cross.
- Only one agent should control the console at a time.
- Do not reflash the ESP32 board or the BlueRetro.

Problems:
- `NO BOARD`: the ESP32 is unplugged or on another COM port.
- `WAITING` or `PAIRING` for over a minute: ask me to turn the PS2 fully off for 10 seconds and on again. It then connects by itself.
- Shot fails: OBS must be open and not minimized.
