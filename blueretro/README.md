# BlueRetro with the connection fix

[BlueRetro](https://github.com/darthcloud/BlueRetro) by Jacques Gagnon is archived, so bugs are no longer fixed there. This folder holds our fix for one that affects cAIntroller.

**The bug:** BlueRetro marks a device that is still connecting as connection 0, but 0 is also a real connection. If another Bluetooth device nearby is in pairing mode, BlueRetro can mix it up with the connected controller. Pairing then fails and BlueRetro stops looking until it restarts.

**The fix:** [connection-mixup.patch](connection-mixup.patch) uses a number that can never be a real connection.

GitHub builds it from BlueRetro v25.04 plus this patch, with the BlueRetro project's own build tools. See the `blueretro` job in [release.yml](../.github/workflows/release.yml).

BlueRetro and this patch are under the [Apache License 2.0](LICENSE). This is not an official BlueRetro release.
