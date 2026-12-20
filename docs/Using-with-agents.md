# Using it with an agent

Any agent should be able to use cAIntroller if it can run commands on your PC and look at image files.

1. Open `start.cmd` and wait for `CONNECTED`.
2. Give your agent this, with the path to your own folder:

```text
Read C:\path\to\cAIntroller\AGENT-PROMPT.md and follow it. It explains how to see and control my real PS2 from this PC. Start by checking the status and taking a screenshot, then tell me what is on screen.
```

[AGENT-PROMPT.md](https://github.com/NathanNeurotic/cAIntroller/blob/main/AGENT-PROMPT.md) is included in the download. It lists the commands and tells the agent to look before it presses anything.

## Playing together

Connect a DualSense or Xbox controller to the PC. Your input and the agent's are combined into one controller:

- Buttons and directions from both are added together.
- For each stick, whoever pushes further wins.

You can leave `start.cmd` running and use the console normally between agent sessions.

## Stay in charge

> **An agent can press anything you can**
>
> That includes "format" and "delete". Keep an eye on it, back up memory cards you care about, and let only one agent control the console at a time.

To stop it, close the `start.cmd` window. All buttons are let go within about half a second.
