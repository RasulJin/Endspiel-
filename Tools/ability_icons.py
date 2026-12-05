#!/usr/bin/env python3
"""The squad's ability icons, drawn: flat shapes with a dark outline, like the item icons.
Run from the project: /usr/bin/python3 Tools/ability_icons.py  ->  Assets/Resources/Icons/Ability<Name>.png"""
import math, os
from PIL import Image, ImageDraw, ImageFilter

N = 1024
INK = (34, 18, 26, 255)
GOLD, GOLD_D = (242, 180, 90, 255), (196, 120, 48, 255)
CREAM = (242, 230, 204, 255)
RED, RED_D = (224, 72, 58, 255), (160, 40, 36, 255)
GREEN, GREEN_L = (110, 196, 96, 255), (176, 232, 150, 255)
BLUE, BLUE_L = (90, 150, 220, 255), (160, 205, 250, 255)
VIOLET, VIOLET_L = (150, 100, 220, 255), (205, 175, 250, 255)
STEEL, STEEL_D = (190, 200, 215, 255), (120, 130, 150, 255)
ORANGE, YELLOW = (240, 120, 50, 255), (255, 220, 90, 255)
GHOST, GHOST_L = (120, 230, 160, 255), (210, 255, 220, 255)


def star(cx, cy, r1, r2, n, turn=-90):
    pts = []
    for i in range(n * 2):
        r = r1 if i % 2 == 0 else r2
        a = math.radians(turn + i * 180 / n)
        pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts


def thick(d, pts, w, c):
    d.line(pts, fill=c, width=w, joint="curve")
    for x, y in (pts[0], pts[-1]):
        d.ellipse([x - w / 2, y - w / 2, x + w / 2, y + w / 2], fill=c)


def icon(draw):
    """draw(d) paints the shapes; the outline goes round all of them."""
    shapes = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    draw(ImageDraw.Draw(shapes))
    a = shapes.getchannel("A").filter(ImageFilter.GaussianBlur(16)).point(lambda v: 255 if v > 6 else 0)
    out = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    out.paste(INK, (0, 0), a)
    out.alpha_composite(shapes)
    return out.resize((256, 256), Image.LANCZOS)


def heal(d):
    d.rounded_rectangle([392, 170, 632, 854], 50, fill=GREEN)
    d.rounded_rectangle([170, 392, 854, 632], 50, fill=GREEN)
    d.rounded_rectangle([420, 200, 500, 480], 30, fill=GREEN_L)
    for cx, cy, r in ((790, 230, 70), (230, 800, 50)):
        d.polygon(star(cx, cy, r, r * 0.3, 4), fill=GREEN_L)


def order(d):   # a raised banner: the duke's command
    d.rounded_rectangle([300, 120, 360, 910], 26, fill=GOLD_D)
    d.ellipse([280, 90, 380, 190], fill=GOLD)
    d.polygon([(360, 190), (820, 250), (700, 400), (820, 560), (360, 500)], fill=RED)
    d.polygon([(360, 190), (820, 250), (760, 320), (360, 280)], fill=(240, 120, 100, 255))
    d.polygon(star(540, 370, 70, 28, 5), fill=GOLD)


def aggro(d):   # a shield that draws the blows
    d.polygon([(512, 110), (850, 220), (820, 560), (512, 900), (204, 560), (174, 220)], fill=STEEL)
    d.polygon([(512, 170), (790, 260), (765, 540), (512, 830)], fill=STEEL_D)
    d.rounded_rectangle([462, 270, 562, 600], 40, fill=RED)
    d.ellipse([457, 650, 567, 760], fill=RED)


def stun(d):   # a bolt and the stars of a ringing head
    d.polygon([(600, 80), (290, 560), (500, 560), (400, 940), (760, 420), (540, 420), (680, 80)], fill=YELLOW)
    d.polygon([(600, 80), (290, 560), (380, 560), (640, 120)], fill=(255, 245, 190, 255))
    for cx, cy, r in ((230, 260, 80), (820, 700, 70)):
        d.polygon(star(cx, cy, r, r * 0.4, 5), fill=GOLD)


def ricochet(d):   # a bolt that bounces from one to the next
    pts = [(140, 260), (470, 760), (640, 300), (830, 640)]
    thick(d, pts, 92, VIOLET)
    thick(d, pts, 34, VIOLET_L)
    x, y = pts[-1]
    ang = math.atan2(y - pts[-2][1], x - pts[-2][0])
    tip = (x + 110 * math.cos(ang), y + 110 * math.sin(ang))
    l = (x + 130 * math.cos(ang + 2.3), y + 130 * math.sin(ang + 2.3))
    r = (x + 130 * math.cos(ang - 2.3), y + 130 * math.sin(ang - 2.3))
    d.polygon([tip, l, r], fill=VIOLET)
    for cx, cy in ((470, 760), (640, 300)):
        d.polygon(star(cx, cy, 120, 50, 6), fill=VIOLET_L)


def explosion(d):
    d.polygon(star(512, 512, 430, 230, 11), fill=ORANGE)
    d.polygon(star(512, 512, 290, 150, 9, -70), fill=YELLOW)
    d.ellipse([420, 420, 604, 604], fill=(255, 250, 220, 255))


def gallop(d):   # a horseshoe and the wind behind it
    d.arc([250, 150, 774, 674], 180, 360, fill=GOLD, width=150)
    d.rectangle([250, 405, 400, 860], fill=GOLD)
    d.rectangle([624, 405, 774, 860], fill=GOLD)
    for x, y in ((325, 470), (325, 620), (325, 770), (699, 470), (699, 620), (699, 770), (400, 250), (624, 250)):
        d.ellipse([x - 24, y - 24, x + 24, y + 24], fill=GOLD_D)
    for y in (330, 500, 670):
        thick(d, [(60, y), (170, y)], 36, CREAM)


def trample(d):   # a blow into the ground and the waves around it
    d.pieslice([140, 520, 884, 900], 180, 360, fill=(170, 110, 70, 255))
    d.pieslice([260, 580, 764, 840], 180, 360, fill=(120, 75, 50, 255))
    d.polygon([(512, 640), (690, 420), (590, 420), (590, 120), (434, 120), (434, 420), (334, 420)], fill=ORANGE)
    for s in (-1, 1):
        thick(d, [(512 + s * 260, 540), (512 + s * 380, 420)], 40, YELLOW)
        thick(d, [(512 + s * 330, 640), (512 + s * 470, 600)], 40, YELLOW)


def sacrifice(d):   # a heart, given away
    d.ellipse([170, 230, 530, 590], fill=RED)
    d.ellipse([494, 230, 854, 590], fill=RED)
    d.polygon([(190, 480), (834, 480), (512, 890)], fill=RED)
    d.ellipse([250, 290, 420, 440], fill=(240, 130, 110, 255))
    d.polygon([(760, 120), (820, 180), (420, 640), (370, 590)], fill=STEEL)
    d.polygon([(300, 560), (470, 730), (430, 770), (260, 600)], fill=GOLD_D)
    d.polygon([(330, 680), (380, 730), (260, 850), (210, 800)], fill=GOLD)


def dash(d):   # straight through, fast
    for x in (150, 450):
        d.polygon([(x, 200), (x + 170, 200), (x + 480, 512), (x + 170, 824), (x, 824), (x + 310, 512)], fill=BLUE)
        d.polygon([(x, 200), (x + 170, 200), (x + 480, 512), (x + 400, 512)], fill=BLUE_L)


def step(d):   # one footprint
    d.ellipse([360, 330, 680, 760], fill=CREAM)
    d.ellipse([400, 770, 640, 930], fill=CREAM)
    for x, y, r in ((380, 230, 55), (480, 180, 60), (590, 200, 52), (680, 260, 46)):
        d.ellipse([x - r, y - r, x + r, y + r], fill=CREAM)


def submit(d):   # a crown: the foe kneels
    d.polygon([(160, 760), (130, 300), (330, 520), (512, 200), (694, 520), (894, 300), (864, 760)], fill=GOLD)
    d.rounded_rectangle([150, 720, 874, 860], 30, fill=GOLD_D)
    for x, y in ((130, 300), (512, 200), (894, 300)):
        d.ellipse([x - 55, y - 55, x + 55, y + 55], fill=GOLD)
    d.ellipse([452, 560, 572, 680], fill=VIOLET)
    for x in (300, 724):
        d.ellipse([x - 40, 600, x + 40, 680], fill=RED)


def call(d):   # the fallen one's flame, rising to its relic
    d.polygon([(512, 80), (760, 420), (800, 640), (512, 920), (224, 640), (264, 420)], fill=GHOST)
    d.ellipse([224, 440, 800, 920], fill=GHOST)
    d.polygon([(512, 250), (640, 520), (512, 820), (384, 520)], fill=GHOST_L)
    for x in (430, 594):
        d.ellipse([x - 50, 560, x + 50, 680], fill=INK)


ICONS = {"Heal": heal, "Order": order, "Aggro": aggro, "Stun": stun, "Ricochet": ricochet, "Explosion": explosion,
         "Gallop": gallop, "Trample": trample, "Sacrifice": sacrifice, "Dash": dash, "Step": step, "Submit": submit, "Call": call}

if __name__ == "__main__":
    root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Resources", "Icons")
    for name, draw in ICONS.items():
        icon(draw).save(os.path.join(root, "Ability" + name + ".png"))
    print(len(ICONS), "icons")
