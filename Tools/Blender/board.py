"""Ashen Gambit board generator (Blender 5.3, headless, deterministic).

    "$BLENDER" -b --factory-startup --python Tools/Blender/board.py -- [--work DIR] [--renders DIR] [--only Part,Part]

Builds every board part (4 slate and 4 bone-stone tiles, a tile of its own for each square a long crack crosses or a
chip marks, frame, finial, dais, wax), gives every face a material named after a docs/palette.json entry, finishes each
with ink_paint.py (triangles, vertex colours from palette.json read at run time, the hatch mask in alpha), exports
Assets/Art/Board/<Part>.fbx with the skill's blender_export_fbx.py, checks each with blender_check.py and prints one
JSON line.
--renders DIR also assembles the whole board as Bootstrap.cs lays it out and runs blender_renders.py --dark on it.

Units are metres. Parts are modelled in Blender axes; Unity sees Blender (x, y, z) as (x, z, y), so a part's front
(Blender -Y) faces Unity -Z. Every part's origin is the centre of its sole; Bootstrap.cs puts the soles at these heights
(keep the two in step): tile -0.10 (top at 0), frame -0.38, finial 0.20 at (+-4.36, +-4.36), wax -0.80, dais -1.46.
A square a long crack crosses, or one of the few chipped ones, gets the model <Kind>Tile_<square> (e.g. BoneTile_c7),
laid unturned.
"""
import bpy, bmesh, json, math, os, random, subprocess, sys, tempfile
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ink_paint
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
SKILL = os.environ.get("ASSET_PIPELINE", os.path.expanduser("~/.claude/skills/game-asset-pipeline/scripts"))
PALETTE = os.path.join(ROOT, "docs", "palette.json")
OUT = os.path.join(ROOT, "Assets", "Art", "Board")

TILE, TILE_H = 0.95, 0.10            # 5 cm gaps; the tile's top is the board's y = 0
RAIL_IN, BAND, RAIL_OUT = (4.02, 4.14), (4.14, 4.50), (4.50, 4.62)
BAND_TOP, RAIL_TOP, FRAME_LOW = 0.04, 0.08, -0.38
CORNER, CORNER_TOP = (3.96, 4.76), 0.20      # corner posts, wider than the rim
FINIAL_AT, WAX_LOW, GROUND = 4.36, -0.80, -1.46


def cli():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opt = {"work": os.path.join(tempfile.gettempdir(), "ashen-board"), "renders": None, "only": None}
    for i in range(0, len(a) - 1, 2):
        opt[a[i].lstrip("-")] = a[i + 1]
    return opt


# ---------------------------------------------------------------- mesh helpers

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def mat(name):
    return bpy.data.materials.get(name) or bpy.data.materials.new(name)


def make(bm, name, material):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    me.materials.append(mat(material))
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def box(size, at=(0, 0, 0), material="iron", bevel=0.0, segs=1, rot=(0, 0, 0), name="box"):
    """A box `size` big centred at `at`, edges chamfered `bevel` wide, turned by Euler `rot` (radians) about its centre."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=size, verts=bm.verts)
    if bevel:
        bmesh.ops.bevel(bm, geom=bm.verts[:] + bm.edges[:], offset=bevel, segments=segs, profile=0.5,
                        affect="EDGES", clamp_overlap=True)
    bmesh.ops.transform(bm, matrix=Matrix.Translation(at) @ Matrix.LocRotScale(None, rot_q(rot), None), verts=bm.verts)
    return make(bm, name, material)


def rot_q(r):
    from mathutils import Euler
    return Euler(r).to_quaternion()


def prism(n, radius, height, at=(0, 0, 0), material="wax", top=None, rot=0.0, name="prism", tip=0.0):
    """An n-sided upright prism (top radius `top`, default = radius) standing on `at`; `tip` > 0 hangs a point below it."""
    bm = bmesh.new()
    top = radius if top is None else top
    lo = [bm.verts.new((radius * math.cos(rot + 2 * math.pi * i / n), radius * math.sin(rot + 2 * math.pi * i / n), 0)) for i in range(n)]
    hi = [bm.verts.new((top * math.cos(rot + 2 * math.pi * i / n), top * math.sin(rot + 2 * math.pi * i / n), height)) for i in range(n)]
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((lo[i], lo[j], hi[j], hi[i]))
    bm.faces.new(hi)
    if tip:
        p = bm.verts.new((0, 0, -tip))
        for i in range(n):
            bm.faces.new((lo[(i + 1) % n], lo[i], p))
    else:
        bm.faces.new(lo[::-1])
    bmesh.ops.translate(bm, vec=at, verts=bm.verts)
    return make(bm, name, material)


def pyramid(base, height, at=(0, 0, 0), material="iron", name="spike"):
    """A four-sided spike standing on `at`, its base square turned 45 degrees."""
    bm = bmesh.new()
    b = [bm.verts.new((base / 2 * math.cos(math.pi / 2 * i), base / 2 * math.sin(math.pi / 2 * i), 0)) for i in range(4)]
    t = bm.verts.new((0, 0, height))
    for i in range(4):
        bm.faces.new((b[i], b[(i + 1) % 4], t))
    bm.faces.new(b[::-1])
    bmesh.ops.translate(bm, vec=at, verts=bm.verts)
    return make(bm, name, material)


def wedge(p, q, top_z, width, depth, name="crack"):
    """A V-shaped cutter along p -> q (x, y): `width` wide at height top_z, `depth` deep; overshoots both ends a little."""
    d = (Vector(q) - Vector(p)); L = d.length; d.normalize()
    side = Vector((-d.y, d.x)); e = 0.03
    a, b = Vector(p) - d * width, Vector(q) + d * width
    k = (depth + e) / depth   # the V is `width` wide at top_z, wider above it
    bm = bmesh.new()
    vs = []
    for c in (a, b):
        vs += [bm.verts.new((*(c + side * width / 2 * k), top_z + e)), bm.verts.new((*(c - side * width / 2 * k), top_z + e)),
               bm.verts.new((*c, top_z - depth))]
    bm.faces.new((vs[0], vs[1], vs[2])); bm.faces.new((vs[5], vs[4], vs[3]))
    for i, j in ((0, 1), (1, 2), (2, 0)):
        bm.faces.new((vs[j], vs[i], vs[i + 3], vs[j + 3]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make(bm, name, "slate")


def bake(o):
    """Apply o's modifiers."""
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    old = o.data; o.modifiers.clear(); o.data = me; bpy.data.meshes.remove(old)


def cut(target, cutters, dark=False):
    """Boolean-subtract every cutter from target. The cut faces take the target's first material, or with `dark` the
    cutters' own (holes painted iron-dark, so they read as ink)."""
    for c in cutters:
        m = target.modifiers.new("cut", "BOOLEAN")
        m.operation, m.operand_type, m.object, m.solver = "DIFFERENCE", "OBJECT", c, "EXACT"
        m.material_mode = "TRANSFER" if dark else "INDEX"
    bake(target)
    for c in cutters:
        bpy.data.objects.remove(c)
    if not dark:
        for p in target.data.polygons:
            p.material_index = 0
    return target


def join(objs, name):
    with bpy.context.temp_override(active_object=objs[0], selected_editable_objects=objs):
        bpy.ops.object.join()
    o = objs[0]; o.name = o.data.name = name
    return o


def chip(corner, size, z):
    """A cube stood on its edge over a corner (x, y), turned 45 degrees and tipped 0.35 rad, centred at height z: cutting
    it leaves a clean sloping notch, never a grazing sliver."""
    return box((size, size, size), (corner[0], corner[1], z), "slate", rot=(0.35, 0.35, math.pi / 4), name="chip")


def dome(radius, at, normal, material="iron_edge"):
    """A faceted half-dome stud `radius` round, its base on `at`, bulging along `normal`."""
    bm = bmesh.new()
    rings = [[bm.verts.new((r * math.cos(math.pi / 3 * i), r * math.sin(math.pi / 3 * i), hz)) for i in range(6)]
             for r, hz in ((radius, 0.0), (radius * 0.72, radius * 0.7))]
    apex = bm.verts.new((0, 0, radius))
    for i in range(6):
        j = (i + 1) % 6
        bm.faces.new((rings[0][i], rings[0][j], rings[1][j], rings[1][i]))
        bm.faces.new((rings[1][i], rings[1][j], apex))
    bm.faces.new(rings[0][::-1])
    bmesh.ops.transform(bm, matrix=Matrix.Translation(at) @ Vector((0, 0, 1)).rotation_difference(Vector(normal)).to_matrix().to_4x4(),
                        verts=bm.verts)
    return make(bm, "stud", material)


def sole(o, low):
    """Shift o's mesh so its lowest point (designed to be `low`) is z = 0; fail loudly if the design drifted."""
    zs = [v.co.z for v in o.data.vertices]
    assert abs(min(zs) - low) < 1e-3, (o.name, min(zs), low)
    for v in o.data.vertices:
        v.co.z -= low


# ---------------------------------------------------------------- parts

CRACKS = [   # long cracks, each over 4-5 tiles, crossing tile edges away from the corners: polylines in board (x, z),
    # which is Blender (x, y). b7 -> c7 -> c6 -> d6 -> d5; f8 -> g8 -> g7 -> h7; a2 -> a1 -> b1 -> c1.
    [(-2.7, 2.35), (-2.3, 2.6), (-1.95, 2.4), (-1.6, 2.15), (-1.45, 1.8), (-1.15, 1.6), (-0.8, 1.45), (-0.55, 1.15),
     (-0.45, 0.8), (-0.2, 0.55)],
    [(1.3, 3.7), (1.6, 3.45), (2.0, 3.55), (2.3, 3.3), (2.45, 2.95), (2.75, 2.7), (3.1, 2.55), (3.4, 2.3)],
    [(-3.75, -2.2), (-3.5, -2.5), (-3.45, -2.85), (-3.3, -3.15), (-3.05, -3.4), (-2.7, -3.5), (-2.35, -3.3), (-2.0, -3.45),
     (-1.7, -3.6), (-1.35, -3.7)],
]
CHIPS = {"d2": 1, "g4": 3, "a6": 2, "e8": 0, "h1": 1}   # the only chipped tiles: square -> corner (0-3)


def special_squares():
    """{square name: (file, rank, [crack segments], chipped corner or None)} for the squares that get a tile of their own."""
    out = {}
    for line in CRACKS:
        for p, q in zip(line, line[1:]):
            for i in range(101):
                c = Vector(p).lerp(Vector(q), i / 100)
                f, r = math.floor(c.x + 4), math.floor(c.y + 4)
                if abs(c.x - (f - 3.5)) < TILE / 2 and abs(c.y - (r - 3.5)) < TILE / 2:
                    segs = out.setdefault("abcdefgh"[f] + str(r + 1), (f, r, [], None))[2]
                    if (p, q) not in segs:
                        segs.append((p, q))
    for sq, corner in CHIPS.items():
        f, r = ord(sq[0]) - 97, int(sq[1]) - 1
        out[sq] = (f, r, out.get(sq, (0, 0, []))[2], corner)
    return out


TILE_SHAPES = {1: (0.030, 0.050), 2: (0.036, 0.060), 3: (0.026, 0.045), 4: (0.033, 0.055)}   # chamfer, flat-rim width


def tile(kind, variant, square=None, cracks=(), corner=None):
    """A 0.95 m square slab 0.10 thick with a chunky three-step chamfer round a flat top; the four variants differ in the
    chamfer and its rim. A tile made for one square also carries the long cracks over it (board-space segments) and/or
    one chipped corner (0-3)."""
    material = "bone_stone" if kind == "Bone" else "slate"
    chamfer, rim = TILE_SHAPES[variant]
    t = box((TILE, TILE, TILE_H), (0, 0, TILE_H / 2), material, bevel=chamfer, segs=3, name="tile")
    bm = bmesh.new(); bm.from_mesh(t.data)
    top = max(bm.faces, key=lambda f: f.calc_center_median().z + f.normal.z)
    bmesh.ops.inset_region(bm, faces=[top], thickness=rim)   # the flat top keeps its base colour right to the chamfer
    bm.to_mesh(t.data); bm.free()
    h = TILE / 2
    cutters = []
    if corner is not None:
        sx, sy = (-1, 1, 1, -1)[corner], (-1, -1, 1, 1)[corner]
        cutters.append(chip((sx * h, sy * h), 0.13, TILE_H))
    if cracks:
        f, r = ord(square[0]) - 97, int(square[1]) - 1
        o = Vector((f - 3.5, r - 3.5))
        cutters += [wedge(Vector(p) - o, Vector(q) - o, TILE_H, 0.045, 0.045) for p, q in cracks]   # wide enough to stay a line at a glance
    o = cut(t, cutters) if cutters else t
    o.name = o.data.name = "%sTile_%s" % (kind, square) if square else "%sTile%d" % (kind, variant)
    return o


GLYPHS = {   # angular "runic" strokes on a 2 x 3 grid (x right, y up, baseline 0; g dips below it)
    "a": [[(0, 2), (2, 2), (2, 0), (0, 0), (0, 1), (2, 1)]],
    "b": [[(0, 3), (0, 0), (1.4, 0), (2, .8), (1.4, 2), (0, 2)]],
    "c": [[(2, 2), (.6, 2), (0, 1), (.6, 0), (2, 0)]],
    "d": [[(2, 3), (2, 0), (.6, 0), (0, .8), (.6, 2), (2, 2)]],
    "e": [[(0, 1), (2, 1), (1.4, 2), (.6, 2), (0, 1), (.6, 0), (2, 0)]],
    "f": [[(1.9, 3), (.9, 3), (.9, 0)], [(0, 2), (1.8, 2)]],
    "g": [[(2, 1), (.5, 1), (0, 1.5), (.5, 2), (2, 2), (2, -.4), (1.4, -1), (.2, -1)]],
    "h": [[(0, 3), (0, 0)], [(0, 2), (1.4, 2), (2, 1.4), (2, 0)]],
    "1": [[(.3, 2.2), (1.2, 3), (1.2, 0)]],
    "2": [[(0, 2.4), (.6, 3), (1.4, 3), (2, 2.4), (0, 0), (2, 0)]],
    "3": [[(0, 3), (2, 3), (.9, 1.8), (2, 1.1), (2, .5), (1.4, 0), (0, 0)]],
    "4": [[(1.5, 0), (1.5, 3), (0, 1), (2, 1)]],
    "5": [[(2, 3), (0, 3), (0, 1.7), (1.4, 1.7), (2, 1.1), (2, .5), (1.4, 0), (0, 0)]],
    "6": [[(1.8, 3), (.6, 3), (0, 2), (0, .5), (.5, 0), (1.5, 0), (2, .5), (2, 1.2), (1.5, 1.7), (0, 1.7)]],
    "7": [[(0, 3), (2, 3), (.7, 0)]],
    "8": [[(.5, 1.6), (0, 2.2), (.5, 3), (1.5, 3), (2, 2.2), (1.5, 1.6), (.5, 1.6), (0, 1), (0, .5), (.5, 0), (1.5, 0), (2, .5),
           (2, 1), (1.5, 1.6)]],
}
UNIT, STROKE, RELIEF = 0.08, 0.04, 0.016


def glyph(ch, to_unity, objs):
    """Raised bone strokes of `ch`; to_unity maps glyph-grid (gx, gy) to Unity (x, z) on the band, which is Blender (x, y)."""
    for line in GLYPHS[ch]:
        for (x0, y0), (x1, y1) in zip(line, line[1:]):
            p = Vector(to_unity(x0, y0)); q = Vector(to_unity(x1, y1))
            d = q - p
            objs.append(box((d.length + STROKE, STROKE, RELIEF), ((p.x + q.x) / 2, (p.y + q.y) / 2, BAND_TOP + RELIEF / 2),
                            "bone", rot=(0, 0, math.atan2(d.y, d.x)), name="stroke"))


def frame():
    """Iron rim round the 8 x 8 field: inner and outer rails, a band carrying a-h / 1-8 between them, a backing plate under
    the tiles, corner blocks for the finials and half-dome studs."""
    objs = [box((8.10, 8.10, 0.02), (0, 0, -0.11), "iron", name="bed")]   # runs under the inner rails
    for side in range(4):
        rz = math.pi / 2 * side
        rot = Matrix.Rotation(rz, 3, "Z")
        for (r0, r1), z0, z1 in ((RAIL_IN, -0.10, RAIL_TOP - 0.02), (BAND, -0.10, BAND_TOP), (RAIL_OUT, FRAME_LOW, RAIL_TOP)):
            c = rot @ Vector((0, -(r0 + r1) / 2, (z0 + z1) / 2))
            objs.append(box((2 * r1, r1 - r0, z1 - z0), c, "iron", bevel=0.012, rot=(0, 0, rz), name="rail"))
        for i in range(7):    # a stud on the band between each pair of glyphs
            objs.append(dome(0.022, rot @ Vector((i - 3.0, -sum(BAND) / 2, BAND_TOP)), (0, 0, 1)))
        for i in range(16):   # and one every 0.5 m down the outer face, between the corner posts
            objs.append(dome(0.022, rot @ Vector((i * 0.5 - 3.75, -RAIL_OUT[1], -0.16)), rot @ Vector((0, -1, 0))))
    for sx in (-1, 1):
        for sy in (-1, 1):
            c = (sx * sum(CORNER) / 2, sy * sum(CORNER) / 2, (FRAME_LOW + CORNER_TOP) / 2)
            objs.append(box((CORNER[1] - CORNER[0],) * 2 + (CORNER_TOP - FRAME_LOW,), c, "iron", bevel=0.02, name="corner"))
    mid = (BAND[0] + BAND[1]) / 2; w, hgt = 2 * UNIT, 3 * UNIT
    for f in range(8):   # letters on the near and far bands, numbers on the left and right bands, all read from white's side
        x = f - 3.5     # except the far letters, which read from black's
        glyph("abcdefgh"[f], lambda gx, gy, x=x: (x - w / 2 + gx * UNIT, -mid + (gy - 1) * UNIT), objs)   # g's tail fits too
        glyph("abcdefgh"[f], lambda gx, gy, x=x: (x + w / 2 - gx * UNIT, mid - (gy - 1) * UNIT), objs)
        z = f - 3.5
        for sx in (-1, 1):
            glyph("12345678"[f], lambda gx, gy, z=z, sx=sx: (sx * mid - w / 2 + gx * UNIT, z - hgt / 2 + gy * UNIT), objs)
    o = join(objs, "Frame")
    sole(o, FRAME_LOW)
    return o


def skull(chin):
    """A chunky skull facing Blender -Y, its chin on `chin`, about 0.34 m wide and 150-300 triangles: a rounded-box cranium
    with two big cut eye sockets and a nasal cavity over a toothed jaw; the holes are painted dark like ink."""
    x0, y0, z0 = chin
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=1, use_grid_fill=True)
    for v in bm.verts:
        v.co = v.co.lerp(v.co.normalized() * 0.62, 0.55)
        if v.co.y < -0.1 and v.co.z < 0:
            v.co.x *= 0.8          # narrower cheeks and upper jaw
    bmesh.ops.scale(bm, vec=(0.30, 0.32, 0.25), verts=bm.verts)
    low = min(v.co.z for v in bm.verts)
    bmesh.ops.translate(bm, vec=(x0, y0, z0 - low), verts=bm.verts)
    cr = make(bm, "cranium", "bone")
    front = y0 - 0.18
    def teeth():
        return [box((0.016, 0.10, 0.05), (x, front, z0 + 0.045), "iron", name="tooth") for x in (-0.05, 0, 0.05)] + \
               [box((0.22, 0.06, 0.014), (x0, front, z0 + 0.062), "iron", name="mouth")]
    eyes = [box((0.10, 0.18, 0.11), (sx * 0.068, front + 0.01, z0 + 0.165), "iron", rot=(0, sx * 0.3, 0), name="eye") for sx in (-1, 1)]
    nb = bmesh.new()   # nasal cavity: a triangle, point up, pushed into the face
    tri = [(-0.032, z0 + 0.085), (0.032, z0 + 0.085), (0, z0 + 0.14)]
    vs = [nb.verts.new((x, y, z)) for y in (front - 0.06, front + 0.08) for x, z in tri]
    nb.faces.new(vs[:3]); nb.faces.new(vs[3:][::-1])
    for i in range(3):
        j = (i + 1) % 3
        nb.faces.new((vs[i], vs[j], vs[j + 3], vs[i + 3]))
    bmesh.ops.recalc_face_normals(nb, faces=nb.faces)
    cut(cr, eyes + [make(nb, "nose", "iron")], dark=True)
    jaw = box((0.20, 0.12, 0.07), (x0, y0 - 0.12, z0 + 0.035), "bone", bevel=0.012, name="jaw")
    cut(jaw, teeth(), dark=True)
    print("skull tris", [sum(len(p.vertices) - 2 for p in o.data.polygons) for o in (cr, jaw)], flush=True)
    return [cr, jaw]


def finial():
    """Corner finial: an iron pedestal crowned with a tall spike and four short ones, a big skull at its foot facing out."""
    objs = [box((0.56, 0.56, 0.20), (0, 0, 0.10), "iron", bevel=0.025, name="pedestal"),
            box((0.38, 0.38, 0.07), (0, 0.03, 0.235), "iron_edge", bevel=0.015, name="collar"),
            pyramid(0.30, 1.15, (0, 0.03, 0.27), "iron", name="spike")]
    objs += [pyramid(0.09, 0.34, (sx * 0.22, sy * 0.22, 0.20), "iron", name="thorn") for sx in (-1, 1) for sy in (-1, 1)]
    objs += skull((0, -0.10, 0.20))
    o = join(objs, "Finial")
    sole(o, 0.0)
    return o


def dais():
    """Stone dais under the frame: a core, two courses of big blocks below the frame and three steps of blocks round it."""
    rng = random.Random(11)
    objs = [box((8.60, 8.60, -0.12 - GROUND), (0, 0, (GROUND - 0.12) / 2), "dais_stone", name="core")]
    rings = [(4.28, 4.58, -0.80, -0.59), (4.28, 4.58, -0.59, -0.38),
             (4.30, 5.03, -1.02, -0.80), (4.75, 5.48, -1.24, -1.02), (5.20, 5.93, GROUND, -1.24)]
    for r0, r1, z0, z1 in rings:
        for side in range(4):
            rz = math.pi / 2 * side
            rot = Matrix.Rotation(rz, 3, "Z")
            half = r1 if side % 2 == 0 else r0     # two sides run over the corners, two fit between them
            x = -half
            while x < half - 1e-6:
                L = min(rng.uniform(0.8, 1.4), half - x)
                if half - x - L < 0.4:
                    L = half - x
                c = rot @ Vector((x + L / 2, -(r0 + r1) / 2, (z0 + z1) / 2))
                b = box((L - 0.02, r1 - r0, z1 - z0), c, "dais_stone", bevel=0.035, rot=(0, 0, rz), name="block")
                if rng.random() < 0.35:   # a broken corner on the outer top edge
                    e = rot @ Vector((x + (0.05 if rng.random() < .5 else L - 0.05), -r1, z1))
                    cut(b, [chip((e.x, e.y), rng.uniform(0.10, 0.16), z1)])
                along = rot @ Vector((1, 0, 0))
                b.data.materials.append(mat("mud"))   # the block's ends, seen down the 2 cm joints, are dirt-dark ink lines
                for p in b.data.polygons:
                    if abs(p.normal.dot(along)) > 0.9:
                        p.material_index = len(b.data.materials) - 1
                objs.append(b)
                x += L
    o = join(objs, "Dais")
    sole(o, GROUND)
    return o


def slab(outline, origin, u, v, out, thick):
    """A flat piece `thick` deep: the (u, v) outline laid at `origin` along unit axes u and v, standing out toward `out`."""
    origin, u, v, out = map(Vector, (origin, u, v, out))
    bm = bmesh.new()
    back = [bm.verts.new(origin + u * a + v * b) for a, b in outline]
    face = [bm.verts.new(origin + u * a + v * b + out * thick) for a, b in outline]
    bm.faces.new(back); bm.faces.new(face[::-1])
    n = len(outline)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((back[i], back[j], face[j], face[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4], quad_method="BEAUTY", ngon_method="BEAUTY")
    return make(bm, "wax", "wax")


def drips(width, body, tongues):
    """Outline of a wax sheet hanging from a top edge (v = 0, down is negative): a body `body` deep and tongues (u, length)."""
    pts = [(-width / 2 + width * i / 4, 0.0) for i in range(5)] + [(width / 2, -body * 0.7)]
    for u, length in sorted(tongues, reverse=True):
        pts += [(u + 0.018, -body), (u + 0.01, -length + 0.025), (u, -length), (u - 0.01, -length + 0.025), (u - 0.018, -body)]
    return pts + [(-width / 2, -body * 0.8)]


def wax():
    """At each corner post: a candle and a stub in a pool on top, wax running down the post's two outer faces as flat
    sheets of drips, and a pool of it on the top step below. The four corners are turned copies of one."""
    c = CORNER[1] - 0.06; e = CORNER[1]; t = CORNER_TOP
    objs = []
    for k in range(4):
        rot = Matrix.Rotation(math.pi / 2 * k, 4, "Z")
        part = [prism(6, 0.085, 0.012, (c, -c, t), "wax", top=0.07, rot=0.3, name="pool"),
                prism(6, 0.036, 0.13, (c, -c, t + 0.012), "wax", top=0.03, name="candle"),
                prism(6, 0.025, 0.05, (c + 0.02, -c + 0.05, t + 0.012), "wax", top=0.02, name="stub"),
                slab(drips(0.11, 0.07, ((0.03, 0.30), (-0.012, 0.56), (-0.04, 0.17))), (c, -e, t), (1, 0, 0), (0, 0, 1), (0, -1, 0), 0.006),
                slab(drips(0.11, 0.06, ((0.025, 0.22), (-0.02, 0.38))), (e, -c, t), (0, 1, 0), (0, 0, 1), (1, 0, 0), 0.006),
                slab([(0.13 * math.cos(a) * (1 + 0.25 * math.sin(3 * a + 1)), 0.13 * math.sin(a) * (1 + 0.25 * math.sin(3 * a + 1)))
                      for a in (2 * math.pi * i / 9 for i in range(9))], (e + 0.07, -e - 0.07, WAX_LOW), (1, 0, 0), (0, 1, 0), (0, 0, 1), 0.01)]
        for p in part:
            p.data.transform(rot)
        objs += part
    o = join(objs, "Wax")
    sole(o, WAX_LOW)
    return o


# ---------------------------------------------------------------- pipeline

def blender(script, *args):
    """Run a pipeline script in a fresh Blender; return its last JSON line."""
    r = subprocess.run([bpy.app.binary_path, "-b", "--factory-startup", "--python-exit-code", "1", "--python",
                        os.path.join(SKILL, script), "--", *args], capture_output=True, text=True)
    for line in reversed(r.stdout.splitlines()):
        try:
            return json.loads(line)
        except ValueError:
            pass
    raise SystemExit("%s failed:\n%s\n%s" % (script, r.stdout[-2000:], r.stderr[-2000:]))


PARTS = [("SlateTile%d" % v, lambda v=v: tile("Slate", v), (150, 400), (0.08, 0.12)) for v in range(1, 5)] + \
        [("BoneTile%d" % v, lambda v=v: tile("Bone", v), (150, 400), (0.08, 0.12)) for v in range(1, 5)] + \
        [("%sTile_%s" % ("Bone" if (f + r) % 2 else "Slate", sq), lambda sq=sq, f=f, r=r, segs=segs, c=c:
          tile("Bone" if (f + r) % 2 else "Slate", 1, sq, segs, c), (150, 400), (0.08, 0.12))
         for sq, (f, r, segs, c) in sorted(special_squares().items())] + \
        [("Frame", frame, (500, 6000), (0.5, 0.65)), ("Finial", finial, (150, 2000), (1.2, 1.6)),
         ("Dais", dais, (1000, 20000), (1.2, 1.5)), ("Wax", wax, (50, 2000), (1.0, 1.3))]


def tile_spot(f, r):
    """Bootstrap.TileSpot in Python: variant 1-4, quarter turns, height and yaw jitter, all from a hash of the square."""
    M = 0xFFFFFFFF
    h = (f * 374761393 + r * 668265263) & M
    h = ((h ^ (h >> 13)) * 1274126177) & M
    h ^= h >> 16
    return 1 + h % 4, (h >> 2) % 4, (((h >> 4) & 255) / 255 * 2 - 1) * 0.01, (((h >> 12) & 255) / 255 * 2 - 1) * 1.0


def assemble(path):
    """The whole board in Blender, laid out as Bootstrap does, for the renders. Unity (x, y, z) is Blender (x, z, y)."""
    reset()
    def put(name, ux, uy, uz, yaw_deg=0.0):
        bpy.ops.import_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"))
        for o in bpy.context.selected_objects:
            o.location = (ux, uz, uy)
            o.rotation_euler.z -= math.radians(yaw_deg)
    cracked = special_squares()
    for f in range(8):
        for r in range(8):
            v, q, dy, yaw = tile_spot(f, r)
            kind, sq = "BoneTile" if (f + r) % 2 else "SlateTile", "abcdefgh"[f] + str(r + 1)
            model = "%s_%s" % (kind, sq) if sq in cracked else "%s%d" % (kind, v)
            put(model, f - 3.5, -TILE_H + dy, r - 3.5, (0 if sq in cracked else 90 * q) + yaw)
    put("Frame", 0, FRAME_LOW, 0); put("Dais", 0, GROUND, 0); put("Wax", 0, WAX_LOW, 0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            put("Finial", sx * FINIAL_AT, CORNER_TOP, sz * FINIAL_AT, math.degrees(math.atan2(-sx, -sz)))
    bpy.ops.wm.save_as_mainfile(filepath=path)


def main():
    opt = cli()
    os.makedirs(opt["work"], exist_ok=True); os.makedirs(OUT, exist_ok=True)
    palette = json.load(open(PALETTE))
    if not opt["only"]:   # a square that no longer has a tile of its own must not keep its old one
        names = {p[0] for p in PARTS}
        for f in os.listdir(OUT):
            if f.endswith(".fbx") and f[:-4] not in names:
                for stale in (f, f + ".meta"):
                    if os.path.exists(os.path.join(OUT, stale)):
                        os.remove(os.path.join(OUT, stale))
    report = {}
    for name, build, tris, height in PARTS:
        if opt["only"] and name not in opt["only"].split(","):
            continue
        reset()
        o = build()
        assert o.name == name, (o.name, name)
        ink_paint.finish(o, palette)
        blend = os.path.join(opt["work"], name + ".blend")
        bpy.ops.wm.save_as_mainfile(filepath=blend)
        fbx = os.path.join(OUT, name + ".fbx")
        blender("blender_export_fbx.py", blend, fbx)
        check = blender("blender_check.py", fbx, "--tris", str(tris[0]), str(tris[1]), "--height", str(height[0]), str(height[1]))
        report[name] = {"tris": check["tris"], "height": check["height"], "pass": check["pass"], "why": check["why"]}
    if opt["renders"]:
        board = os.path.join(opt["work"], "Board.blend")
        assemble(board)
        report["renders"] = blender("blender_renders.py", board, opt["renders"], "--dark")["images"]
    ok = all(p["pass"] for k, p in report.items() if k != "renders")
    print(json.dumps({"parts": report, "pass": ok}), flush=True)
    sys.exit(0 if ok else 1)


if __name__ == "__main__":
    main()
