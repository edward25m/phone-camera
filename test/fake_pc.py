"""Stands in for the PC program: accepts the Android app and saves the pictures it sends."""
import socket, struct, sys, time, json
out, secs = sys.argv[1], float(sys.argv[2])
srv = socket.socket(); srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1); srv.bind(('0.0.0.0', 47920)); srv.listen(5); srv.settimeout(240)
def rd(c, n):
    b = b''
    while len(b) < n:
        x = c.recv(n - len(b))
        if not x: raise EOFError
        b += x
    return b
def hello(c):
    c.settimeout(8); assert rd(c, 5) == b'PHCM\x01'
    i = rd(c, rd(c, 1)[0]).decode(); n = rd(c, rd(c, 1)[0]).decode(); return i, n
c, a = srv.accept(); i, n = hello(c); print('hello', len(i), n, flush=True)
c.sendall(b'W'); time.sleep(3); c.sendall(b'Y')
frames = []; t0 = time.time(); last = 0
while time.time() - t0 < secs:
    L, t, q, _, _ = struct.unpack('>IBBBB', rd(c, 8)); d = rd(c, L)
    if t == 1: frames.append((time.time() - t0, q, d))
    if time.time() - last > 1: c.sendall(b'C'); last = time.time()
print('frames', len(frames), 'fps', len(frames) / secs, 'avg', sum(len(f[2]) for f in frames) // max(1, len(frames)), flush=True)
c.close(); t1 = time.time()                       # cut the line: the app must come back by itself
c, a = srv.accept(); i2, _ = hello(c); c.sendall(b'Y'); h = rd(c, 8); rd(c, struct.unpack('>I', h[:4])[0])
print('reconnected after %.1fs same id %s' % (time.time() - t1, i2 == i), flush=True); assert i2 == i
with open(out, 'wb') as f:
    for t, q, d in frames[-90:]: f.write(struct.pack('>IB', len(d), q) + d)
open('last.jpg', 'wb').write(frames[-1][2]); assert len(frames) > secs * 3
t0 = time.time()
while time.time() - t0 < 6: 
    L, *_ = struct.unpack('>IBBBB', rd(c, 8)); rd(c, L); c.sendall(b'C')
