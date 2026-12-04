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
from board import box, prism, make, cut, join, chip, mat, reset, wedge, slab, dome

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


# ---------------------------------------------------------------- the battle halls (hall1..hall4)

def flat(outline, at, material, thick=0.03, axis="z"):
    """A flat cut-out: the (u, v) outline laid on the floor (axis z, up) or stood upright facing the player (axis y, -Y)."""
    o = slab(outline, at, (1, 0, 0), (0, 1, 0) if axis == "z" else (0, 0, 1), (0, 0, 1) if axis == "z" else (0, -1, 0), thick)
    o.data.materials.clear(); o.data.materials.append(mat(material))
    return o


def move(o, at=(0, 0, 0), rot=(0, 0, 0), k=1.0):
    from mathutils import Euler
    o.data.transform(Matrix.Translation(at) @ Euler(rot).to_matrix().to_4x4() @ Matrix.Scale(k, 4))
    return o


def lathe(profile, material, n=12, at=(0, 0, 0), name="lathe", squash=1.0):
    """A turned solid: rings of n points at each (radius, z) of the profile, closed at both ends."""
    bm = bmesh.new()
    rings = [[bm.verts.new((max(r, 0.002) * math.cos(2 * math.pi * i / n), max(r, 0.002) * squash * math.sin(2 * math.pi * i / n), z)) for i in range(n)] for r, z in profile]
    for a, b in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(rings[0][::-1]); bm.faces.new(rings[-1])
    bmesh.ops.translate(bm, vec=at, verts=bm.verts)
    return make(bm, name, material)


def tube(points, radii, material, n=6, name="tube"):
    """A tapered tube along a polyline of points."""
    bm = bmesh.new()
    pts = [Vector(p) for p in points]
    rings = []
    for k, p in enumerate(pts):
        d = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]).normalized()
        side = d.cross(Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))).normalized()
        up = side.cross(d)
        rings.append([bm.verts.new(p + (side * math.cos(2 * math.pi * i / n) + up * math.sin(2 * math.pi * i / n)) * radii[k]) for i in range(n)])
    for a, b in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(rings[0][::-1]); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make(bm, name, material)


def board_tile(name, material, seed):
    """One square of the chessboard: a 0.97 m slab with a stepped rim, two or three thin cracks and (odd seeds) a chip."""
    rng = random.Random(seed)
    t = box((0.97, 0.97, TILE_H), (0, 0, TILE_H / 2), material, bevel=0.03, segs=2, name="tile")
    cutters = []
    for _ in range(1 + seed % 2):
        p = Vector((rng.uniform(-0.35, 0.35), rng.uniform(-0.35, 0.35)))
        a = rng.uniform(0, math.pi)
        for _ in range(3):
            a += rng.uniform(-0.7, 0.7)
            q = p + Vector((math.cos(a), math.sin(a))) * rng.uniform(0.07, 0.14)
            q.x, q.y = max(-0.4, min(0.4, q.x)), max(-0.4, min(0.4, q.y))
            cutters.append(wedge(p, q, TILE_H, 0.02, 0.02))
            p = q
    if seed % 3 == 1:
        cutters.append(chip((rng.choice([-1, 1]) * 0.485, rng.choice([-1, 1]) * 0.485), 0.12, TILE_H))
    o = cut(t, cutters)
    o.name = o.data.name = name
    return o


RIM_W, RIM_TOP = 0.24, TILE_H + 0.05


def rim_edge():
    """A metre of the frame round the 8 x 8 board, along x, for the -Y side of an edge cell (the origin is that cell's
    centre): a stone kerb standing 5 cm over the tiles, a gold line and a gold diamond along its top."""
    rng = random.Random(3)
    y = -0.5 - 0.02 - RIM_W / 2
    return join([stone((0.99, RIM_W, RIM_TOP), (0, y, RIM_TOP / 2), rng, "board_rim", name="kerb", rough=0.004),
                 box((1.0, 0.04, 0.02), (0, y + 0.07, RIM_TOP + 0.004), "inlay", name="line"),
                 box((0.1, 0.1, 0.02), (0, y - 0.04, RIM_TOP + 0.004), "inlay", rot=(0, 0, math.pi / 4), name="stud")], "RimEdge")


def rim_corner():
    """The frame's corner post (the origin is the post's foot centre, 4.14 m from the board's middle both ways)."""
    return join([box((0.42, 0.42, 0.3), (0, 0, 0.15), "board_rim", bevel=0.04, name="post"),
                 prism(4, 0.17, 0.1, (0, 0, 0.3), "inlay", top=0.03, rot=math.pi / 4, name="cap")], "RimCorner")


def paver(seed):
    """A floor cell outside the board: a dark bed with 4-6 rough flagstones of different sizes and tones."""
    rng = random.Random(seed * 17 + 5)
    objs = [box((CELL, CELL, 0.06), (0, 0, 0.03), "paver_dark", name="bed")]
    x0, x1 = -0.5, 0.5
    split = rng.uniform(-0.12, 0.12)
    for a, b in ((x0, split), (split, x1)):
        y = -0.5
        while y < 0.45:
            h = min(rng.uniform(0.3, 0.6), 0.5 - y)
            if 0.5 - y - h < 0.18: h = 0.5 - y
            t = TILE_H - rng.uniform(0.0, 0.022)
            objs.append(stone((b - a - 0.03, h - 0.03, t), ((a + b) / 2, y + h / 2, t / 2), rng, rng.choice(["paver", "paver", "paver_warm", "paver_dark"]), name="flag", rough=0.008))
            y += h
    return join(objs, "Paver%d" % seed)


def column():
    """An eight-sided column 2.6 m tall: square base, two rings, a tapering shaft in drums, a spread capital."""
    objs = [box((0.66, 0.66, 0.2), (0, 0, 0.1), "marble_dark", bevel=0.03, name="base"),
            prism(8, 0.31, 0.1, (0, 0, 0.2), "marble", top=0.29, rot=math.pi / 8, name="ring")]
    z, r = 0.3, 0.25
    for k in range(4):
        objs.append(prism(8, r, 0.44, (0, 0, z), "marble" if k % 2 else "marble_dark", top=r - 0.012, rot=math.pi / 8, name="drum"))
        z += 0.45; r -= 0.012
    objs += [prism(8, 0.22, 0.08, (0, 0, z), "marble", top=0.28, rot=math.pi / 8, name="neck"),
             prism(8, 0.24, 0.2, (0, 0, z + 0.06), "marble_dark", top=0.36, rot=math.pi / 8, name="bell"),
             box((0.66, 0.66, 0.16), (0, 0, z + 0.34), "marble", bevel=0.03, name="abacus")]
    return join(objs, "Column")


def column_stump():
    """A broken column, 0.95 m: base, two drums, a slanted broken top, chips at its foot. Low enough to see over."""
    rng = random.Random(6)
    objs = [box((0.7, 0.7, 0.16), (0, 0, 0.08), "marble_dark", bevel=0.03, name="base"),
            prism(8, 0.31, 0.08, (0, 0, 0.16), "marble", top=0.29, rot=math.pi / 8, name="ring"),
            prism(8, 0.27, 0.36, (0, 0, 0.24), "marble_dark", top=0.26, rot=math.pi / 8, name="drum")]
    top = prism(8, 0.26, 0.24, (0, 0, 0.61), "marble", top=0.25, rot=math.pi / 8, name="drum2")
    for v in top.data.vertices:
        if v.co.z > 0.7: v.co.z += v.co.x * 0.5 + rng.uniform(-0.07, 0.07)
    objs.append(top)
    for _ in range(5):
        a, sz = rng.uniform(0, 6.28), rng.uniform(0.08, 0.15)
        objs.append(stone((sz, sz, sz * 0.7), (0.4 * math.cos(a), 0.4 * math.sin(a), sz * 0.3), rng, "marble", rot=(rng.random(), rng.random(), rng.random()), name="chip"))
    o = join(objs, "ColumnStump"); floor_up(o); return o


def column_fallen():
    """Three drums and a capital of a fallen column lying along x, 2 m."""
    objs = []
    for k, x in enumerate((-0.75, -0.25, 0.35)):
        d = prism(8, 0.25 - k * 0.01, 0.46, (0, 0, -0.23), "marble" if k % 2 else "marble_dark", rot=math.pi / 8, name="drum")
        objs.append(move(d, (x, 0.06 * (-1) ** k, 0.22), (0.1 * k, math.pi / 2, 0.12 * (k - 1))))
    objs.append(box((0.16, 0.6, 0.6), (0.85, 0.1, 0.27), "marble", bevel=0.03, rot=(0.3, 0.2, 0.2), name="cap"))
    o = join(objs, "ColumnFallen"); floor_up(o); return o


def arcade():
    """The round arch over a 2 m bay between two columns' tops (z = 0 is the capitals' top): voussoirs, block spandrels,
    a coping with small merlons. Runs along x, 0.5 deep."""
    rng = random.Random(8)
    objs = []
    n, r = 9, 0.78
    for k in range(n):
        a = math.pi * (k + 0.5) / n
        objs.append(box((0.26, 0.5, 0.3), (r * math.cos(a), 0, r * math.sin(a) + 0.02), "marble" if k % 2 else "marble_dark", bevel=0.02, rot=(0, -(a - math.pi / 2), 0), name="voussoir"))
    for sx in (-1, 1):   # spandrels: stepped blocks filling the corners
        for x, z, w, h in ((0.92, 0.2, 0.2, 0.4), (0.86, 0.6, 0.3, 0.36), (0.72, 0.9, 0.56, 0.24)):
            objs.append(stone((w, 0.4, h), (sx * x, 0, z), rng, stone_mat(rng), name="spandrel", rough=0.01))
    objs.append(stone((2.0, 0.44, 0.16), (0, 0, 1.06), rng, "wall_face", name="course", rough=0.008))
    objs.append(stone((2.0, 0.58, 0.12), (0, 0, 1.2), rng, "coping", name="coping", rough=0.008))
    for k in range(4):
        objs.append(stone((0.26, 0.4, 0.2), (-0.75 + k * 0.5, 0, 1.35), rng, stone_mat(rng), name="merlon", rough=0.014))
    return join(objs, "Arcade")


def arcade_broken():
    """A bay whose arch has fallen in: the springers still stand on both sides, jagged."""
    rng = random.Random(9)
    objs = []
    n, r = 9, 0.78
    for k in (0, 1, 2, 7, 8):
        a = math.pi * (k + 0.5) / n
        objs.append(box((0.26, 0.5, 0.3), (r * math.cos(a), 0, r * math.sin(a) + 0.02), "marble" if k % 2 else "marble_dark", bevel=0.02, rot=(0, -(a - math.pi / 2), 0), name="voussoir"))
    for x, z, w, h in ((0.92, 0.2, 0.2, 0.4), (0.86, 0.6, 0.3, 0.36), (0.8, 0.9, 0.4, 0.24), (-0.92, 0.2, 0.2, 0.4)):
        objs.append(stone((w, 0.4, h), (x, 0, z), rng, stone_mat(rng), name="spandrel", rough=0.012))
    return join(objs, "ArcadeBroken")


def balustrade():
    """A metre of stone railing along x, 0.62 m tall: foot, four balusters, a handrail, a post at the left end."""
    objs = [box((CELL, 0.22, 0.1), (0, 0, 0.05), "marble_dark", bevel=0.015, name="foot"),
            box((CELL, 0.24, 0.1), (0, 0, 0.56), "marble", bevel=0.02, name="rail"),
            box((0.24, 0.26, 0.68), (-0.4, 0, 0.34), "marble_dark", bevel=0.02, name="post")]
    for k in range(3):
        objs.append(lathe([(0.05, 0.1), (0.085, 0.2), (0.05, 0.36), (0.07, 0.51)], "marble", n=6, at=(-0.14 + k * 0.24, 0, 0), name="baluster"))
    return join(objs, "Balustrade")


def gate_frame():
    """The great gate in the far wall: a frame 2 m wide, 3.1 m tall, standing 0.35 m out of the wall's face (y = 0): jambs of big blocks, a round arch of voussoirs with a keystone crown, a threshold step.
    The opening is 1.24 wide and 2.3 tall at its top."""
    rng = random.Random(21)
    objs = []
    for sx in (-1, 1):
        z = 0.0
        for k, h in enumerate((0.36, 0.44, 0.4, 0.44)):
            wide = 0.42 if k % 2 == 0 else 0.34
            objs.append(stone((wide, 0.55, h - 0.02), (sx * (0.62 + wide / 2), -0.08, z + h / 2), rng, "marble" if k % 2 else "marble_dark", name="jamb", rough=0.01))
            z += h
        objs.append(box((0.5, 0.62, 0.12), (sx * 0.84, -0.08, z + 0.02), "marble", bevel=0.02, name="impost"))
    n, r, z0 = 9, 0.79, 1.7
    for k in range(n):
        a = math.pi * (k + 0.5) / n
        big = k == 4
        objs.append(box((0.3, 0.55 + (0.1 if big else 0), 0.36 + (0.12 if big else 0)), ((r + (0.04 if big else 0)) * math.cos(a), -0.08 - (0.04 if big else 0), z0 + (r + (0.04 if big else 0)) * math.sin(a)),
                        "inlay" if big else ("marble" if k % 2 else "marble_dark"), bevel=0.025, rot=(0, -(a - math.pi / 2), 0), name="voussoir"))
    for sx in (-1, 1):   # the corners over the arch
        for x, z, w, h in ((0.95, 2.3, 0.24, 0.4), (0.8, 2.66, 0.5, 0.32)):
            objs.append(stone((w, 0.4, h), (sx * x, 0, z), rng, stone_mat(rng), name="corner", rough=0.01))
    objs.append(stone((2.1, 0.5, 0.18), (0, -0.04, 2.93), rng, "wall_face_light", name="cornice", rough=0.008))
    objs.append(box((1.5, 0.5, 0.06), (0, -0.25, 0.03), "marble", bevel=0.015, name="step"))
    return join(objs, "GateFrame")


def gate_leaf():
    """One leaf of the great gate, hinged on z through the origin, opening toward +X: planks, iron straps, a ring.
    0.62 wide, its top following the round arch (1.7 m at the hinge, 2.32 m at the middle)."""
    objs = []
    n = 4
    for k in range(n):
        x0, x1 = 0.62 * k / n, 0.62 * (k + 1) / n
        t = lambda x: 1.7 + math.sqrt(max(0.0, 0.62 ** 2 - (0.62 - x) ** 2))
        objs.append(flat([(x0 + 0.006, 0.02), (x1 - 0.006, 0.02), (x1 - 0.006, t(x1 - 0.01)), (x0 + 0.006, t(x0 + 0.01))], (0, 0.05, 0), "door_wood" if k % 2 else "chest_wood", 0.1, "y"))
    for z in (0.35, 1.0, 1.65):
        objs.append(box((0.58, 0.14, 0.09), (0.3, 0, z), "iron", name="strap"))
        for x in (0.1, 0.3, 0.5):
            objs.append(box((0.05, 0.17, 0.05), (x, 0, z), "iron_edge", name="stud"))
    objs.append(box((0.06, 0.2, 0.16), (0.54, -0.0, 1.2), "brass", bevel=0.02, name="ring"))
    return join(objs, "GateLeaf")


def gate_seal():
    """Chains crossed over a shut gate with a round seal in the middle (faces -Y, stands at the frame's foot)."""
    objs = []
    for s in (-1, 1):
        for k in range(15):
            t = k / 14 - 0.5
            objs.append(box((0.15, 0.04, 0.075), (t * 1.7, -0.4 - 0.02 * s, 1.35 + s * t * 2.0), "iron_edge" if k % 2 else "iron", rot=(math.pi / 2 * (k % 2), -s * 0.87, 0), name="link"))
    d = prism(12, 0.36, 0.1, (0, 0, 0), "crystal_dark", name="disc"); objs.append(move(d, (0, -0.42, 1.35), (math.pi / 2, 0, 0)))
    d = prism(12, 0.28, 0.12, (0, 0, 0), "iron", name="disc2"); objs.append(move(d, (0, -0.42, 1.35), (math.pi / 2, 0, 0)))
    objs.append(flat(CROWN, (0, -0.53, 1.23), "crystal", 0.03, "y"))
    return join(objs, "GateSeal")


CROWN = [(-0.16, 0), (0.16, 0), (0.2, 0.24), (0.09, 0.13), (0.0, 0.28), (-0.09, 0.13), (-0.2, 0.24)]
TOWER_SIGIL = [(-0.16, 0), (0.16, 0), (0.12, 0.2), (0.18, 0.24), (0.18, 0.36), (0.08, 0.36), (0.08, 0.3), (0.04, 0.3), (0.04, 0.36), (-0.04, 0.36), (-0.04, 0.3), (-0.08, 0.3), (-0.08, 0.36), (-0.18, 0.36), (-0.18, 0.24), (-0.12, 0.2)]
DROP = [(0.0, 0.42), (0.1, 0.22), (0.15, 0.1), (0.1, -0.02), (0.0, -0.06), (-0.1, -0.02), (-0.15, 0.1), (-0.1, 0.22)]
COIN = [(0.19 * math.cos(math.pi * 2 * k / 12), 0.17 + 0.19 * math.sin(math.pi * 2 * k / 12)) for k in range(12)]


def hall_banner(name, cloth, sigil, trim):
    """A tall wall banner 0.8 x 2.1 m on an iron rod, a lighter border, a chess sigil, a swallow-tail hem. Its back on
    y = 0.08; its top (the rod) at z = 2.2."""
    objs = [flat([(-0.4, 2.15), (0.4, 2.15), (0.4, 0.25), (0.2, 0.42), (0, 0.0), (-0.2, 0.42), (-0.4, 0.25)], (0, 0, 0), trim, 0.03, "y"),
            flat([(-0.34, 2.15), (0.34, 2.15), (0.34, 0.42), (0.19, 0.54), (0, 0.16), (-0.19, 0.54), (-0.34, 0.42)], (0, -0.025, 0), cloth, 0.02, "y")]
    s = flat(sigil, (0, 0, 0), trim, 0.03, "y"); objs.append(move(s, (0, -0.035, 1.0), k=1.5))
    objs.append(box((0.98, 0.06, 0.06), (0, 0, 2.18), "iron", name="rod"))
    for sx in (-1, 1):
        objs.append(box((0.1, 0.1, 0.1), (sx * 0.5, 0, 2.18), "brass", bevel=0.02, name="knob"))
    return join(objs, name)


def pilaster():
    """A wall buttress 0.5 wide and 3.2 m tall, standing 0.3 out of a face (its back on y = 0)."""
    rng = random.Random(14)
    objs = [stone((0.62, 0.42, 0.34), (0, -0.18, 0.17), rng, "wall_trim", name="foot", rough=0.01)]
    z = 0.34
    for k in range(6):
        objs.append(stone((0.46 if k % 2 else 0.5, 0.3, 0.42), (0, -0.14, z + 0.21), rng, "marble_dark" if k % 2 else "wall_face", name="block", rough=0.012))
        z += 0.43
    objs.append(stone((0.6, 0.42, 0.2), (0, -0.18, z + 0.1), rng, "coping", name="cap", rough=0.01))
    return join(objs, "Pilaster")


def pedestal(objs, w=0.86, h=0.5):
    objs += [box((w, w, 0.12), (0, 0, 0.06), "statue_dark", bevel=0.02, name="foot"),
             box((w * 0.82, w * 0.82, h - 0.2), (0, 0, h / 2), "statue_dark", bevel=0.02, name="die"),
             box((w * 0.95, w * 0.95, 0.1), (0, 0, h - 0.05), "statue", bevel=0.02, name="top")]
    return h


BASE = [(0.36, 0.0), (0.38, 0.08), (0.34, 0.14), (0.36, 0.2), (0.25, 0.3)]


def statue(kind):
    """A great stone chess piece on a pedestal, 1.6-2.6 m in all."""
    objs = []
    h = pedestal(objs)
    m, d = "statue", "statue_dark"
    if kind == "Pawn":
        objs += [lathe(BASE + [(0.17, 0.5), (0.13, 0.7), (0.22, 0.75), (0.14, 0.8)], m), lathe([(0.1, 0.78), (0.19, 0.86), (0.21, 0.97), (0.17, 1.08), (0.06, 1.16)], m)]
    if kind == "Rook":
        objs.append(lathe(BASE + [(0.24, 0.5), (0.2, 0.85), (0.22, 0.95), (0.31, 1.02), (0.31, 1.2)], m))
        for k in range(6):
            a = math.pi / 3 * k
            objs.append(box((0.16, 0.12, 0.16), (0.24 * math.cos(a), 0.24 * math.sin(a), 1.27), d, bevel=0.015, rot=(0, 0, a + math.pi / 2), name="crenel"))
    if kind == "Bishop":
        objs += [lathe(BASE + [(0.18, 0.5), (0.13, 0.9), (0.23, 0.96), (0.14, 1.02)], m), lathe([(0.12, 1.0), (0.2, 1.12), (0.19, 1.25), (0.1, 1.42), (0.04, 1.48), (0.07, 1.53), (0.03, 1.6)], m),
                 box((0.06, 0.4, 0.3), (0.08, -0.1, 1.33), "shadow_face", rot=(0, 0.6, 0), name="slit")]
    if kind == "King":
        objs += [lathe(BASE + [(0.2, 0.5), (0.15, 0.95), (0.25, 1.02), (0.17, 1.08), (0.18, 1.12), (0.25, 1.38), (0.12, 1.44), (0.06, 1.48)], m),
                 box((0.08, 0.08, 0.3), (0, 0, 1.62), "inlay", name="cross"), box((0.24, 0.08, 0.08), (0, 0, 1.64), "inlay", name="arm")]
    if kind == "Queen":
        objs.append(lathe(BASE + [(0.2, 0.5), (0.14, 0.95), (0.25, 1.02), (0.16, 1.08), (0.17, 1.12), (0.27, 1.4), (0.18, 1.36)], m))
        for k in range(8):
            a = math.pi / 4 * k
            objs.append(move(prism(4, 0.07, 0.2, (0, 0, 0), "inlay", top=0.0, name="spike"), (0.24 * math.cos(a), 0.24 * math.sin(a), 1.38), (-0.25 * math.sin(a) * -1, 0.25 * math.cos(a), 0)))
        objs.append(lathe([(0.05, 1.36), (0.11, 1.42), (0.11, 1.5), (0.04, 1.57)], "inlay", n=8))
    if kind == "Knight":
        objs.append(lathe(BASE + [(0.22, 0.36)], m))
        head = [(-0.22, 0.34), (0.2, 0.34), (0.24, 0.6), (0.2, 0.95), (0.1, 1.2), (0.02, 1.36), (-0.02, 1.24), (-0.14, 1.18), (-0.3, 0.98), (-0.36, 0.86), (-0.3, 0.78), (-0.18, 0.86), (-0.08, 0.82), (-0.16, 0.6)]
        objs.append(slab(head, (0, 0.11, 0), (1, 0, 0), (0, 0, 1), (0, -1, 0), 0.22)); objs[-1].data.materials.clear(); objs[-1].data.materials.append(mat(m))
        mane = [(0.1, 0.4), (0.3, 0.5), (0.3, 0.95), (0.18, 1.25), (0.06, 1.38), (0.1, 1.1), (0.14, 0.8)]
        objs.append(slab(mane, (0, 0.14, 0), (1, 0, 0), (0, 0, 1), (0, -1, 0), 0.28)); objs[-1].data.materials.clear(); objs[-1].data.materials.append(mat(d))
        for sy in (-1, 1):
            objs.append(box((0.06, 0.04, 0.06), (-0.14, sy * 0.12, 1.02), "inlay", name="eye"))
    for o in objs[3:]:
        move(o, (0, 0, h), k=1.25)
    o = join(objs, "Statue" + kind)
    floor_up(o)
    return o


def chain_span(sag=0.5, n=17):
    """A chain sagging over 2 m along x between two points at z = 0."""
    objs = []
    for k in range(n):
        t = k / (n - 1) * 2 - 1
        slope = 2 * sag * t
        objs.append(box((0.15, 0.03, 0.08), (t, 0, -sag * (1 - t * t)), "iron" if k % 2 else "iron_edge", rot=(math.pi / 2 * (k % 2), -math.atan(slope), 0), name="link"))
    return join(objs, "ChainSpan")


def weapon_rack():
    """A wooden rack 1.4 m wide with three spears, two swords and a round shield (its back on y = 0.2)."""
    objs = [box((1.4, 0.1, 0.1), (0, 0.1, z), "wood_table", bevel=0.015, name="rail") for z in (0.25, 1.05)]
    for sx in (-1, 1):
        objs += [box((0.1, 0.14, 1.3), (sx * 0.65, 0.1, 0.65), "wood_dark", bevel=0.015, name="post"), box((0.12, 0.5, 0.1), (sx * 0.65, 0.1, 0.05), "wood_dark", bevel=0.015, name="foot")]
    for k, x in enumerate((-0.5, -0.3, -0.1)):
        objs += [box((0.045, 0.045, 1.9), (x, 0.0, 0.98), "wood_light", rot=(0.06, 0, 0), name="shaft"),
                 move(prism(4, 0.08, 0.3, (0, 0, 0), "steel", top=0.0, name="tip"), (x, -0.06, 1.9), (0.06, 0, 0))]
    for x in (0.15, 0.36):
        objs += [box((0.08, 0.03, 0.85), (x, 0.0, 0.55), "steel", name="blade"), box((0.26, 0.06, 0.06), (x, 0, 1.0), "brass", name="guard"), box((0.05, 0.05, 0.2), (x, 0, 1.12), "leather", name="grip")]
    s = prism(12, 0.3, 0.06, (0, 0, 0), "cape_red", name="shield"); objs.append(move(s, (0.48, -0.1, 0.36), (math.pi / 2 - 0.2, 0, 0)))
    s = prism(8, 0.1, 0.1, (0, 0, 0), "brass", top=0.05, name="boss"); objs.append(move(s, (0.48, -0.12, 0.36), (math.pi / 2 - 0.2, 0, 0)))
    o = join(objs, "WeaponRack"); floor_up(o); return o


def shield():
    """A round shield with crossed swords to hang on a wall (faces -Y, centred, 0.9 m)."""
    objs = []
    for s in (-1, 1):
        objs += [box((0.09, 0.03, 1.3), (0, -0.04 - 0.02 * s, 0), "steel", rot=(0, s * 0.8, 0), name="blade"),
                 box((0.3, 0.06, 0.07), (-s * 0.33, -0.05, -0.33), "brass", rot=(0, s * 0.8, 0), name="guard")]
    for r, t, m in ((0.4, 0.08, "iron"), (0.36, 0.1, "cape_red"), (0.14, 0.15, "brass")):
        objs.append(move(prism(14, r, t, (0, 0, 0), m, top=r * 0.92, name="disc"), (0, -0.03, 0), (math.pi / 2, 0, 0)))
    return join(objs, "Shield")


def chest():
    """An open chest of gold: 0.8 wide, its lid thrown back."""
    rng = random.Random(33)
    objs = [box((0.8, 0.5, 0.36), (0, 0, 0.18), "chest_wood", bevel=0.02, name="body")]
    for x in (-0.36, 0.0, 0.36):
        objs.append(box((0.08, 0.54, 0.38), (x, 0, 0.19), "iron", name="band"))
    objs.append(box((0.72, 0.42, 0.08), (0, 0, 0.36), "gold", bevel=0.03, name="gold"))
    for _ in range(14):
        objs.append(prism(8, 0.06, 0.015, (rng.uniform(-0.3, 0.3), rng.uniform(-0.16, 0.16), 0.4 + rng.uniform(0, 0.05)), "gold", name="coin"))
    lid = prism(8, 0.27, 0.8, (0, 0, -0.4), "chest_wood", rot=math.pi / 8, name="lid")
    for v in lid.data.vertices: v.co.x = max(v.co.x, -0.06)
    objs.append(move(lid, (0, 0.34, 0.5), (0.25, math.pi / 2, 0)))
    objs.append(box((0.14, 0.06, 0.14), (0, -0.27, 0.3), "brass", bevel=0.01, name="lock"))
    o = join(objs, "Chest"); floor_up(o); return o


def coin_heap():
    """A heap of gold 1 m across, 0.35 tall, with coins, a goblet and gems."""
    rng = random.Random(41)
    objs = [lathe([(0.5, 0), (0.42, 0.1), (0.25, 0.24), (0.06, 0.32)], "gold", n=11)]
    for v in objs[0].data.vertices: v.co += Vector((rng.uniform(-0.05, 0.05), rng.uniform(-0.05, 0.05), 0))
    for _ in range(36):
        a, r = rng.uniform(0, 6.28), rng.uniform(0.05, 0.62)
        c = prism(7, 0.06, 0.018, (0, 0, 0), rng.choice(["gold", "gold", "inlay"]), name="coin")
        objs.append(move(c, (r * math.cos(a), r * math.sin(a), max(0.0, 0.34 - r * 0.72)), (rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), 0)))
    objs.append(lathe([(0.09, 0), (0.03, 0.03), (0.03, 0.12), (0.1, 0.2), (0.11, 0.28)], "brass", n=8, at=(0.18, -0.12, 0.2)))
    for x, y, m in ((-0.2, -0.2, "cape_red"), (0.05, 0.2, "crystal")):
        objs.append(rock(3, (0.07, 0.07, 0.07), "gem", m)); move(objs[-1], (x, y, 0.24))
    o = join(objs, "CoinHeap"); floor_up(o); return o


def crate_stack():
    """Crates of three sizes piled up, 1.3 m, with a sack on top."""
    objs = []
    for (x, y, z, s, r) in ((-0.22, 0.1, 0, 0.6, 0.1), (0.36, -0.02, 0, 0.5, -0.25), (-0.1, 0.08, 0.6, 0.48, 0.5)):
        o = crate(); move(o, (x, y, z), (0, 0, r), s / 0.52); objs.append(o)
    objs.append(move(lathe([(0.18, 0), (0.22, 0.1), (0.16, 0.26), (0.05, 0.32), (0.09, 0.38)], "cloth_white", n=8), (0.38, -0.02, 0.5)))
    o = join(objs, "CrateStack"); floor_up(o); return o


def auction_stand():
    """The auctioneer's stand: a panelled desk 1.2 m wide with a gold crest, a gavel on its block, a ledger."""
    objs = [box((1.2, 0.6, 1.0), (0, 0, 0.5), "chest_wood", bevel=0.03, name="desk"), box((1.36, 0.76, 0.1), (0, 0, 1.05), "wood_dark", bevel=0.02, name="top"),
            box((1.3, 0.7, 0.12), (0, 0, 0.06), "wood_dark", bevel=0.02, name="foot")]
    for x in (-0.38, 0.38):
        objs.append(box((0.34, 0.06, 0.6), (x, -0.3, 0.52), "wood_table", bevel=0.02, name="panel"))
    objs += [move(flat(COIN, (0, 0, 0), "gold", 0.05, "y"), (0, -0.31, 0.36), k=1.1),
             prism(10, 0.14, 0.05, (0.3, -0.1, 1.1), "wood_table", name="block"), box((0.1, 0.18, 0.1), (0.3, -0.1, 1.22), "wood_light", bevel=0.02, name="gavel"),
             box((0.34, 0.04, 0.04), (0.48, -0.1, 1.22), "wood_light", name="handle"),
             box((0.4, 0.3, 0.06), (-0.25, 0.0, 1.13), "cream", rot=(0, 0, 0.2), name="ledger")]
    o = join(objs, "AuctionStand"); floor_up(o); return o


def blob(seed, r, thick, material, at=(0, 0, 0), n=16, wob=0.28):
    rng = random.Random(seed)
    ph = [rng.uniform(0, 6.28) for _ in range(3)]
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        q = r * (1 + wob * (math.sin(2 * a + ph[0]) * 0.5 + math.sin(3 * a + ph[1]) * 0.35 + math.sin(5 * a + ph[2]) * 0.2))
        pts.append((q * math.cos(a), q * math.sin(a)))
    return flat(pts, at, material, thick, "z")


def slime_pool(seed):
    """A pool of glowing slime on the floor, 1-1.4 m, darker rim, bubbles."""
    rng = random.Random(seed)
    objs = [blob(seed, 0.62, 0.015, "hall_slime_dark", (0, 0, 0)), blob(seed, 0.5, 0.025, "hall_slime", (0, 0, 0))]
    for _ in range(5):
        a, r, s = rng.uniform(0, 6.28), rng.uniform(0.05, 0.4), rng.uniform(0.04, 0.09)
        objs.append(move(dome(s, (0, 0, 0), (0, 0, 1), "hall_slime"), (r * math.cos(a), r * math.sin(a), 0.02)))
    return join(objs, "SlimePool%d" % seed)


def pod(seed, h):
    """An incubator's egg: a ribbed pod held by root claws, split at the top, slime in the crack."""
    rng = random.Random(seed)
    objs = [lathe([(0.2, 0.0), (0.34, 0.2), (0.38, 0.45), (0.3, 0.75), (0.14, 0.95)], "pod", n=10, name="egg"),
            lathe([(0.15, 0.88), (0.17, 0.95), (0.04, 1.0)], "hall_slime", n=8, name="ooze")]
    for k in range(5):
        a = 2 * math.pi * k / 5 + rng.uniform(-0.2, 0.2)
        c, s = math.cos(a), math.sin(a)
        objs.append(tube([(0.62 * c, 0.62 * s, 0.0), (0.45 * c, 0.45 * s, 0.14), (0.41 * c, 0.41 * s, 0.45), (0.3 * c, 0.3 * s, 0.8)], [0.07, 0.06, 0.045, 0.015], "root", 5))
    for k in range(6):
        a = 2 * math.pi * (k + 0.5) / 6
        objs.append(move(dome(0.07, (0, 0, 0), (math.cos(a), math.sin(a), 0.2), "hall_slime"), (0.355 * math.cos(a), 0.355 * math.sin(a), rng.uniform(0.3, 0.6))))
    o = join(objs, "Pod%d" % seed); floor_up(o)
    for v in o.data.vertices: v.co *= h
    return o


def root(seed, length):
    """A thick root crawling along x over the floor, arching up twice, with side shoots."""
    rng = random.Random(seed)
    pts, rad, n = [], [], 9
    for k in range(n):
        t = k / (n - 1)
        pts.append((length * (t - 0.5), 0.22 * math.sin(t * 7 + seed), max(0.04, 0.2 * math.sin(t * 9 + seed * 2) + 0.06)))
        rad.append(0.16 * (1 - t) + 0.03)
    objs = [tube(pts, rad, "root", 7)]
    for k in (2, 4, 6):
        p = Vector(pts[k]); s = rng.choice([-1, 1])
        objs.append(tube([p, p + Vector((0.2, s * 0.25, 0.08)), p + Vector((0.3, s * 0.5, -p.z + 0.02))], [0.07, 0.05, 0.015], "root_dark", 5))
    return join(objs, "Root%d" % seed)


def vine():
    """Roots and vines hanging down a wall's face, 2.4 m, leaves and slime drops (its back on y = 0, its top at z = 0)."""
    rng = random.Random(19)
    objs = []
    for x in (-0.4, -0.15, 0.1, 0.36):
        L = rng.uniform(1.2, 2.4)
        pts = [(x + 0.09 * math.sin(k * 1.4 + x * 9), -0.07, -L * k / 6) for k in range(7)]
        objs.append(tube(pts, [0.07, 0.065, 0.055, 0.05, 0.04, 0.03, 0.015], "root" if rng.random() < 0.6 else "grass_dark", 5))
        for k in range(1, 6):
            if rng.random() < 0.75:
                objs.append(move(rock(k, (0.11, 0.05, 0.08), "leaf", rng.choice(["moss", "grass_dark", "grass"])), (pts[k][0] + rng.uniform(-0.1, 0.1), -0.13, pts[k][2])))
        objs.append(move(lathe([(0.015, 0.14), (0.05, 0.05), (0.04, 0.0)], "hall_slime", n=6), (pts[-1][0], -0.07, -L - 0.08)))
    return join(objs, "Vine")


def mushrooms():
    """A clump of glowing mushrooms, the tallest 0.5 m."""
    objs = []
    for x, y, h, r in ((0, 0, 0.46, 0.17), (0.2, 0.08, 0.28, 0.12), (-0.18, 0.06, 0.32, 0.13), (0.04, -0.2, 0.2, 0.09), (-0.16, -0.16, 0.14, 0.07)):
        objs += [prism(6, 0.05, h, (x, y, 0), "cream", top=0.035, name="stem"), lathe([(r, h - 0.02), (r * 0.9, h + 0.05), (r * 0.4, h + r * 0.75), (0.01, h + r * 0.85)], "shroom", n=8, at=(x, y, 0))]
    return join(objs, "Mushrooms")


def throne():
    """The Queen's throne, 3.6 m: a tall pointed back with spikes, high arms, violet gems and a seat cushion."""
    objs = [box((1.7, 1.3, 0.24), (0, 0, 0.12), "throne", bevel=0.03, name="step"), box((1.3, 1.0, 0.5), (0, 0.05, 0.45), "throne", bevel=0.03, name="seat"),
            box((0.9, 0.8, 0.1), (0, -0.03, 0.74), "banner_violet", bevel=0.03, name="cushion")]
    back = [(-0.62, 0.6), (0.62, 0.6), (0.66, 2.3), (0.4, 2.5), (0.3, 3.0), (0.0, 3.6), (-0.3, 3.0), (-0.4, 2.5), (-0.66, 2.3)]
    objs.append(flat(back, (0, 0.6, 0), "throne", 0.22, "y"))
    objs.append(flat([(x * 0.7, 0.85 + (z - 0.6) * 0.78) for x, z in back], (0, 0.4, 0), "throne_edge", 0.05, "y"))
    objs.append(flat([(x * 0.55, 0.95 + (z - 0.6) * 0.66) for x, z in back], (0, 0.36, 0), "banner_violet", 0.04, "y"))
    for sx in (-1, 1):
        objs += [box((0.22, 0.95, 0.2), (sx * 0.62, 0.0, 1.12), "throne_edge", bevel=0.03, name="arm"), box((0.18, 0.18, 0.9), (sx * 0.62, -0.38, 0.65), "throne", bevel=0.02, name="armpost"),
                 move(prism(4, 0.13, 0.34, (0, 0, 0), "crystal", top=0.0, name="gem"), (sx * 0.62, -0.4, 1.22)),
                 move(prism(4, 0.14, 0.8, (0, 0, 0), "throne_edge", top=0.0, name="spike"), (sx * 0.6, 0.5, 2.25), (0, sx * 0.2, 0)),
                 move(prism(4, 0.1, 0.55, (0, 0, 0), "throne_edge", top=0.0, name="spike2"), (sx * 0.36, 0.5, 2.75), (0, sx * 0.15, 0))]
    objs.append(move(flat(CROWN, (0, 0, 0), "inlay", 0.05, "y"), (0, 0.3, 2.1), k=1.4))
    o = join(objs, "Throne"); floor_up(o); return o


def crystal(seed, h):
    """A cluster of violet crystals, the tallest h."""
    rng = random.Random(seed)
    objs = []
    for k in range(6):
        a = rng.uniform(0, 6.28); r = 0.0 if k == 0 else rng.uniform(0.16, 0.34)
        L = h if k == 0 else h * rng.uniform(0.3, 0.65)
        w = 0.07 + L * 0.1
        c = lathe([(w * 0.8, 0), (w, L * 0.62), (0.0, L)], "crystal" if k % 2 == 0 else "crystal_dark", n=5)
        objs.append(move(c, (r * math.cos(a), r * math.sin(a), -0.05), (-0.5 * r / 0.3 * math.sin(a), 0.5 * r / 0.3 * math.cos(a), 0)))
    return join(objs, "Crystal%d" % seed)


def obelisk():
    """A dark rune pillar 2.8 m tall with violet runes on its four faces."""
    objs = [box((0.9, 0.9, 0.2), (0, 0, 0.1), "throne", bevel=0.03, name="foot"), box((0.7, 0.7, 0.2), (0, 0, 0.3), "throne_edge", bevel=0.03, name="foot2"),
            prism(4, 0.42, 2.0, (0, 0, 0.4), "throne", top=0.3, rot=math.pi / 4, name="shaft"), prism(4, 0.3, 0.4, (0, 0, 2.4), "throne_edge", top=0.0, rot=math.pi / 4, name="tip")]
    for side in range(4):
        for z, g in ((0.8, 0.12), (1.2, 0.09), (1.6, 0.1), (2.0, 0.08)):
            w = 0.3 - (z - 0.4) * 0.042
            r = box((g, 0.03, 0.14), (0, -w, z), "crystal", rot=(0, 0.6 * (-1) ** int(z * 5), 0), name="rune")
            r.data.transform(Matrix.Rotation(math.pi / 2 * side, 4, "Z")); objs.append(r)
    return join(objs, "Obelisk")


def rune_ring():
    """A ring of runes standing upright, 3 m across, facing -Y (the light behind the throne)."""
    objs = []
    n = 32
    for r, w, m in ((1.5, 0.07, "crystal"), (1.14, 0.05, "crystal")):
        for k in range(n):
            a = 2 * math.pi * k / n
            objs.append(box((2 * math.pi * r / n + 0.01, 0.04, w), (r * math.cos(a), 0, r * math.sin(a)), m, rot=(0, -(a + math.pi / 2), 0), name="arc"))
    for k in range(12):
        a = 2 * math.pi * k / 12
        for j in (-1, 1):
            objs.append(box((0.05, 0.04, 0.22), (1.32 * math.cos(a), 0, 1.32 * math.sin(a)), "crystal", rot=(0, -a + 0.6 * j * (1 if k % 3 else 0.2), 0), name="rune"))
    for k in range(8):
        a, b = 2 * math.pi * k / 8, 2 * math.pi * (k + 3) / 8
        p, q = Vector((1.14 * math.cos(a), 0, 1.14 * math.sin(a))), Vector((1.14 * math.cos(b), 0, 1.14 * math.sin(b)))
        objs.append(box(((q - p).length, 0.03, 0.03), (p + q) / 2, "crystal", rot=(0, -math.atan2(q.z - p.z, q.x - p.x), 0), name="star"))
    return join(objs, "RuneRing")


def tower_big():
    """A great eight-sided tower 1.9 m across and 7 m tall: rough courses, two ledges, a jutting crown, arrow slits glowing."""
    rng = random.Random(88)
    objs = [prism(8, 0.9, 6.4, (0, 0, 0), "wall_trim", rot=math.pi / 8, name="core")]
    for side in range(8):
        m = Matrix.Rotation(math.pi / 4 * side, 4, "Z")
        z, c = 0.0, 0
        while z < 6.2:
            h = min(rng.uniform(0.9, 1.15), 6.4 - z)
            cuts = (-0.36, rng.uniform(-0.1, 0.1), 0.36) if c % 2 else (-0.36, 0.36)
            for a, b in zip(cuts, cuts[1:]):
                s = stone((b - a - 0.02, 0.1, h - 0.03), ((a + b) / 2, -0.85, z + h / 2), rng, stone_mat(rng, z, 6.4), name="block", rough=0.014)
                s.data.transform(m); objs.append(s)
            z += h; c += 1
        if side % 2 == 0:
            for zz in (2.6, 5.0):
                s = box((0.13, 0.12, 0.55), (0, -0.86, zz), "door_glow", name="slit"); s.data.transform(m); objs.append(s)
        s = stone((0.5, 0.28, 0.5), (0, -1.02, 6.95), rng, stone_mat(rng), name="merlon"); s.data.transform(m); objs.append(s)
    for z, r in ((1.7, 0.98), (4.2, 0.98)):
        objs.append(prism(8, r, 0.16, (0, 0, z), "coping", rot=math.pi / 8, name="ledge"))
    objs += [prism(8, 0.9, 0.4, (0, 0, 6.1), "wall_face_dark", top=1.18, rot=math.pi / 8, name="corbel"), prism(8, 1.2, 0.22, (0, 0, 6.5), "coping", rot=math.pi / 8, name="crown")]
    return join(objs, "TowerBig")


def cliff(seed, w, d, h):
    """A hanging mass of rock under the hall's floor, its top at z = 0: big faceted chunks tapering down."""
    rng = random.Random(seed)
    objs = []
    for k in range(6):
        t = k / 5
        o = rock(seed * 10 + k, (w * (0.55 - 0.3 * t) * rng.uniform(0.8, 1.1), d * (0.5 - 0.28 * t) * rng.uniform(0.8, 1.1), h * 0.24), "chunk", "dungeon_stone" if k < 2 else "dungeon_dark")
        objs.append(move(o, (rng.uniform(-0.18, 0.18) * w, rng.uniform(-0.15, 0.15) * d, -h * (0.14 + 0.72 * t))))
    o = join(objs, "Cliff%d" % seed)
    for v in o.data.vertices:   # flat on top: nothing of it may come through the floor
        v.co.z = min(v.co.z, 0.0)
    return o


def float_isle():
    """A broken piece of the dungeon floating off: a slab of floor on a rock, a stump of wall, a few tiles."""
    rng = random.Random(71)
    objs = [move(rock(5, (1.3, 0.9, 0.55), "rock", "dungeon_dark"), (0, 0, -0.45)), move(rock(6, (0.6, 0.45, 0.8), "rock2", "dungeon_dark"), (0.1, 0, -1.0)),
            box((1.8, 1.2, 0.14), (0, 0, -0.02), "paver", bevel=0.03, name="slab")]
    for k in range(4):
        objs.append(stone((0.42, 0.36, 0.34), (-0.6 + 0.3 * (k % 2), 0.3, 0.2 + 0.32 * (k // 2)), rng, stone_mat(rng), name="block"))
    objs.append(prism(8, 0.2, 0.9, (0.5, 0.1, 0.0), "marble", top=0.18, name="column"))
    return join(objs, "FloatIsle")


def carpet(name, main, trim):
    """A metre of carpet along y: 1.5 wide, trimmed, worn."""
    objs = [box((1.5, 1.0, 0.02), (0, 0, 0.01), trim, name="edge"), box((1.26, 1.0, 0.026), (0, 0, 0.013), main, name="cloth")]
    objs.append(box((0.3, 0.3, 0.03), (0, 0, 0.015), trim, rot=(0, 0, math.pi / 4), name="diamond"))
    return join(objs, name)


def stone_block():
    """An obstacle for the board: a squat cracked block with a carved rook crest, 0.75 m."""
    rng = random.Random(51)
    objs = [stone((0.84, 0.84, 0.16), (0, 0, 0.08), rng, "statue_dark", name="foot", rough=0.008), stone((0.66, 0.66, 0.46), (0, 0, 0.39), rng, "statue", name="die", rough=0.02),
            stone((0.8, 0.8, 0.14), (0, 0, 0.67), rng, "statue_dark", name="cap", rough=0.012)]
    s = flat(TOWER_SIGIL, (0, 0, 0), "inlay", 0.05, "y"); objs.append(move(s, (0, -0.3, 0.26), k=0.8))
    o = join(objs, "StoneBlock"); floor_up(o); return o


def lantern():
    """A wall lantern on an iron arm, its pane aglow (its back on y = 0)."""
    objs = [box((0.1, 0.06, 0.3), (0, -0.03, 0.3), "iron", name="plate"), box((0.05, 0.36, 0.05), (0, -0.2, 0.42), "iron", name="arm"),
            prism(6, 0.11, 0.26, (0, -0.36, 0.06), "door_glow", top=0.13, name="pane"), prism(6, 0.16, 0.12, (0, -0.36, 0.32), "iron", top=0.03, name="hat"), prism(6, 0.14, 0.04, (0, -0.36, 0.02), "iron", name="dish")]
    return join(objs, "Lantern")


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
    "BoardWhite0": lambda: board_tile("BoardWhite0", "board_white", 1), "BoardWhite1": lambda: board_tile("BoardWhite1", "board_white", 2), "BoardWhite2": lambda: board_tile("BoardWhite2", "board_white", 3),
    "BoardBlack0": lambda: board_tile("BoardBlack0", "board_black", 4), "BoardBlack1": lambda: board_tile("BoardBlack1", "board_black", 5), "BoardBlack2": lambda: board_tile("BoardBlack2", "board_black", 6),
    "RimEdge": rim_edge, "RimCorner": rim_corner, "Paver0": lambda: paver(0), "Paver1": lambda: paver(1), "Paver2": lambda: paver(2), "Paver3": lambda: paver(3),
    "Column": column, "ColumnStump": column_stump, "ColumnFallen": column_fallen, "Arcade": arcade, "ArcadeBroken": arcade_broken, "Balustrade": balustrade,
    "GateFrame": gate_frame, "GateLeaf": gate_leaf, "GateSeal": gate_seal, "Pilaster": pilaster,
    "BannerRed": lambda: hall_banner("BannerRed", "banner_red", TOWER_SIGIL, "inlay"), "BannerGreen": lambda: hall_banner("BannerGreen", "banner_green", DROP, "hall_slime"),
    "BannerGold": lambda: hall_banner("BannerGold", "cape_red", COIN, "gold"), "BannerViolet": lambda: hall_banner("BannerViolet", "banner_violet", CROWN, "crystal"),
    "StatuePawn": lambda: statue("Pawn"), "StatueRook": lambda: statue("Rook"), "StatueBishop": lambda: statue("Bishop"), "StatueKnight": lambda: statue("Knight"),
    "StatueKing": lambda: statue("King"), "StatueQueen": lambda: statue("Queen"), "ChainSpan": chain_span, "WeaponRack": weapon_rack, "Shield": shield,
    "Chest": chest, "CoinHeap": coin_heap, "CrateStack": crate_stack, "AuctionStand": auction_stand,
    "SlimePool1": lambda: slime_pool(1), "SlimePool2": lambda: slime_pool(2), "Pod1": lambda: pod(1, 0.9), "Pod2": lambda: pod(2, 1.9),
    "Root1": lambda: root(1, 2.4), "Root2": lambda: root(2, 3.2), "Vine": vine, "Mushrooms": mushrooms,
    "Throne": throne, "Crystal1": lambda: crystal(1, 0.9), "Crystal2": lambda: crystal(2, 1.9), "Obelisk": obelisk, "RuneRing": rune_ring,
    "TowerBig": tower_big, "Cliff1": lambda: cliff(1, 3.4, 2.6, 3.0), "Cliff2": lambda: cliff(2, 2.4, 2.2, 4.2), "FloatIsle": float_isle,
    "CarpetRed": lambda: carpet("CarpetRed", "banner_red", "inlay"), "CarpetViolet": lambda: carpet("CarpetViolet", "banner_violet", "crystal_dark"),
    "StoneBlock": stone_block, "Lantern": lantern,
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
