"""Assemble a whole level in Blender from the kit, by the same map and rules as the Unity preview (VoidShot.cs), and save
it as a .blend to open, fly through and check; also renders a few views to look at without opening it.

    "$BLENDER" -b --factory-startup --python Tools/Blender/level.py -- [--level Levels/level1.txt] [--out Levels/level1.blend]

Every module is built once (kit.py, heroes.py, master.py painted with ink_paint) into a hidden "Modules" collection and
placed as linked copies, sorted into collections: Floor, Walls, Doors, Props, Torches, Lights, Figures, Markers. Walls are
shown full height (the game cuts the near ones away for its camera); every zone is shown (the game hides unopened ones).
Blender's axes: map x -> +X, map rows upward -> +Y (the far side), up = +Z.
"""
import bpy, json, math, os, sys
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ink_paint
import kit
import heroes
import master
from board import reset

ROOT = kit.ROOT
STEP, WALL_H, FIG_SCALE = 0.96, 3.2, 1.3
SPOTS = {}   # name -> (world point, the direction to look from) noted while assembling, for --inspect close-ups
DIRS = [(0, -1, 0.0), (0, 1, math.pi), (1, 0, math.pi / 2), (-1, 0, -math.pi / 2)]   # neighbour, turn of a part whose front is -Y


def cli():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opt = {"level": os.path.join(ROOT, "Assets", "Resources", "Levels", "level1.txt"), "out": None}
    for i in range(0, len(a) - 1, 2):
        opt[a[i].lstrip("-")] = a[i + 1]
    if not opt["out"]:
        opt["out"] = os.path.join(ROOT, "Levels", os.path.splitext(os.path.basename(opt["level"]))[0] + ".blend")
    return opt


def load(path):
    sec, mp, hm, figs = None, [], [], []
    for line in open(path, encoding="utf-8").read().splitlines():
        if line.startswith("#"):
            continue
        if line.startswith("["):
            sec = line.strip()
            continue
        if sec == "[map]":
            mp.append(line)
        elif sec == "[height]":
            hm.append(line)
        elif sec == "[figures]" and line.strip():
            p = line.split()
            figs.append((None if p[0] == "enemy" else p[0], int(p[1]), int(p[2]), p[3] == "key"))
    w = len(mp[0])
    return [r.ljust(w) for r in mp], [r.ljust(w) for r in hm], figs


def int32(v):
    v &= 0xFFFFFFFF
    return v - (1 << 32) if v >= 1 << 31 else v


# ---------------------------------------------------------------- modules

def collection(name, parent=None, hide=False):
    c = bpy.data.collections.new(name)
    (parent or bpy.context.scene.collection).children.link(c)
    if hide:
        c.hide_render = True
        bpy.context.view_layer.layer_collection.children[name].exclude = True
    return c


def build_modules():
    """Every part once, painted, kept out of view; returns name -> mesh."""
    lib = {}
    makers = dict(kit.PARTS)
    makers.update(heroes.PARTS)
    makers["MasterHand"] = lambda: join_hand()
    for name, make in makers.items():
        before = set(bpy.data.objects)
        o = make()
        if name in heroes.PARTS:
            o = kit.join(o, name) if isinstance(o, list) else o
            kit.floor_up(o)
        ink_paint.finish(o, kit.PALETTE)
        o.name = o.data.name = name
        lib[name] = o.data
        for ob in set(bpy.data.objects) - before:
            bpy.data.objects.remove(ob)
    return lib


def join_hand():
    o = kit.join(master.hand(), "MasterHand")
    return o


class Placer:
    def __init__(self, lib, mat):
        self.lib, self.mat = lib, mat
        self.cols = {}

    def col(self, name):
        if name not in self.cols:
            self.cols[name] = collection(name)
        return self.cols[name]

    def put(self, part, at, turn=0.0, group="Props", scale_z=1.0, scale=1.0):
        me = self.lib[part]
        if self.mat and not me.materials or (me.materials and me.materials[0] != self.mat):
            me.materials.clear()
            me.materials.append(self.mat)
        o = bpy.data.objects.new(part, me)
        o.location = Vector(at)
        o.rotation_euler = (0, 0, turn)
        o.scale = (scale, scale, scale * scale_z)
        self.col(group).objects.link(o)
        return o


# ---------------------------------------------------------------- materials, light

def vertex_material():
    m = bpy.data.materials.new("InkVertex")
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    attr = nt.nodes.new("ShaderNodeVertexColor")
    attr.layer_name = "Col"
    nt.links.new(attr.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.85
    return m


def emissive(name, colour, strength):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs["Color"].default_value = (*colour, 1)
    em.inputs["Strength"].default_value = strength
    nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
    return m


def flame(at, size, placer, hot, warm):
    """A fire: three nested cones (white-yellow core, yellow, orange skin) that glow, and a warm point light over it."""
    objs = []
    for k, (r, h, m) in enumerate(((0.05, 0.16, hot), (0.08, 0.26, warm), (0.11, 0.34, warm))):
        bpy.ops.mesh.primitive_cone_add(vertices=7, radius1=r * size / 0.3, radius2=0.0, depth=h * size / 0.3,
                                        location=(at[0], at[1], at[2] + h * size / 0.3 / 2))
        c = bpy.context.active_object
        c.name = "Flame"
        c.data.materials.append(m)
        c.rotation_euler = (0, 0, 0.6 * k)
        for col in c.users_collection:
            col.objects.unlink(c)
        placer.col("Torches").objects.link(c)
        objs.append(c)
    light = bpy.data.lights.new("Fire", "POINT")
    light.color = (1.0, 0.6, 0.29)
    light.energy = 140 * size / 0.3
    light.shadow_soft_size = 0.15
    light.use_shadow = size > 0.4   # only braziers cast shadows: a torch on every fourth face would overflow the buffer
    lo = bpy.data.objects.new("Fire", light)
    lo.location = (at[0], at[1], at[2] + 0.3 * size / 0.3)
    placer.col("Lights").objects.link(lo)


# ---------------------------------------------------------------- the level

def assemble(path):
    mp, hm, figs = load(path)
    w, h = len(mp[0]), len(mp)
    lib = build_modules()
    vmat = vertex_material()
    hot, warm = emissive("FlameCore", (1.0, 0.78, 0.25), 3.0), emissive("Flame", (1.0, 0.38, 0.06), 2.2)
    beam_mat, gold_mat = emissive("Beam", (0.3, 0.85, 0.78), 2.5), emissive("Marker", (0.95, 0.65, 0.2), 0.8)
    P = Placer(lib, vmat)

    def raw(x, y):
        return " " if x < 0 or y < 0 or x >= w or y >= h else mp[h - 1 - y][x]

    def at_(x, y):   # inside the map's rectangle, rock fills every gap: the level is one block of stone
        c = raw(x, y)
        return " " if x < 0 or y < 0 or x >= w or y >= h else ("T" if c == " " else c)

    def lvl(x, y):
        if x < 0 or y < 0 or x >= w or y >= h:
            return 0
        c = hm[h - 1 - y][x]
        return int(c) if c.isdigit() else 0

    def top(x, y):
        return 0.12 + STEP * lvl(x, y)

    def wall(c):
        return c in "TOdKD"

    def door(c):
        return c in "dKD"

    def floor(c):
        return c != " " and not wall(c)

    def cell(x, y, z=0.0):
        return (x - (w - 1) / 2, y - (h - 1) / 2, z)

    def high_beside(x, y):
        t = 0.12
        for dx, dy, _ in DIRS:
            if floor(at_(x + dx, y + dy)):
                t = max(t, top(x + dx, y + dy))
        return t

    tops = {}
    for y in range(h):
        for x in range(w):
            if wall(at_(x, y)) and not door(at_(x, y)) and raw(x, y) != " ":
                tops[(x, y)] = high_beside(x, y) + WALL_H
    fill = [(x, y) for y in range(h) for x in range(w) if raw(x, y) == " "]
    for (x, y) in fill:
        tops[(x, y)] = 0.12 + WALL_H
    for _ in range(w + h):   # rock fill rises to the highest wall round it, so its top never sinks into a pit
        changed = False
        for (x, y) in fill:
            best = max([tops.get((x + dx, y + dy), 0) for dx, dy, _ in DIRS] + [tops[(x, y)]])
            if best > tops[(x, y)] + 1e-6:
                tops[(x, y)] = best
                changed = True
        if not changed:
            break

    for y in range(h):
        for x in range(w):
            c = at_(x, y)
            if c == " ":
                continue
            if wall(c) and not door(c):
                by_door = any(door(at_(x + dx, y + dy)) for dx, dy, _ in DIRS)
                kind = int32(int32(x * 73856093) ^ int32(y * 19349663)) % 20   # same hash and split as VoidShot.cs
                caved = not by_door and (c == "O" or kind < 3)
                half = not by_door and not caved and raw(x, y) != " " and 3 <= kind < 6
                broken = not caved and not half and 6 <= kind < 9
                ft = high_beside(x, y)
                if half and "half" not in SPOTS:
                    for dx, dy, _ in DIRS:
                        if floor(at_(x + dx, y + dy)):
                            SPOTS["half"] = (Vector(cell(x, y, ft + 0.6)), Vector((dx, dy, 0)))
                            break
                if broken and "broken" not in SPOTS:
                    for dx, dy, _ in DIRS:
                        if floor(at_(x + dx, y + dy)):
                            SPOTS["broken"] = (Vector(cell(x, y, ft + 1.4)), Vector((dx, dy, 0)))
                            break
                if caved and "caved" not in SPOTS:
                    for dx, dy, _ in DIRS:
                        if floor(at_(x + dx, y + dy)):
                            SPOTS["caved"] = (Vector(cell(x, y, ft + 0.8)), Vector((dx, dy, 0)))
                            break
                if half:   # broken down to chest height: the floor beyond shows over it
                    P.put("HalfWall%d" % (1 + (x + y) % 2), cell(x, y, ft - 0.12), (x * 5 + y) % 4 * math.pi / 2, "Walls")
                    continue
                if caved:
                    P.put("Ruin1" if (x + y) % 2 else "Ruin2", cell(x, y, ft - 0.12), (x * 3 + y) % 4 * math.pi / 2, "Walls")
                    for dx, dy, _ in DIRS:
                        if at_(x + dx, y + dy) == ".":
                            P.put("RubblePile", cell(x + dx, y + dy, top(x + dx, y + dy)), (x + y) % 4 * math.pi / 2, "Props")
                            break
                    continue
                t = tops[(x, y)]
                P.put("MassWall", cell(x, y), 0.0, "Walls", scale_z=t / 3.2)
                for dx, dy, turn in DIRS:
                    n = at_(x + dx, y + dy)
                    if wall(n):
                        continue
                    mk = (x * 5 + y * 3 + dx + 2 * dy) % 5
                    P.put("MerlonsBroken%d" % (1 + mk % 2) if broken or mk == 4 else "Merlons%d" % (1 + mk % 3), cell(x, y, t), turn, "Walls")
                    if n == " ":   # the level's outer side, toward the void: faced too, so no bare slab shows
                        P.put("FaceWall%d" % (1 + (x + y) % 2), (cell(x, y)[0] + dx * 0.5, cell(x, y)[1] + dy * 0.5, 0.12), turn, "Walls", scale_z=(t - 0.12) / 3.2)
                        continue
                    fz = top(x + dx, y + dy)
                    pick = (x * 7 + y * 3) % 6
                    part = "FaceBroken%d" % (1 + pick % 2) if broken else "FaceNiche" if pick == 0 else "FaceWall%d" % (1 + pick % 2)
                    P.put(part, (cell(x, y)[0] + dx * 0.5, cell(x, y)[1] + dy * 0.5, fz), turn, "Walls")
                    if (x * 11 + y * 7 + dx * 3 + dy) % 4 == 0:   # about one face in four gets a torch
                        base = Vector((cell(x, y)[0] + dx * 0.58, cell(x, y)[1] + dy * 0.58, fz + 1.35))
                        P.put("Torch", base, turn, "Torches", scale=1.3)
                        SPOTS.setdefault("torch", (base.copy(), Vector((dx, dy, 0))))
                        tip = Matrix.Rotation(turn, 3, "Z") @ (Vector(kit.TORCH_TIP) * 1.3)
                        flame(base + tip, 0.3, P, hot, warm)
                continue
            if door(c):
                lv = max(lvl(x + dx, y + dy) for dx, dy, _ in DIRS)
                fz = 0.12 + STEP * lv
                for k in range(lv * 2):
                    P.put("Plinth", cell(x, y, 0.48 * k), 0.0, "Floor")
                along_x = wall(at_(x + 1, y)) or wall(at_(x - 1, y))
                P.put({"K": "LockedDoor", "D": "Door", "d": "InnerDoor"}[c], cell(x, y, fz), 0.0 if along_x else math.pi / 2, "Doors")
                P.put("MassWall", cell(x, y, fz + 1.93), 0.0, "Walls", scale_z=(WALL_H - 1.93) / 3.2)
                if c == "K":
                    o = P.put("LockIcon", cell(x, y, fz + WALL_H + 0.8), 0.0, "Markers", scale=2.2)
                    o.data.materials.clear(); o.data.materials.append(gold_mat)
                continue
            # floor
            lv = lvl(x, y)
            for k in range(lv * 2):
                P.put("Plinth", cell(x, y, 0.48 * k), 0.0, "Floor")
            fz = STEP * lv
            surf = fz + 0.12
            if c in "^v><":
                P.put("StairsTall", cell(x, y, fz), {"^": 0.0, "v": math.pi, ">": -math.pi / 2, "<": math.pi / 2}[c], "Floor")
                continue
            P.put("Planks" if c == "," else "Tile%d" % ((x + y) % 4), cell(x, y, fz), 0.0, "Floor")
            if c == "P":
                P.put("Pillar", cell(x, y, fz), 0.0, "Props")
            elif c == "F":
                P.put("Brazier", cell(x, y, surf), 0.0, "Props")
                flame(Vector(cell(x, y, surf + 1.02)), 0.55, P, hot, warm)
            elif c == "c":
                P.put("Crate", cell(x, y, surf), (x + y) * 0.3, "Props")
            elif c == "o":
                P.put("Barrel", cell(x, y, surf), 0.0, "Props")
            elif c == "x":
                P.put("Bones", cell(x, y, surf), x * 0.7, "Props")
            elif c == "n":
                P.put("Candles", cell(x, y, surf), y * 0.5, "Props")
            elif c == "g":
                P.put("Gold", cell(x, y, surf), x * 0.4, "Props")
            elif c == "E":
                bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=0.3, depth=14, location=cell(x, y, surf + 7))
                b = bpy.context.active_object
                b.name = "ExitBeam"
                b.data.materials.append(beam_mat)
                for col in b.users_collection:
                    col.objects.unlink(b)
                P.col("Markers").objects.link(b)

    for fig, x, y, has_key in figs:
        z = top(x, y)
        o = P.put(fig or "Thief", cell(x, y, z), 0.0 if fig else math.pi, "Figures", scale=FIG_SCALE)
        o.name = fig or "Enemy"
        if not fig:
            o.color = (0.5, 0.65, 0.55, 1.0)
        if has_key:
            k = P.put("Key", cell(x, y, z + 2.3), 0.0, "Markers", scale=2.2)
            k.rotation_euler = (math.pi / 2, 0, 0)
            k.data.materials.clear(); k.data.materials.append(gold_mat)

    hand = P.put("MasterHand", (-w * 0.55, h * 0.55, 6.0), 2.3, "Markers", scale=5.0)
    hand.rotation_euler = (0.35, -0.25, 2.3)
    return w, h, lib


def stage(w, h):
    scene = bpy.context.scene
    try:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    except TypeError:
        scene.render.engine = "BLENDER_EEVEE"
    scene.world = bpy.data.worlds.new("Void")
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.012, 0.008, 0.02, 1)
    bg.inputs["Strength"].default_value = 1.0
    sun = bpy.data.lights.new("Moon", "SUN")
    sun.energy = 1.1
    sun.color = (0.75, 0.7, 0.9)
    so = bpy.data.objects.new("Moon", sun)
    so.rotation_euler = (math.radians(40), 0, math.radians(30))
    bpy.data.collections["Lights"].objects.link(so)
    fill = bpy.data.lights.new("Fill", "SUN")
    fill.energy = 0.25
    fill.color = (0.55, 0.45, 0.6)
    fo = bpy.data.objects.new("Fill", fill)
    fo.rotation_euler = (math.radians(70), 0, math.radians(200))
    bpy.data.collections["Lights"].objects.link(fo)
    scene.render.resolution_x, scene.render.resolution_y = 1600, 900
    try:
        scene.view_settings.view_transform = "Standard"
    except TypeError:
        pass
    cams = {}
    for name, target, dist, pitch, yaw in (("Overview", (0, 0, 0), max(w, h) * 1.35, 52, 15),
                                           ("Party", (-8.5, -5.5, 0.5), 11.0, 50, 15),
                                           ("Hall", (3.5, -2.0, 1.0), 12.0, 48, -20),
                                           ("FromFar", (0, 2, 1), 20.0, 40, 180)):
        cam = bpy.data.objects.new(name, bpy.data.cameras.new(name))
        cam.data.lens = 35
        bpy.data.collections["Lights"].objects.link(cam)
        p, yw = math.radians(pitch), math.radians(yaw)
        off = Vector((-math.sin(yw) * math.cos(p), -math.cos(yw) * math.cos(p), math.sin(p))) * dist
        cam.location = Vector(target) + off
        cam.rotation_euler = (Vector(target) - cam.location).to_track_quat("-Z", "Y").to_euler()
        cams[name] = cam
    scene.camera = cams["Party"]
    return cams


def inspect(w, h):
    """Close-ups for checking the level by eye: fixed places on level 1 and the spots noted while assembling."""
    def cellp(x, y, z):
        return Vector((x - (w - 1) / 2, y - (h - 1) / 2, z))
    shots = [("01_start", cellp(3, 2.5, 0.8), 30, 32, 6.0), ("02_corridor", cellp(9, 2.5, 0.8), -70, 25, 5.0),
             ("03_hall_door", cellp(12, 2.5, 1.2), 90, 12, 4.0), ("04_stairs", cellp(2.5, 7.5, 1.0), 10, 28, 5.0),
             ("05_gallery", cellp(5, 12, 1.5), -140, 35, 7.0), ("06_balcony_edge", cellp(16, 8.6, 0.8), 15, 30, 6.0),
             ("07_locked_door", cellp(17, 11.7, 1.8), 0, 10, 4.2), ("08_vault", cellp(17.5, 14.5, 2.2), 200, 40, 7.0),
             ("09_crypt", cellp(3.5, 14.5, 1.5), 160, 40, 6.5), ("10_rock_edge", cellp(0, 0, 0.5), 45, 12, 9.0),
             ("11_hall", cellp(16.5, 4, 0.8), 210, 30, 7.0), ("12_exit_beam", cellp(17, 16, 2.5), 160, 25, 9.0)]
    for name, (p, d) in SPOTS.items():
        yaw = math.degrees(math.atan2(-d.x, -d.y)) + 180   # stand on the floor side, look at the wall
        shots.append(("20_" + name, p, yaw + 20, 15, 3.0 if name == "torch" else 4.0))
    cams = {}
    for name, target, yaw, pitch, dist in shots:
        cam = bpy.data.objects.new(name, bpy.data.cameras.new(name))
        cam.data.lens = 28
        cam.data.clip_start = max(0.1, dist - 3.0)   # see through walls between the camera and the subject (cut-away view)
        bpy.data.collections["Lights"].objects.link(cam)
        p, yw = math.radians(pitch), math.radians(yaw)
        cam.location = target + Vector((-math.sin(yw) * math.cos(p), -math.cos(yw) * math.cos(p), math.sin(p))) * dist
        cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
        cams[name] = cam
    return cams


def main():
    opt = cli()
    reset()
    w, h, lib = assemble(opt["level"])
    cams = stage(w, h)
    for me in list(bpy.data.meshes):   # leftovers of building the parts
        if me.users == 0 and me not in lib.values():
            bpy.data.meshes.remove(me)
    mods = collection("Modules", hide=True)   # one of each part, out of view, to reuse when editing by hand
    for name, me in lib.items():
        mods.objects.link(bpy.data.objects.new(name, me))
    if "--inspect" not in sys.argv:
        bpy.ops.wm.save_as_mainfile(filepath=opt["out"])
    renders = os.path.join(os.path.dirname(opt["out"]), "renders")
    if "--inspect" in sys.argv:
        cams = inspect(w, h)
        renders = os.path.join(renders, "inspect")
        bpy.context.scene.render.resolution_x, bpy.context.scene.render.resolution_y = 960, 540
    os.makedirs(renders, exist_ok=True)
    for name, cam in cams.items():
        bpy.context.scene.camera = cam
        bpy.context.scene.render.filepath = os.path.join(renders, name + ".png")
        bpy.ops.render.render(write_still=True)
    counts = {c.name: len(c.objects) for c in bpy.data.collections}
    print(json.dumps({"blend": opt["out"], "renders": renders, "objects": counts}))


if __name__ == "__main__":
    main()
