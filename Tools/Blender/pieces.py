"""The player's living chess pieces (Blender, headless, deterministic): King, Queen, Rook, Bishop, Knight, Pawn in White and Black.

    "$BLENDER" -b --factory-startup --python Tools/Blender/pieces.py -- [--only KingWhite,Pawn] [--renders DIR]

Chunky characters after heroes.py, each recognisable from above (a 55 degree camera): the sign of the piece is its head.
No base: they stand on their own feet or robes on z = 0, facing -Y. Both sides share the geometry: it is painted with slots
("body", "trim", ...) that become the palette entries piece_white_<slot> or piece_black_<slot> ("glow" is piece_glow, the
Queen's green, on both). --only takes a piece, a side or both joined (Pawn, White, PawnWhite). --renders DIR writes <Part>_front.png and
<Part>_top.png, and lineup.png when all twelve are built. Exports Assets/Art/Figures/<Part>.fbx.
"""
import bpy, bmesh, json, math, os, sys
from mathutils import Euler, Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ink_paint
from board import box, cut, make, join, reset
from kit import export, floor_up, PALETTE, ROOT, cli
from heroes import ell, flat, limb

OUT = os.path.join(ROOT, "Assets", "Art", "Figures")
MAX_TRIS, FOOT = 4500, 0.75
SIDES = ("White", "Black")
PI = math.pi


# ---------------------------------------------------------------- shapes

def skin(rings, material, loop=True, name="skin"):
    """Faces between successive rings of points (a ring of one point is a tip), the first and last ring capped."""
    bm = bmesh.new()
    vs = [[bm.verts.new(p) for p in ring] for ring in rings]
    for a, b in zip(vs, vs[1:]):
        n = max(len(a), len(b))
        for i in range(n if loop else n - 1):
            j = (i + 1) % n
            quad = [a[i % len(a)], a[j % len(a)], b[j % len(b)], b[i % len(b)]]
            bm.faces.new(list(dict.fromkeys(quad)))
    for ring in (vs[0], vs[-1]):
        if len(ring) > 2:
            bm.faces.new(ring)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make(bm, name, material)


def lathe(profile, material, n=12, at=(0, 0, 0), sx=1.0, sy=1.0, rot=0.0, name="lathe"):
    """A turned solid from (radius, z[, flute]) points: radius 0 is a tip, `flute` pleats the ring in and out."""
    rings = []
    for r, z, *f in profile:
        f = f[0] if f else 0.0
        pts = []
        for i in range(n if r else 1):
            a, k = rot + 2 * PI * i / n, r * (1 + (f if i % 2 else -f))
            pts.append(Vector(at) + Vector((k * sx * math.sin(a), -k * sy * math.cos(a), z)))
        rings.append(pts)
    return skin(rings, material, name=name)


def loft(sections, material, n=8, name="loft"):
    """A tube of ellipses: each section is (centre, half width along x, (y, z) half-axis across it)."""
    return skin([[Vector(c) + Vector((rx * math.cos(2 * PI * i / n), v[0] * math.sin(2 * PI * i / n), v[1] * math.sin(2 * PI * i / n)))
                  for i in range(n)] for c, rx, v in sections], material, name=name)


def shell(rows, material, face=0.0, steps=8, thick=0.02, jag=0.0, at=(0, 0, 0), sx=1.0, sy=1.0, name="shell"):
    """A curved sheet round the z axis: rows of (radius, z, half angle), turned to `face` (0 = front, pi = back); every
    other point of the LAST row is moved up by `jag` (negative: down), a ragged hem or a spiked collar."""
    bm = bmesh.new()
    grid = []
    for k, (r, z, half) in enumerate(rows):
        row = []
        for i in range(steps + 1):
            a = face - half + 2 * half * i / steps
            lift = jag if k == len(rows) - 1 and i % 2 else 0.0
            row.append([bm.verts.new(Vector(at) + Vector((q * sx * math.sin(a), -q * sy * math.cos(a), z + lift))) for q in (r, r + thick)])
        grid.append(row)
    for k in range(len(grid) - 1):
        for i in range(steps):
            for s in (0, 1):
                bm.faces.new([grid[k][i][s], grid[k][i + 1][s], grid[k + 1][i + 1][s], grid[k + 1][i][s]])
    edge = [(g[0]) for g in grid] + grid[-1][1:] + [g[-1] for g in grid[-2::-1]] + grid[0][-2:0:-1]
    for p, q in zip(edge, edge[1:] + edge[:1]):
        bm.faces.new([p[0], q[0], q[1], p[1]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make(bm, name, material)


def crown(r0, r1, z0, z1, spikes, h, material, out=0.0, thick=0.02):
    """A ring flaring from r0 to r1 with `spikes` points h tall (the points lean out by `out`), one of them at the front."""
    n = spikes * 2
    def ring(r, z, inner):
        pts = []
        for i in range(n):
            a, tip = 2 * PI * i / n, (i % 2 == 0)
            k = r - inner + (out if tip and z == z1 else 0)
            pts.append(Vector((k * math.sin(a), -k * math.cos(a), z + (h if tip and z == z1 else 0))))
        return pts
    bm = bmesh.new()
    vs = [[bm.verts.new(p) for p in ring(*a)] for a in ((r0, z0, 0), (r1, z1, 0), (r1, z1, thick), (r0, z0, thick))]
    for k in range(4):
        a, b = vs[k], vs[(k + 1) % 4]
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new([a[i], a[j], b[j], b[i]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make(bm, "crown", material)


def taper(p, q, r0, r1, material, n=7, name="taper"):
    """A round bar from p to q, radius r0 to r1."""
    p, q = Vector(p), Vector(q)
    o = lathe([(r0, 0), (r1, (q - p).length)], material, n=n, name=name)
    o.data.transform(Matrix.Translation(p) @ (q - p).to_track_quat("Z", "Y").to_matrix().to_4x4())
    return o


def spin(o, at, rot):
    """Turn a part by Euler `rot` about the point `at`."""
    at = Vector(at)
    o.data.transform(Matrix.Translation(at) @ Euler(rot).to_matrix().to_4x4() @ Matrix.Translation(-at))
    return o


def eyes(x, y, z, r, material="eye", slant=0.0):
    out = []
    for s in (-1, 1):
        e = ell((r, r * 0.45, r * 0.85), (s * x, y, z), material, name="eye", subdiv=1)
        out.append(spin(e, (s * x, y, z), (0, s * slant, 0)))
    return out


def feet(x, y, size, material):
    return [box(size, (s * x, y, size[2] / 2), material, bevel=min(size) * 0.22, name="foot") for s in (-1, 1)]


# ---------------------------------------------------------------- pieces

def pawn():
    o = feet(0.075, -0.02, (0.1, 0.15, 0.08), "trim")
    o += [taper((s * 0.07, 0, 0.06), (s * 0.06, 0, 0.16), 0.045, 0.05, "shade", name="leg") for s in (-1, 1)]
    o.append(lathe([(0.155, 0.11, 0.05), (0.12, 0.22, 0.05), (0.1, 0.33, 0.05)], "body", n=14, sy=0.9, name="tunic"))
    o.append(lathe([(0.134, 0.2), (0.126, 0.235)], "trim", n=14, sy=0.92, name="belt"))
    o.append(lathe([(0.1, 0.3), (0.15, 0.315), (0.15, 0.335), (0.1, 0.35)], "light", n=14, name="collar"))   # the pawn's collar
    # round head in a round helmet: the pawn's ball
    o.append(ell((0.14, 0.14, 0.14), (0, 0, 0.475), "body", name="helmet"))
    o.append(lathe([(0.138, 0.488), (0.156, 0.495), (0.156, 0.51), (0.135, 0.52)], "trim", n=16, name="rim"))
    o.append(ell((0.105, 0.055, 0.07), (0, -0.1, 0.43), "face", name="face"))
    o += eyes(0.042, -0.15, 0.445, 0.022)
    o.append(ell((0.035, 0.035, 0.035), (0, 0, 0.62), "trim", name="knob", subdiv=1))
    for s in (-1, 1):
        o.append(taper((s * 0.1, 0, 0.31), (s * 0.18, -0.04, 0.22), 0.045, 0.04, "body", name="arm"))
    o += [ell((0.045, 0.045, 0.045), (s * 0.19, -0.06, 0.2), "face", name="hand", subdiv=1) for s in (-1, 1)]
    o.append(limb((-0.2, -0.09, 0.0), (-0.2, -0.09, 0.5), 0.016, "face", name="spear"))
    o.append(lathe([(0.02, 0.48), (0.05, 0.52), (0, 0.64)], "trim", n=4, at=(-0.2, -0.09, 0), name="spearhead"))
    return o


def rook():
    o = feet(0.13, -0.02, (0.19, 0.24, 0.12), "shade")
    o += [box((0.15, 0.17, 0.14), (s * 0.12, 0, 0.16), "body", bevel=0.03, name="leg") for s in (-1, 1)]
    torso = lathe([(0.2, 0.18), (0.27, 0.42), (0.24, 0.52), (0.15, 0.56)], "body", n=8, rot=PI / 8, sy=0.78, name="torso")
    o.append(torso)
    o.append(lathe([(0.23, 0.2), (0.235, 0.25)], "trim", n=8, rot=PI / 8, sy=0.8, name="belt"))
    # the head is a castle turret
    o.append(lathe([(0.15, 0.5), (0.145, 0.68), (0.2, 0.73), (0.2, 0.77)], "body", n=12, rot=PI / 12, at=(0, -0.01, 0), name="turret"))
    o.append(lathe([(0.153, 0.665), (0.208, 0.725), (0.208, 0.745), (0.15, 0.75)], "trim", n=12, rot=PI / 12, at=(0, -0.01, 0), name="corbel"))
    o.append(lathe([(0.14, 0.76), (0.14, 0.775)], "dark", n=12, rot=PI / 12, at=(0, -0.01, 0), name="pit"))
    for k in range(6):
        o.append(shell([(0.145, 0.765, 0.32), (0.145, 0.87, 0.32)], "light", face=PI / 3 * k, steps=2, thick=0.065, at=(0, -0.01, 0), name="merlon"))
    o.append(shell([(0.14, 0.585, 0.75), (0.14, 0.645, 0.75)], "dark", steps=6, thick=0.012, at=(0, -0.01, 0), name="visor"))
    o += [box((0.045, 0.02, 0.026), (s * 0.055, -0.15, 0.615), "gem", rot=(0, s * 0.25, s * 0.35), name="eye") for s in (-1, 1)]
    for s in (-1, 1):
        o.append(box((0.17, 0.19, 0.16), (s * 0.265, 0, 0.49), "light", bevel=0.03, rot=(0, s * 0.25, 0), name="shoulder"))
        o.append(taper((s * 0.28, 0, 0.45), (s * 0.28, -0.03, 0.28), 0.07, 0.08, "body", n=6, name="arm"))
    o.append(box((0.15, 0.16, 0.14), (-0.28, -0.04, 0.22), "shade", bevel=0.03, name="fist"))
    o.append(box((0.13, 0.2, 0.13), (0.275, -0.1, 0.27), "shade", bevel=0.03, name="fist"))
    # the tower shield, on its left arm
    out = [(-0.16, 0.5), (-0.16, 0.12), (0, 0.0), (0.16, 0.12), (0.16, 0.5), (0.08, 0.53), (-0.08, 0.53)]
    parts = [flat(out, (0.19, -0.22, 0.02), (1, 0, 0), (0, 0, 1), (0, -1, 0), 0.04, "trim", name="rim"),
             flat([(u * 0.8, 0.05 + v * 0.83) for u, v in out], (0.19, -0.225, 0.02), (1, 0, 0), (0, 0, 1), (0, -1, 0), 0.055, "cloth", name="field")]
    castle = [(-0.07, 0), (0.07, 0), (0.07, 0.04), (0.045, 0.06), (0.045, 0.14), (0.075, 0.16), (0.075, 0.22), (0.035, 0.22), (0.035, 0.19),
              (-0.035, 0.19), (-0.035, 0.22), (-0.075, 0.22), (-0.075, 0.16), (-0.045, 0.14), (-0.045, 0.06), (-0.07, 0.04)]
    parts.append(flat(castle, (0.19, -0.27, 0.2), (1, 0, 0), (0, 0, 1), (0, -1, 0), 0.02, "trim", name="emblem"))
    o += [spin(p, (0.19, -0.22, 0.1), (-0.1, 0, 0.25)) for p in parts]
    return o


def bishop():
    o = [lathe([(0.23, 0, 0.05), (0.21, 0.08, 0.05), (0.14, 0.34, 0.05), (0.13, 0.5, 0.05)], "body", n=16, sy=0.9, name="robe")]
    o.append(lathe([(0.245, 0.0), (0.238, 0.045)], "trim", n=16, sy=0.9, name="hem"))
    o.append(shell([(0.225, 0.045, 0.22), (0.16, 0.3, 0.3), (0.14, 0.48, 0.35)], "cloth", steps=2, thick=0.025, sy=0.9, name="stole"))
    o.append(shell([(0.245, 0.03, 1.1), (0.16, 0.38, 1.2), (0.12, 0.47, 1.3)], "cloth", face=PI, steps=8, thick=0.02, sy=0.92, name="cape"))
    o.append(lathe([(0.21, 0.4), (0.19, 0.47), (0.1, 0.55)], "light", n=14, sy=0.85, name="mantle"))
    o.append(lathe([(0.222, 0.392), (0.216, 0.42)], "trim", n=14, sy=0.86, name="mantlehem"))
    o.append(ell((0.105, 0.1, 0.105), (0, -0.015, 0.605), "face", name="head"))
    o += eyes(0.042, -0.112, 0.612, 0.022)
    o.append(lathe([(0.06, 0.5), (0.07, 0.56), (0.0, 0.6)], "light", n=6, at=(0, -0.07, 0), name="beard"))
    # the tall mitre with the bishop's slanting cleft
    m = lathe([(0.11, 0.64), (0.135, 0.71), (0.13, 0.77), (0.09, 0.86), (0.03, 0.935), (0, 0.94)], "body", n=14, name="mitre")
    cut(m, [box((0.3, 0.4, 0.045), (0.12, 0, 0.865), "gem", rot=(0, -0.8, 0), name="cleft")], dark=True)
    o.append(m)
    o.append(lathe([(0.11, 0.635), (0.13, 0.65), (0.138, 0.685), (0.12, 0.69)], "trim", n=14, name="mitreband"))
    o.append(ell((0.035, 0.035, 0.035), (0, 0, 0.945), "trim", name="knob", subdiv=1))
    for s in (-1, 1):
        o.append(taper((s * 0.13, 0, 0.5), (s * 0.23, -0.08, 0.38), 0.045, 0.075, "body", name="sleeve"))
        o.append(ell((0.045, 0.045, 0.045), (s * 0.245, -0.105, 0.365), "face", name="hand", subdiv=1))
    # the bow-staff: a crescent holding a crystal
    sx, sy = -0.25, -0.13
    o.append(limb((sx, sy, 0), (sx, sy, 0.66), 0.018, "face", name="staff"))
    for s in (-1, 1):
        pts = [(sx, sy, 0.64), (sx + s * 0.08, sy, 0.67), (sx + s * 0.095, sy, 0.74), (sx + s * 0.06, sy, 0.8)]
        for p, q, r0, r1 in zip(pts, pts[1:], (0.024, 0.022, 0.018), (0.022, 0.018, 0.006)):
            o.append(taper(p, q, r0, r1, "trim", n=6, name="crescent"))
    o.append(lathe([(0, 0.65), (0.055, 0.74), (0, 0.86)], "gem", n=6, at=(sx, sy, 0), name="crystal"))
    return o


def knight():
    o = feet(0.095, -0.03, (0.12, 0.19, 0.09), "trim")
    for s in (-1, 1):
        o.append(taper((s * 0.095, 0, 0.07), (s * 0.085, 0, 0.28), 0.06, 0.07, "body", name="leg"))
        o.append(ell((0.06, 0.06, 0.05), (s * 0.095, -0.04, 0.2), "trim", name="knee", subdiv=1))
    o.append(lathe([(0.18, 0.2, 0.06), (0.14, 0.3, 0.06)], "cloth", n=14, sy=0.85, name="skirt"))
    o.append(lathe([(0.135, 0.28), (0.19, 0.42), (0.16, 0.5), (0.1, 0.54)], "body", n=10, sy=0.8, name="breastplate"))
    o.append(lathe([(0.148, 0.28), (0.152, 0.315)], "trim", n=10, sy=0.85, name="belt"))
    # the horse: arched neck, long head, mane
    o.append(loft([((0, 0.03, 0.45), 0.13, (0.13, 0.0)), ((0, 0.05, 0.56), 0.105, (0.125, 0.0)),
                   ((0, 0.05, 0.67), 0.09, (0.11, 0.03)), ((0, 0.02, 0.77), 0.07, (0.075, 0.03))], "body", n=8, name="neck"))
    o.append(loft([((0, 0.075, 0.765), 0.06, (-0.03, 0.05)), ((0, 0.01, 0.755), 0.095, (-0.06, 0.085)), ((0, -0.07, 0.715), 0.09, (-0.06, 0.085)),
                   ((0, -0.15, 0.665), 0.064, (-0.04, 0.062)), ((0, -0.2, 0.635), 0.064, (-0.036, 0.056))], "body", n=8, name="horsehead"))
    o.append(loft([((0, -0.185, 0.644), 0.07, (-0.042, 0.062)), ((0, -0.25, 0.605), 0.074, (-0.042, 0.06)), ((0, -0.29, 0.582), 0.052, (-0.026, 0.038))], "light", n=8, name="muzzle"))
    for s in (-1, 1):
        o.append(ell((0.016, 0.03, 0.026), (s * 0.088, -0.06, 0.765), "eye", name="eye", subdiv=1))
        o.append(ell((0.014, 0.014, 0.018), (s * 0.042, -0.294, 0.61), "dark", name="nostril", subdiv=1))
        ear = lathe([(0.035, 0), (0.038, 0.04), (0, 0.13)], "body", n=5, at=(s * 0.06, 0.02, 0.79), sy=0.7, name="ear")
        o.append(spin(ear, (s * 0.06, 0.02, 0.79), (0.1, s * 0.25, 0)))
    o.append(flat([(-0.045, 0), (0.045, 0), (0.03, 0.14), (0, 0.18), (-0.03, 0.14)], (0, -0.055, 0.845), (1, 0, 0), (0, -0.765, -0.645), (0, -0.645, 0.765), 0.032, "trim", name="chamfron"))
    # a ridged mane down the neck, forelock first: (y, z) on the crest, the way it stands out, how far
    mane = [(-0.05, 0.82, -0.3, 0.02), (-0.03, 0.82, -0.1, 0.08), (0.0, 0.825, 0.0, 0.05), (0.02, 0.825, 0.1, 0.1), (0.06, 0.8, 0.5, 0.055), (0.1, 0.77, 0.7, 0.11),
            (0.13, 0.7, 1.1, 0.06), (0.14, 0.66, 1.2, 0.11), (0.15, 0.59, 1.4, 0.055), (0.15, 0.55, 1.5, 0.09), (0.14, 0.46, 1.7, 0.01)]
    rings = []
    for y, z, a, h in mane:
        d = Vector((0, math.sin(a), math.cos(a)))
        c, w = Vector((0, y, z)) - d * 0.03, 0.025 + 0.025 * min(h / 0.06, 1)
        rings.append([c + Vector((-w, 0, 0)), c + Vector((w, 0, 0)), c + Vector((w * 0.45, 0, 0)) + d * (h + 0.03), c + Vector((-w * 0.45, 0, 0)) + d * (h + 0.03)])
    o.append(skin(rings, "cloth", name="mane"))
    tail = [((0, 0.12, 0.31), 0.03, (0.03, 0.03)), ((0, 0.22, 0.32), 0.05, (0.03, 0.05)), ((0, 0.27, 0.2), 0.05, (0.05, 0.0)), ((0, 0.25, 0.08), 0.01, (0.01, 0.0))]
    o.append(loft(tail, "cloth", n=6, name="tail"))
    for s in (-1, 1):
        o.append(ell((0.1, 0.1, 0.075), (s * 0.2, 0, 0.48), "light", name="pauldron"))
        o.append(lathe([(0.1, 0.455), (0.104, 0.475)], "trim", n=10, at=(s * 0.2, 0, 0), name="pauldronrim"))
        o.append(taper((s * 0.215, 0, 0.46), (s * 0.24, -0.08, 0.33), 0.05, 0.055, "body", name="arm"))
        o.append(ell((0.055, 0.055, 0.055), (s * 0.245, -0.1, 0.31), "trim", name="gauntlet", subdiv=1))
    # the lance
    lance = [lathe([(0.022, 0.0), (0.022, 0.26)], "face", n=7, name="grip"), lathe([(0.085, 0.36), (0.03, 0.44)], "trim", n=8, name="vamplate"),
             lathe([(0.03, 0.26), (0.03, 0.38)], "face", n=7, name="grip"), lathe([(0.034, 0.43), (0.026, 0.78)], "light", n=7, name="shaft"), lathe([(0.032, 0.78), (0, 0.92)], "trim", n=7, name="tip")]
    for p in lance:
        p.data.transform(Matrix.Translation((-0.25, -0.12, 0)))
        o.append(p)
    return o


def king():
    o = [lathe([(0.28, 0, 0.035), (0.265, 0.08, 0.035), (0.22, 0.3, 0.035), (0.2, 0.52, 0.035)], "body", n=18, sy=0.85, name="robe")]
    o.append(lathe([(0.298, 0.0), (0.29, 0.06)], "light", n=18, sy=0.86, name="hem"))
    o.append(shell([(0.285, 0.0, 0.3), (0.235, 0.3, 0.32), (0.21, 0.5, 0.35)], "cloth", steps=2, thick=0.025, sy=0.87, name="front"))
    o.append(lathe([(0.243, 0.27), (0.238, 0.32)], "trim", n=18, sy=0.97, name="belt"))
    o.append(box((0.08, 0.03, 0.08), (0, -0.245, 0.295), "gem", bevel=0.015, rot=(0, PI / 4, 0), name="buckle"))
    o.append(shell([(0.2, 0.5, 1.5), (0.26, 0.4, 1.35), (0.335, 0.0, 1.2)], "cloth", face=PI, steps=10, thick=0.02, sy=0.87, name="cape"))
    o.append(lathe([(0.3, 0.42), (0.28, 0.5), (0.2, 0.57), (0.1, 0.61)], "light", n=16, sy=0.8, name="ermine"))
    o.append(lathe([(0.12, 0.575), (0.14, 0.6), (0.1, 0.63)], "trim", n=12, name="chain"))
    for i in range(7):   # ermine spots
        a = -1.2 + 0.4 * i
        o.append(ell((0.014, 0.014, 0.024), (0.287 * math.sin(a), -0.287 * 0.8 * math.cos(a), 0.475), "dark", name="spot", subdiv=1))
    o.append(ell((0.125, 0.12, 0.125), (0, -0.015, 0.715), "face", name="head"))
    o += eyes(0.047, -0.13, 0.74, 0.024)
    o.append(ell((0.024, 0.032, 0.028), (0, -0.14, 0.705), "face", name="nose", subdiv=1))
    o.append(lathe([(0.0, 0.5), (0.06, 0.56), (0.1, 0.65), (0.09, 0.69), (0, 0.69)], "light", n=8, at=(0, -0.07, 0), sy=0.8, name="beard"))
    o.append(ell((0.125, 0.08, 0.1), (0, 0.055, 0.68), "light", name="hair"))
    # the crown and its cross
    o.append(lathe([(0.125, 0.79), (0.13, 0.84), (0.08, 0.89), (0, 0.905)], "cloth", n=12, name="cap"))
    o.append(crown(0.135, 0.17, 0.775, 0.835, 8, 0.055, "trim", out=0.02, thick=0.025))
    for i in range(4):
        a = PI / 2 * i
        o.append(ell((0.024, 0.024, 0.024), (0.155 * math.sin(a), -0.155 * math.cos(a), 0.805), "gem", name="jewel", subdiv=1))
    spin(o[-5], (0, 0, 0), (0, 0, PI / 8))   # a gap between spikes at the back, so the cross stands clear of them
    cross = [(-0.02, 0), (0.02, 0), (0.016, 0.045), (0.06, 0.04), (0.06, 0.09), (0.016, 0.085), (0.022, 0.13), (-0.022, 0.13), (-0.016, 0.085), (-0.06, 0.09), (-0.06, 0.04), (-0.016, 0.045)]
    cross = [(u * 1.25, v * 1.1) for u, v in cross]
    o.append(flat(cross, (0, -0.03, 0.885), (1, 0, 0), (0, 0, 1), (0, -1, 0), 0.04, "trim", name="cross"))
    for s in (-1, 1):
        o.append(taper((s * 0.22, 0, 0.5), (s * 0.28, -0.12, 0.38), 0.07, 0.09, "body", name="sleeve"))
        o.append(taper((s * 0.278, -0.112, 0.387), (s * 0.288, -0.132, 0.362), 0.095, 0.095, "trim", n=8, name="cuff"))
        o.append(ell((0.05, 0.05, 0.05), (s * 0.295, -0.16, 0.36), "face", name="hand", subdiv=1))
    o.append(limb((-0.3, -0.18, 0.0), (-0.3, -0.18, 0.66), 0.02, "trim", name="sceptre"))
    o.append(ell((0.055, 0.055, 0.055), (-0.3, -0.18, 0.71), "gem", name="sceptreorb"))
    o.append(lathe([(0.035, 0.63), (0.06, 0.66), (0.035, 0.69)], "trim", n=8, at=(-0.3, -0.18, 0), name="sceptrecup"))
    o.append(lathe([(0.03, 0.75), (0, 0.8)], "trim", n=6, at=(-0.3, -0.18, 0), name="sceptretip"))
    return o


def queen():
    o = [lathe([(0.3, 0, 0.05), (0.275, 0.07, 0.05), (0.19, 0.28, 0.05), (0.115, 0.5, 0.05), (0.085, 0.6, 0.05)], "body", n=20, sy=0.95, name="gown")]
    o.append(lathe([(0.317, 0.0), (0.305, 0.04)], "trim", n=20, sy=0.95, name="hem"))
    o.append(shell([(0.3, 0.02, 0.34), (0.19, 0.28, 0.3), (0.1, 0.55, 0.25)], "trim", steps=4, thick=0.016, sy=0.96, name="split"))
    o.append(shell([(0.304, 0.045, 0.24), (0.196, 0.28, 0.19), (0.106, 0.52, 0.1)], "glow", steps=4, thick=0.02, sy=0.96, name="glowsplit"))
    o.append(shell([(0.13, 0.74, 1.3), (0.14, 0.58, 1.2), (0.25, 0.28, 1.15), (0.345, 0.02, 1.1)], "cloth", face=PI, steps=10, thick=0.02, jag=0.05, name="train"))
    o.append(lathe([(0.085, 0.58), (0.125, 0.7), (0.13, 0.75), (0.06, 0.79), (0.05, 0.83)], "body", n=12, sy=0.8, name="bodice"))
    o.append(lathe([(0.098, 0.575), (0.098, 0.61)], "trim", n=12, sy=0.9, name="girdle"))
    o.append(lathe([(0, -0.045), (0.035, 0), (0, 0.045)], "glow", n=4, at=(0, -0.11, 0.7), sy=0.6, name="heart"))
    # the spiked collar, fanned behind the head
    o.append(shell([(0.1, 0.75, 1.7), (0.2, 0.87, 1.6), (0.24, 0.92, 1.5)], "cloth", face=PI, steps=12, thick=0.018, jag=0.07, sy=0.9, name="collar"))
    o.append(ell((0.09, 0.088, 0.11), (0, -0.015, 0.89), "face", name="head"))
    o += eyes(0.04, -0.1, 0.905, 0.026, "glow", slant=0.55)
    for e in o[-2:]:   # narrowed to slits
        e.data.transform(Matrix.Translation((0, 0, 0.905)) @ Matrix.Diagonal((1, 1, 0.7, 1)) @ Matrix.Translation((0, 0, -0.905)))
    o.append(ell((0.105, 0.09, 0.12), (0, 0.03, 0.9), "dark", name="hair"))
    o.append(lathe([(0.1, 0.94), (0.11, 1.0), (0, 1.04)], "dark", n=12, name="hairtop"))
    # a crown of long spikes
    o.append(crown(0.105, 0.15, 0.94, 1.0, 8, 0.12, "trim", out=0.05, thick=0.022))
    for i in range(8):
        a = PI / 4 * i
        o.append(ell((0.02, 0.02, 0.02), (0.188 * math.sin(a), -0.188 * math.cos(a), 1.12), "glow", name="tip", subdiv=1))
    o.append(ell((0.04, 0.04, 0.04), (0, 0, 1.06), "glow", name="crownorb"))
    for s in (-1, 1):
        o.append(ell((0.075, 0.07, 0.06), (s * 0.15, 0, 0.74), "light", name="puff", subdiv=1))
        sp = lathe([(0.035, 0), (0, 0.12)], "trim", n=5, at=(s * 0.17, 0, 0.77), name="spike")
        o.append(spin(sp, (s * 0.17, 0, 0.77), (0, s * 0.7, 0)))
        o.append(taper((s * 0.16, 0, 0.72), (s * 0.23, -0.03, 0.58), 0.045, 0.04, "body", name="arm"))
        o.append(taper((s * 0.23, -0.02, 0.58), (s * 0.27, -0.17, 0.63), 0.04, 0.065, "body", name="sleeve"))
        o.append(ell((0.045, 0.045, 0.04), (s * 0.275, -0.205, 0.645), "face", name="hand", subdiv=1))
    for k in (-1, 0, 1):   # claws
        p = (0.275 + k * 0.03, -0.235, 0.645)
        o.append(taper(p, (p[0] + k * 0.02, p[1] - 0.05, p[2] - 0.05), 0.016, 0.003, "trim", n=5, name="claw"))
    o.append(lathe([(0, 0.66), (0.05, 0.71), (0.045, 0.75), (0, 0.87)], "glow", n=7, at=(-0.275, -0.21, 0), name="flame"))   # a green flame on her palm
    return o


PIECES = {"King": king, "Queen": queen, "Rook": rook, "Bishop": bishop, "Knight": knight, "Pawn": pawn}
SCALE = {"Bishop": 0.92, "Knight": 0.97, "Pawn": 0.92}   # to their heights: pawn 0.6 m, the minor pieces 0.9 m


def build(piece, side):
    """The piece joined, standing on the floor and painted in its side's colours."""
    o = join(PIECES[piece](), piece + side)
    o.data.transform(Matrix.Scale(SCALE.get(piece, 1.0), 4))
    floor_up(o)
    for i, m in enumerate(o.data.materials):
        key = "piece_glow" if m.name == "glow" else f"piece_{side.lower()}_{m.name}"
        o.data.materials[i] = bpy.data.materials.get(key) or bpy.data.materials.new(key)
    ink_paint.finish(o, PALETTE)
    return o


# ---------------------------------------------------------------- pictures

def shoot(path, centre, span, pitch, yaw, size):
    """A workbench picture in the game's mood: flat-ish vertex colours on a dark floor, orthographic, `pitch` degrees down."""
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.view_settings.view_transform, scene.view_settings.exposure = "Standard", 0.7
    sh = scene.display.shading
    sh.color_type, sh.light, sh.show_cavity, sh.cavity_type, sh.show_shadows = "VERTEX", "STUDIO", True, "BOTH", True
    sh.curvature_ridge_factor, sh.curvature_valley_factor = 0.3, 1.0
    sh.show_object_outline, sh.object_outline_color = True, (0.02, 0.01, 0.02)
    scene.world = scene.world or bpy.data.worlds.new("w")
    scene.world.color = (0.02, 0.015, 0.025)
    scene.render.resolution_x, scene.render.resolution_y = size
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.type, cam.data.ortho_scale = "ORTHO", span
    scene.collection.objects.link(cam)
    p, y = math.radians(pitch), math.radians(yaw)
    cam.location = Vector(centre) + 10 * Vector((math.sin(y) * math.cos(p), -math.cos(y) * math.cos(p), math.sin(p)))
    cam.rotation_euler = (Vector(centre) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)


def ground(w, d):
    g = box((w, d, 0.02), (0, 0, -0.012), "dungeon_stone", name="ground")
    ink_paint.finish(g, PALETTE)
    return g


def main():
    opt = cli()
    want = opt["only"].split(",") if opt["only"] else [""]
    todo = [(p, s) for s in SIDES for p in PIECES if any(w in ("", p, s, p + s) for w in want)]
    os.makedirs(OUT, exist_ok=True)
    for p, s in todo:
        reset()
        o = build(p, s)
        tris = sum(len(f.vertices) for f in o.data.polygons) // 3
        xs, ys = [v.co.x for v in o.data.vertices], [v.co.y for v in o.data.vertices]
        reach = [round(v, 3) for v in (min(xs), max(xs), min(ys), max(ys))]
        export(o, os.path.join(OUT, p + s + ".fbx"))
        if opt["renders"]:
            os.makedirs(opt["renders"], exist_ok=True)
            ground(1.0, 1.0)
            shoot(os.path.join(opt["renders"], f"{p}{s}_front.png"), (0, 0, 0.5), 1.4, 15, 30, (560, 560))
            shoot(os.path.join(opt["renders"], f"{p}{s}_top.png"), (0, 0, 0.45), 1.4, 55, 0, (560, 560))
        print(json.dumps({"part": p + s, "tris": tris, "size": [round(v, 2) for v in o.dimensions], "reach": reach,
                          "ok": tris <= MAX_TRIS and max(map(abs, reach)) <= FOOT / 2}))
    if opt["renders"] and len(todo) == len(PIECES) * len(SIDES):
        reset()
        for p, s in todo:
            o = build(p, s)
            o.location = ((list(PIECES).index(p) - 2.5) * 0.85, 1.05 if s == "Black" else -0.65, 0)
        ground(5.4, 3.6)
        shoot(os.path.join(opt["renders"], "lineup.png"), (0, 0.15, 0.4), 5.4, 42, 0, (1800, 1150))


if __name__ == "__main__":
    main()
