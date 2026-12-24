"""Contact sheet of recorded frames. Usage: python QA/v3/sheet.py <lab name> <first> <last> [step] [columns] [crop l,t,r,b in 0..1] [cell width]"""
import os, sys
from PIL import Image, ImageDraw
a = sys.argv[1:]
d = f'QA/v3/lab/{a[0]}'
first, last = int(a[1]), int(a[2])
step = int(a[3]) if len(a) > 3 else 1
cols = int(a[4]) if len(a) > 4 else 4
crop = [float(x) for x in a[5].split(',')] if len(a) > 5 else [0, 0, 1, 1]
cell = int(a[6]) if len(a) > 6 else 480
ims = []
for i in range(first, last + 1, step):
    p = f'{d}/{i:04d}.jpg'
    if not os.path.exists(p): continue
    im = Image.open(p); w, h = im.size
    im = im.crop((int(crop[0]*w), int(crop[1]*h), int(crop[2]*w), int(crop[3]*h)))
    im = im.resize((cell, int(cell * im.size[1] / im.size[0])), Image.LANCZOS)
    ImageDraw.Draw(im).text((6, 4), str(i), fill=(255, 255, 0)); ims.append(im)
rows = (len(ims) + cols - 1) // cols
W, H = ims[0].size
s = Image.new('RGB', (W * cols, H * rows))
for k, im in enumerate(ims): s.paste(im, (W * (k % cols), H * (k // cols)))
s.save(f'QA/v3/lab/{a[0]}_sheet.png'); print(s.size, len(ims))
