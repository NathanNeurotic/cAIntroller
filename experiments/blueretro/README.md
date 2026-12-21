# PS2 feedback timing test results

The [20 ms feedback patch](../../blueretro/feedback-20ms.patch) changes only the feedback task's sleep and idle counter on BlueRetro v25.04 (`d05e6ad208b8ca048771b148494e5ee17a50c44c`). Standard builds apply it after `blueretro/connection-mixup.patch`.

The original conversion, queue draining and HID transmission conditions remain intact. Active rumble can cause more frequent retransmissions, so monitor traffic and controller responsiveness on hardware.

## Baseline and test

With the restored firmware and RiptOPL open, eight alternating left/right presses produced eight nonzero rumble transitions and eight zero transitions in the Windows log. This verifies report delivery for that sequence, not physical motor timing.

The same sequence was repeated with the 20 ms HW1 build. Compare transition counts, time between each on/off pair, responsiveness and whether vibration stops reliably. Sustained rumble and physical motor timing remain useful follow-up checks. Keep the restored firmware available for rollback.

The experimental HW1 image was flashed with a verified write. Repeating eight alternating 100 ms presses with 800 ms between presses produced eight nonzero and eight zero transitions in the Windows log. This checks delivery for this sequence only. The log timestamps do not establish command-to-motor latency, and physical vibration has not been measured.

A second run with sixteen alternating 60 ms presses and 120 ms between presses produced sixteen nonzero and sixteen zero transitions. No connection or output errors appeared in the captured log.
