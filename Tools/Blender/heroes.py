"""The three hero miniatures (Blender, headless, deterministic), after docs/art-refs/02-heroes.png.

    "$BLENDER" -b --factory-startup --python Tools/Blender/heroes.py -- [--only Warrior,Thief,Priestess] [--renders DIR]

Each figure is built from chunky primitives (big head and hands, flat colour areas: the ink shader draws the detail), about
0.9 m tall, standing on z = 0 (the top of the stone base, Assets/Art/Props/Base.fbx, which Unity puts under it), facing -Y
(the player). Painted with ink_paint.finish, exported to Assets/Art/Figures/<Name>.fbx.
"""
import bpy, bmesh, json, math, os, sys
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ink_paint
from board import box, prism, make, join, reset, slab, mat
from kit import export, render, floor_up, PALETTE, ROOT, cli

OUT = os.path.join(ROOT, "Assets", "Art", "Figures")
MAX_TRIS = 3000


def ell(r, at, material, name="ell", subdiv=2):
    """A low-poly ellipsoid with radii r = (x, y, z) centred at `at`."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    bmesh.ops.transform(bm, matrix=Matrix.Translation(at) @ Matrix.Diagonal((*r, 1)), verts=bm.verts)
    return make(bm, name, material)


def cone(n, r0, r1, h, at, material, rot=0.0, sx=1.0, sy=1.0, name="cone"):
    """An n-sided frustum r0 -> r1 over height h standing on `at`, squashed by (sx, sy)."""
    o = prism(n, r0, h, (0, 0, 0), material, top=r1, rot=rot, name=name)
    o.data.transform(Matrix.Translation(at) @ Matrix.Diagonal((sx, sy, 1, 1)))
    return o


def flat(outline, origin, u, v, out, thick, material, name="flat"):
    o = slab(outline, origin, u, v, out, thick)
    o.data.materials.clear()
    o.data.materials.append(mat(material))
    o.name = name
    return o


def limb(p, q, r, material, n=6, name="limb"):
    """A prism of radius r from point p to point q."""
    p, q = Vector(p), Vector(q)
    d = q - p
    o = prism(n, r, d.length, (0, 0, 0), material, top=r * 0.9, name=name)
    o.data.transform(Matrix.Translation(p) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4())
    return o


def jag(width, top, bottom, teeth):
    """A cape's outline in (u, v): top edge `width` wide at v = top, a ragged hem of `teeth` points at v = bottom."""
    pts = [(-width / 2 * 0.55, top), (width / 2 * 0.55, top)]
    for i in range(teeth, -1, -1):
        u = -width / 2 + width * i / teeth
        pts.append((u, bottom + (0.0 if i % 2 else 0.05)))
    return pts


def boots(x, material="leather"):
    return [box((0.09, 0.14, 0.1), (s * x, -0.015, 0.05), material, bevel=0.02, name="boot") for s in (-1, 1)]


def head(at, skin="skin"):
    return ell((0.1, 0.095, 0.11), at, skin, name="head")


def hand(at, material="skin"):
    return ell((0.045, 0.045, 0.045), at, material, name="hand", subdiv=1)


# ---------------------------------------------------------------- heroes

def warrior():
    o = boots(0.075, "leather")
    o += [limb((s * 0.075, 0, 0.1), (s * 0.08, 0, 0.3), 0.05, "steel", name="leg") for s in (-1, 1)]
    o.append(cone(8, 0.16, 0.2, 0.3, (0, 0, 0.28), "steel", sy=0.75, name="torso"))         # breastplate
    o.append(cone(8, 0.17, 0.17, 0.04, (0, 0, 0.3), "gold", sy=0.78, name="belt"))
    o.append(ell((0.24, 0.16, 0.08), (0, 0.01, 0.6), "fur", name="collar"))                 # the fur mantle
    for s in (-1, 1):
        o.append(ell((0.08, 0.08, 0.07), (s * 0.2, 0, 0.56), "steel", name="pauldron", subdiv=1))
        o.append(limb((s * 0.2, 0, 0.53), (s * 0.06, -0.12, 0.42), 0.045, "steel", name="arm"))
    o += [hand((-0.03, -0.14, 0.42), "leather"), hand((0.03, -0.14, 0.42), "leather")]   # hands on the pommel
    o.append(head((0, -0.01, 0.73)))
    o.append(ell((0.105, 0.1, 0.07), (0, 0.025, 0.78), "hair_ginger", name="hair"))
    o.append(ell((0.07, 0.05, 0.07), (0, -0.075, 0.67), "hair_ginger", name="beard", subdiv=1))
    # sword: point down in front, grip in the hands
    o.append(box((0.065, 0.018, 0.36), (0, -0.16, 0.18), "steel", bevel=0.006, name="blade"))
    o.append(box((0.16, 0.035, 0.03), (0, -0.16, 0.37), "gold", bevel=0.008, name="guard"))
    o.append(box((0.03, 0.03, 0.08), (0, -0.16, 0.42), "leather", name="grip"))
    o.append(ell((0.025, 0.025, 0.025), (0, -0.16, 0.47), "gold", name="pommel", subdiv=1))
    o.append(flat(jag(0.46, 0.62, 0.06, 7), (0, 0.13, 0), (1, 0, 0), (0, 0, 1), (0, 1, 0), 0.025, "cape_red", name="cape"))
    return o


def thief():
    o = boots(0.07, "leather")
    o += [limb((s * 0.07, 0, 0.1), (s * 0.07, 0, 0.3), 0.045, "cloth_dark", name="leg") for s in (-1, 1)]
    o.append(cone(8, 0.13, 0.15, 0.26, (0, 0, 0.28), "leather", sy=0.75, name="torso"))
    o.append(cone(8, 0.14, 0.14, 0.035, (0, 0, 0.33), "cloth_dark", sy=0.78, name="belt"))
    o.append(box((0.04, 0.02, 0.24), (0.04, -0.11, 0.45), "cloth_dark", rot=(0, 0.6, 0), name="strap"))
    for s in (-1, 1):
        o.append(limb((s * 0.15, 0, 0.5), (s * 0.19, -0.04, 0.33), 0.04, "leather", name="arm"))
        o.append(hand((s * 0.19, -0.05, 0.3), "leather"))
        o.append(box((0.025, 0.012, 0.2), (s * 0.22, -0.08, 0.22), "steel", rot=(0.5, s * 0.4, 0), name="dagger"))
    o.append(head((0, -0.01, 0.66)))
    o.append(ell((0.075, 0.03, 0.075), (0, -0.085, 0.655), "shadow_face", name="faceshadow", subdiv=1))   # the face lost in the hood
    o.append(ell((0.125, 0.12, 0.13), (0, 0.02, 0.68), "cloak_olive", name="hood"))
    o.append(cone(6, 0.07, 0.0, 0.12, (0, 0.06, 0.76), "cloak_olive", name="hoodtip"))
    o[-1].data.transform(Matrix.Translation((0, 0.06, 0.76)) @ Matrix.Rotation(-0.5, 4, "X") @ Matrix.Translation((0, -0.06, -0.76)))
    o.append(ell((0.22, 0.14, 0.08), (0, 0.02, 0.55), "cloak_olive", name="mantle"))
    o.append(flat(jag(0.4, 0.56, 0.12, 6), (0, 0.11, 0), (1, 0, 0), (0, 0, 1), (0, 1, 0), 0.02, "cloak_olive", name="cloak"))
    return o


def priestess():
    o = [cone(10, 0.2, 0.13, 0.5, (0, 0, 0), "cream", sy=0.85, name="robe")]
    o.append(box((0.07, 0.02, 0.42), (0, -0.165, 0.24), "gold", rot=(0.16, 0, 0), name="stole"))
    o.append(cone(8, 0.13, 0.12, 0.14, (0, 0, 0.48), "cream", sy=0.8, name="chest"))
    o.append(ell((0.2, 0.13, 0.07), (0, 0.01, 0.6), "cream", name="mantle"))
    o.append(flat(jag(0.42, 0.6, 0.04, 6), (0, 0.13, 0), (1, 0, 0), (0, 0, 1), (0, 1, 0), 0.02, "cape_red", name="lining"))
    o.append(flat(jag(0.38, 0.6, 0.08, 6), (0, 0.155, 0), (1, 0, 0), (0, 0, 1), (0, 1, 0), 0.02, "cream", name="cloak"))
    for s in (-1, 1):   # right arm holds the staff (-x), left the lantern (+x)
        o.append(limb((s * 0.15, 0, 0.56), (s * 0.2, -0.06, 0.42), 0.04, "cream", name="arm"))
        o.append(hand((s * 0.2, -0.07, 0.4)))
    o.append(head((0, -0.01, 0.7)))
    o.append(ell((0.125, 0.11, 0.125), (0, 0.035, 0.72), "cream", name="hood"))   # set back so the face shows
    o.append(cone(6, 0.06, 0.0, 0.1, (0, 0.06, 0.8), "cream", name="hoodtip"))
    # staff with a sun ring
    o.append(limb((-0.2, -0.07, 0.0), (-0.2, -0.07, 0.95), 0.018, "gold", name="staff"))
    ring = [limb((-0.2 + 0.07 * math.cos(a), -0.07, 1.0 + 0.07 * math.sin(a)),
                 (-0.2 + 0.07 * math.cos(a + math.pi / 4), -0.07, 1.0 + 0.07 * math.sin(a + math.pi / 4)), 0.014, "gold", name="ring")
            for a in (math.pi / 4 * i for i in range(8))]
    o += ring
    for i in range(8):   # sun rays
        a = math.pi / 4 * i + math.pi / 8
        o.append(limb((-0.2 + 0.08 * math.cos(a), -0.07, 1.0 + 0.08 * math.sin(a)),
                      (-0.2 + 0.12 * math.cos(a), -0.07, 1.0 + 0.12 * math.sin(a)), 0.012, "gold", n=4, name="ray"))
    # lantern hanging from the left hand
    o.append(limb((0.2, -0.07, 0.38), (0.2, -0.07, 0.33), 0.006, "iron", n=4, name="handle"))
    o.append(box((0.08, 0.08, 0.1), (0.2, -0.07, 0.27), "glow", name="lamp"))
    o.append(cone(4, 0.065, 0.02, 0.04, (0.2, -0.07, 0.32), "brass_dark", rot=math.pi / 4, name="lid"))
    o.append(box((0.09, 0.09, 0.02), (0.2, -0.07, 0.215), "brass_dark", name="lampbase"))
    return o


PARTS = {"Warrior": warrior, "Thief": thief, "Priestess": priestess}


def main():
    opt = cli()
    names = opt["only"].split(",") if opt["only"] else list(PARTS)
    os.makedirs(OUT, exist_ok=True)
    for name in names:
        reset()
        o = join(PARTS[name](), name)
        floor_up(o)
        ink_paint.finish(o, PALETTE)
        tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
        export(o, os.path.join(OUT, name + ".fbx"))
        if opt["renders"]:
            os.makedirs(opt["renders"], exist_ok=True)
            render(o, os.path.join(opt["renders"], name + ".png"))
        print(json.dumps({"part": name, "tris": tris, "size": [round(v, 2) for v in o.dimensions], "ok": tris <= MAX_TRIS}))


if __name__ == "__main__":
    main()
