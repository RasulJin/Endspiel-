"""The enemies, the items and the weather vane (Blender, headless, deterministic), in the style of heroes.py.

    "$BLENDER" -b --factory-startup --python Tools/Blender/foes.py -- [--only Swordsman,Slime] [--renders DIR]

Figures stand on z = 0 with no base, facing -Y, at most 0.8 x 0.8 m on the floor: bone + rust + sickly green + dark red
cloth, so nobody takes them for the player's chess pieces. The faces are tipped up a little: the game camera looks down at
55 degrees. Painted with ink_paint.finish, exported to Assets/Art/Figures and Assets/Art/Props. Renders imitate the game's
ink shader (three light bands + an outline); a full run also draws lineup.png, items.png and the 256 px UI icons.
"""
import bpy, bmesh, json, math, os, random, sys
from math import cos, sin, pi
from mathutils import Euler, Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ink_paint
from board import box, prism, make, join, reset, mat
from kit import export, floor_up, PALETTE, ROOT, cli
from heroes import ell, cone, flat, limb, jag

ART = os.path.join(ROOT, "Assets", "Art")
ICONS = os.path.join(ROOT, "Assets", "Resources", "Icons")
MAX_TRIS, ITEM_SIZE = 4500, 0.48
TAU = 2 * pi


# ---------------------------------------------------------------- helpers

def xf(objs, at=(0, 0, 0), rot=(0, 0, 0), s=1.0):
    """Scale, turn (Euler XYZ, radians) and then move parts; returns them as a list."""
    objs = objs if isinstance(objs, list) else [objs]
    m = Matrix.Translation(at) @ Matrix.LocRotScale(None, Euler(rot), (s, s, s) if isinstance(s, (int, float)) else s)
    for o in objs:
        o.data.transform(m)
    return objs


def aim(objs, at, z, y=(0, 1, 0)):
    """Move parts so their local +Z points along `z`, their back (+Y) staying as close to `y` as it can."""
    z = Vector(z).normalized()
    x = Vector(y).cross(z).normalized()
    m = Matrix.Translation(at) @ Matrix((x, z.cross(x), z)).transposed().to_4x4()
    for o in objs:
        o.data.transform(m)
    return objs


def revolve(profile, mats, n=10, at=(0, 0, 0), sx=1.0, sy=1.0, jags=0.0, folds=0.0, rot=0.0, name="revolve"):
    """The (r, z) profile, bottom to top, turned about z. `mats` is one material or one per segment. `jags` lifts every
    second vertex of the first full ring (a ragged hem), `folds` pulls every second column of the lower rings inward."""
    bm = bmesh.new()
    rings = []
    first = next(i for i, (r, _) in enumerate(profile) if r > 0)
    for k, (r, z) in enumerate(profile):
        if r <= 0:
            rings.append([bm.verts.new((0, 0, z))])
            continue
        ring = []
        for i in range(n):
            a = rot + TAU * i / n
            f = 1 - folds * (i % 2) * (1 - k / len(profile))
            ring.append(bm.verts.new((r * f * cos(a) * sx, r * f * sin(a) * sy, z + (jags * (i % 2) if k == first else 0))))
        rings.append(ring)
    segs = [mats] * (len(profile) - 1) if isinstance(mats, str) else mats
    names = list(dict.fromkeys(segs))
    def face(vs, m):
        f = bm.faces.new(vs)
        f.material_index = names.index(m)
    for k in range(len(profile) - 1):
        a, b = rings[k], rings[k + 1]
        for i in range(n):
            j = (i + 1) % n
            if len(a) == 1 and len(b) > 1: face((a[0], b[j], b[i]), segs[k])
            elif len(b) == 1 and len(a) > 1: face((a[i], a[j], b[0]), segs[k])
            elif len(a) > 1: face((a[i], a[j], b[j], b[i]), segs[k])
    if len(rings[0]) > 1: face(rings[0][::-1], segs[0])
    if len(rings[-1]) > 1: face(rings[-1], segs[-1])
    bmesh.ops.translate(bm, vec=at, verts=bm.verts)
    o = make(bm, name, names[0])
    for m in names[1:]:
        o.data.materials.append(mat(m))
    return o


def tube(pts, rads, material, n=6, name="tube"):
    """A round tube through the points, one radius each (0 closes it to a tip); the ends are capped."""
    pts = [Vector(p) for p in pts]
    if isinstance(rads, (int, float)):
        rads = [rads] * len(pts)
    bm = bmesh.new()
    d0 = (pts[1] - pts[0]).normalized()
    side = d0.orthogonal().normalized()
    rings = []
    for k, p in enumerate(pts):
        d = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]).normalized()
        side = (side - d * side.dot(d)).normalized()
        up = d.cross(side)
        r = rads[k]
        rings.append([bm.verts.new(p)] if r <= 0 else
                     [bm.verts.new(p + (side * cos(TAU * i / n) + up * sin(TAU * i / n)) * r) for i in range(n)])
    for a, b in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            if len(a) == 1: bm.faces.new((a[0], b[j], b[i]))
            elif len(b) == 1: bm.faces.new((a[i], a[j], b[0]))
            else: bm.faces.new((a[i], a[j], b[j], b[i]))
    if len(rings[0]) > 1: bm.faces.new(rings[0][::-1])
    if len(rings[-1]) > 1: bm.faces.new(rings[-1])
    return make(bm, name, material)


def torus(R, r, material, n=12, m=5, sx=1.0, sy=1.0, name="torus"):
    """A ring lying in the XY plane about the origin."""
    bm = bmesh.new()
    vs = [[bm.verts.new(((R + r * cos(TAU * j / m)) * cos(TAU * i / n) * sx, (R + r * cos(TAU * j / m)) * sin(TAU * i / n) * sy,
                         r * sin(TAU * j / m))) for j in range(m)] for i in range(n)]
    for i in range(n):
        for j in range(m):
            i2, j2 = (i + 1) % n, (j + 1) % m
            bm.faces.new((vs[i][j], vs[i2][j], vs[i2][j2], vs[i][j2]))
    return make(bm, name, material)


def poly(outline, y, thick, material, name="poly"):
    """An (x, z) outline standing upright, its front at y, `thick` deep."""
    return flat(outline, (0, y, 0), (1, 0, 0), (0, 0, 1), (0, 1, 0), thick, material, name=name)


def star(points, outer, inner, at=(0, 0), turn=0.0):
    return [(at[0] + (outer if i % 2 == 0 else inner) * sin(turn + pi * i / points),
             at[1] + (outer if i % 2 == 0 else inner) * cos(turn + pi * i / points)) for i in range(points * 2)]


def heart(w, at=(0, 0), n=14):
    pts = []
    for i in range(n):
        t = TAU * (i + 0.5) / n
        pts.append((at[0] + w / 2 * sin(t) ** 3, at[1] + w / 34 * (13 * cos(t) - 5 * cos(2 * t) - 2 * cos(3 * t) - cos(4 * t))))
    return pts


def flame(h, r, hot="ember_hot", mid="ember", at=(0, 0, 0)):
    """A chunky fire: an outer drop with a bent tip and two side tongues, a hot drop showing at the front."""
    x, y, z = at
    out = [tube([(x, y, z), (x, y, z + h * .15), (x, y, z + h * .4), (x + r * .25, y, z + h * .72), (x + r * .05, y, z + h)],
                [r * .55, r * .95, r * .85, r * .42, 0], mid, n=7, name="flame")]
    for s in (-1, 1):
        out.append(tube([(x + s * r * .5, y, z + h * .12), (x + s * r * .95, y, z + h * .35), (x + s * r * .95, y, z + h * .62)],
                        [r * .5, r * .42, 0], mid, n=5, name="tongue"))
    out.append(tube([(x, y - r * .55, z + h * .08), (x, y - r * .62, z + h * .25), (x, y - r * .4, z + h * .6)],
                    [r * .35, r * .52, 0], hot, n=6, name="hot"))
    return out


# ---------------------------------------------------------------- bones

def skull(bone="foe_bone", eye="foe_eye", jaw=True):
    """A big-eyed skull about 0.28 m wide, its cranium centred on the origin, facing -Y."""
    o = [ell((0.142, 0.145, 0.13), (0, 0.02, 0.02), bone, name="cranium"),
         box((0.17, 0.12, 0.10), (0, -0.07, -0.075), bone, bevel=0.025, name="cheeks")]
    for s in (-1, 1):
        o.append(ell((0.05, 0.035, 0.052), (s * 0.06, -0.105, 0.0), "shadow_face", name="socket", subdiv=2))
        o.append(ell((0.021, 0.016, 0.023), (s * 0.056, -0.135, -0.002), eye, name="eye", subdiv=1))
    o.append(poly([(-0.022, -0.07), (0.022, -0.07), (0, -0.028)], -0.14, 0.03, "shadow_face", name="nose"))
    if jaw:
        o.append(box((0.145, 0.10, 0.05), (0, -0.07, -0.145), bone, bevel=0.015, name="jaw"))
        o.append(box((0.15, 0.10, 0.018), (0, -0.074, -0.119), "shadow_face", name="mouth"))
    for x in (-0.042, 0, 0.042):
        o.append(box((0.011, 0.02, 0.05 if jaw else 0.03), (x, -0.125, -0.12 if jaw else -0.106), "shadow_face", name="gap"))
    return o


def joint(at, r=0.036, material="foe_bone"):
    return ell((r, r, r), at, material, name="joint", subdiv=1)


def arm(shoulder, elbow, wrist, r=0.03, material="foe_bone", fist=0.05):
    return [limb(shoulder, elbow, r, material, n=5), joint(elbow, r * 1.25, material), limb(elbow, wrist, r, material, n=5),
            ell((fist, fist, fist), wrist, material, name="fist", subdiv=1)]


def ribs(z, w=0.14, h=0.2, bone="foe_bone"):
    """A ribcage centred on height z: a dark core wrapped in three rib hoops and a breastbone."""
    o = [ell((w * .82, w * .6, h * .55), (0, 0, z), "foe_bone_dark", name="core")]
    for k, f in ((-1, .78), (0, 1.0), (1, .95)):
        o += xf(torus(w * f * .86, 0.021, bone, n=10, m=4, sy=.74), (0, 0, z + k * h * .33), (0.15, 0, 0))
    o.append(box((0.036, 0.03, h * .85), (0, -w * .72, z + 0.01), bone, bevel=0.01, rot=(0.12, 0, 0), name="sternum"))
    o.append(tube([(-w * 1.15, 0, z + h * .52), (0, -0.02, z + h * .58), (w * 1.15, 0, z + h * .52)], 0.03, bone, n=5, name="collar"))
    return o


def legs(x=0.085, hip=0.29, bone="foe_bone", boot=None, r=0.034, step=0.03):
    o = [box((0.2, 0.12, 0.08), (0, 0.0, hip), bone, bevel=0.025, name="pelvis"), limb((0, 0, hip), (0, 0, hip + 0.14), 0.035, bone)]
    for s in (-1, 1):
        y = -s * step
        o += [limb((s * x * .9, 0, hip), (s * x * 1.1, y * .5 - 0.02, hip * .52), r, bone, n=5), joint((s * x * 1.1, y * .5 - 0.02, hip * .52), r * 1.25, bone),
              limb((s * x * 1.1, y * .5 - 0.02, hip * .52), (s * x * 1.15, y, 0.05), r, bone, n=5),
              box((0.085, 0.15, 0.06), (s * x * 1.2, y - 0.03, 0.03), boot or bone, bevel=0.02, name="foot")]
    return o


def loincloth(z, w, low, material="foe_red"):
    return [poly([(-w * .42, z), (w * .42, z), (w * .5, low + .05), (w * .25, low), (0, low + .05), (-w * .25, low), (-w * .5, low + .05)],
                 y, 0.025, material, name="cloth") for y in (-0.095, 0.07)]


def sword(length, w=0.075, blade="iron_edge", guard="rust"):
    """Point up the local +Z, the grip at the origin, the flat facing -Y."""
    tip = [(-w / 2, 0.06), (w / 2, 0.06), (w * .46, length * .8), (0, length), (-w * .46, length * .8)]
    return [poly(tip, -0.014, 0.028, blade, name="blade"), box((w * 2.6, 0.05, 0.036), (0, 0, 0.055), guard, bevel=0.01, name="guard"),
            limb((0, 0, -0.07), (0, 0, 0.05), 0.02, "leather", n=5), joint((0, 0, -0.085), 0.03, guard)]


def mantle(z, rx, ry, rz, material, drop=0.0):
    return revolve([(rx * .9, z - rz - drop), (rx, z - rz * .4), (rx * .75, z + rz * .6), (rx * .4, z + rz)], material, n=10, sy=ry / rx, jags=drop * .8 or 0.02, name="mantle")


# ---------------------------------------------------------------- enemies

def swordsman():
    o = legs() + ribs(0.49) + loincloth(0.33, 0.22, 0.12)
    o.append(cone(8, 0.115, 0.11, 0.045, (0, 0, 0.31), "leather", sy=0.75, name="belt"))
    o.append(box((0.06, 0.03, 0.055), (0, -0.095, 0.333), "rust", bevel=0.01, name="buckle"))
    o.append(limb((0, 0, 0.55), (0, 0, 0.66), 0.04, "foe_bone"))
    o.append(mantle(0.6, 0.16, 0.13, 0.05, "foe_red", 0.03))
    o += xf(skull(), (0, -0.02, 0.745), (-0.3, 0, 0))
    # a rusty half helmet, with a rim and a ridge
    cap = [revolve([(0.152, 0.03), (0.15, 0.07), (0.115, 0.135), (0.05, 0.165), (0, 0.17)], "rust", n=10, sy=1.0, name="helm"),
           revolve([(0.16, 0.02), (0.164, 0.045), (0.155, 0.065)], "foe_iron", n=10, sy=1.02, name="rim"),
           joint((0, 0, 0.17), 0.03, "foe_iron")]
    o += xf(cap, (0, 0.025, 0.745), (-0.62, 0, 0))
    # sword arm, raised to the side
    o += arm((-0.16, 0, 0.58), (-0.235, 0.0, 0.46), (-0.25, -0.13, 0.48))
    o.append(ell((0.075, 0.075, 0.06), (-0.17, 0, 0.6), "rust", name="pauldron"))
    o += aim(sword(0.46, 0.085), (-0.25, -0.13, 0.48), (-0.28, 0.5, 0.85))
    # the round shield, tipped up to show its face from above
    o += arm((0.16, 0, 0.58), (0.24, 0.0, 0.44), (0.18, -0.12, 0.4))
    sh = [revolve([(0.05, -0.03), (0.17, -0.015), (0.185, 0.0), (0.165, 0.03)], "foe_iron", n=12, name="shieldrim"),
          revolve([(0.15, 0.02), (0.15, 0.036), (0.07, 0.06), (0, 0.062)], "foe_red", n=12, name="shieldface"),
          revolve([(0.065, 0.045), (0.06, 0.075), (0.025, 0.095), (0, 0.096)], "rust", n=8, name="boss")]
    sh += [box((0.04, 0.3, 0.02), (0, 0, 0.044), "rust", rot=(0, 0, pi / 4), bevel=0.006, name="band")]
    o += aim(sh, (0.19, -0.17, 0.4), (0.18, -0.85, 0.55))
    return o


def archer():
    o = legs(x=0.08, step=-0.04) + ribs(0.48, w=0.125) + loincloth(0.33, 0.2, 0.13, "foe_rustcloth")
    o.append(cone(8, 0.105, 0.1, 0.04, (0, 0, 0.31), "leather", sy=0.75, name="belt"))
    o.append(limb((0, 0, 0.55), (0, 0, 0.66), 0.04, "foe_bone"))
    o += xf(skull(), (0, -0.04, 0.72), (-0.28, 0, 0))
    # hood: open at the front, a point falling back
    hood = [ell((0.165, 0.14, 0.16), (0, 0.06, 0.02), "foe_red", name="hood"),
            xf(torus(0.145, 0.032, "foe_red", n=12, m=5), (0, -0.045, 0.005), (pi / 2 - .15, 0, 0))[0],
            tube([(0, 0.06, 0.1), (0, 0.17, 0.13), (0, 0.26, 0.06)], [0.11, 0.07, 0], "foe_red", n=6, name="hoodtip")]
    o += xf(hood, (0, -0.02, 0.73), (-0.25, 0, 0))
    o.append(mantle(0.585, 0.2, 0.15, 0.06, "foe_red", 0.05))
    # bow held slanted across, so it shows from the front and from above; the arrow points at the player
    ax = Vector((0.72, 0.0, 0.69)).normalized(); fw = Vector((0, -1, 0.0)); c = Vector((0.13, -0.2, 0.44))
    arc = [c + ax * t * 0.36 + fw * (0.09 * (1 - t * t) - 0.02) for t in (-1, -.8, -.5, 0, .5, .8, 1)]
    o.append(tube(arc, [0.012, 0.02, 0.026, 0.03, 0.026, 0.02, 0.012], "wood_light", n=5, name="bow"))
    nock = c - fw * 0.1
    o += [tube([arc[0], nock], 0.007, "quill", n=3, name="string"), tube([arc[-1], nock], 0.007, "quill", n=3, name="string")]
    o.append(tube([nock, c + fw * 0.15], 0.011, "wood_dark", n=4, name="arrow"))
    o.append(tube([c + fw * 0.12, c + fw * 0.13, c + fw * 0.2], [0.012, 0.034, 0], "iron_edge", n=4, name="arrowhead"))
    o += arm((0.15, 0, 0.56), (0.22, -0.06, 0.48), c + fw * 0.06, fist=0.046)
    o += arm((-0.15, 0, 0.56), (-0.22, -0.03, 0.46), nock, fist=0.046)
    # quiver over the right shoulder
    q = [cone(7, 0.05, 0.065, 0.27, (0, 0, -0.17), "leather", name="quiver"), cone(7, 0.07, 0.07, 0.03, (0, 0, 0.08), "rust", name="lip")]
    for x, y, z in ((-0.03, 0.0, 0.0), (0.03, 0.015, 0.03), (0.0, -0.03, 0.05)):
        q.append(limb((x, y, 0.08), (x, y, 0.2 + z), 0.009, "wood_light", n=4))
        q.append(box((0.045, 0.014, 0.075), (x, y, 0.19 + z), "scar_red", name="fletch"))
        q.append(box((0.014, 0.045, 0.075), (x, y, 0.19 + z), "scar_red", name="fletch"))
    o += xf(q, (-0.14, 0.16, 0.6), (0.25, -0.45, 0))
    return o


def mage():
    o = [revolve([(0, 0.02), (0.235, 0.0), (0.2, 0.1), (0.15, 0.32), (0.14, 0.48), (0.17, 0.55), (0.08, 0.62)], ["foe_rustcloth"] * 6,
                 n=12, sy=0.88, jags=0.05, folds=0.12, name="robe")]
    o.append(cone(10, 0.162, 0.157, 0.05, (0, 0, 0.3), "ember", sy=0.86, name="sash"))
    o.append(box((0.07, 0.03, 0.2), (0.02, -0.165, 0.2), "ember", bevel=0.008, rot=(-0.28, 0, 0), name="sashend"))
    o.append(mantle(0.585, 0.21, 0.17, 0.055, "foe_red", 0.05))
    o += xf(skull(), (0, -0.03, 0.725), (-0.3, 0, 0))
    hat = [revolve([(0.12, -0.02), (0.27, 0.0), (0.275, 0.02), (0.14, 0.045)], "foe_red", n=12, name="brim"),
           tube([(0, 0, 0.0), (0, 0, 0.06), (0.0, 0.01, 0.17), (0.02, 0.05, 0.29), (0.09, 0.09, 0.35), (0.17, 0.1, 0.33)],
                [0.155, 0.15, 0.105, 0.06, 0.035, 0], "foe_red", n=9, name="hat"),
           tube([(0, 0, 0.035), (0, 0, 0.085)], [0.16, 0.15], "ember", n=9, name="band"),
           box((0.07, 0.03, 0.07), (0, -0.15, 0.065), "gold", rot=(0.15, 0, 0), bevel=0.01, name="buckle")]
    o += xf(hat, (0, 0.025, 0.795), (-0.36, 0.0, 0))
    # a fire orb held out over the right palm
    o.append(tube([(-0.15, 0, 0.56), (-0.22, -0.03, 0.47), (-0.24, -0.12, 0.47)], [0.055, 0.06, 0.085], "foe_rustcloth", n=7, name="sleeve"))
    o.append(ell((0.05, 0.05, 0.035), (-0.25, -0.165, 0.485), "foe_bone", name="palm", subdiv=1))
    for a in (-0.6, 0.5, 1.6, 2.7, 3.8):
        o.append(tube([(-0.25 + .03 * cos(a), -0.175 + .03 * sin(a), 0.49), (-0.25 + .085 * cos(a), -0.175 + .085 * sin(a), 0.53),
                       (-0.25 + .075 * cos(a), -0.175 + .075 * sin(a), 0.575)], [0.02, 0.018, 0.008], "foe_bone", n=4, name="finger"))
    o.append(ell((0.085, 0.085, 0.085), (-0.25, -0.175, 0.585), "ember", name="orb"))
    o += flame(0.2, 0.07, at=(-0.25, -0.175, 0.62))
    o.append(tube([(0.15, 0, 0.56), (0.22, -0.02, 0.45), (0.19, -0.12, 0.38)], [0.055, 0.06, 0.08], "foe_rustcloth", n=7, name="sleeve"))
    o.append(ell((0.045, 0.045, 0.045), (0.18, -0.16, 0.37), "foe_bone", name="fist", subdiv=1))
    return o


def necromancer():
    o = [revolve([(0, 0.02), (0.25, 0.0), (0.22, 0.12), (0.19, 0.3), (0.2, 0.42), (0.13, 0.56), (0.0, 0.6)], "foe_purple",
                 n=12, sy=0.95, jags=0.06, folds=0.14, at=(0, 0.03, 0), name="robe")]
    o.append(ell((0.21, 0.2, 0.16), (0, 0.08, 0.5), "foe_purple", name="hump"))
    o.append(poly([(-0.06, 0.46), (0.06, 0.46), (0.085, 0.07), (0, 0.02), (-0.085, 0.07)], -0.2, 0.05, "foe_purple_dark", name="stole"))
    xf(o[-1], (0, -0.055, 0.03), (-0.16, 0, 0))
    for z, w in ((0.13, 0.055), (0.26, 0.05)):
        o.append(poly(star(4, w, w * .4, (0, z)), -0.212, 0.03, "foe_green", name="rune"))
        xf(o[-1], (0, -0.055, 0.03), (-0.16, 0, 0))
    # the head hangs forward out of the hump
    o += xf(skull(), (0, -0.17, 0.6), (-0.22, 0, 0))
    hood = [ell((0.172, 0.16, 0.165), (0, 0.065, 0.02), "foe_purple", name="hood"),
            xf(torus(0.15, 0.036, "foe_purple_dark", n=12, m=5), (0, -0.055, 0.0), (pi / 2 - .1, 0, 0))[0],
            tube([(0, 0.06, 0.1), (0, 0.15, 0.16), (0, 0.25, 0.12)], [0.11, 0.07, 0], "foe_purple", n=6, name="tip")]
    o += xf(hood, (0, -0.155, 0.605), (-0.18, 0, 0))
    o.append(tube([(-0.13, -0.02, 0.5), (-0.2, -0.05, 0.42), (-0.25, -0.14, 0.4)], [0.07, 0.07, 0.085], "foe_purple", n=7, name="sleeve"))
    o.append(ell((0.052, 0.052, 0.052), (-0.265, -0.175, 0.4), "foe_bone", name="fist", subdiv=1))
    # crooked staff with a skull caged in green fire
    o.append(tube([(-0.28, -0.16, 0.0), (-0.262, -0.175, 0.25), (-0.275, -0.18, 0.5), (-0.26, -0.17, 0.7)], [0.02, 0.025, 0.024, 0.03], "wood_dark", n=6, name="staff"))
    for s in (-1, 1):
        o.append(tube([(-0.26, -0.17, 0.66), (-0.26 + s * .1, -0.16, 0.72), (-0.26 + s * .125, -0.15, 0.82), (-0.26 + s * .09, -0.15, 0.9)],
                      [0.02, 0.022, 0.018, 0], "wood_dark", n=5, name="prong"))
    o += xf(skull("slime_bone", "foe_eye"), (-0.26, -0.17, 0.79), (-0.25, 0, 0), 0.56)
    for x, y, h in ((-0.04, 0.02, .13), (0.045, 0.02, .11), (0.0, 0.0, .2)):
        o.append(tube([(-0.26 + x * .7, -0.15 + y, 0.83), (-0.26 + x, -0.14 + y, 0.87 + h * .2), (-0.26 + x * 1.2 + .012, -0.14 + y, 0.84 + h)],
                      [0.03, 0.042, 0], "foe_green", n=6, name="ghostfire"))
    # the other hand claws up, a green spark over it
    o.append(tube([(0.13, -0.02, 0.5), (0.22, -0.05, 0.42), (0.25, -0.15, 0.42)], [0.07, 0.07, 0.085], "foe_purple", n=7, name="sleeve"))
    o.append(ell((0.05, 0.05, 0.035), (0.26, -0.19, 0.435), "foe_bone", name="palm", subdiv=1))
    for a in (-2.4, -1.2, 0.0, 1.2, 2.4):
        o.append(tube([(0.26 + .03 * cos(a), -0.195 + .03 * sin(a), 0.44), (0.26 + .07 * cos(a), -0.195 + .07 * sin(a), 0.475),
                       (0.26 + .06 * cos(a), -0.195 + .06 * sin(a), 0.52)], [0.018, 0.016, 0.006], "foe_bone", n=4, name="finger"))
    o += [ell((0.045, 0.045, 0.05), (0.26, -0.195, 0.5), "foe_green", name="spark", subdiv=1)]
    return o


def captain():
    o = legs(x=0.11, hip=0.34, boot="foe_iron", r=0.045, step=0.02)
    for s in (-1, 1):
        o.append(cone(7, 0.06, 0.07, 0.13, (s * 0.127, -s * .02, 0.04), "foe_iron", name="greave"))
        o.append(cone(7, 0.077, 0.077, 0.025, (s * 0.127, -s * .02, 0.16), "gold", name="trim"))
    o += loincloth(0.4, 0.26, 0.16)
    o.append(cone(8, 0.16, 0.22, 0.27, (0, 0, 0.4), "foe_iron", sy=0.72, name="cuirass"))
    o.append(cone(8, 0.168, 0.168, 0.05, (0, 0, 0.385), "gold", sy=0.74, name="belt"))
    # ribs show through the split breastplate
    o.append(poly([(-0.075, 0.46), (0.075, 0.46), (0.1, 0.63), (-0.1, 0.63)], -0.165, 0.06, "shadow_face", name="split"))
    for z in (0.485, 0.545, 0.605):
        o.append(box((0.17, 0.04, 0.026), (0, -0.152 - (z - .485) * .12, z), "foe_bone", bevel=0.008, name="rib"))
    o.append(box((0.03, 0.05, 0.17), (0, -0.162, 0.548), "foe_bone", bevel=0.008, name="sternum"))
    for s in (-1, 1):
        o.append(ell((0.115, 0.115, 0.085), (s * 0.235, 0.0, 0.68), "foe_iron", name="pauldron"))
        o.append(revolve([(0.122, -0.025), (0.128, 0.0), (0.118, 0.02)], "gold", n=10, at=(s * 0.235, 0, 0.665), name="trim"))
        o.append(cone(5, 0.035, 0.0, 0.09, (s * 0.245, 0, 0.745), "gold", name="spike"))
    o.append(ell((0.2, 0.15, 0.08), (0, 0.04, 0.69), "foe_red", name="collar"))
    # cape: spread wide behind so it frames the body from above
    o.append(flat([(-0.2, 0.0), (0.2, 0.0), (0.34, -0.2)] + jag(0.84, 0.0, -0.72, 7)[2:] + [(-0.34, -0.2)], (0, 0.11, 0.72), (1, 0, 0), (0, -0.26, 0.966), (0, 0.966, 0.26), 0.03, "foe_red", name="cape"))
    o += xf(skull(eye="ember"), (0, -0.04, 0.86), (-0.28, 0, 0))
    helm = [revolve([(0.16, -0.0), (0.162, 0.06), (0.125, 0.145), (0.055, 0.18), (0, 0.185)], "foe_iron", n=10, sy=1.04, name="helm"),
            revolve([(0.17, 0.0), (0.174, 0.03), (0.165, 0.055)], "gold", n=10, sy=1.04, name="rim"),
            tube([(0, -0.165, 0.05), (0, -0.12, 0.15), (0, 0.0, 0.195), (0, 0.12, 0.15), (0, 0.165, 0.04)], 0.026, "gold", n=5, name="crest"),
            box((0.04, 0.03, 0.12), (0, -0.172, 0.0), "gold", bevel=0.008, name="nasal")]
    for s in (-1, 1):
        helm.append(tube([(s * .13, 0.02, 0.06), (s * .21, 0.02, 0.07), (s * .27, 0.0, 0.14), (s * .265, -0.02, 0.24), (s * .235, -.03, .3)],
                         [0.052, 0.052, 0.043, 0.028, 0], "foe_bone", n=7, name="horn"))
        helm += xf(torus(0.047, 0.016, "gold", n=8, m=4), (s * .165, 0.02, 0.063), (0, pi / 2, 0))
    o += xf(helm, (0, -0.01, 0.865), (-0.2, 0, 0))
    # sword: a heavy blade resting point-down to his right
    o += arm((-0.23, 0, 0.66), (-0.3, -0.04, 0.52), (-0.27, -0.2, 0.5), r=0.042, fist=0.065)
    o.append(limb((-0.3, -0.05, 0.51), (-0.277, -0.16, 0.5), 0.062, "foe_iron", n=7))
    o += aim(sword(0.5, 0.125, guard="gold"), (-0.27, -0.21, 0.5), (0.0, 0.06, -1), (0, 1, 0))
    # left hand weighs the purse: he runs the auction
    o += arm((0.23, 0, 0.66), (0.31, -0.03, 0.52), (0.25, -0.19, 0.49), r=0.042, fist=0.06)
    o.append(limb((0.305, -0.05, 0.52), (0.262, -0.15, 0.495), 0.062, "foe_iron", n=7))
    purse = [revolve([(0, -0.1), (0.07, -0.09), (0.1, -0.03), (0.085, 0.03), (0.04, 0.07), (0.062, 0.1), (0.05, 0.1)], "leather", n=9, name="purse"),
             xf(torus(0.045, 0.014, "gold", n=8, m=4), (0, 0, 0.066))[0]]
    for x, y, r in ((-0.02, -0.015, .3), (0.025, 0.0, -.3), (0, 0.02, .1)):
        purse += xf(prism(8, 0.034, 0.014, material="coin"), (x, y, 0.1), (r, r, 0))
    purse += xf(prism(8, 0.05, 0.02, material="coin"), (0, -0.097, -0.02), (pi / 2 - .1, 0, 0))
    o += xf(purse, (0.25, -0.22, 0.53), s=1.05)
    return xf(o, s=0.92)


def blob(profile, n, seed, rough, sx=1.0, sy=1.0, mats="slime"):
    """A lumpy drop: a revolve with its vertices shifted a little in a seeded way."""
    rng = random.Random(seed)
    o = revolve(profile, mats, n=n, sx=sx, sy=sy, name="blob")
    for v in o.data.vertices:
        k = 1 + rng.uniform(-rough, rough)
        v.co.x *= k; v.co.y *= k
    return o


def slime():
    # translucency is faked with paint: a pale rim at the foot, a dark deep zone round the bones, wet highlights on top
    o = [blob([(0, 0.0), (0.36, 0.0), (0.385, 0.035), (0.355, 0.09), (0.335, 0.18), (0.315, 0.28), (0.275, 0.38), (0.2, 0.47), (0.11, 0.53), (0, 0.55)],
              14, 4, 0.035, sy=0.92, mats=["slime_dark", "slime_light", "slime_light", "slime", "slime", "slime", "slime", "slime", "slime_light"])]
    o += [ell((0.2, 0.1, 0.18), (0.0, -0.225, 0.275), "slime_dark", name="depth"),
          ell((0.085, 0.07, 0.03), (0.1, 0.06, 0.495), "slime_light", name="shine", subdiv=1),
          ell((0.04, 0.04, 0.02), (-0.06, 0.12, 0.5), "slime_light", name="shine", subdiv=1)]
    o += xf(skull("slime_bone", "foe_eye"), (0, -0.225, 0.3), (-0.35, 0.12, 0), 0.98)
    # a thigh bone and a ribcage piece sticking out
    o.append(limb((0.18, -0.02, 0.36), (0.315, -0.06, 0.53), 0.027, "slime_bone", n=6))
    o += [joint((0.31, -0.085, 0.545), 0.036, "slime_bone"), joint((0.345, -0.045, 0.535), 0.036, "slime_bone")]
    for k in range(3):
        a = 2.9 + k * .32
        o.append(tube([(0.24 * cos(a), 0.24 * sin(a), 0.26), (0.33 * cos(a), 0.33 * sin(a), 0.32), (0.36 * cos(a), 0.36 * sin(a), 0.41 - .03 * k), (0.3 * cos(a), 0.3 * sin(a), 0.47 - .03 * k)],
                      [0.026, 0.026, 0.022, 0.006], "slime_bone", n=5, name="rib"))
    for x, y, z, r in ((0.235, -0.215, 0.17, 0.045), (0.27, -0.14, 0.27, 0.03), (-0.24, -0.2, 0.13, 0.04), (0.29, 0.13, 0.25, 0.04)):
        o.append(ell((r, r, r), (x, y, z), "slime_light", name="bubble", subdiv=1))
    return o


def small_slime():
    o = [blob([(0, 0.0), (0.2, 0.0), (0.215, 0.025), (0.195, 0.07), (0.18, 0.14), (0.15, 0.21), (0.095, 0.275), (0.035, 0.32), (0, 0.345)],
              12, 9, 0.035, mats=["slime_dark", "slime_light", "slime_light", "slime", "slime", "slime", "slime_light", "slime_light"])]
    o.append(ell((0.125, 0.07, 0.1), (0, -0.125, 0.155), "slime_dark", name="depth"))
    o += xf(skull("slime_bone", "foe_eye", jaw=False), (0, -0.125, 0.165), (-0.4, -0.15, 0), 0.66)
    o.append(limb((-0.1, 0.03, 0.2), (-0.175, 0.02, 0.28), 0.018, "slime_bone", n=5))
    o += [joint((-0.185, 0.0, 0.285), 0.024, "slime_bone"), joint((-0.175, 0.035, 0.3), 0.024, "slime_bone")]
    o.append(ell((0.026, 0.026, 0.026), (0.13, -0.07, 0.1), "slime_light", name="bubble", subdiv=1))
    o.append(ell((0.02, 0.02, 0.02), (0.1, 0.05, 0.24), "slime_light", name="bubble", subdiv=1))
    return o


def incubator():
    rng = random.Random(12)
    o = [revolve([(0.16, 0.06), (0.21, 0.16), (0.27, 0.32), (0.26, 0.46), (0.2, 0.52), (0.05, 0.5)],
                 ["pod_flesh", "pod_flesh", "pod_flesh", "pod_inner", "foe_bone_dark"], n=10, folds=0.1, name="pod")]
    # roots grip the floor
    for i in range(7):
        a = TAU * i / 7 + 0.25
        r = 0.36 + rng.uniform(-0.02, 0.02)
        b = a + rng.uniform(-0.25, 0.25)
        o.append(tube([(0.13 * cos(a), 0.13 * sin(a), 0.26), (0.24 * cos(a), 0.24 * sin(a), 0.15), (0.3 * cos(b), 0.3 * sin(b), 0.045), (r * cos(b + .15), r * sin(b + .15), 0.015)],
                      [0.075, 0.06, 0.045, 0.012], "pod_root", n=6, name="root"))
    # petals: flesh outside, curling back from the clutch
    for i in range(7):
        a = TAU * i / 7 - pi / 2 + pi / 7
        tall = 0.16 if sin(a) < -0.3 else 0.36      # low at the front: the eggs must show
        c, s = cos(a), sin(a)
        o.append(tube([(0.2 * c, 0.2 * s, 0.36), (0.285 * c, 0.285 * s, 0.46), (0.31 * c, 0.31 * s, 0.48 + tall * .55), (0.36 * c, 0.36 * s, 0.5 + tall)],
                      [0.085, 0.085, 0.055, 0], "pod_flesh", n=6, name="petal"))
        o.append(tube([(0.225 * c, 0.225 * s, 0.46), (0.27 * c, 0.27 * s, 0.5 + tall * .3), (0.3 * c, 0.3 * s, 0.5 + tall * .62)],
                      [0.05, 0.052, 0], "pod_inner", n=5, name="lining"))
    for x, y, z, r, m in ((0.0, -0.12, 0.6, 0.105, "foe_eye"), (-0.145, -0.03, 0.6, 0.09, "foe_green"), (0.15, -0.02, 0.59, 0.095, "foe_green"),
                          (0.07, 0.12, 0.62, 0.09, "foe_green"), (-0.07, 0.1, 0.64, 0.1, "foe_eye"), (0.01, 0.0, 0.72, 0.1, "foe_green")):
        o.append(ell((r * .92, r * .92, r * 1.18), (x, y, z), m, name="egg"))
    # an embryo's dark curl in the two nearest eggs
    o.append(ell((0.04, 0.02, 0.05), (0.005, -0.208, 0.61), "foe_green_dark", name="embryo", subdiv=1))
    o.append(ell((0.035, 0.02, 0.045), (0.01, -0.085, 0.745), "foe_green_dark", name="embryo", subdiv=1))
    # glowing sores on the pod's front
    for x, z, r in ((-0.12, 0.3, 0.05), (0.1, 0.24, 0.042), (0.02, 0.36, 0.034)):
        y = -math.sqrt(max(0.26 ** 2 - x * x, 0)) * .97
        o.append(ell((r, 0.03, r * 1.25), (x, y, z), "foe_green", name="sore", subdiv=1))
    return o


def lich():
    o = [revolve([(0, 0.3), (0.28, 0.24), (0.27, 0.36), (0.2, 0.58), (0.175, 0.82), (0.23, 0.95), (0.12, 1.04)],
                 ["foe_robe"] * 6, n=14, sy=0.82, jags=0.12, folds=0.16, name="robe")]
    # wisps in place of feet
    for i in range(7):
        a = TAU * i / 7 + 0.2
        c, s = cos(a), sin(a)
        low = 0.02 + 0.07 * (i % 3)
        o.append(tube([(0.18 * c, 0.15 * s, 0.36), (0.22 * c, 0.18 * s, 0.24), (0.17 * c + .04 * s, 0.15 * s - .04 * c, 0.14 + low * .5), (0.24 * c + .06 * s, 0.2 * s - .06 * c, low)],
                      [0.085, 0.075, 0.045, 0], ("foe_robe", "foe_purple_dark")[i % 2], n=6, name="wisp"))
    o.append(tube([(0, 0, 0.36), (0.02, -0.02, 0.2), (-0.03, 0.0, 0.1), (0.02, 0.0, 0.0)], [0.12, 0.09, 0.05, 0], "foe_green_dark", n=6, name="core"))
    o.append(poly([(-0.075, 0.9), (0.075, 0.9), (0.1, 0.34), (0.05, 0.22), (0, 0.34), (-0.05, 0.2), (-0.1, 0.34)], -0.17, 0.03, "foe_purple", name="stole"))
    xf(o[-1], (0, -0.07, 0.06), (-0.12, 0, 0))
    for z in (0.42, 0.56, 0.7):
        o.append(poly(star(4, 0.055, 0.022, (0, z)), -0.182, 0.03, "foe_green", name="rune"))
        xf(o[-1], (0, -0.07, 0.06), (-0.12, 0, 0))
    o += [x for x in ribs(0.9, w=0.15, h=0.17)]
    o.append(mantle(1.0, 0.29, 0.2, 0.08, "foe_robe", 0.08))
    for s in (-1, 1):
        o.append(tube([(s * .16, 0.0, 0.93), (s * .26, 0.0, 1.0), (s * .34, 0.02, 1.09), (s * .36, 0.08, 1.22)], [0.07, 0.075, 0.05, 0], "foe_bone", n=7, name="shoulderspike"))
    o += xf(skull(), (0, -0.07, 1.16), (-0.2, 0, 0), 1.0)
    hood = [ell((0.178, 0.16, 0.17), (0, 0.075, 0.01), "foe_robe", name="hood"),
            xf(torus(0.155, 0.036, "foe_purple", n=12, m=5), (0, -0.05, -0.005), (pi / 2 - .1, 0, 0))[0],
            tube([(0, 0.1, -0.05), (0, 0.2, -0.16), (0, 0.22, -0.4)], [0.13, 0.12, 0.02], "foe_robe", n=7, name="hoodtail")]
    o += xf(hood, (0, -0.055, 1.165), (-0.15, 0, 0))
    crown = [revolve([(0.15, 0.0), (0.16, 0.0), (0.168, 0.06), (0.15, 0.06)], "coin", n=10, name="crown")]
    for i in range(6):
        a = TAU * i / 6 - pi / 2
        crown.append(cone(4, 0.045, 0.0, 0.12, (0.158 * cos(a), 0.158 * sin(a), 0.045), "coin", rot=a, name="point"))
        crown.append(ell((0.02, 0.02, 0.024), (0.17 * cos(a), 0.17 * sin(a), 0.035), "foe_eye" if i == 0 else "scar_red", name="gem", subdiv=1))
    crown.append(revolve([(0.15, 0.02), (0.13, 0.085), (0.06, 0.12), (0, 0.125)], "foe_purple", n=10, name="crowncap"))
    o += xf(crown, (0, -0.0, 1.275), (-0.12, 0, 0))
    # right hand up with a green fire
    o.append(tube([(-0.2, 0, 0.98), (-0.29, -0.04, 0.88), (-0.28, -0.13, 0.9)], [0.075, 0.085, 0.11], "foe_robe", n=8, name="sleeve"))
    o.append(limb((-0.28, -0.1, 0.9), (-0.27, -0.2, 0.94), 0.032, "foe_bone"))
    o.append(ell((0.055, 0.055, 0.04), (-0.27, -0.22, 0.95), "foe_bone", name="palm", subdiv=1))
    for a in (-2.4, -1.2, 0.0, 1.2, 2.4):
        o.append(tube([(-0.27 + .035 * cos(a), -0.225 + .035 * sin(a), 0.955), (-0.27 + .09 * cos(a), -0.225 + .09 * sin(a), 1.0), (-0.27 + .085 * cos(a), -0.225 + .085 * sin(a), 1.06)],
                      [0.02, 0.018, 0.006], "foe_bone", n=4, name="finger"))
    o += flame(0.22, 0.065, "foe_eye", "foe_green", (-0.27, -0.225, 0.98))
    # left hand carries the open book
    o.append(tube([(0.2, 0, 0.98), (0.29, -0.03, 0.86), (0.24, -0.12, 0.82)], [0.075, 0.085, 0.11], "foe_robe", n=8, name="sleeve"))
    o.append(limb((0.25, -0.1, 0.82), (0.23, -0.2, 0.8), 0.032, "foe_bone"))
    o.append(ell((0.06, 0.06, 0.04), (0.225, -0.22, 0.785), "foe_bone", name="palm", subdiv=1))
    o += xf(book(0.3), (0.225, -0.25, 0.8), (0.5, -0.08, -0.12))
    return o


def book(w, cover="foe_red", page="quill"):
    """An open book lying on its spine (along Y) at the origin, `w` wide, pages up."""
    h, o = w * .72, []
    for s in (-1, 1):
        o.append(box((w * .52, h, w * .05), (s * w * .25, 0, w * .065), cover, bevel=w * .015, rot=(0, -s * .22, 0), name="cover"))
        o.append(box((w * .46, h * .88, w * .1), (s * w * .238, 0, w * .125), page, bevel=w * .02, rot=(0, -s * .22, 0), name="pages"))
        for k in (-1, 0, 1):
            o.append(box((w * .28, h * .06, w * .02), (s * w * .245, k * h * .22, w * .18), "foe_purple", rot=(0, -s * .22, 0), name="line"))
    o.append(box((w * .07, h, w * .06), (0, 0, w * .03), cover, bevel=w * .015, name="spine"))
    return o


# ---------------------------------------------------------------- the vane

def vane_post():
    o = [prism(8, 0.2, 0.09, (0, 0, 0), "wall_face_light", top=0.185, rot=pi / 8, name="foot"),
         prism(8, 0.14, 0.09, (0, 0, 0.09), "wall_stone", top=0.115, rot=pi / 8, name="foot2"),
         prism(8, 0.065, 0.05, (0, 0, 0.18), "brass_dark", top=0.05, name="collar"),
         limb((0, 0, 0.2), (0, 0, 1.14), 0.032, "iron", n=8, name="post"),
         ell((0.06, 0.06, 0.06), (0, 0, 0.84), "brass", name="knot", subdiv=2),
         ell((0.05, 0.05, 0.04), (0, 0, 1.1), "brass", name="cap", subdiv=2), limb((0, 0, 1.1), (0, 0, 1.2), 0.016, "iron_edge", n=6)]
    for s in (-1, 1):       # scrolls bracing the foot
        for ax in (0, 1):
            p = lambda r, z: (s * r, 0, z) if ax == 0 else (0, s * r, z)
            o.append(tube([p(0.1, 0.19), p(0.12, 0.26), p(0.085, 0.32), p(0.02, 0.4)], [0.014, 0.018, 0.016, 0.012], "iron", n=5, name="scroll"))
    letters = {"N": (0, 1, [((-1, -1), (-1, 1)), ((-1, 1), (1, -1)), ((1, -1), (1, 1))]),
               "S": (0, -1, [((1, 1), (-1, 1)), ((-1, 1), (-1, 0)), ((-1, 0), (1, 0)), ((1, 0), (1, -1)), ((1, -1), (-1, -1))]),
               "E": (1, 0, [((-1, -1), (-1, 1)), ((-1, 1), (1, 1)), ((-1, 0), (.6, 0)), ((-1, -1), (1, -1))]),
               "W": (-1, 0, [((-1, 1), (-.6, -1)), ((-.6, -1), (0, .5)), ((0, .5), (.6, -1)), ((.6, -1), (1, 1))])}
    for dx, dy, strokes in letters.values():
        o.append(limb((0, 0, 0.84), (dx * 0.25, dy * 0.25, 0.84), 0.018, "iron", n=6, name="bar"))
        for (u0, v0), (u1, v1) in strokes:   # every letter faces the player and lies back a little
            p = lambda u, v: (dx * 0.31 + u * 0.05, dy * 0.31 + v * 0.02, 0.84 + v * 0.062)
            o.append(limb(p(u0, v0), p(u1, v1), 0.016, "coin", n=4, name="stroke"))
            o.append(joint(p(u0, v0), 0.018, "coin")); o.append(joint(p(u1, v1), 0.018, "coin"))
    return o


def vane_arrow():
    """Turns about the origin: the sleeve sits on the post's pin, the arrow lies along Y with its point at -Y."""
    o = [prism(8, 0.045, 0.09, (0, 0, -0.045), "brass", name="sleeve"), limb((0, -0.36, 0), (0, 0.36, 0), 0.024, "iron", n=6, name="shaft")]
    up = lambda pts, z, t, m: flat(pts, (0, 0, z), (1, 0, 0), (0, 1, 0), (0, 0, 1), t, m)
    o.append(up([(0, -0.5), (0.125, -0.27), (0.04, -0.3), (-0.04, -0.3), (-0.125, -0.27)], -0.03, 0.06, "coin"))
    o.append(up([(0, 0.27), (0.1, 0.36), (0.1, 0.5), (0, 0.41), (-0.1, 0.5), (-0.1, 0.36)], -0.03, 0.06, "coin"))
    # the rooster, a thick cut-out along the shaft, looking at -Y
    side = lambda pts, t, m: flat(pts, (-t / 2, 0, 0), (0, 1, 0), (0, 0, 1), (1, 0, 0), t, m)
    body = [(-0.14, 0.3), (-0.1, 0.35), (-0.055, 0.33), (-0.03, 0.24), (0.05, 0.19), (0.13, 0.22), (0.2, 0.2), (0.17, 0.12), (0.06, 0.07), (-0.07, 0.1), (-0.13, 0.2)]
    o.append(side(body, 0.08, "rust"))
    for m, x, pts in (("scar_red", 0, [(0.12, 0.16), (0.19, 0.3), (0.28, 0.38), (0.38, 0.35)]), ("coin", 0.03, [(0.12, 0.16), (0.2, 0.24), (0.3, 0.29), (0.38, 0.25)]),
                      ("rust", -0.03, [(0.12, 0.15), (0.19, 0.18), (0.28, 0.2), (0.35, 0.15)]), ("coin", -0.02, [(0.1, 0.18), (0.14, 0.32), (0.19, 0.41), (0.28, 0.43)])):
        o.append(tube([(x * k, y, z) for k, (y, z) in enumerate(pts)], [0.03, 0.04, 0.036, 0], m, n=5, name="feather"))
    o.append(side([(-0.06, 0.19), (0.04, 0.16), (0.12, 0.17), (0.06, 0.1), (-0.02, 0.11)], 0.12, "brass"))                  # wing
    o.append(side([(-0.14, 0.33), (-0.145, 0.39), (-0.11, 0.37), (-0.095, 0.42), (-0.07, 0.375), (-0.045, 0.4), (-0.05, 0.33)], 0.045, "scar_red"))
    o.append(side([(-0.13, 0.29), (-0.2, 0.275), (-0.135, 0.25)], 0.04, "coin"))                                                # beak
    o.append(side([(-0.14, 0.25), (-0.11, 0.25), (-0.11, 0.19), (-0.135, 0.18)], 0.045, "scar_red"))                            # wattle
    for s in (-1, 1):
        o.append(ell((0.012, 0.018, 0.018), (s * 0.04, -0.1, 0.305), "shadow_face", name="eye", subdiv=1))
    for y in (-0.005, 0.07):
        o.append(limb((0, y, 0.0), (0, y, 0.1), 0.018, "coin", n=5, name="leg"))
    return o


# ---------------------------------------------------------------- items

def item_hammer():
    h = [box((0.3, 0.19, 0.17), (0, 0, 0.33), "wood_light", bevel=0.025, name="head")]
    for s in (-1, 1):
        h.append(box((0.045, 0.21, 0.19), (s * 0.115, 0, 0.33), "iron_edge", bevel=0.01, name="band"))
    h.append(limb((0, 0, 0.0), (0, 0, 0.27), 0.034, "wood_dark", n=8, name="handle"))
    h += [cone(8, 0.044, 0.044, 0.1, (0, 0, 0.03), "foe_red", name="wrap"), ell((0.045, 0.045, 0.03), (0, 0, 0.005), "wood_dark", name="butt", subdiv=1)]
    h.append(box((0.07, 0.07, 0.03), (0, 0, 0.42), "wood_dark", bevel=0.008, name="tenon"))
    # a small green mending cross on the face: this one heals
    h += [box((0.085, 0.02, 0.03), (0, -0.097, 0.33), "foe_green", name="cross"), box((0.03, 0.02, 0.085), (0, -0.0965, 0.33), "foe_green", name="cross")]
    return xf(h, (0, 0, 0), (0.0, 0.5, 0))


def item_shackles():
    """A leg iron chained to a ball."""
    cuff = xf(torus(0.115, 0.03, "iron_edge", n=12, m=6), s=(1, 1, 1.8))
    cuff += [box((0.1, 0.06, 0.13), (0, -0.14, 0), "rust", bevel=0.014, name="lock"), box((0.024, 0.02, 0.05), (0, -0.14, 0.066), "shadow_face", name="keyhole")]
    o = xf(cuff, (-0.15, -0.02, 0.17), (pi / 2 - .1, 0, 0.3))
    o += [ell((0.15, 0.15, 0.15), (0.16, 0.0, 0.15), "foe_iron", name="ball"), box((0.06, 0.06, 0.05), (0.13, 0, 0.3), "rust", bevel=0.01, name="lug"),
          ell((0.045, 0.03, 0.04), (0.105, -0.115, 0.205), "iron_edge", name="shine", subdiv=1)]
    pts = [(-0.125, 0.315), (-0.075, 0.375), (0.0, 0.405), (0.075, 0.38), (0.12, 0.325)]
    for i, (x, z) in enumerate(pts):
        q = pts[min(i + 1, 4)]; p = pts[max(i - 1, 0)]
        o += xf(xf(torus(0.038, 0.016, "iron_edge", n=8, m=4), s=(1.3, 1, 1)), (x, -0.01, z), (pi / 2 if i % 2 == 0 else 0.5, -math.atan2(q[1] - p[1], q[0] - p[0]), 0))
    return o


def item_stick():
    o = [tube([(-0.3, 0, 0.05), (-0.17, 0, 0.0), (0.02, 0, 0.02), (0.16, 0, -0.01), (0.3, 0, 0.03)], [0.045, 0.055, 0.05, 0.044, 0.05], "wood_light", n=7, name="barrel"),
         tube([(-0.2, 0, 0.0), (-0.25, 0, -0.09), (-0.24, 0, -0.17)], [0.05, 0.045, 0.04], "wood_light", n=7, name="grip"),
         tube([(-0.11, 0, -0.03), (-0.095, 0, -0.08), (-0.12, 0, -0.11)], [0.018, 0.016, 0.01], "bark", n=5, name="trigger"),
         tube([(0.06, 0, 0.03), (0.1, 0, 0.12), (0.17, 0, 0.17)], [0.03, 0.024, 0.008], "wood_light", n=5, name="twig"),
         poly([(0, 0), (0.05, 0.03), (0.11, 0.02), (0.07, -0.02)], -0.01, 0.02, "foe_green", name="leaf")]
    xf(o[-1], (0.165, 0, 0.165))
    for x, m in ((-0.06, "foe_red"), (0.12, "foe_red")):
        o.append(tube([(x - .03, 0, 0.013), (x + .03, 0, 0.013)], 0.06, m, n=8, name="twine"))
    o.append(tube([(0.28, 0, 0.026), (0.305, 0, 0.031)], [0.052, 0.04], "shadow_face", n=7, name="muzzle"))
    # a cartoon bang at the muzzle and a knot for an eye
    o.append(poly(star(7, 0.12, 0.06, (0.36, 0.04), .2), -0.02, 0.03, "ember", name="bang"))
    o.append(poly(star(7, 0.07, 0.035, (0.36, 0.04), .2), -0.035, 0.03, "ember_hot", name="bang2"))
    o.append(ell((0.024, 0.015, 0.024), (-0.15, -0.05, 0.005), "shadow_face", name="knot", subdiv=1))
    return xf(o, (-0.03, 0, 0.25), (0, -0.42, 0), 0.8)


def item_inspiration():
    o = []
    o.append(poly(heart(0.4, (0, 0.18)), -0.06, 0.12, "scar_red", name="heart"))
    o.append(poly(heart(0.26, (0, 0.18)), -0.08, 0.16, "ember", name="heart2"))
    o.append(poly(heart(0.13, (0, 0.17)), -0.1, 0.2, "ember_hot", name="heart3"))
    for x, h, r in ((-0.1, 0.16, 0.05), (0.0, 0.26, 0.065), (0.1, 0.18, 0.05)):
        o.append(tube([(x, 0, 0.18), (x * 1.1, 0, 0.26), (x * 1.0 + .03, 0, 0.26 + h * .45), (x * 1.3, 0, 0.22 + h)], [r, r, r * .6, 0], "ember", n=6, name="fire"))
    o.append(tube([(0.0, -0.04, 0.2), (0.0, -0.05, 0.28), (0.01, -0.03, 0.37)], [0.035, 0.04, 0], "ember_hot", n=6, name="hot"))
    # the quill, stuck through
    q = [limb((0, 0, -0.06), (0, 0, 0.42), 0.011, "quill", n=5), poly([(-0.035, 0.15), (-0.05, 0.24), (-0.03, 0.25), (-0.052, 0.33), (0.0, 0.47), (0.055, 0.36), (0.03, 0.31), (0.055, 0.27), (0.04, 0.15), (0, 0.18)], -0.012, 0.024, "quill", name="vane"),
         tube([(0, 0, -0.06), (0, 0, -0.1)], [0.016, 0], "shadow_face", n=5, name="nib")]
    o += xf(q, (-0.02, -0.12, 0.1), (0, 0.75, 0))
    return o


def rune_rock(h, r, material, seed, n=6, sy=0.55):
    o = revolve([(r * .7, 0.0), (r, h * .2), (r * .95, h * .62), (r * .55, h * .9), (r * .2, h)], material, n=n, sy=sy, rot=pi / n, name="stone")
    rng = random.Random(seed)
    for v in o.data.vertices:
        v.co.x += rng.uniform(-.012, .012); v.co.z += rng.uniform(-.015, .015) if v.co.z > .05 else 0
    return o


def item_teleport():
    o = [rune_rock(0.45, 0.18, "rune_stone", 3)]
    y = -0.105
    swirl = [(0.1 * (1 - t * .85) * cos(TAU * 1.6 * t - 1.2), y - 0.005, 0.23 + 0.1 * (1 - t * .85) * 1.15 * sin(TAU * 1.6 * t - 1.2)) for t in [i / 16 for i in range(17)]]
    o.append(tube(swirl, [0.016] + [0.019] * 15 + [0.016], "rune_glow", n=5, name="swirl"))
    for x, yy, h, r in ((-0.2, -0.04, 0.16, 0.06), (0.2, 0.0, 0.2, 0.065), (0.14, -0.13, 0.1, 0.045)):
        o += xf(rune_rock(h, r, "rune_glow" if h == .2 else "rune_stone", 5, n=5, sy=.9), (x, yy, 0), (0, x * .6, 0))
    for x, z in ((0.0, 0.385), (-0.11, 0.1), (0.11, 0.09)):
        o.append(poly(star(4, 0.03, 0.012, (x, z)), y + (0.01 if z < .2 else 0.02), 0.04, "rune_glow", name="spark"))
    return o


def item_cloak():
    # hung from an iron hook; the night cloth pales and tears away to nothing at the hem
    o = [revolve([(0, 0.02), (0.185, 0.0), (0.18, 0.07), (0.165, 0.15), (0.145, 0.23), (0.11, 0.31), (0.045, 0.375), (0, 0.39)],
                 ["cloak_ghost", "cloak_ghost", "cloak_mist", "cloak_night", "cloak_night", "cloak_night", "cloak_night"], n=14, sy=0.6, jags=0.06, folds=0.22, name="cloak")]
    for k in (-1, 1):       # the two front edges, falling open a little
        o.append(tube([(0, -0.085, 0.28), (k * .016, -0.105, 0.2), (k * .034, -0.12, 0.1), (k * .06, -0.125, 0.035)], [0.012, 0.014, 0.016, 0.01], "cloak_ghost", n=4, name="edge"))
    o.append(poly([(0, 0.2), (0.03, 0.1), (0.055, 0.035), (-0.055, 0.035), (-0.03, 0.1)], -0.105, 0.04, "shadow_face", name="slit"))
    xf(o[-1], (0, -0.011, 0), (0, 0, 0))
    o += [tube([(0, 0.0, 0.27), (0, 0.0, 0.33), (0, 0.005, 0.39), (0, 0.01, 0.46)], [0.1, 0.1, 0.062, 0], "cloak_night", n=9, name="hood"),
          poly([(-0.05, 0.31), (0.0, 0.295), (0.05, 0.31), (0.03, 0.365), (0, 0.4), (-0.03, 0.365)], -0.105, 0.06, "shadow_face", name="dark"),
          revolve([(0.12, 0.262), (0.128, 0.28), (0.105, 0.3)], "cloak_mist", n=10, sy=.85, name="collar")]
    o.append(ell((0.03, 0.025, 0.03), (0, -0.115, 0.275), "coin", name="clasp", subdiv=1))
    o.append(tube([(0, 0.1, 0.5), (0, 0.06, 0.505), (0, 0.0, 0.5), (0, 0.0, 0.43)], 0.016, "iron_edge", n=5, name="hook"))
    o.append(tube([(0, 0.11, 0.0), (0, 0.11, 0.5)], 0.02, "wood_dark", n=6, name="pole"))
    o += [box((0.22, 0.07, 0.03), (0, 0.11, 0.015), "wood_dark", bevel=0.008, name="footbar")]
    for x, z, r in ((-0.085, 0.2, 0.152), (0.09, 0.17, 0.158), (0.06, 0.235, 0.142), (-0.1, 0.1, 0.173)):
        y = -0.6 * math.sqrt(r * r - x * x)
        o += aim([poly(star(4, 0.028, 0.011), -0.012, 0.024, "quill", name="twinkle")], (x * .93, y * .9, z), (-x * .4, 0.2, 1), (-x, -y * 1.7, 0))
    return o


def item_thorns():
    o = [ell((0.12, 0.12, 0.12), (0, 0, 0.225), "thorn", name="ball")]
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
    rot = Matrix.Rotation(0.3, 3, "X") @ Matrix.Rotation(0.2, 3, "Y")
    dirs = [rot @ v.co for v in bm.verts] + [rot @ (f.calc_center_median().normalized()) for f in bm.faces]
    bm.free()
    for i, d in enumerate(dirs):
        long = i < 12
        a, b, c = 0.09, 0.15 if long else 0.135, 0.245 if long else 0.18
        p = Vector((0, 0, 0.225))
        r = 0.045 if long else 0.028
        o.append(tube([p + d * a, p + d * b], [r, r * .62], "thorn", n=5, name="root"))
        o.append(tube([p + d * b, p + d * c], [r * .62, 0], "thorn_tip" if long else "foe_bone", n=5, name="spike"))
    return o


def item_sands():
    o = []
    for z, f in ((0.0, 0.03), (0.4, 0.0)):
        o.append(revolve([(0.15, z), (0.165, z + .02), (0.15, z + .05), (0.1, z + .05)], "wood_light", n=10, name="plate"))
        o.append(revolve([(0.17, z + .018), (0.175, z + .025), (0.17, z + .034)], "coin", n=10, name="trim"))
    o.append(revolve([(0.1, 0.045), (0.11, 0.1), (0.098, 0.135), (0.07, 0.18), (0.022, 0.225), (0.05, 0.255), (0.085, 0.295), (0.108, 0.34), (0.1, 0.405)],
                     ["sand", "sand", "glass", "glass", "sand", "sand", "glass", "glass"], n=10, name="bulbs"))
    o.append(revolve([(0.024, 0.212), (0.04, 0.225), (0.024, 0.238)], "coin", n=8, name="neck"))
    for i in range(3):
        a = TAU * i / 3 + pi / 2
        o.append(limb((0.135 * cos(a), 0.135 * sin(a), 0.03), (0.135 * cos(a), 0.135 * sin(a), 0.42), 0.018, "wood_dark", n=6, name="post"))
        o.append(joint((0.135 * cos(a), 0.135 * sin(a), 0.225), 0.028, "coin"))
    return xf(o, (0, 0, 0), (0, 0, 0), 1.0)


def item_kiznaiver():
    o = xf(torus(0.125, 0.034, "iron_edge", n=14, m=6), (-0.09, 0, 0.28), (pi / 2 + .3, 0, 0))
    o += xf(torus(0.125, 0.034, "coin", n=14, m=6), (0.09, 0, 0.28), (pi / 2 - .3, 0, 0))
    o.append(poly(heart(0.21, (0, 0.13)), -0.14, 0.11, "scar_red", name="heart"))
    # the scar: one dark seam crossed by stitches
    o.append(box((0.018, 0.02, 0.17), (0.0, -0.142, 0.13), "shadow_face", rot=(0, 0.5, 0), name="seam"))
    for k in (-1, 0, 1):
        o.append(box((0.06, 0.026, 0.016), (0.026 * k, -0.146, 0.13 + 0.047 * k), "quill", rot=(0, 0.5, 0), name="stitch"))
    return xf(o, (0, 0, 0), (0, 0, 0), 1.1)


def item_reincarnation():
    o = [ell((0.11, 0.1, 0.145), (0, 0, 0.19), "ember", name="stone")]
    wing = [(0.06, 0.1), (0.15, 0.13), (0.13, 0.16), (0.21, 0.2), (0.18, 0.23), (0.25, 0.29), (0.21, 0.31), (0.25, 0.4), (0.15, 0.36), (0.07, 0.26)]
    for s in (-1, 1):
        o.append(poly([(s * x, z) for x, z in (wing if s > 0 else wing)], 0.0, 0.05, "ember_dark", name="wing"))
        o.append(poly([(s * (x * .8 + .012), z * .84 + .03) for x, z in wing], -0.025, 0.05, "ember_hot", name="feathers"))
    o.append(poly([(-0.012, 0.33), (0.0, 0.46), (0.012, 0.33)], -0.0, 0.03, "ember_hot", name="plume"))
    for s in (-1, 1):
        o.append(tube([(s * .02, 0, 0.31), (s * .05, 0, 0.38), (s * .04, 0, 0.43)], [0.03, 0.022, 0], "ember_hot", n=5, name="crest"))
    # a glowing bird rune on the stone, and a nest of ash-dark twigs
    o.append(ell((0.06, 0.03, 0.085), (0, -0.085, 0.19), "ember_hot", name="glow", subdiv=2))
    o.append(poly([(-0.05, 0.22), (-0.02, 0.2), (0, 0.17), (0.02, 0.2), (0.05, 0.22), (0.03, 0.17), (0.0, 0.12), (-0.03, 0.17)], -0.13, 0.04, "ember_dark", name="rune"))
    for i in range(9):
        a = TAU * i / 9
        o.append(tube([(0.13 * cos(a), 0.11 * sin(a), 0.02), (0.14 * cos(a + .5), 0.12 * sin(a + .5), 0.055), (0.15 * cos(a + 1), 0.13 * sin(a + 1), 0.035)], [0.02, 0.026, 0.012], "wood_plank", n=5, name="twig"))
    o.append(prism(9, 0.13, 0.05, (0, 0, 0), "wood_plank", name="nest"))
    return o


def coin_at(x, y, z, r=0.06, tilt=(0, 0, 0)):
    c = [revolve([(r * .9, 0), (r, 0.006), (r, 0.022), (r * .9, 0.028), (r * .72, 0.028), (r * .68, 0.02), (0, 0.02)], "coin", n=10, name="coin")]
    return xf(c, (x, y, z), tilt)


def icon_gold():
    rng = random.Random(5)
    o = []
    for x, y, n in ((-0.12, 0.05, 5), (0.02, 0.09, 8), (0.14, 0.02, 3), (-0.04, -0.07, 3), (0.1, -0.1, 1), (-0.16, -0.08, 1)):
        for k in range(n):
            o += coin_at(x + rng.uniform(-.01, .01), y + rng.uniform(-.01, .01), k * 0.03, 0.08)
    o += coin_at(0.035, -0.145, 0.085, 0.085, (1.15, 0, 0.1))
    o += xf([poly(star(4, 0.042, 0.018), -0.03, 0.02, "brass_dark", name="mark")], (0.035, -0.152, 0.085), (-0.4, 0, 0.1))
    o += [ell((0.035, 0.035, 0.03), (-0.14, -0.13, 0.03), "scar_red", name="ruby", subdiv=1)]
    return o


def icon_chest():
    o = [box((0.44, 0.28, 0.2), (0, 0, 0.1), "door_wood", bevel=0.012, name="body")]
    for x in (-0.16, 0.16):
        o.append(box((0.05, 0.3, 0.215), (x, 0, 0.105), "iron_edge", bevel=0.008, name="strap"))
    o.append(box((0.46, 0.3, 0.03), (0, 0, 0.19), "iron", bevel=0.006, name="rim"))
    o.append(box((0.09, 0.03, 0.11), (0, -0.15, 0.15), "coin", bevel=0.012, name="lock"))
    o.append(box((0.022, 0.02, 0.045), (0, -0.16, 0.145), "shadow_face", name="keyhole"))
    # gold heaped inside
    o.append(ell((0.195, 0.12, 0.1), (0, 0.0, 0.2), "coin", name="heap"))
    for x, y, z, t in ((-0.1, -0.06, 0.24, (0.5, 0.2, 0)), (0.08, -0.07, 0.24, (0.6, -0.3, 0)), (0.0, -0.02, 0.275, (0.2, 0.2, 0)), (0.14, 0.01, 0.225, (0, 0.5, 0)), (-0.14, 0.02, 0.23, (0, -0.4, 0))):
        o += coin_at(x, y, z, 0.05, t)
    o.append(ell((0.035, 0.035, 0.035), (-0.035, -0.085, 0.265), "scar_red", name="ruby", subdiv=1))
    # the lid, thrown back
    n = 6
    arc = [(-0.14 * cos(pi * i / n), 0.12 * sin(pi * i / n)) for i in range(n + 1)]
    def lid(x0, x1, k, m):
        return flat([(a * k, b * k) for a, b in arc], (x0, 0, 0), (0, 1, 0), (0, 0, 1), (1, 0, 0), x1 - x0, m, name="lid")
    L = [lid(-0.22, 0.22, 1.0, "door_wood")] + [lid(x - .025, x + .025, 1.06, "iron_edge") for x in (-0.16, 0.16)]
    L.append(lid(-0.2, 0.2, 0.8, "shadow_face")); xf(L[-1], (0, 0, -0.012))
    for p in L: xf(p, (0, -0.14, 0))
    o += xf(L, (0, 0.14, 0.21), (-1.15, 0, 0))
    return o


def icon_ability():
    o = xf(book(0.46, "foe_purple"), (0, 0, 0.06), (0.55, 0, 0))
    s = [poly(star(5, 0.13, 0.058), -0.028, 0.056, "ember_hot", name="star"), poly(star(5, 0.07, 0.03), -0.04, 0.08, "quill", name="core")]
    o += xf(s, (0, -0.02, 0.3), (-0.1, 0, 0))
    for x, z, r in ((-0.185, 0.25, 0.055), (0.19, 0.27, 0.06)):
        o.append(poly(star(4, r, r * .38, (x, z)), 0.08, 0.04, "rune_glow", name="spark"))
    return o


FIGURES = {"Swordsman": swordsman, "Archer": archer, "Slime": slime, "SmallSlime": small_slime, "Incubator": incubator,
           "Mage": mage, "Necromancer": necromancer, "Captain": captain, "Lich": lich}
VANE = {"VanePost": vane_post, "VaneArrow": vane_arrow}
ITEMS = {"ItemHammer": item_hammer, "ItemShackles": item_shackles, "ItemStick": item_stick, "ItemInspiration": item_inspiration,
         "ItemTeleport": item_teleport, "ItemCloak": item_cloak, "ItemThorns": item_thorns, "ItemSands": item_sands,
         "ItemKiznaiver": item_kiznaiver, "ItemReincarnation": item_reincarnation, "IconGold": icon_gold, "IconChest": icon_chest,
         "IconAbility": icon_ability}
PARTS = {**FIGURES, **VANE, **ITEMS}


# ---------------------------------------------------------------- looking

def ink_look(objs, width):
    """Dress parts as the game's shader does: vertex colours in three hard light bands, plus an inverted-hull outline."""
    def material(name):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        m.node_tree.nodes.clear()
        new = m.node_tree.nodes.new
        return m, new, new("ShaderNodeOutputMaterial"), new("ShaderNodeEmission"), m.node_tree.links.new
    toon, new, out, emit, link = material("Toon")
    diff, rgb, ramp, col, mul = new("ShaderNodeBsdfDiffuse"), new("ShaderNodeShaderToRGB"), new("ShaderNodeValToRGB"), new("ShaderNodeVertexColor"), new("ShaderNodeMixRGB")
    col.layer_name = "Col"
    ramp.color_ramp.interpolation = "CONSTANT"
    ramp.color_ramp.elements[0].color = (0.30, 0.27, 0.36, 1)
    e = ramp.color_ramp.elements[1]; e.position, e.color = 0.10, (0.62, 0.55, 0.64, 1)
    e = ramp.color_ramp.elements.new(0.3); e.color = (1.0, 0.97, 0.92, 1)
    mul.blend_type, mul.inputs[0].default_value = "MULTIPLY", 1
    link(diff.outputs[0], rgb.inputs[0]); link(rgb.outputs[0], ramp.inputs[0]); link(ramp.outputs[0], mul.inputs[1])
    link(col.outputs[0], mul.inputs[2]); link(mul.outputs[0], emit.inputs[0]); link(emit.outputs[0], out.inputs[0])
    ink, new, out, emit, link = material("Ink")
    emit.inputs[0].default_value = (0.0103, 0.0052, 0.0075, 1)
    link(emit.outputs[0], out.inputs[0])
    ink.use_backface_culling = ink.use_backface_culling_shadow = True
    for o in objs:
        o.data.materials.clear()
        o.data.materials.append(toon); o.data.materials.append(ink)
        o.data.polygons.foreach_set("material_index", [0] * len(o.data.polygons))
        s = o.modifiers.new("ink", "SOLIDIFY")
        s.thickness, s.offset, s.use_rim, s.use_flip_normals, s.material_offset = width, 1.0, False, True, 1


def shoot(path, objs, pitch, yaw=0.0, res=(640, 640), transparent=False, margin=1.12):
    """An orthographic picture of `objs` from `pitch` degrees above and `yaw` degrees to the side, framed to fit."""
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = 32
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA" if transparent else "RGB"
    scene.render.film_transparent = transparent
    scene.render.resolution_x, scene.render.resolution_y = res
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs[0].default_value = (0.028, 0.02, 0.04, 1)
    if "key" not in bpy.data.objects:
        for name, rot, power in (("key", (0.85, 0.0, -0.5), 3.5), ("fill", (0.9, 0, 0.9), 0.35)):
            light = bpy.data.lights.new(name, "SUN"); light.energy = power; light.use_shadow = name == "key"
            l = bpy.data.objects.new(name, light); l.rotation_euler = rot
            scene.collection.objects.link(l)
    p, y = math.radians(pitch), math.radians(yaw)
    back = Vector((sin(y) * cos(p), -cos(y) * cos(p), sin(p)))
    rot = (-back).to_track_quat("-Z", "Y")
    rx, ry = rot @ Vector((1, 0, 0)), rot @ Vector((0, 1, 0))
    pts = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
    us, vs = [q.dot(rx) for q in pts], [q.dot(ry) for q in pts]
    asp = res[0] / res[1]
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    cam.data.type = "ORTHO"
    w, h = (max(us) - min(us)) * margin, (max(vs) - min(vs)) * margin
    cam.data.ortho_scale = max(w, h * asp) if asp >= 1 else max(h, w / asp)
    cam.rotation_euler = rot.to_euler()
    cam.location = rx * (max(us) + min(us)) / 2 + ry * (max(vs) + min(vs)) / 2 + back * 20
    cam.data.clip_end = 60
    scene.camera = cam
    scene.render.filepath = path
    bpy.context.view_layer.update()
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)


def build(name):
    o = join(PARTS[name](), name)
    if name != "VaneArrow":     # the arrow's pivot is its turning axis
        floor_up(o)
        if name in ITEMS:       # ITEM_SIZE at its longest, centred over the origin
            k = ITEM_SIZE / max(max(c) - min(c) for c in zip(*(v.co for v in o.data.vertices)))
            o.data.transform(Matrix.Scale(k, 4))
            xs, ys = [v.co.x for v in o.data.vertices], [v.co.y for v in o.data.vertices]
            o.data.transform(Matrix.Translation((-(min(xs) + max(xs)) / 2, -(min(ys) + max(ys)) / 2, 0)))
    ink_paint.finish(o, PALETTE)
    bpy.context.view_layer.update()
    return o


def lineup(names, path, per_row, dx, dz, pitch, res):
    """All the parts in one picture: rows `dz` apart up the screen, the first row on top."""
    reset()
    p, objs = math.radians(pitch), []
    for i, n in enumerate(names):
        o = build(n)
        o.location = Vector(((i % per_row) * dx, 0, 0)) - Vector((0, sin(p), cos(p))) * dz * (i // per_row)
        objs.append(o)
    bpy.context.view_layer.update()
    ink_look(objs, 0.01)
    shoot(path, objs, pitch, 0, res, margin=1.06)


def main():
    opt = cli()
    names = opt["only"].split(",") if opt["only"] else list(PARTS)
    out = os.path.abspath(opt["renders"] or os.path.join(ROOT, "docs", "art-refs", "blender", "foes"))
    os.makedirs(out, exist_ok=True); os.makedirs(ICONS, exist_ok=True)
    for name in names:
        reset()
        o = build(name)
        tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
        export(o, os.path.join(ART, "Figures" if name in FIGURES else "Props", name + ".fbx"))
        size = [round(v, 2) for v in o.dimensions]
        reach = max(max(abs(v.co.x), abs(v.co.y)) for v in o.data.vertices)
        ink_look([o], 0.008 if name in ITEMS else 0.01)
        shoot(os.path.join(out, name + ".png"), [o], 22, 28)
        if name not in ITEMS:
            shoot(os.path.join(out, name + "_top.png"), [o], 55)
        else:
            shoot(os.path.join(ICONS, name + ".png"), [o], 22, 24, (256, 256), True, 1.06)
        ok = tris <= MAX_TRIS and (name not in FIGURES or reach <= 0.42)
        print(json.dumps({"part": name, "tris": tris, "size": size, "reach": round(reach, 3), "ok": ok}), flush=True)
    if not opt["only"]:
        lineup(list(FIGURES), os.path.join(out, "lineup.png"), 5, 0.95, 1.5, 14, (1600, 1000))
        lineup(list(FIGURES), os.path.join(out, "lineup_top.png"), 5, 0.95, 1.25, 55, (1600, 1000))
        lineup(list(ITEMS), os.path.join(out, "items.png"), 5, 0.65, 0.68, 20, (1600, 1000))


if __name__ == "__main__":
    main()
