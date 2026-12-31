# Using it with an agent

Any agent should be able to use cAIntroller if it can run commands on your PC and look at image files.

1. Open **cAIntroller** (from the Start Menu, by typing `caintroller`, or by opening `cAIntroller-gui.exe` in a portable zip folder) and wait for `CONNECTED`.
2. Give your agent this (if you used the portable zip instead of the installer, replace `%LocalAppData%\cAIntroller` with the folder shown by **Open Folder**):

```text
Read %LocalAppData%\cAIntroller\AGENT-PROMPT.md and follow it. It explains how to see and control my real PS2 from this PC. Start by checking the status and taking a screenshot, then tell me what is on screen.
```

[AGENT-PROMPT.md](https://github.com/NathanNeurotic/cAIntroller/blob/main/AGENT-PROMPT.md) is included in the download. It lists the commands and tells the agent to look before it presses anything.

## Playing together

Connect a DualSense or Xbox controller to the PC. Your input and the agent's are combined into one controller:

- Buttons and directions from both are added together.
- For each stick, whoever pushes further wins.

To play a PC game while the agent works, open the cAIntroller window:

- **Controllers** lists what is connected. Untick one, and the PS2 no longer gets its input.
- **Disable my controllers** turns off all of them, also those you connect later. It is in the tray icon's menu too, and `caintroller pads off` does the same.

cAIntroller remembers both. A controller that is turned off does not vibrate with the PS2 either.

You can leave cAIntroller running in the system tray and use the console normally between agent sessions.

## Stay in charge

> **An agent can press anything you can**
>
> That includes "format" and "delete". Keep an eye on it, back up memory cards you care about, and let only one agent control the console at a time.

To stop it, click **Quit** in the cAIntroller window (or right-click the tray icon and choose **Quit**), or run `caintroller stop`. All buttons are let go within about half a second.
