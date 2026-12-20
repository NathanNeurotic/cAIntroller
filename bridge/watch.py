# Restarts the board and prints its serial output. Usage: watch.py PORT SECONDS
import sys, time, serial
p = serial.Serial(); p.port = sys.argv[1]; p.baudrate = 115200; p.timeout = 0.2
p.dtr = False; p.rts = False
p.open()
p.rts = True; time.sleep(0.2); p.rts = False
t = time.time(); nextq = 2
while time.time() - t < float(sys.argv[2]):
    l = p.readline().decode('ascii', 'replace').strip()
    if l and not (l.startswith('S ') and l == globals().get('prev')): print('%6.2f %s' % (time.time() - t, l), flush=True)
    if l.startswith('S '): prev = l
    if time.time() - t > nextq: p.write(b'?\n'); nextq += 2
