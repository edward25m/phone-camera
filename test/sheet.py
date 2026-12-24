"""Prints one small contact sheet of the test screenshots into the build log."""
import sys, io, base64, textwrap
from PIL import Image
H = int(sys.argv[1]); ims = []
for f in sys.argv[2:]:
    try: i = Image.open(f).convert('RGB'); ims.append(i.resize((max(1, i.width * H // i.height), H), Image.LANCZOS))
    except Exception as e: print('no', f, e)
if ims:
    o = Image.new('RGB', (sum(i.width + 8 for i in ims), H), 'white'); x = 0
    for i in ims: o.paste(i, (x, 0)); x += i.width + 8
    b = io.BytesIO(); o.save(b, 'JPEG', quality=70)
    print('SHEET<'); print('\n'.join('#' + l for l in textwrap.wrap(base64.b64encode(b.getvalue()).decode(), 4000))); print('>SHEET')
