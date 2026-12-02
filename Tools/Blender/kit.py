"""DungeonJam's table kit (Blender, headless, deterministic), after docs/art-refs/01-tavern-table.png.

    BLENDER=".../Blender.app/Contents/MacOS/Blender"
    "$BLENDER" -b --factory-startup --python Tools/Blender/kit.py -- [--only Part,Part] [--renders DIR]

Builds the dungeon map's pieces and the table round them, paints each with ink_paint.finish (palette from docs/palette.json,
materials named after its keys), exports Assets/Art/Props/<Part>.fbx and prints one JSON line per part with its triangle
count and size. Units are metres, 1 map cell = 1 m. Every part stands on z = 0 centred over the origin, its front -Y
(Blender) = the player's side; Unity sees Blender (x, y, z) as (x, z, y).
"""
import bpy, bmesh, json, math, os, random, sys
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ink_paint
from board import box, prism, make, cut, join, chip, mat, reset, wedge, slab

ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Art", "Props")
PALETTE = json.load(open(os.path.join(ROOT, "docs", "palette.json")))
CELL, TILE, TILE_H = 1.0, 0.96, 0.12
MAX_TRIS = 4000


def cli():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opt = {"only": None, "renders": None}
    for i in range(0, len(a) - 1, 2):
        opt[a[i].lstrip("-")] = a[i + 1]
    return opt


def floor_up(o):
    zs = [v.co.z for v in o.data.vertices]
    low = min(zs)
    for v in o.data.vertices:
        v.co.z -= low


# ---------------------------------------------------------------- parts

def tile(variant):
    """A 0.96 m stone slab, chamfered; variants 0-1 dark and 2-3 light (the map's checker), each with a few thin jagged
    cracks cut as V grooves and a chipped corner on odd variants."""
    rng = random.Random(variant * 7 + 1)
    material = "dungeon_light" if variant >= 2 else "dungeon_stone"
    t = box((TILE, TILE, TILE_H), (0, 0, TILE_H / 2), material, bevel=0.025, segs=2, name="tile")
    cutters = []
    for _ in range(2):
        p = Vector((rng.uniform(-0.35, 0.35), rng.uniform(-0.35, 0.35)))
        a = rng.uniform(0, math.pi)
        for _ in range(3):
            a += rng.uniform(-0.7, 0.7)
            q = p + Vector((math.cos(a), math.sin(a))) * rng.uniform(0.08, 0.16)
            q.x, q.y = max(-0.42, min(0.42, q.x)), max(-0.42, min(0.42, q.y))
            cutters.append(wedge(p, q, TILE_H, 0.022, 0.025))
            p = q
    if variant % 2 == 1:
        sx, sy = rng.choice([(-1, -1), (1, -1), (1, 1), (-1, 1)])
        cutters.append(chip((sx * TILE / 2, sy * TILE / 2), 0.14, TILE_H))
    o = cut(t, cutters)
    o.name = o.data.name = "Tile%d" % variant
    return o


def bricks(width, height, depth, rng, broken=0.0, material="dungeon_stone"):
    """A wall of chunky bevelled bricks in courses 0.24 high, staggered; `broken` drops that share of the top course's
    bricks and lowers the rest a little, so the top reads as ruined."""
    objs, z, course = [], 0.0, 0
    bh = 0.24
    while z + bh <= height + 1e-6:
        top = z + bh > height - bh + 1e-6
        x = -width / 2 - (0.17 if course % 2 else 0.0)
        while x < width / 2 - 0.05:
            bw = rng.uniform(0.3, 0.42)
            x0, x1 = max(x, -width / 2), min(x + bw, width / 2)
            if x1 - x0 > 0.08 and not (top and rng.random() < broken):
                h = bh - 0.02 - (rng.uniform(0, 0.06) if top and broken else 0)
                d = depth - rng.uniform(0, 0.04)
                objs.append(box((x1 - x0 - 0.02, d, h), ((x0 + x1) / 2, rng.uniform(-0.015, 0.015), z + h / 2), material,
                                bevel=0.03, segs=1, rot=(0, 0, rng.uniform(-0.03, 0.03)), name="brick"))
            x += bw
        z += bh
        course += 1
    return objs


def wall(name, broken):
    """One map cell's wall: a block of bricks 0.96 wide, 0.72 high, 0.9 deep on its own tile."""
    rng = random.Random(len(name) * 13 + int(broken * 10))
    objs = bricks(TILE, 0.72, 0.9, rng, broken)
    for o in objs:
        o.data.transform(Matrix.Translation((0, 0, TILE_H)))
    objs.append(tile(0))
    if broken:   # rubble at its foot
        for i in range(4):
            objs.append(box((0.12, 0.1, 0.08), (rng.uniform(-0.35, 0.35), -0.42 + rng.uniform(-0.04, 0.04), TILE_H + 0.04), "dungeon_stone",
                            bevel=0.02, rot=(rng.random(), rng.random(), rng.random()), name="rubble"))
    o = join(objs, name)
    floor_up(o)
    return o


def door():
    """A wooden door in an arched stone frame, standing on its cell's back edge (+Y), facing the player (-Y)."""
    rng = random.Random(5)
    objs = []
    for sx in (-1, 1):   # jambs: stacked blocks
        for k in range(4):
            objs.append(box((0.2, 0.3, 0.22), (sx * 0.38, 0.3, TILE_H + 0.12 + k * 0.24), "dungeon_stone", bevel=0.03, name="jamb"))
    for k in range(7):   # the arch: wedge-ish blocks round a half circle
        a = math.pi * k / 6
        r = 0.38
        objs.append(box((0.2, 0.3, 0.16), (r * math.cos(a), 0.3, TILE_H + 1.0 + r * 0.6 * math.sin(a)), "dungeon_stone",
                        bevel=0.03, rot=(0, -(a - math.pi / 2), 0), name="arch"))
    leaf = box((0.56, 0.08, 1.0), (0, 0.3, TILE_H + 0.5), "wood_plank", bevel=0.01, name="leaf")
    objs.append(leaf)
    objs.append(prism(12, 0.28, 0.08, (0, 0.34, TILE_H + 1.0), "wood_plank", rot=0, name="leaftop"))
    objs[-1].data.transform(Matrix.Translation((0, 0.34, TILE_H + 1.0)) @ Matrix.Rotation(math.pi / 2, 4, "X") @ Matrix.Translation((0, -0.34, -TILE_H - 1.0)))
    for z in (0.3, 0.8):  # iron bands
        objs.append(box((0.6, 0.1, 0.05), (0, 0.29, TILE_H + z), "iron", name="band"))
    objs.append(box((0.06, 0.06, 0.06), (0.18, 0.24, TILE_H + 0.55), "brass", name="ring"))
    objs.append(tile(1))
    o = join(objs, "Door")
    floor_up(o)
    return o


def table():
    """The tavern table under the map: a 12 x 10 m top of planks 0.3 thick with gaps and worn ends, on four thick legs."""
    rng = random.Random(3)
    objs = []
    W, D, T, LEG = 12.0, 10.0, 0.3, 3.2
    n = 10
    for i in range(n):
        y = -D / 2 + D * (i + 0.5) / n
        objs.append(box((W - rng.uniform(0, 0.25), D / n - 0.05, T), (rng.uniform(-0.08, 0.08), y, LEG + T / 2 + rng.uniform(-0.01, 0.01)),
                        "wood_table", bevel=0.04, segs=1, name="plank"))
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(box((0.6, 0.6, LEG), (sx * (W / 2 - 0.8), sy * (D / 2 - 0.8), LEG / 2), "wood_plank", bevel=0.05, name="leg"))
        objs.append(box((W - 1.6, 0.3, 0.4), (0, sx * (D / 2 - 0.8), LEG - 0.4), "wood_plank", bevel=0.04, name="apron"))
    o = join(objs, "Table")
    floor_up(o)
    return o


def candle():
    """The thick candle of the reference: a wax pillar 0.5 round with drips, in a brass dish on a short foot."""
    objs = [prism(10, 0.42, 0.06, (0, 0, 0), "brass_dark", top=0.36, name="foot"),
            prism(10, 0.16, 0.22, (0, 0, 0.06), "brass_dark", top=0.12, name="stem"),
            prism(12, 0.5, 0.12, (0, 0, 0.28), "brass", top=0.56, name="dish"),
            prism(10, 0.27, 0.95, (0, 0, 0.4), "wax", top=0.25, name="wax")]
    rng = random.Random(9)
    for i in range(6):   # drips: thin bars down the pillar's side
        a = 2 * math.pi * i / 6 + rng.uniform(-0.2, 0.2)
        length = rng.uniform(0.25, 0.6)
        objs.append(box((0.07, 0.05, length), (0.27 * math.cos(a), 0.27 * math.sin(a), 1.35 - length / 2), "wax",
                        bevel=0.02, rot=(0, 0, a), name="drip"))
    objs.append(prism(6, 0.02, 0.1, (0, 0, 1.35), "iron", top=0.012, name="wick"))
    o = join(objs, "Candle")
    floor_up(o)
    return o


def wall_h(name, height, broken, seed):
    """A map cell's wall of bricks `height` tall on its tile (the diorama's far walls ~2 m, the cut-away near walls ~0.45 m)."""
    rng = random.Random(seed)
    objs = bricks(TILE, height, 0.9, rng, broken)
    for o in objs:
        o.data.transform(Matrix.Translation((0, 0, TILE_H)))
    objs.append(tile(0))
    o = join(objs, name)
    floor_up(o)
    return o


def pillar():
    """A square stone pillar 2.2 m tall with a chunky base and capital, on its tile."""
    objs = [tile(2),
            box((0.7, 0.7, 0.2), (0, 0, TILE_H + 0.1), "dungeon_stone", bevel=0.04, name="plinth"),
            box((0.5, 0.5, 1.7), (0, 0, TILE_H + 0.2 + 0.85), "dungeon_light", bevel=0.05, name="shaft"),
            box((0.72, 0.72, 0.22), (0, 0, TILE_H + 1.9 + 0.11), "dungeon_stone", bevel=0.04, name="capital")]
    o = join(objs, "Pillar")
    floor_up(o)
    return o


def rock(seed, size, name, material="dungeon_dark"):
    """A lumpy faceted rock: an icosphere with its vertices pushed in and out."""
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
    for v in bm.verts:
        v.co *= rng.uniform(0.75, 1.15)
    bmesh.ops.scale(bm, vec=size, verts=bm.verts)
    return make(bm, name, material)


def edge_rock(seed):
    """What hangs under one cell at the diorama's edge (after docs/art-refs/05-level-void.png): chunky stone blocks stacked
    downward, each layer smaller and shifted, 0.6-1.6 m deep. Its top is flush with the tiles' sole: z = 0 is its top."""
    rng = random.Random(seed)
    objs, z, w = [], 0.0, CELL
    layers = rng.randint(2, 4)
    for k in range(layers):
        h = rng.uniform(0.3, 0.45)
        for _ in range(rng.randint(1, 3)):
            bw, bd = rng.uniform(0.35, 0.6) * w / CELL, rng.uniform(0.35, 0.6) * w / CELL
            x = rng.uniform(-(w - bw) / 2, (w - bw) / 2)
            y = rng.uniform(-(w - bd) / 2, (w - bd) / 2)
            objs.append(box((bw, bd, h), (x, y, z - h / 2), "dungeon_stone" if k == 0 else "dungeon_dark", bevel=0.04,
                            rot=(0, 0, rng.uniform(-0.1, 0.1)), name="block"))
        if k == 0:
            objs.append(box((CELL * 0.98, CELL * 0.98, h * 0.8), (0, 0, -h * 0.4), "dungeon_stone", bevel=0.05, name="crust"))
        z -= h
        w *= 0.7
    return join(objs, "EdgeRock%d" % seed)


def banner():
    """A red cloth banner 1.1 m long with a ragged hem and a gear sigil, on a short iron rod (hang it on a wall's face)."""
    rng = random.Random(4)
    pts = [(-0.25, 0), (0.25, 0), (0.25, -0.9)] + [(0.25 - 0.1 * i, -0.9 - (0.12 if i % 2 else 0.0) - rng.uniform(0, 0.04)) for i in range(1, 5)] + [(-0.25, -0.9)]
    cloth = slab(pts, (0, 0, 1.15), (1, 0, 0), (0, 0, 1), (0, -1, 0), 0.025)
    cloth.data.materials.clear(); cloth.data.materials.append(mat("banner_red"))
    rod = box((0.64, 0.05, 0.05), (0, -0.01, 1.17), "iron", name="rod")
    sig = prism(8, 0.1, 0.02, (0, 0, 0), "sigil", name="sigil")
    sig.data.transform(Matrix.Translation((0, -0.03, 0.75)) @ Matrix.Rotation(math.pi / 2, 4, "X"))
    o = join([cloth, rod, sig], "Banner")
    floor_up(o)
    return o


def arch():
    """An open stone archway filling one cell of an inner wall: two jambs and a round arch of blocks, 1.5 m tall."""
    objs = []
    for sx in (-1, 1):
        for k in range(4):
            objs.append(box((0.24, 0.5, 0.24), (sx * 0.36, 0, TILE_H + 0.12 + k * 0.25), "dungeon_stone", bevel=0.03, name="jamb"))
    for k in range(7):
        a = math.pi * k / 6
        objs.append(box((0.22, 0.5, 0.18), (0.36 * math.cos(a), 0, TILE_H + 1.05 + 0.3 * math.sin(a)), "dungeon_light",
                        bevel=0.03, rot=(0, -(a - math.pi / 2), 0), name="arch"))
    objs.append(tile(3))
    o = join(objs, "Arch")
    floor_up(o)
    return o


def cone_rock(rng, depth):
    bm = bmesh.new()
    n = 7
    top = [bm.verts.new((0.5 * math.cos(2 * math.pi * i / n) * rng.uniform(0.85, 1.05), 0.5 * math.sin(2 * math.pi * i / n) * rng.uniform(0.85, 1.05), -0.35)) for i in range(n)]
    mid = [bm.verts.new((0.32 * math.cos(2 * math.pi * i / n + 0.3) * rng.uniform(0.7, 1.1), 0.32 * math.sin(2 * math.pi * i / n + 0.3) * rng.uniform(0.7, 1.1), -depth * 0.55)) for i in range(n)]
    tip = bm.verts.new((rng.uniform(-0.1, 0.1), rng.uniform(-0.1, 0.1), -depth))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((top[i], top[j], mid[j], mid[i]))
        bm.faces.new((mid[i], mid[j], tip))
    bm.faces.new(top[::-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make(bm, "cone", "dungeon_dark")


def brazier():
    """An iron fire bowl on three legs, 1.1 m, coals on top (Unity puts the flame and light at its top)."""
    objs = [prism(8, 0.32, 0.22, (0, 0, 0.8), "iron", top=0.42, name="bowl"),
            prism(8, 0.34, 0.06, (0, 0, 0.98), "rust", top=0.3, name="coals")]
    for k in range(3):
        a = 2 * math.pi * k / 3
        objs.append(box((0.07, 0.07, 0.9), (0.24 * math.cos(a), 0.24 * math.sin(a), 0.42), "iron", rot=(0.15 * math.sin(a), -0.15 * math.cos(a), 0), name="leg"))
    objs.append(prism(6, 0.12, 0.05, (0, 0, 0.55), "iron", name="ring"))
    o = join(objs, "Brazier")
    floor_up(o)
    return o


def planks():
    """A wooden floor cell: five planks 0.18 wide with gaps, a few shorter or lower, on two cross beams."""
    rng = random.Random(31)
    objs = [box((TILE, 0.12, 0.06), (0, sy * 0.3, 0.03), "wood_table", name="beam") for sy in (-1, 1)]
    for i in range(5):
        x = -0.38 + i * 0.19
        length = TILE - rng.uniform(0, 0.12)
        objs.append(box((0.17, length, 0.06), (x, rng.uniform(-0.03, 0.03), 0.06 + 0.03 - rng.uniform(0, 0.012)),
                        "wood_plank" if i % 2 else "plank_light", bevel=0.012, name="plank"))
    o = join(objs, "Planks")
    floor_up(o)
    return o


def tufts(rng, n, z, spread=0.4):
    """Low grass tufts: clusters of thin green spikes."""
    objs = []
    for _ in range(n):
        cx, cy = rng.uniform(-spread, spread), rng.uniform(-spread, spread)
        for k in range(rng.randint(3, 5)):
            h = rng.uniform(0.08, 0.16)
            sp = prism(3, 0.025, h, (0, 0, 0), rng.choice(["grass", "grass_dark"]), top=0.0, name="blade")
            sp.data.transform(Matrix.Translation((cx + rng.uniform(-0.05, 0.05), cy + rng.uniform(-0.05, 0.05), z))
                              @ Matrix.Rotation(rng.uniform(-0.4, 0.4), 4, "X") @ Matrix.Rotation(rng.uniform(-0.4, 0.4), 4, "Y"))
            objs.append(sp)
    return objs


def dirt(seed):
    """An earth cell: a lumpy slab of dirt with a mossy patch and grass tufts."""
    rng = random.Random(seed)
    objs = [box((TILE, TILE, 0.1), (0, 0, 0.05), "earth", bevel=0.03, name="dirt")]
    for _ in range(3):
        objs.append(box((rng.uniform(0.2, 0.4), rng.uniform(0.2, 0.4), 0.03), (rng.uniform(-0.25, 0.25), rng.uniform(-0.25, 0.25), 0.1),
                        rng.choice(["moss", "mud"]), bevel=0.01, rot=(0, 0, rng.uniform(0, 3)), name="patch"))
    objs += tufts(rng, rng.randint(2, 4), 0.1)
    o = join(objs, "Dirt%d" % seed)
    floor_up(o)
    return o


def plinth():
    """What a raised floor stands on: one cell of bricks 0.48 tall (one height step) with no tile on top; Unity stacks them
    under a higher floor and puts the floor piece on top."""
    rng = random.Random(42)
    o = join(bricks(TILE, 0.48, TILE, rng, 0.0, "dungeon_stone"), "Plinth")
    floor_up(o)
    return o


def raised():
    """A stone ledge one step up (0.5 m): a block of bricks with a tile on top; stand it where the floor rises."""
    rng = random.Random(41)
    objs = bricks(TILE, 0.48, TILE, rng, 0.0, "dungeon_stone")
    t = tile(2)
    t.data.transform(Matrix.Translation((0, 0, 0.48)))
    objs.append(t)
    o = join(objs, "Raised")
    floor_up(o)
    return o


def stairs():
    """Three steps up across one cell, rising 0.5 m toward +Y (Blender), sides closed."""
    objs = []
    for k in range(3):
        h = 0.12 + 0.16 * (k + 1) - 0.12
        objs.append(box((TILE, TILE / 3, 0.16 * (k + 1) + 0.12), (0, -TILE / 2 + TILE / 6 + k * TILE / 3, (0.16 * (k + 1) + 0.12) / 2),
                        "dungeon_light" if k % 2 else "dungeon_stone", bevel=0.025, name="step"))
    o = join(objs, "Stairs")
    floor_up(o)
    return o


def bridge():
    """A plank bridge over a gap: planks across two long beams and rope posts at the corners; nothing under it."""
    rng = random.Random(51)
    objs = [box((0.12, TILE, 0.1), (sx * 0.35, 0, 0.05), "wood_table", name="beam") for sx in (-1, 1)]
    for i in range(6):
        objs.append(box((TILE * 0.9, 0.13, 0.05), (rng.uniform(-0.02, 0.02), -0.4 + i * 0.16, 0.12), "wood_plank", bevel=0.01,
                        rot=(0, 0, rng.uniform(-0.05, 0.05)), name="plank"))
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(box((0.07, 0.07, 0.35), (sx * 0.42, sy * 0.45, 0.25), "wood_table", name="post"))
    o = join(objs, "Bridge")
    floor_up(o)
    return o


def crate():
    objs = [box((0.5, 0.5, 0.5), (0, 0, 0.25), "wood_plank", bevel=0.02, name="crate")]
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(box((0.07, 0.07, 0.52), (sx * 0.22, sy * 0.22, 0.26), "wood_table", name="edge"))
    objs.append(box((0.52, 0.06, 0.06), (0, -0.25, 0.25), "wood_table", rot=(0, 0.78, 0), name="cross"))
    o = join(objs, "Crate")
    floor_up(o)
    return o


def barrel():
    objs = [prism(10, 0.22, 0.3, (0, 0, 0), "wood_plank", top=0.26, name="low"),
            prism(10, 0.26, 0.3, (0, 0, 0.3), "wood_plank", top=0.22, name="high"),
            prism(10, 0.23, 0.04, (0, 0, 0.07), "iron", top=0.235, name="band"),
            prism(10, 0.235, 0.04, (0, 0, 0.49), "iron", top=0.225, name="band2")]
    o = join(objs, "Barrel")
    floor_up(o)
    return o


def bush(seed):
    rng = random.Random(seed)
    objs = [rock(rng.randint(0, 99), (rng.uniform(0.15, 0.25), rng.uniform(0.15, 0.25), rng.uniform(0.12, 0.2)), "leaf", rng.choice(["grass", "grass_dark", "moss"]))
            for _ in range(4)]
    for o in objs:
        o.data.transform(Matrix.Translation((rng.uniform(-0.15, 0.15), rng.uniform(-0.15, 0.15), rng.uniform(0.1, 0.2))))
    o = join(objs, "Bush%d" % seed)
    floor_up(o)
    return o


def rubble():
    rng = random.Random(61)
    objs = [box((rng.uniform(0.1, 0.22), rng.uniform(0.1, 0.2), rng.uniform(0.07, 0.14)), (rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), 0.05),
                "dungeon_stone", bevel=0.02, rot=(rng.random() * 0.5, rng.random() * 0.5, rng.random() * 3), name="stone") for _ in range(7)]
    o = join(objs, "Rubble")
    floor_up(o)
    return o


TORCH_TIP = (0.0, -0.34, 0.62)   # where the flame sits, in the torch's own space (Unity and level.py put it there)


def torch():
    """A wall torch: an iron plate on the wall's face (y = 0) with a bracket ring out at 0.34 m holding a wooden torch
    0.6 m long, its head wrapped in pitch-soaked rags under a little iron basket; the flame goes at TORCH_TIP.
    Origin at the plate's centre on the wall face; hang it ~1.3 m over the floor."""
    objs = [box((0.18, 0.06, 0.34), (0, -0.03, 0), "iron", bevel=0.01, name="plate"),
            box((0.05, 0.3, 0.05), (0, -0.18, 0.04), "iron", name="arm"),
            prism(8, 0.07, 0.04, (0, -0.34, 0.02), "iron", top=0.07, name="ring"),
            prism(6, 0.035, 0.5, (0, -0.34, -0.12), "wood_table", top=0.045, name="stick"),
            prism(7, 0.065, 0.14, (0, -0.34, 0.36), "rust", top=0.075, name="rags"),
            prism(7, 0.09, 0.1, (0, -0.34, 0.48), "iron", top=0.11, name="basket")]
    return join(objs, "Torch")


def bones():
    """A pile of bones and a skull on the floor."""
    rng = random.Random(71)
    objs = []
    for _ in range(6):
        b = box((rng.uniform(0.2, 0.32), 0.035, 0.035), (rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), 0.03), "bone", bevel=0.01,
                rot=(0, rng.uniform(-0.2, 0.2), rng.uniform(0, 3.1)), name="bone")
        objs.append(b)
        for sx in (-1, 1):
            objs.append(rock(rng.randint(0, 99), (0.03, 0.03, 0.03), "knob", "bone"))
            objs[-1].data.transform(Matrix.Translation(b.data.vertices[0].co * 0 + Vector((0, 0, 0))))
    skull = rock(5, (0.11, 0.13, 0.1), "skull", "bone")
    skull.data.transform(Matrix.Translation((0.12, -0.1, 0.1)))
    objs.append(skull)
    for sx in (-1, 1):
        e = box((0.035, 0.02, 0.03), (0.12 + sx * 0.04, -0.225, 0.11), "shadow_face", name="eye")
        objs.append(e)
    o = join(objs, "Bones")
    floor_up(o)
    return o


def puddle_tile():
    """A dark stone tile with a puddle and moss creeping in from one edge."""
    rng = random.Random(81)
    t = tile(1)
    objs = [t, prism(9, 0.24, 0.01, (0.1, 0.05, TILE_H + 0.002), "puddle", rot=0.4, name="puddle")]   # a round-ish pool, not a slot
    objs[-1].data.transform(Matrix.Translation((0.1, 0.05, 0)) @ Matrix.Diagonal((1.3, 0.85, 1, 1)) @ Matrix.Translation((-0.1, -0.05, 0)))
    for _ in range(3):
        objs.append(box((rng.uniform(0.15, 0.3), rng.uniform(0.08, 0.15), 0.015), (rng.uniform(-0.4, -0.2), rng.uniform(-0.35, 0.35), TILE_H + 0.006),
                        "moss", rot=(0, 0, rng.uniform(0, 3)), name="moss"))
    o = join(objs, "Puddle")
    floor_up(o)
    return o


def chains():
    """Chains hanging down a wall's face from an iron ring: rings of thin boxes alternating flat and edge-on."""
    objs = [box((0.16, 0.05, 0.06), (0, 0, 0), "iron", name="mount")]
    for k in range(7):
        z = -0.08 - k * 0.1
        ring = box((0.07, 0.015, 0.11), (0, -0.04, z), "iron", rot=(0, 0, (math.pi / 2) * (k % 2)), name="link")
        objs.append(ring)
    return join(objs, "Chains")


WALL_T = 0.5   # wall thickness: walls run along the cell's centre line, the floor shows on both sides


def masonry(x0, x1, height, rng, ragged, depth=WALL_T):
    """Brick facing over a dark mortar core from x0 to x1 (Blender x), `depth` thick, about `height` tall: courses 0.17
    high of bricks 0.18-0.32 wide with 2.5 cm joints where the core shows through, on both faces; the top in columns
    ~0.25 wide whose heights drop by up to `ragged`, each column capped with a chunky stone."""
    objs = []
    n = max(1, round((x1 - x0) / 0.25))
    cw = (x1 - x0) / n
    for i in range(n):
        a, b = x0 + i * cw, x0 + (i + 1) * cw
        top = height - (rng.uniform(0.0, ragged) if ragged else rng.uniform(0.0, 0.05))
        objs.append(box((cw, depth - 0.06, top), ((a + b) / 2, 0, top / 2), "dungeon_dark", name="core"))
        for side in (-1, 1):
            z, course = 0.0, 0
            while z + 0.17 <= top + 1e-6:
                x = a - (cw * 0.5 if (course + i) % 2 else 0.0)
                while x < b - 0.04:
                    w = rng.uniform(0.18, 0.32)
                    u0, u1 = max(x, a), min(x + w, b)
                    if u1 - u0 > 0.06:
                        objs.append(box((u1 - u0 - 0.025, 0.06, 0.145), ((u0 + u1) / 2, side * (depth / 2 - 0.03 + rng.uniform(-0.008, 0.008)), z + 0.085),
                                        "dungeon_light" if rng.random() < 0.18 else "dungeon_stone", name="brick"))
                    x += w
                z += 0.17
                course += 1
        objs.append(box((cw + 0.02, depth + 0.04, 0.11), ((a + b) / 2 + rng.uniform(-0.01, 0.01), 0, top + 0.04), "dungeon_light",
                        bevel=0.02, rot=(rng.uniform(-0.04, 0.04), rng.uniform(-0.04, 0.04), rng.uniform(-0.05, 0.05)), name="cap"))
    return objs


def wall_half(name, height, ragged, seed):
    """Half a cell of wall, from the cell's centre (x = 0) out to its edge (x = +0.5). Unity puts one toward every wall
    neighbour of a wall cell, on top of a post, so runs, corners, T-joins and ends all join up."""
    o = join(masonry(0.0, CELL / 2, height, random.Random(seed), ragged), name)
    return o


def wall_post(name, height, seed):
    """The square column at a wall cell's centre that the halves meet at; a little taller, with a bigger cap."""
    rng = random.Random(seed)
    objs = masonry(-WALL_T / 2 - 0.02, WALL_T / 2 + 0.02, height + 0.06, rng, 0.0, depth=WALL_T + 0.04)
    return join(objs, name)


def mass(name, height):
    """A wall cell as solid rock: a block exactly one cell square (so neighbours merge without a seam) and `height` tall,
    its top dark (the light stays on the floor, where the play is), its sides plain; Unity adds a Face on every side that
    looks onto floor."""
    rng = random.Random(len(name) + int(height * 10))
    objs = [box((CELL, CELL, height), (0, 0, height / 2), "wall_trim", name="core")]
    for _ in range(3):   # a few loose stones and cracks on the dark top
        objs.append(box((rng.uniform(0.15, 0.3), rng.uniform(0.15, 0.3), 0.04), (rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), height + 0.02),
                        "wall_top", rot=(0, 0, rng.uniform(0, 3)), name="stone"))
    top = box((CELL, CELL, 0.02), (0, 0, height - 0.005), "wall_top", name="top")
    objs.append(top)
    return join(objs, name)


def zigzag(z):
    """A carved band across a face at height z: a flat strip with a row of triangles pointing alternately up and down."""
    objs = [box((CELL, 0.1, 0.22), (0, -0.07, z), "wall_trim", name="band")]
    n = 6
    for k in range(n):
        x = -CELL / 2 + CELL / n * (k + 0.5)
        up = k % 2 == 0
        tri = slab([(-0.08, -0.08 if up else 0.08), (0.08, -0.08 if up else 0.08), (0, 0.08 if up else -0.08)],
                   (x, -0.12, z), (1, 0, 0), (0, 0, 1), (0, -1, 0), 0.03)
        tri.data.materials.clear(); tri.data.materials.append(mat("wall_face_light"))
        objs.append(tri)
    return objs


def stone_mat(rng, z=1.0, height=3.0):
    """A block's colour: four stone tones mixed, darker toward the floor (damp and grime in the lowest courses)."""
    if z < 0.5 and rng.random() < 0.6:
        return "wall_grime"
    r = rng.random()
    return "wall_face_light" if r < 0.2 else "wall_face_dark" if r < 0.42 else "wall_face_warm" if r < 0.6 else "wall_face"


def stone(size, at, rng, material, rot=(0, 0, 0), name="stone", rough=0.018):
    """A hand-cut block, not a toy brick: a chamfered box (chamfer 1.5-4 cm, different on every block) whose corners are
    each pushed a little off square, so no two blocks match and their faces are not quite flat."""
    o = box(size, at, material, bevel=rng.uniform(0.015, 0.04), segs=1, rot=rot, name=name)
    centre = Vector(at)
    for v in o.data.vertices:
        d = v.co - centre
        v.co += Vector((rng.uniform(-rough, rough), rng.uniform(-rough, rough) * 0.6, rng.uniform(-rough, rough)))
        if d.length > 1e-6:
            v.co += d.normalized() * rng.uniform(-rough * 0.5, rough * 0.3)
    return o


def face(name, height, seed, damage=0.0, ragged=0.0):
    """The face of a wall cell toward the floor: rough hand-cut blocks in courses of different heights (0.3-0.5 m) with
    dark joints, four stone tones mixed and grimier near the floor, a plinth along the foot, a carved zigzag band, a
    cornice along the top. `damage` knocks out that share of blocks (the dark core shows through) and drops a few of them
    at the foot; `ragged` breaks the top away in steps down to that depth toward +X, with no cornice over the break.
    One cell's side (1 m wide), its back on y = 0, its front toward -Y (Blender)."""
    rng = random.Random(seed)
    objs = [stone((CELL, 0.1, 0.22), (0, -0.05, 0.11), rng, "wall_trim", name="plinth", rough=0.01)]
    z, course = 0.22, 0
    top = height - 0.16
    fallen = 0
    while z < top - 0.12:
        h = min(rng.uniform(0.3, 0.5), top - z)
        x = -CELL / 2 - rng.uniform(0.12, 0.3) * (course % 2)
        while x < CELL / 2 - 0.05:
            w = rng.uniform(0.3, 0.62)
            u0, u1 = max(x, -CELL / 2), min(x + w, CELL / 2)
            cut = top - ragged * ((u0 + u1) / 2 + CELL / 2) / CELL   # the broken top falls away toward +X
            if u1 - u0 > 0.1 and z + h * 0.5 < cut:
                if rng.random() < damage:
                    fallen += 1
                else:
                    objs.append(stone((u1 - u0 - 0.03, 0.06 + rng.uniform(0, 0.03), h - 0.03), ((u0 + u1) / 2, -0.035 - rng.uniform(0, 0.015), z + h / 2),
                                      rng, stone_mat(rng, z, height), rot=(0, rng.uniform(-0.02, 0.02), 0), name="block"))
            x += w
        z += h
        course += 1
    if not ragged:
        objs.append(stone((CELL, 0.14, 0.16), (0, -0.06, height - 0.08), rng, "wall_trim", name="cornice", rough=0.012))
    for _ in range(min(fallen, 5) + (3 if ragged else 0)):   # what fell out lies at the foot
        sz = rng.uniform(0.16, 0.3)
        objs.append(stone((sz, sz * 0.8, sz * 0.7), (rng.uniform(-0.4, 0.4), -0.25 - rng.uniform(0, 0.3), sz * 0.3), rng, stone_mat(rng),
                          rot=(rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), rng.uniform(0, 3)), name="fallen"))
    objs += zigzag(height * 0.34)
    return join(objs, name)


def stairs_tall():
    """Six steps up across one cell, rising 0.96 m (two plinths, one height level) toward +Y (Blender), sides closed in brick."""
    objs = []
    n = 6
    for k in range(n):
        h = 0.12 + 0.96 * (k + 1) / n
        objs.append(box((TILE, TILE / n, h), (0, -TILE / 2 + TILE / n * (k + 0.5), h / 2),
                        "dungeon_light" if k % 2 else "dungeon_stone", bevel=0.015, name="step"))
    o = join(objs, "StairsTall")
    floor_up(o)
    return o


def inner_door(name, locked):
    """A door in a wall cell between two zones: two leaves of upright planks, each crossed by an X of darker braces, with
    warm light glowing through the gaps between the planks; iron studs at the brace ends; set back 0.15 m in a thick
    square frame of big chamfered stone blocks (two jamb stacks and a lintel), 1.9 m like the wall masses. `locked` adds
    two iron straps across both leaves and a big brass padlock where they meet."""
    objs = []
    for sx in (-1, 1):   # jambs: stacked big blocks
        for k in range(4):
            objs.append(box((0.22, 0.8, 0.45), (sx * 0.39, 0, 0.23 + k * 0.46), "wall_face_light" if k % 2 else "wall_face", bevel=0.035, name="jamb"))
    objs.append(box((CELL, 0.8, 0.34), (0, 0, 1.75), "wall_face_light", bevel=0.035, name="lintel"))
    objs.append(box((CELL, CELL, 0.02), (0, 0, 1.93), "wall_top", name="top"))
    objs.append(box((0.56, 0.03, 1.56), (0, 0, 0.78), "door_glow", name="glow"))   # the light between the two plank skins
    for lx in (-0.14, 0.14):   # two leaves, planked on both faces so it reads as a door from either side
        for p in range(3):
            for yy in (-0.045, 0.045):
                objs.append(box((0.085, 0.05, 1.54), (lx - 0.09 + p * 0.09, yy, 0.78), "door_wood", bevel=0.008, name="plank"))
        for a in (1, -1):
            objs.append(box((0.05, 0.1, 1.6), (lx, -0.07, 0.78), "door_brace", rot=(0, a * 0.17, 0), name="brace"))
        for z in (0.12, 1.44):
            objs.append(box((0.27, 0.1, 0.07), (lx, -0.07, z), "door_brace", name="rail"))
        for (dx, z) in ((-0.1, 0.12), (0.1, 0.12), (-0.1, 1.44), (0.1, 1.44)):
            objs.append(box((0.03, 0.12, 0.03), (lx + dx, -0.09, z), "iron", name="stud"))
    if locked:
        for z in (0.5, 1.05):
            objs.append(box((0.6, 0.12, 0.08), (0, -0.1, z), "iron", name="strap"))
        objs.append(box((0.2, 0.14, 0.18), (0, -0.16, 0.78), "brass", bevel=0.02, name="padlock"))
        sh = prism(8, 0.07, 0.05, (0, 0, 0), "brass_dark", name="shackle")
        sh.data.transform(Matrix.Translation((0, -0.16, 0.9)) @ Matrix.Rotation(math.pi / 2, 4, "X"))
        objs.append(sh)
    o = join(objs, name)
    floor_up(o)
    return o


def key():
    """A big brass key lying on the floor (0.5 m long, a pickup)."""
    objs = [prism(10, 0.1, 0.03, (0, 0.18, 0), "brass", name="bow"),
            box((0.05, 0.36, 0.03), (0, -0.04, 0.015), "brass", name="shaft"),
            box((0.12, 0.05, 0.03), (0.05, -0.2, 0.015), "brass", name="bit1"),
            box((0.08, 0.04, 0.03), (0.04, -0.13, 0.015), "brass", name="bit2")]
    hole = prism(10, 0.05, 0.03, (0, 0.18, 0.002), "brass_dark", name="hole")
    objs.append(hole)
    o = join(objs, "Key")
    floor_up(o)
    return o


WALL_H = 3.2   # the dungeon's walls: about three times a figure (Demeo's scale), floors one level apart are 0.96 m


def face_niche(name, height, seed):
    """A wall face with a blind arch: the big-block face with a tall recessed niche (dark) under a round arch of voussoirs,
    a carved panel and a skull on a little shelf in it; breaks up long walls the way Demeo's carved panels do."""
    rng = random.Random(seed)
    objs = [box((CELL, 0.1, 0.22), (0, -0.05, 0.11), "wall_trim", bevel=0.02, name="plinth")]
    for sx in (-1, 1):   # side piers of big blocks
        z = 0.22
        while z < height - 0.3:
            h = min(rng.uniform(0.38, 0.5), height - 0.16 - z)
            objs.append(box((0.24, 0.08, h - 0.03), (sx * 0.38, -0.04, z + h / 2), "wall_face", bevel=0.015, name="pier"))
            z += h
    objs.append(box((0.52, 0.03, 1.9), (0, -0.015, 0.22 + 0.95), "wall_top", name="niche"))
    for k in range(7):
        a = math.pi * k / 6
        objs.append(box((0.16, 0.1, 0.14), (0.27 * math.cos(a), -0.05, 2.12 + 0.27 * math.sin(a)), "wall_face_light",
                        bevel=0.015, rot=(0, -(a - math.pi / 2), 0), name="voussoir"))
    z = 2.5
    while z < height - 0.3:
        h = min(0.4, height - 0.16 - z)
        objs.append(box((0.5, 0.08, h - 0.03), (0, -0.04, z + h / 2), "wall_face", bevel=0.015, name="block"))
        z += h
    objs.append(box((0.4, 0.14, 0.05), (0, -0.07, 0.9), "wall_trim", name="shelf"))
    skull = rock(9, (0.08, 0.07, 0.07), "skull", "bone")
    skull.data.transform(Matrix.Translation((0.0, -0.08, 0.98)))
    objs.append(skull)
    objs.append(box((CELL, 0.14, 0.16), (0, -0.06, height - 0.08), "wall_trim", bevel=0.02, name="cornice"))
    return join(objs, name)


def tower():
    """A tower on a wall cell, taller than the walls (4.6 m): a square shaft of big blocks with a jutting crenellated top."""
    rng = random.Random(77)
    H = WALL_H + 1.4
    objs = [box((CELL, CELL, H - 0.4), (0, 0, (H - 0.4) / 2), "wall_trim", name="core")]
    for side in range(4):
        rot = Matrix.Rotation(math.pi / 2 * side, 4, "Z")
        z = 0.0
        while z < H - 0.8:
            h = min(rng.uniform(0.4, 0.55), H - 0.4 - z)
            x = -0.5
            while x < 0.48:
                w = rng.uniform(0.35, 0.55)
                u0, u1 = x, min(x + w, 0.5)
                b = box((u1 - u0 - 0.03, 0.06, h - 0.03), ((u0 + u1) / 2, -0.52, z + h / 2), "wall_face" if rng.random() > 0.2 else "wall_face_light", name="block")
                b.data.transform(rot)
                objs.append(b)
                x += w
            z += h
    objs.append(box((1.24, 1.24, 0.25), (0, 0, H - 0.4 + 0.12), "wall_face_light", bevel=0.03, name="corbel"))
    for i in range(4):
        for j in range(4):
            if i in (0, 3) or j in (0, 3):
                if (i + j) % 2 == 0:
                    objs.append(box((0.26, 0.26, 0.3), (-0.45 + i * 0.3, -0.45 + j * 0.3, H - 0.15 + 0.13), "wall_face", bevel=0.02, name="merlon"))
    objs.append(box((1.0, 1.0, 0.02), (0, 0, H - 0.14), "wall_top", name="roof"))
    return join(objs, "Tower")


def cobweb():
    """A cobweb across a wall's inner corner: a fan of thin threads (flat, both faces)."""
    objs = []
    for k in range(5):
        a = math.pi / 2 * k / 4
        objs.append(box((0.6, 0.008, 0.008), (0.3 * math.cos(a), 0.3 * math.sin(a), 0), "bone", rot=(0, 0, a), name="thread"))
    for r in (0.18, 0.34, 0.5):
        for k in range(4):
            a0, a1 = math.pi / 2 * k / 4, math.pi / 2 * (k + 1) / 4
            p, q = Vector((r * math.cos(a0), r * math.sin(a0))), Vector((r * math.cos(a1), r * math.sin(a1)))
            m = (p + q) / 2
            objs.append(box(((q - p).length, 0.008, 0.008), (m.x, m.y, 0), "bone", rot=(0, 0, math.atan2(q.y - p.y, q.x - p.x)), name="ring"))
    return join(objs, "Cobweb")


def candles():
    """Three candles of different heights in a puddle of wax, for shelves and floors."""
    objs = [prism(9, 0.16, 0.015, (0, 0, 0), "wax", top=0.15, name="pool")]
    for (x, y, h) in ((0, 0, 0.22), (0.08, 0.05, 0.14), (-0.06, 0.07, 0.1)):
        objs.append(prism(7, 0.03, h, (x, y, 0.015), "wax", top=0.028, name="candle"))
        objs.append(prism(4, 0.004, 0.03, (x, y, 0.015 + h), "iron", name="wick"))
    o = join(objs, "Candles")
    floor_up(o)
    return o


def gold():
    """A small heap of gold coins."""
    rng = random.Random(91)
    objs = [prism(8, 0.06, 0.012, (rng.uniform(-0.15, 0.15), rng.uniform(-0.15, 0.15), rng.uniform(0, 0.06)), "gold", name="coin") for _ in range(22)]
    objs.append(prism(9, 0.18, 0.06, (0, 0, 0), "gold", top=0.06, name="heap"))
    o = join(objs, "Gold")
    floor_up(o)
    return o


def lock_icon():
    """The floating LOCKED marker over a locked door: a big padlock, 0.6 m, facing -Y."""
    objs = [box((0.5, 0.18, 0.4), (0, 0, 0.2), "brass", bevel=0.04, name="body"),
            box((0.08, 0.2, 0.12), (0, -0.02, 0.2), "brass_dark", name="keyhole")]
    for sx in (-1, 1):
        objs.append(box((0.07, 0.07, 0.25), (sx * 0.16, 0, 0.52), "iron_edge", name="leg"))
    objs.append(box((0.4, 0.07, 0.07), (0, 0, 0.63), "iron_edge", name="arc"))
    return join(objs, "LockIcon")


def merlons(seed, broken=0.12):
    """One open edge of a wall's top (along -Y): a strip of lighter coping jutting past the face, and on it four rough
    blocks of different widths, alternately tall (0.24-0.34) and low (0.1-0.15); `broken` is the share knocked down to a
    stump or gone. Unity and level.py put one on each edge of a wall cell that looks onto floor or void."""
    rng = random.Random(seed)
    objs = [stone((CELL, 0.42, 0.12), (0, -CELL / 2 + 0.15, 0.06), rng, "coping", name="coping", rough=0.012)]
    x = -CELL / 2
    k = 0
    while x < CELL / 2 - 0.08:
        w = min(rng.uniform(0.2, 0.3), CELL / 2 - x)
        tall = k % 2 == 0
        h = rng.uniform(0.24, 0.34) if tall else rng.uniform(0.1, 0.15)
        r = rng.random()
        if r < broken * 0.5:
            pass                                    # gone
        else:
            if r < broken:
                h *= 0.35                           # a stump
            objs.append(stone((w - 0.03, 0.24, h), (x + w / 2, -CELL / 2 + 0.12, 0.12 + h / 2), rng, stone_mat(rng) if tall else "wall_face_dark", name="merlon"))
        x += w
        k += 1
    return join(objs, "Merlons%d" % seed)


def half_wall(name, height, seed):
    """A wall cell broken down to about `height`: rough blocks laid across the whole cell in courses, each block's top at
    its own height (the top is ragged, a few blocks higher at one end), fallen blocks round the foot. Faced on every side,
    so it stands alone; the floor beyond shows over it."""
    rng = random.Random(seed)
    objs = []
    z = 0.0
    while z < height - 0.15:
        h = rng.uniform(0.3, 0.45)
        for yy in (-0.25, 0.25):
            x = -CELL / 2 - rng.uniform(0, 0.25)
            while x < CELL / 2 - 0.05:
                w = rng.uniform(0.3, 0.55)
                u0, u1 = max(x, -CELL / 2), min(x + w, CELL / 2)
                limit = height + 0.35 * math.sin((u0 + u1) * 2.3 + seed) - rng.uniform(0, 0.25)
                if u1 - u0 > 0.1 and z + h * 0.6 < limit:
                    objs.append(stone((u1 - u0 - 0.03, 0.47, h - 0.03), ((u0 + u1) / 2, yy + rng.uniform(-0.015, 0.015), z + h / 2), rng,
                                      stone_mat(rng, z, height), rot=(0, 0, rng.uniform(-0.03, 0.03)), name="block"))
                x += w
        z += h
    for _ in range(6):
        sz = rng.uniform(0.18, 0.32)
        a, r = rng.uniform(0, 2 * math.pi), rng.uniform(0.5, 0.8)
        objs.append(stone((sz, sz * 0.9, sz * 0.7), (r * math.cos(a), r * math.sin(a), sz * 0.3), rng, stone_mat(rng),
                          rot=(rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), rng.uniform(0, 3)), name="fallen"))
    o = join(objs, name)
    floor_up(o)
    return o


def ruin(name, height, seed):
    """A wall cell that has caved in: courses of big blocks (0.4 m) laid across the whole cell, each course shorter than the
    one below so the top breaks away in steps from `height` at -X down toward +X, the last blocks askew, and the fallen
    blocks lying at its foot on the +X side and in front, spilling past the cell. Stands on the floor."""
    rng = random.Random(seed)
    objs = []
    n = max(2, round(height / 0.4))
    for k in range(n):
        z = k * 0.4
        length = CELL - k * (0.8 / n) + rng.uniform(-0.08, 0.05)
        x = -CELL / 2
        while x < -CELL / 2 + length - 0.12:
            w = min(rng.uniform(0.32, 0.5), -CELL / 2 + length - x)
            for yy in (-0.25, 0.25):
                last = x + w >= -CELL / 2 + length - 0.12
                objs.append(stone((w - 0.03, 0.47, 0.37), (x + w / 2, yy + rng.uniform(-0.02, 0.02), z + 0.2), rng, stone_mat(rng, z),
                                rot=((rng.uniform(-0.12, 0.12), rng.uniform(-0.15, 0.15), rng.uniform(-0.12, 0.12)) if last and k == n - 1 else (0, 0, rng.uniform(-0.03, 0.03))),
                                name="block"))
            x += w
    for _ in range(8):
        sz = rng.uniform(0.2, 0.36)
        objs.append(stone((sz, sz * rng.uniform(0.8, 1.2), sz * 0.8), (rng.uniform(0.2, 0.85), rng.uniform(-0.75, 0.45), sz * 0.35), rng, stone_mat(rng),
                        rot=(rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), rng.uniform(0, 3)), name="fallen"))
    o = join(objs, name)
    floor_up(o)
    return o


def rubble_pile():
    """A heap of fallen wall blocks on the floor, 0.6 m high, filling most of a cell."""
    rng = random.Random(97)
    objs = []
    for k in range(14):
        layer = k // 6
        sz = rng.uniform(0.18, 0.32) * (1 - layer * 0.15)
        objs.append(box((sz, sz * rng.uniform(0.7, 1.3), sz * 0.75), (rng.uniform(-0.35, 0.35) * (1 - layer * 0.35), rng.uniform(-0.35, 0.35) * (1 - layer * 0.35), 0.1 + layer * 0.18),
                        "wall_face_light" if rng.random() < 0.3 else "wall_face", bevel=0.025, rot=(rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), rng.uniform(0, 3)), name="block"))
    o = join(objs, "RubblePile")
    floor_up(o)
    return o


PARTS = {
    "Tile0": lambda: tile(0), "Tile1": lambda: tile(1), "Tile2": lambda: tile(2), "Tile3": lambda: tile(3),
    "Wall": lambda: wall("Wall", 0.15), "WallBroken": lambda: wall("WallBroken", 0.6),
    "Door": door, "Table": table, "Candle": candle,
    "WallTall": lambda: wall_h("WallTall", 2.0, 0.2, 11), "WallTallBroken": lambda: wall_h("WallTallBroken", 1.7, 0.7, 12),
    "WallLow": lambda: wall_h("WallLow", 0.48, 0.3, 13), "Pillar": pillar, "Brazier": brazier,
    "EdgeRock1": lambda: edge_rock(1), "EdgeRock2": lambda: edge_rock(2), "EdgeRock3": lambda: edge_rock(3),
    "Banner": banner, "Arch": arch,
    "Planks": planks, "Dirt1": lambda: dirt(1), "Dirt2": lambda: dirt(2), "Raised": raised, "Plinth": plinth, "StairsTall": stairs_tall,
    "InnerDoor": lambda: inner_door("InnerDoor", False), "LockedDoor": lambda: inner_door("LockedDoor", True), "Key": key, "Stairs": stairs, "Bridge": bridge,
    "HalfTall": lambda: wall_half("HalfTall", 2.0, 0.08, 101), "HalfTallBroken": lambda: wall_half("HalfTallBroken", 1.9, 0.9, 102),
    "HalfMid": lambda: wall_half("HalfMid", 0.95, 0.1, 103), "HalfMidBroken": lambda: wall_half("HalfMidBroken", 0.9, 0.45, 104),
    "HalfLow": lambda: wall_half("HalfLow", 0.5, 0.06, 105),
    "PostTall": lambda: wall_post("PostTall", 2.0, 111), "PostMid": lambda: wall_post("PostMid", 0.95, 112), "PostLow": lambda: wall_post("PostLow", 0.5, 113),
    "MassTall": lambda: mass("MassTall", 1.9), "MassLow": lambda: mass("MassLow", 0.7),
    "FaceTall1": lambda: face("FaceTall1", 1.9, 201), "FaceTall2": lambda: face("FaceTall2", 1.9, 202), "FaceLow": lambda: face("FaceLow", 0.7, 203),
    "MassWall": lambda: mass("MassWall", WALL_H), "FaceWall1": lambda: face("FaceWall1", WALL_H, 211), "FaceWall2": lambda: face("FaceWall2", WALL_H, 212),
    "FaceNiche": lambda: face_niche("FaceNiche", WALL_H, 213), "Tower": tower, "Cobweb": cobweb, "Candles": candles, "Gold": gold, "LockIcon": lock_icon,
    "Merlons1": lambda: merlons(1), "Merlons2": lambda: merlons(2), "Merlons3": lambda: merlons(3),
    "MerlonsBroken1": lambda: merlons(11, 0.6), "MerlonsBroken2": lambda: merlons(12, 0.75),
    "HalfWall1": lambda: half_wall("HalfWall1", 1.2, 401), "HalfWall2": lambda: half_wall("HalfWall2", 1.7, 402),
    "FaceBroken1": lambda: face("FaceBroken1", WALL_H, 221, damage=0.22), "FaceBroken2": lambda: face("FaceBroken2", WALL_H, 222, damage=0.12, ragged=1.4),
    "Ruin1": lambda: ruin("Ruin1", 2.2, 301), "Ruin2": lambda: ruin("Ruin2", 1.4, 302), "RubblePile": rubble_pile,
    "Torch": torch, "Bones": bones, "Puddle": puddle_tile, "Chains": chains,
    "Crate": crate, "Barrel": barrel, "Bush1": lambda: bush(1), "Bush2": lambda: bush(2), "Rubble": rubble,
    "FloatRock1": lambda: rock(21, (0.35, 0.3, 0.28), "FloatRock1"), "FloatRock2": lambda: rock(22, (0.6, 0.45, 0.4), "FloatRock2"),
}


# ---------------------------------------------------------------- pipeline

def export(o, path):
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, mesh_smooth_type="FACE",
                             colors_type="SRGB", apply_scale_options="FBX_SCALE_UNITS", add_leaf_bones=False, bake_anim=False)


def render(o, path):
    """A quick look: workbench, vertex colours, a 3/4 camera framing the part."""
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.color_type = "VERTEX"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.show_cavity = True
    scene.render.resolution_x, scene.render.resolution_y = 640, 480
    size = max(o.dimensions) or 1.0
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    bb = [o.matrix_world @ Vector(c) for c in o.bound_box]
    centre = sum(bb, Vector()) / 8
    cam.location = centre + Vector((size * 1.0, -size * 1.9, size * 0.8))
    cam.rotation_euler = (centre - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)


def main():
    opt = cli()
    names = opt["only"].split(",") if opt["only"] else list(PARTS)
    os.makedirs(OUT, exist_ok=True)
    for name in names:
        reset()
        o = PARTS[name]()
        ink_paint.finish(o, PALETTE)
        tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
        export(o, os.path.join(OUT, name + ".fbx"))
        if opt["renders"]:
            os.makedirs(opt["renders"], exist_ok=True)
            render(o, os.path.join(opt["renders"], name + ".png"))
        print(json.dumps({"part": name, "tris": tris, "size": [round(v, 2) for v in o.dimensions], "ok": tris <= MAX_TRIS}))


if __name__ == "__main__":
    main()
