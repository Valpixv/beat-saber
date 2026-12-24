"""Draws the struck-glass pattern used by BoothSaberShatter.shader -> Assets/_Project/Resources/Fx/cracks.bytes (a PNG).
R = distance to the nearest crack (sqrt, 1 = 0.15 of half the picture), G and B = two random numbers per piece, A = how far out the piece is."""
import io, sys
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd
rng = np.random.default_rng(int(sys.argv[1]) if len(sys.argv) > 1 else 11)
S, OUT, N = 2048, 512, 17
half = S / 2
# Long cracks run outwards with small kinks; short ones join them at irregular distances.
ang = np.sort((np.arange(N) + rng.uniform(-.33, .33, N)) / N * 2 * np.pi)
rad = np.array([0, .035, .085, .15, .235, .345, .48, .65, .86, 1.5])
J = len(rad)
P = np.zeros((N, J, 2))
for k in range(N):
    a = ang[k]
    for j in range(J):
        step = rad[min(j + 1, J - 1)] - rad[j] if j < J - 1 else 0
        r = rad[j] + (rng.uniform(-.36, .36) * step if 0 < j < J - 1 else 0)
        a += rng.normal(0, .05) if j else 0
        P[k, j] = (half + r * half * np.cos(a), half + r * half * np.sin(a))
lab = Image.new('I', (S, S), 0); dr = ImageDraw.Draw(lab)
cells, n = [], 0
def poly(pts, ring):
    global n
    n += 1; cells.append(ring); dr.polygon([tuple(p) for p in pts], fill=n)
for k in range(N):
    m, j = (k + 1) % N, 0
    while j < J - 1:
        long_ = 2 if j < J - 2 and rng.random() < .42 else 1     # skip a cross crack: a long splinter
        e = min(j + long_, J - 1)
        a, b = P[k, j:e + 1], P[m, j:e + 1]
        ring = (rad[j] + rad[min(e, J - 2)]) / 2
        x = rng.random()
        if j > 1 and x < .30:   poly([*a, b[-1]], ring); poly([a[0], *b], ring + .02)       # split from corner to corner
        elif j > 1 and x < .55: poly([*a, b[-1], b[0]] if long_ == 1 else [*a, *b[::-1]], ring); poly([a[0], *b], ring + .02)
        else: poly([*a, *b[::-1]], ring)
        j = e
L = np.array(lab)
edge = np.zeros(L.shape, bool)
edge[:, 1:] |= L[:, 1:] != L[:, :-1]; edge[1:] |= L[1:] != L[:-1]
d = nd.distance_transform_edt(~edge) / half
r1, r2 = rng.random(n + 1), rng.random(n + 1)
rings = np.array([0] + cells)
# Values per piece come from its middle pixel, so shrinking the picture never mixes neighbours into them.
q = S // OUT
def shrink(a): return a.reshape(OUT, q, OUT, q).mean((1, 3))
near = L[q // 2::q, q // 2::q]
img = np.stack([np.sqrt(np.clip(shrink(d) / .15, 0, 1)), r1[near], r2[near], np.clip(rings[near], 0, 1)], -1)
b = io.BytesIO(); Image.fromarray((img * 255 + .5).astype(np.uint8), 'RGBA').save(b, 'PNG', optimize=True)
open('Assets/_Project/Resources/Fx/cracks.bytes', 'wb').write(b.getvalue())
print(n, 'pieces', len(b.getvalue()) // 1024, 'KB')
# preview: frozen, breaking, nearly gone
yy, xx = np.mgrid[0:OUT, 0:OUT] / OUT * 2 - 1
rr = np.hypot(xx, yy); e = img[..., 0] ** 2 * .15; views = []
ss = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))
for gap in (0, .25, .6):
    g = np.clip(gap * 1.45 - img[..., 1] * .35, 0, 1) ** 2 * .1; ed = e - g; on = ed >= 0
    th = .0045 + .006 * rr
    line = ss(th, th * .3, ed) * on; glow = np.exp(-ed * 45) * on; sheen = img[..., 2] ** 3 * on
    c = line[..., None] * 1.1 + np.array([1, .15, .2]) * (glow * .35 + .05 * on + sheen * .45)[..., None]
    views.append(np.clip(c * ss(1, .25, rr)[..., None], 0, 1))
Image.fromarray((np.concatenate(views, 1) * 255).astype(np.uint8)).save('QA/v3/lab/cracks.png')
