"""Ready_pieces (textured with one palette) -> painted figures like Tools/Blender/pieces.py: vertex colours, z up from 0,
    "$BLENDER" -b --factory-startup --python Tools/Blender/ready_pieces.py -- ~/Downloads/Ready_pieces Assets/Art/Figures /tmp/lineup.png
centred, facing -Y, the artist's proportions kept, a White and a darker Black of each. Then a lineup render."""
import bpy, os, sys, math, colorsys, array
from mathutils import Vector, Matrix
args = sys.argv[sys.argv.index("--")+1:]
src, out, shots = args[0], args[1], args[2]
SCALE = 1.03 / 9.13          # the King as tall as the old one; everyone else by the artist's measure
NAMES = {"King": "King", "Queen": "Queen", "Rook": "Rook", "Bishop": "Bishop", "Knight": "Knight", "Pawn_1": "Pawn", "Pawn_2": "Pawn2"}
bpy.ops.wm.read_factory_settings(use_empty=True)
pal = bpy.data.images.load(os.path.join(src, "Palette - Towa.png"))
W, H = pal.size
px = array.array("f", [0.0]) * (W * H * 4)
pal.pixels.foreach_get(px)

def sample(u, v):
    x = min(W - 1, max(0, int((u % 1.0) * W))); y = min(H - 1, max(0, int((v % 1.0) * H)))
    i = (y * W + x) * 4
    return px[i], px[i + 1], px[i + 2]

GAMMA = {"King": 0.6}   # his robe is near black: raised more, or he is a hole in the board

def lift(c, g=0.85):
    """The artist's colours, the darkest raised a little: a near-black robe reads as navy in the dungeon's dim light."""
    h, s, v = colorsys.rgb_to_hsv(*c)
    return colorsys.hsv_to_rgb(h, s, 0.08 + 0.92 * v ** g)

def dark(c, g=0.85):
    """The same piece on a dark cell: the artist's colours, only somewhat darker, so it stays itself."""
    h, s, v = colorsys.rgb_to_hsv(*lift(c, g))
    return colorsys.hsv_to_rgb(h, s, v * 0.72)

def paint(o, f):
    me = o.data
    uv = me.uv_layers.active.data
    for a in list(me.color_attributes): me.color_attributes.remove(a)
    col = me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    for p in me.polygons:
        u = sum(uv[i].uv.x for i in p.loop_indices) / p.loop_total
        v = sum(uv[i].uv.y for i in p.loop_indices) / p.loop_total
        c = f(sample(u, v))
        for i in p.loop_indices: col.data[i].color_srgb = (c[0], c[1], c[2], 1.0)

row = []
for name, kind in NAMES.items():
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(src, name + ".fbx"))
    new = [o for o in bpy.data.objects if o not in before]
    o = [x for x in new if x.type == "MESH"][0]
    for x in new:
        if x != o: bpy.data.objects.remove(x)
    o.parent = None
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bb = [Vector(c) for c in o.bound_box]
    lo = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb))); hi = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
    o.data.transform(Matrix.Scale(SCALE, 4) @ Matrix.Translation(-Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z))))
    o.data.materials.clear()
    g = GAMMA.get(kind, 0.85)
    for side, f in (("White", lambda c: lift(c, g)), ("Black", lambda c: dark(c, g))):
        part = o.copy(); part.data = o.data.copy(); part.name = kind + side
        bpy.context.scene.collection.objects.link(part)
        paint(part, f)
        bpy.ops.object.select_all(action="DESELECT"); part.select_set(True); bpy.context.view_layer.objects.active = part
        bpy.ops.export_scene.fbx(filepath=os.path.join(out, kind + side + ".fbx"), use_selection=True, object_types={"MESH"}, mesh_smooth_type="FACE",
                                 colors_type="SRGB", apply_scale_options="FBX_SCALE_UNITS", add_leaf_bones=False, bake_anim=False)
        row.append(part)
        print(kind + side, "h", round(part.dimensions.z, 3), "tris", sum(len(p.vertices) - 2 for p in part.data.polygons))
    bpy.data.objects.remove(o)

for i, part in enumerate(row):
    part.location = ((i // 2) * 0.9 - 3.0, 0.9 if i % 2 else -0.3, 0)
scene = bpy.context.scene
scene.render.engine = "BLENDER_WORKBENCH"
scene.display.shading.color_type = "VERTEX"; scene.display.shading.light = "STUDIO"; scene.display.shading.show_cavity = True
scene.render.resolution_x, scene.render.resolution_y = 1600, 700
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); scene.collection.objects.link(cam); scene.camera = cam
cam.data.type = "ORTHO"; cam.data.ortho_scale = 7.0
cam.location = (0, -8, 5.2); cam.rotation_euler = (math.radians(58), 0, 0)
scene.render.filepath = shots
bpy.ops.render.render(write_still=True)
