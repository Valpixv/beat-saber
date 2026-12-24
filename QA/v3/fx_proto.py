"""The flash and slash shaders in numpy, to shape them quickly. Usage: python QA/v3/fx_proto.py"""
import numpy as np
from PIL import Image
S = 300
yy, xx = np.mgrid[0:S, 0:S]
px = (xx + .5) / S * 2 - 1; py = 1 - (yy + .5) / S * 2
def h(n): return np.modf(np.abs(np.sin(n)) * 43758.5453)[0]
def fr(x): return x - np.floor(x)
def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def sat(x): return np.clip(x, 0, 1)
def lerp(a, b, t): return a + (b - a) * t
def noise2(x, y):
    ix, iy = np.floor(x), np.floor(y); fx, fy = x - ix, y - iy
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy)
    H = lambda a, b: fr(np.sin(a * 127.1 + b * 311.7) * 43758.5453)
    return lerp(lerp(H(ix, iy), H(ix + 1, iy), fx), lerp(H(ix, iy + 1), H(ix + 1, iy + 1), fx), fy)
def needles(turn, r, along, n, salt, T, seed, power, long_, fat):
    x = turn * n; idd = np.mod(np.floor(x), n) + salt + seed
    h1 = fr(np.sin(idd * 12.9898) * 43758.5453); h2 = fr(np.sin(idd * 78.233) * 43758.5453); h3 = fr(np.sin(idd * 37.719) * 43758.5453)
    ln = long_ * lerp(.35, 1, h1) * lerp(.7, 1, along * along) * lerp(.75, 1, power)
    k = sat((T - h2 * .06) / lerp(.62, .95, h3)); head = ln * (1 - (1 - k) ** 6); tail = ln * k * k * 1.03
    u = sat((r - tail) / np.maximum(head - tail, 1e-3))
    axis = np.abs(fr(x) - .5 + (h2 - .5) * .5) * 2 * np.pi / n * r
    w = fat * lerp(.35, 1, h3 * h3) * (1 - u) * ss(0, .10, u)
    return ss(w, w * .4 - 1e-6, axis) * (r > tail) * (r < head)
def impact(T, col, seed=3., power=.9, light=1., darkA=.55):
    r = np.hypot(px, py); q = 1 - T; turn = np.arctan2(py, px) / (2 * np.pi) + .5; along = np.abs(px) / np.maximum(r, 1e-3)
    # core: a jagged star, not a ball
    x = turn * 17; idd = np.mod(np.floor(x), 17) + seed; f = np.abs(fr(x) - .5) * 2
    jag = lerp(lerp(.75, 2.3, fr(np.sin(idd * 91.17) * 43758.5453)) * lerp(.8, 1.35, along), .62, f ** .55)
    cr = .25 * q ** 4 * jag
    core = ss(cr, cr * .72 - 1e-6, r) * ss(0, .12, q)
    bloom = np.exp(-r * r / (.10 * q + .004)) * q * q
    ne = needles(turn, r, along, 13, 0, T, seed, power, 1., .036) + needles(turn, r, along, 29, 40, T, seed, power, .62, .02)
    fx = np.exp(-np.abs(py) * lerp(22, 190, T)) * sat(1 - np.abs(px) * lerp(.95, 1.6, T)) * q
    fy = np.exp(-np.abs(px) * lerp(60, 260, T)) * sat(1 - np.abs(py) * lerp(1.5, 3.2, T)) * q
    torn = noise2(turn * 110 + seed, seed) * .6 + noise2(turn * 23 + seed, 4.) * .4
    R = .08 + .88 * (1 - q ** 4); w = .26 * q * q * lerp(.3, 1.4, torn) + .008
    ring = ss(R + .008, R - .004, r) * ss(R - w, R, r) ** 2 * q * lerp(.25, 1, torn)
    white = sat(core + ne * .9 + fx * 1.1 + fy * .8 + ring * .35); tint = bloom * .9 + ring * .9 + ne * .3 + fx * .4
    c = (np.array(col) * tint[..., None] * 1.5 + white[..., None] * 1.7) * light
    dark = ss(1, .3, r) * sat(1 - T * 1.6) * darkA
    return c, sat(np.maximum(dark, sat(white + tint) * light))
def slash(head, tail, thin, col, curve=.5, seed=3., light=1.):
    y0 = py / .3 # the quad is 0.3 as high as it is wide
    inq = np.abs(y0) <= 1
    x = px; y = y0 - curve * (.42 - x * x)
    taper = sat(1 - x * x) ** .8 * lerp(.45, 1, ss(-1, .5, x)); w = np.maximum(taper * .5 * (1 - .8 * thin), 1e-4); v = y / w
    st = noise2(x * 1.7 + seed, y0 * 22 + seed * 7) * .65 + noise2(x * 4.1 - seed, y0 * 47) * .35
    show = ss(head + .01, head - .05, x) * ss(tail - .06, tail + .10, x - st * .9 + .35)
    inside = ss(1, .92, v) * ss(-1.0, .1, v + (st - .5) * 2.2); hot = ss(1, .88, v) * ss(.05, .62, v + (st - .5) * .5)
    lip = ss(1.5, 1.04, v) * ss(-1.5, -.7, v); hair = np.exp(-np.abs(y - w * .8) * 95) * sat(1.05 - np.abs(x)) * (1 - thin)
    c = (np.array(col) * inside[..., None] * 1.45 + (hot * 1.55 + hair * .9)[..., None]) * (show * light)[..., None]
    a = sat(np.maximum(lip * .62, sat(inside + hot + hair))) * show
    return c * inq[..., None], a * inq
def over(bg, ca): c, a = ca; return c + bg * (1 - a[..., None])
red, blue = (1., .16, .22), (.15, .5, 1.)
rows = []
for bgv, col in ((.03, red), (.55, blue)):
    row = []
    for f in range(0, 12):
        age = f / 60; stop = .085; life = stop + .12
        bg = np.full((S, S, 3), bgv); 
        sweep = min((age + .012) / .03, 1); leave = min(max((age - stop * .9) / .17, 0), 1)
        im = over(bg, slash(lerp(-1, 1.15, sweep), lerp(-1.5, 1.3, leave ** 2), min(.25 * age / stop, 1) * .8 + leave * .8, col))
        im = over(im, impact(min(age / life, 1), col)) if age < life else im
        row.append(np.clip(im, 0, 1))
    rows.append(np.concatenate(row[:6], 1)); rows.append(np.concatenate(row[6:], 1))
Image.fromarray((np.concatenate(rows, 0) ** (1 / 1.0) * 255).astype(np.uint8)).save('QA/v3/lab/proto.png')
