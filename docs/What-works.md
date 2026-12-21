# What has been tested

Tested on one real PS2 with a plug-in BlueRetro, running v1.7.3 (`psx_external`):

- Agent commands: the whole D-pad, L1, R1, cross, circle and screenshots
- Sharing control with a DualSense connected by USB, including its buttons and analog sticks
- Updating the board over USB without the BOOT button
- Reconnecting by itself after the PS2 is turned off and on

With our [fixed BlueRetro](Fixed-BlueRetro.md), based on v25.04:

- Reconnecting after the board restarts while the PS2 is on, 12 times out of 12
- Reconnecting by itself after the PS2 is turned off and on
- Button presses from a DualSense connected by USB

Known problem:

- BlueRetro may [not reconnect after the board restarts](Troubleshooting.md#it-stops-connecting-after-the-board-restarts) while the PS2 is on and another Bluetooth device nearby is in pairing mode. The fixed BlueRetro solves this

Not yet confirmed on a console:

- Installing the board firmware or the fixed BlueRetro from the browser
- Installing the fixed BlueRetro with `install.py`. We used the same files and steps with our own tool
- The fixed BlueRetro on a board installed inside a console (HW2)
- Playing whole games with the fixed BlueRetro
- The `stick` command
- A DualSense over Bluetooth input and rumble forwarding
- Physical rumble feedback from PS2 games to a DualSense (USB or Bluetooth)
- Xbox controllers
- Other BlueRetro versions, which should work going by their source
- Other consoles that BlueRetro supports

If you try one of these, please [say how it went](https://github.com/NathanNeurotic/cAIntroller/issues/new/choose).
