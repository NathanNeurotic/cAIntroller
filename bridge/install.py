# Installs the firmware on the USB board. Usage: install.py PORT [SECONDS_TO_WAIT] [BLUERETRO_FOLDER]
# With a folder such as blueretro/hw1, installs that BlueRetro instead and keeps its settings.
# Needs: pip install esptool==4.8.1
# Uses the ready-made files in a firmware folder beside it, or else your own PlatformIO build.
# Restarts the board over and over until it comes up in download mode, beeps, then installs.
# Hold BOOT until the beep if it does not get there by itself.
import glob, os, re, subprocess, sys, time, winsound, serial
if len(sys.argv) < 2: sys.exit('usage: install.py PORT [SECONDS_TO_WAIT] [BLUERETRO_FOLDER]')
here = os.path.dirname(os.path.abspath(__file__))
d = os.path.join(here, 'firmware', '')
a0 = d + 'boot_app0.bin'
if not os.path.isdir(d):
    d = os.path.join(here, '.pio', 'build', 'bridge', '')
    a0 = os.path.expanduser('~/.platformio/packages/framework-arduinoespressif32/tools/partitions/boot_app0.bin')
parts = ['0x1000', d + 'bootloader.bin', '0x8000', d + 'partitions.bin', '0xe000', a0, '0x10000', d + 'firmware.bin']
if len(sys.argv) > 3:
    d = os.path.join(sys.argv[3], '')
    app = glob.glob(d + 'BlueRetro_*.bin')
    if len(app) != 1: sys.exit('no BlueRetro in ' + d)
    parts = ['0x1000', d + 'bootloader.bin', '0x8000', d + 'partition-table.bin', '0xd000', d + 'ota_data_initial.bin', '0x10000', app[0]]
for f in parts[1::2]:
    if not os.path.isfile(f): sys.exit('missing ' + f)
port = sys.argv[1]; limit = float(sys.argv[2]) if len(sys.argv) > 2 else 60
p = serial.Serial(); p.port = port; p.baudrate = 115200; p.timeout = 0.05
p.dtr = False; p.rts = False; p.open()
t = time.time(); ok = False; n = 0
while time.time() - t < limit and not ok:
    for low in (0.1, 0.3, 0.02, 1.0):
        for hold in (0.05, 0.55):
            p.reset_input_buffer()
            p.dtr = False; p.rts = True; time.sleep(low)
            p.dtr = True; p.rts = False; time.sleep(hold); p.dtr = False
            b = b''; e = time.time() + 0.6
            while time.time() < e: b += p.read(512)
            n += 1
            if b'waiting for download' in b:
                print('download mode after %d tries, %.0f s (low=%s hold=%s)' % (n, time.time() - t, low, hold), flush=True)
                ok = True; break
        if ok: break
p.close()
if not ok: sys.exit('never reached download mode in %d tries' % n)
winsound.Beep(1200, 700)
r = subprocess.run([sys.executable, '-m', 'esptool', '--chip', 'esp32', '--port', port, '--baud', '460800', '--before', 'no_reset',
    '--after', 'hard_reset', 'write_flash', '--flash_mode', 'dio', '--flash_size', '4MB', *parts], capture_output=True, text=True)
print('\n'.join(l for l in r.stdout.splitlines() if re.search('MAC|verified|fatal|Hard', l)), flush=True)
if r.returncode: sys.exit('install failed\n' + r.stdout[-600:] + r.stderr[-600:])
print('FLASH-OK', flush=True)
for f in (1000, 1300, 1700): winsound.Beep(f, 200)
