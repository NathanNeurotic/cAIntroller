# cAIntroller

Let an AI agent, or any script, see and control a real PlayStation 2 from a Windows PC. You can keep your own controller in hand and play at the same time.

[![Build](https://github.com/NathanNeurotic/cAIntroller/actions/workflows/release.yml/badge.svg)](https://github.com/NathanNeurotic/cAIntroller/actions/workflows/release.yml)

**[Download for Windows](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-windows.zip)** · [Website](https://nathanneurotic.github.io/cAIntroller/) · [Getting started](docs/Getting-started.md) · [Wiki](https://github.com/NathanNeurotic/cAIntroller/wiki)

![A PS2 menu, captured by cAIntroller](docs/screen.png)

## What you need

- A PS2 with a [BlueRetro](https://github.com/darthcloud/BlueRetro) adapter
- A second, original ESP32 board connected to the PC by USB
- A video capture device, shown in [OBS Studio](https://obsproject.com/)
- Windows 10 or 11
- Optional: a DualSense or Xbox controller, to play alongside the agent

## Quick start

1. [Install the firmware](https://nathanneurotic.github.io/cAIntroller/install-firmware.html) on the second board from your browser. This replaces what is on it.
2. [Download cAIntroller](https://github.com/NathanNeurotic/cAIntroller/releases/latest/download/cAIntroller-windows.zip), extract it, and open `start.cmd`.
3. Open OBS so it shows the PS2, and do not minimize it.
4. Tell your agent to read [AGENT-PROMPT.md](AGENT-PROMPT.md) in that folder.

[Getting started](docs/Getting-started.md) has the full steps, and [Troubleshooting](docs/Troubleshooting.md) covers common problems.

An agent can press anything you can, including "format" and "delete". Keep an eye on it, and back up memory cards you care about.

## Documentation

- [Getting started](docs/Getting-started.md)
- [Installing the board firmware](docs/Install-firmware.md)
- [Using it with an agent](docs/Using-with-agents.md)
- [Commands](docs/Commands.md)
- [Troubleshooting](docs/Troubleshooting.md)
- [How it works, and building it yourself](docs/How-it-works.md)
- [What has been tested](docs/What-works.md)

## Credits

[BlueRetro](https://github.com/darthcloud/BlueRetro) by Jacques Gagnon does the hard part on the console side. The board firmware uses [NimBLE-Arduino](https://github.com/h2zero/NimBLE-Arduino), and the website installs it with [ESP Web Tools](https://github.com/esphome/esp-web-tools). This project is not affiliated with any of them, or with Sony.

[MIT license](LICENSE)
