# What has been tested

Tested on one real PS2 with BlueRetro v1.7.3 (`psx_external`):

- Agent commands: the whole D-pad, L1, R1, cross, circle and screenshots
- Sharing control with a DualSense connected by USB, including its buttons and analog sticks
- Updating the board over USB without the BOOT button
- Reconnecting by itself after the PS2 is turned off and on

Known problem:

- BlueRetro v1.7.3 may [not reconnect after the board restarts](Troubleshooting.md#it-stops-connecting-after-the-board-restarts) while the PS2 is on

Not yet confirmed on a console:

- Installing the firmware from the browser
- The `stick` command
- A DualSense over Bluetooth
- Xbox controllers
- Newer BlueRetro versions, which should work going by their source
- Other consoles that BlueRetro supports

If you try one of these, please [say how it went](https://github.com/NathanNeurotic/cAIntroller/issues/new/choose).
