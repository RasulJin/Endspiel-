#!/usr/bin/env python3
"""Draws the interface's pieces (stone, iron, gems) into Assets/Resources/Ui. No outside pictures: all from code."""
import os, numpy as np
from PIL import Image, ImageDraw, ImageFilter
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Resources", "Ui")
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(7)


def noise(w, h, cell):
    n = rng.random((max(2, h // cell + 2), max(2, w // cell + 2)))
    return np.asarray(Image.fromarray((n * 255).astype("uint8")).resize((w, h), Image.BICUBIC)) / 255.0


def stone(w, h, base, rough=0.16):
    n = 0.5 * noise(w, h, 40) + 0.3 * noise(w, h, 12) + 0.2 * noise(w, h, 3)
    k = 1 + rough * (n - 0.5) * 2
    return np.clip(np.asarray(base)[None, None, :] * k[..., None], 0, 255)


def inset(w, h):
    """how deep each pixel lies from the nearest side, and which side that is (0 top, 1 right, 2 bottom, 3 left)"""
    y, x = np.mgrid[0:h, 0:w]
    d = np.stack([y, w - 1 - x, h - 1 - y, x])
    return d.min(0), d.argmin(0)


def rounded(w, h, r, pad=0):
    s = 4
    im = Image.new("L", (w * s, h * s), 0)
    ImageDraw.Draw(im).rounded_rectangle([pad * s, pad * s, (w - pad) * s - 1, (h - pad) * s - 1], r * s, fill=255)
    return np.asarray(im.resize((w, h), Image.LANCZOS)).astype(float)


def save(name, rgb, alpha):
    Image.fromarray(np.dstack([np.clip(rgb, 0, 255), np.clip(alpha, 0, 255)]).astype("uint8"), "RGBA").save(os.path.join(OUT, name + ".png"))


def bevel(rgb, depth, side, start, width, light=1.0):
    """an iron strip: lit from above"""
    iron = stone(rgb.shape[1], rgb.shape[0], (88, 78, 84), 0.22)
    t = np.clip((depth - start) / width, 0, 1)
    round_ = np.sin(t * np.pi)
    lit = np.choose(side, [1.25, 0.95, 0.62, 1.05]) * (0.55 + 0.6 * round_) * light
    m = (depth >= start) & (depth < start + width)
    rgb[m] = (iron * lit[..., None])[m]


# the panel: dark stone in an iron frame with rivets
def panel():
    W = H = 256
    rgb = stone(W, H, (37, 29, 39), 0.2)
    d, side = inset(W, H)
    rgb *= (0.62 + 0.38 * np.clip(d / 70, 0, 1))[..., None]
    im = Image.new("L", (W, H), 0)
    dr = ImageDraw.Draw(im)
    for _ in range(3):      # hairline cracks, inside the border only so that they don't repeat when stretched
        p = [(rng.integers(8, 248), rng.integers(8, 40))]
        for _ in range(5): p.append((p[-1][0] + rng.integers(-9, 10), p[-1][1] + rng.integers(2, 7)))
        dr.line(p, fill=90, width=1)
    rgb *= (1 - np.asarray(im.filter(ImageFilter.GaussianBlur(0.6))) / 255.0)[..., None]
    bevel(rgb, d, side, 2, 13)
    rgb[(d >= 15) & (d < 18)] *= 0.35
    rgb[d < 2] = (10, 7, 10)
    y, x = np.mgrid[0:H, 0:W]
    for cx, cy in [(17, 17), (W - 18, 17), (17, H - 18), (W - 18, H - 18)]:
        # a corner plate
        q = np.maximum(abs(x - cx), abs(y - cy)) + 0.45 * np.minimum(abs(x - cx), abs(y - cy))
        m = q < 23
        plate = stone(W, H, (104, 92, 92), 0.2) * (1.12 - 0.5 * np.clip((y - cy + 22) / 44, 0, 1))[..., None]
        rgb[m] = plate[m]
        rgb[(q >= 21.2) & (q < 24)] *= 0.4
        r = np.hypot(x - cx, y - cy)
        m = r < 8
        dome = 120 * (1.15 - np.clip(np.hypot(x - cx + 3, y - cy + 3) / 11, 0, 1))
        rgb[m] = (np.dstack([dome * 1.45, dome * 1.15, dome * 0.8]))[m]
        rgb[(r >= 8) & (r < 9.6)] *= 0.35
    save("panel", rgb, rounded(W, H, 9))


# a thin inlaid line, tinted by the game
def edge():
    W = H = 256
    d, _ = inset(W, H)
    a = np.where((d >= 19) & (d < 23), 255, 0).astype(float)
    y, x = np.mgrid[0:H, 0:W]
    for cx, cy in [(17, 17), (W - 18, 17), (17, H - 18), (W - 18, H - 18)]:
        a[(abs(x - cx) < 27) & (abs(y - cy) < 27)] = 0
    glow = np.asarray(Image.fromarray(a.astype("uint8")).filter(ImageFilter.GaussianBlur(4))).astype(float) * 0.75
    save("edge", np.full((H, W, 3), 255.0), np.maximum(a * 0.95, glow))


# a button: a worn plate, lighter than the panel, lit from above
def button():
    W, H = 256, 128
    rgb = stone(W, H, (82, 64, 62), 0.2)
    y = np.mgrid[0:H, 0:W][0]
    rgb *= (1.18 - 0.5 * y / H)[..., None]
    d, side = inset(W, H)
    rgb *= (0.8 + 0.2 * np.clip(d / 26, 0, 1))[..., None]
    bevel(rgb, d, side, 2, 9, 1.15)
    rgb[(d >= 11) & (d < 13)] *= 0.4
    rgb[d < 2] = (12, 8, 10)
    save("button", rgb, rounded(W, H, 10))


def button_edge():
    W, H = 256, 128
    d, _ = inset(W, H)
    a = np.where((d >= 14) & (d < 17), 255, 0).astype(float)
    glow = np.asarray(Image.fromarray(a.astype("uint8")).filter(ImageFilter.GaussianBlur(4))).astype(float) * 0.8
    save("button_edge", np.full((H, W, 3), 255.0), np.maximum(a * 0.9, glow) * (rounded(W, H, 10) / 255))


# a cut gem (tinted) and its empty socket
def gem():
    N = 128
    y, x = np.mgrid[0:N, 0:N]
    u, v = (x - 63.5) / 54, (y - 63.5) / 54
    r = abs(u) + abs(v)
    k = np.where(v < 0, np.where(u < 0, 1.0, 0.82), np.where(u < 0, 0.62, 0.48))
    k = np.where(r < 0.52, np.where(v < 0, 1.0, 0.8), k)
    k = k + 0.5 * np.exp(-((u + 0.2) ** 2 + (v + 0.28) ** 2) / 0.02)
    k[(abs(r - 0.52) < 0.025)] = 1.0
    a = np.clip((1 - r) * 54, 0, 1) * 255
    save("gem", np.repeat((k * 255)[..., None], 3, 2), a)
    out = np.clip((1.12 - r) * 54, 0, 1) * 255
    s = np.where(r > 0.9, 96 - 40 * (v > 0), 20 + 14 * np.clip(v + 0.4, 0, 1))
    save("socket", np.dstack([s * 1.05, s * 0.92, s]), out * np.where(r > 0.9, 1, 0.85))


# the ornament under headings: a fading line with a gem in the middle
def divider():
    W, H = 512, 64
    y, x = np.mgrid[0:H, 0:W]
    far = abs(x - 255.5)
    a = np.where(abs(y - 31.5) < 1.6, 255 * np.clip(1 - far / 250, 0, 1) ** 0.7, 0)
    for c, s in [(0, 15), (46, 7), (74, 4)]:
        q = np.abs(far - c) + abs(y - 31.5)
        a = np.maximum(a, 255 * np.clip(s - q, 0, 1))
        if s == 15: a = np.where((q < 9) & (q > 6), 0, a)
    a = np.where((far < 40) & (far > 16) & (abs(y - 31.5) < 1.6), 255, a)
    save("divider", np.full((H, W, 3), 255.0), a)


# dark washes
def washes():
    W, H = 512, 64
    x = np.linspace(0, 1, W)
    k = np.clip(np.minimum(x, 1 - x) / 0.28, 0, 1)
    k = k * k * (3 - 2 * k)
    save("ribbon", np.zeros((H, W, 3)) + (14, 9, 15), np.tile(k * 235, (H, 1)))
    k = np.clip(1 - x, 0, 1) ** 1.3
    save("side", np.zeros((H, W, 3)) + (8, 5, 10), np.tile(k * 245, (H, 1)))
    N = 256
    y, x = np.mgrid[0:N, 0:N]
    r = np.hypot(x - 127.5, y - 127.5) / 127.5
    save("glow", np.full((N, N, 3), 255.0), 255 * np.clip(1 - r, 0, 1) ** 2)
    save("vignette", np.zeros((N, N, 3)) + (6, 4, 8), 235 * np.clip((r - 0.55) / 0.85, 0, 1) ** 1.4)


# a sunken channel: health bars, sliders
def channel():
    W, H = 128, 64
    rgb = stone(W, H, (20, 15, 21), 0.2)
    d, side = inset(W, H)
    rgb *= np.choose(side, [0.6, 0.9, 1.5, 1.0])[..., None] * 0.7 + 0.3
    bevel(rgb, d, side, 0, 8, 0.95)
    save("channel", rgb, rounded(W, H, 10))
    f = np.full((H, W, 3), 255.0) * (1.05 - 0.45 * np.abs(np.mgrid[0:H, 0:W][0] / H - 0.28))[..., None]
    save("fill", f, rounded(W, H, 6))


for f in (panel, edge, button, button_edge, gem, divider, washes, channel): f()
print(sorted(os.listdir(OUT)))
