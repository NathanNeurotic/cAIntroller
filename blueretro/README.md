# BlueRetro for cAIntroller

[BlueRetro](https://github.com/darthcloud/BlueRetro) by Jacques Gagnon is archived, so bugs are no longer fixed there. This folder holds two patches for cAIntroller: a fix for one of those bugs, and a change to how often BlueRetro checks for rumble.

**The bug:** BlueRetro marks a device that is still connecting as connection 0, but 0 is also a real connection. If another Bluetooth device nearby is in pairing mode, BlueRetro can mix it up with the connected controller. Pairing then fails and BlueRetro stops looking until it restarts.

**The fix:** [connection-mixup.patch](connection-mixup.patch) uses a number that can never be a real connection.

**Feedback timing:** [feedback-20ms.patch](feedback-20ms.patch) checks the feedback queue every 20 ms instead of 100 ms. The idle retransmission interval remains approximately 3 seconds. Active rumble can cause more frequent retransmissions.

GitHub builds BlueRetro v25.04 with both patches, with the BlueRetro project's own build tools. See the `blueretro` job in [release.yml](../.github/workflows/release.yml). The connection patch is applied first. The same patches are included in the firmware package.

BlueRetro and these patches are under the [Apache License 2.0](LICENSE). This is not an official BlueRetro release.
