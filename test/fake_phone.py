"""Stands in for the phone: replays pictures recorded from the Android app (or a test card) to the PC program."""
import socket, struct, sys, time, io, os, threading
ID = 'c1' * 16; secs = float(sys.argv[1]); src = sys.argv[2]; drop = len(sys.argv) > 3
fr = []
if src == 'card':
    from PIL import Image, ImageDraw
    for k in range(30):
        im = Image.new('RGB', (1280, 720), (200, 30, 30)); d = ImageDraw.Draw(im)
        d.rectangle((640, 0, 1279, 719), fill=(30, 60, 200)); d.rectangle((k * 40, 660, k * 40 + 40, 719), fill='white')
        b = io.BytesIO(); im.save(b, 'JPEG', quality=80); fr.append((0, b.getvalue()))
else:
    d = open(src, 'rb').read(); p = 0
    while p < len(d): L, q = struct.unpack('>IB', d[p:p + 5]); fr.append((q, d[p + 5:p + 5 + L])); p += 5 + L
u = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); u.settimeout(3); u.sendto(b'PHCAM?1', ('127.0.0.1', 47921)); print('discovery', u.recv(200), flush=True)
t0 = time.time(); k = 0; used = set()
def go():
    s = socket.create_connection(('127.0.0.1', 47920), 5); s.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
    n = b'Test phone'; s.sendall(b'PHCM\x01' + bytes([32]) + ID.encode() + bytes([len(n)]) + n); r = s.recv(1); print('answer', r, flush=True); assert r == b'Y'
    def rd():
        try:
            while True:
                x = s.recv(1)
                if not x: break
                used.add(x)
        except OSError: pass
    threading.Thread(target=rd, daemon=True).start(); return s
s = go(); nxt = time.time(); cut = time.time() + 8
while time.time() - t0 < secs:
    q, d = fr[k % len(fr)]; k += 1
    s.sendall(struct.pack('>IBBBB', len(d), 1, q, 0, 0) + d)
    if drop and time.time() > cut: s.close(); time.sleep(4); s = go(); cut = time.time() + 30; nxt = time.time()
    nxt += 1 / 30; time.sleep(max(0, nxt - time.time()))
print('sent', k, 'status seen', used, flush=True)
