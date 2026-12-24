"""Frames side by side at full size. Usage: python QA/v3/big.py <lab name> <frame> [frame ...]   -> QA/v3/lab/<name>_big.png (2 per row)"""
import sys
from PIL import Image, ImageDraw
n, fr = sys.argv[1], [int(x) for x in sys.argv[2:]]
ims = [Image.open(f'QA/v3/lab/{n}/{i:04d}.jpg') for i in fr]
w, h = ims[0].size
s = Image.new('RGB', (w * 2, h * ((len(ims) + 1) // 2)))
for k, im in enumerate(ims):
    ImageDraw.Draw(im).text((6, 4), str(fr[k]), fill=(255, 255, 0)); s.paste(im, (w * (k % 2), h * (k // 2)))
s.save(f'QA/v3/lab/{n}_big.png')
