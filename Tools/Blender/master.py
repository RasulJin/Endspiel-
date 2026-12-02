"""The Master's mechanical hand (Blender, headless, deterministic), after docs/art-refs/04-master.png and 05-level-void.png.

    "$BLENDER" -b --factory-startup --python Tools/Blender/master.py -- [--renders DIR]

A brass-and-wood automaton hand reaching down like a claw, its forearm of dark wood staves with brass bands and a ragged
crimson sleeve. Modelled at about 1.6 m long (wrist to fingertips about 0.7 m); Unity scales it up to hang over a level.
The palm faces down (-Z), the fingers point +Y (Blender). Exported to Assets/Art/Figures/MasterHand.fbx.
"""
import bpy, json, math, os, sys
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ink_paint
from board import box, prism, join, reset, slab, mat
from kit import export, render, PALETTE, ROOT, cli
from heroes import limb, flat

OUT = os.path.join(ROOT, "Assets", "Art", "Figures")


def finger(base, length, curl, width, spread=0.0):
    """Three brass segments from `base` along +Y, each bending down by `curl` radians more than the last."""
    objs, p, a = [], Vector(base), 0.0
    for k, seg in enumerate((length * 0.4, length * 0.33, length * 0.27)):
        a += curl
        d = Vector((math.sin(spread), math.cos(a) * math.cos(spread), -math.sin(a)))
        q = p + d * seg
        w = width * (1 - 0.12 * k)
        objs.append(limb(p, q, w, "brass", n=4, name="seg"))  # square knuckle blocks, chunky as in the reference
        objs.append(prism(6, w * 1.15, w * 0.6, (0, 0, 0), "brass_dark", name="joint"))
        objs[-1].data.transform(Matrix.Translation(p) @ Matrix.Rotation(math.pi / 2, 4, "Y") @ Matrix.Translation((0, 0, -w * 0.3)))
        p = q
    return objs


def hand():
    objs = [box((0.36, 0.34, 0.12), (0, 0, 0), "brass", bevel=0.02, name="palm"),
            box((0.3, 0.26, 0.05), (0, -0.02, 0.07), "brass", bevel=0.015, name="backplate")]
    for i, x in enumerate((-0.13, -0.045, 0.045, 0.13)):
        objs += finger((x, 0.17, 0.0), 0.42 - abs(x) * 0.6, 0.5, 0.05, spread=x * 0.5)
    objs += finger((-0.2, 0.02, -0.02), 0.3, 0.4, 0.055, spread=-0.8)   # the thumb
    # the wrist band and forearm of wooden staves with brass bands
    objs.append(prism(8, 0.17, 0.08, (0, 0, 0), "brass", name="wrist"))
    objs[-1].data.transform(Matrix.Translation((0, -0.2, 0)) @ Matrix.Rotation(math.pi / 2, 4, "X"))
    objs.append(limb((0, -0.22, 0), (0, -0.95, 0.12), 0.15, "wood_table", n=8, name="forearm"))
    for t in (0.35, 0.75):
        objs.append(prism(8, 0.165, 0.07, (0, 0, 0), "brass", name="band"))
        objs[-1].data.transform(Matrix.Translation(Vector((0, -0.22, 0)).lerp(Vector((0, -0.95, 0.12)), t)) @ Matrix.Rotation(math.pi / 2 - 0.16, 4, "X"))
    # the ragged sleeve hanging off the forearm's end
    hem = [(-0.22, 0.0), (0.22, 0.0), (0.24, -0.35), (0.14, -0.26), (0.06, -0.4), (-0.04, -0.28), (-0.12, -0.42), (-0.2, -0.3), (-0.24, -0.38)]
    objs.append(flat(hem, (0, -0.98, 0.28), (1, 0, 0), (0, -0.2, 1), (0, -1, 0), 0.03, "cape_red", name="sleeve"))
    return objs


def main():
    opt = cli()
    os.makedirs(OUT, exist_ok=True)
    reset()
    o = join(hand(), "MasterHand")
    ink_paint.finish(o, PALETTE)
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
    export(o, os.path.join(OUT, "MasterHand.fbx"))
    if opt["renders"]:
        os.makedirs(opt["renders"], exist_ok=True)
        render(o, os.path.join(opt["renders"], "MasterHand.png"))
    print(json.dumps({"part": "MasterHand", "tris": tris, "size": [round(v, 2) for v in o.dimensions]}))


if __name__ == "__main__":
    main()
