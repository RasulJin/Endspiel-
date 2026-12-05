"""The turn's dice (Blender, headless): a twenty-sided die with raised numbers, the high ones rare (Defs.DiceFaces).

    "$BLENDER" -b --factory-startup --python Tools/Blender/dice.py -- [OUTDIR] [RENDER.png]

One wooden die for both sides: light wood with grain, the numbers burnt in. The body and each number are
separate objects ("Body", "N<number>_<face>") so the game reads which faces carry a number from where they sit. Painted in
vertex colours like the other props; exported to Assets/Art/Props/<Die>.fbx (ModelImport gives them the ink outline).
"""
import bpy, bmesh, os, sys, math, random
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = args[0] if args else os.path.join(ROOT, "Assets", "Art", "Props")
RENDER = args[1] if len(args) > 1 else None
FONT = "/System/Library/Fonts/Supplemental/Luminari.ttf"
NUMBERS = [3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 5, 6, 6, 6, 6, 7, 7, 8, 8]   # as Defs.DiceFaces
RADIUS = 0.6
DICE = {
    "Die": dict(body=(0.74, 0.52, 0.30), dirt=(0.50, 0.32, 0.17), num=(0.17, 0.08, 0.04), grain=True),
}


def paint(o, colour_of):
    """Vertex colours by face: colour_of(face centre, face normal) -> sRGB."""
    me = o.data
    for a in list(me.color_attributes):
        me.color_attributes.remove(a)
    col = me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    for p in me.polygons:
        c = colour_of(p.center, p.normal)
        for i in p.loop_indices:
            col.data[i].color_srgb = (c[0], c[1], c[2], 1.0)


def faces():
    """The icosahedron's twenty faces: centre, outward normal and an "up" toward one corner, numbers spread round it."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=1, radius=RADIUS)
    out = [(f.calc_center_median().copy(), f.normal.copy(), (f.verts[0].co - f.calc_center_median()).normalized()) for f in bm.faces]
    bm.free()
    numbers = NUMBERS[:]
    random.Random(11).shuffle(numbers)
    return list(zip(numbers, out))


def body(spec, rng):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=1, radius=RADIUS)
    me = bpy.data.meshes.new("Body")
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new("Body", me)
    bpy.context.scene.collection.objects.link(o)
    bpy.context.view_layer.objects.active = o
    bev = o.modifiers.new("bevel", "BEVEL")
    bev.width, bev.segments, bev.limit_method = 0.035, 2, "NONE"
    bpy.ops.object.modifier_apply(modifier="bevel")
    # worn: the rounded edges a little darker, as old bone and stone are
    def colour(c, n):
        k = min(1.0, max(0.0, (n.dot(c.normalized()) - 0.9) / 0.08))   # 1 on a face, less on the rounding
        j = rng.uniform(-0.03, 0.03)
        if spec.get("grain"):   # wood: bands along one axis, a little wavy
            j += 0.07 * math.sin(c.z * 40.0 + 3.0 * math.sin(c.x * 9.0)) - 0.02
        return tuple(min(1.0, max(0.0, spec["dirt"][i] + (spec["body"][i] - spec["dirt"][i]) * k + j)) for i in range(3))
    paint(o, colour)
    return o


def number(n, i, centre, normal, up, spec):
    bpy.ops.object.text_add()
    t = bpy.context.active_object
    t.data.body = str(n)
    if os.path.exists(FONT):
        t.data.font = bpy.data.fonts.load(FONT, check_existing=True)
    t.data.size = 0.3
    t.data.resolution_u = 4   # light: twenty of them
    t.data.extrude = 0.014
    t.data.align_x, t.data.align_y = "CENTER", "CENTER"
    bpy.ops.object.convert(target="MESH")
    o = bpy.context.active_object
    o.name = "N%d_%d" % (n, i)
    # lying in XY facing +Z: turn +Z to the face's normal and +Y toward its corner, then set it on the face
    z = Vector(normal).normalized()
    y = (Vector(up) - z * Vector(up).dot(z)).normalized()
    x = y.cross(z)
    o.data.transform(Matrix((x, y, z)).transposed().to_4x4())
    o.location = Vector(centre)
    paint(o, lambda c, nn: spec["num"])
    return o


def build(name, spec):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    rng = random.Random(7)
    parts = [body(spec, rng)] + [number(n, i, c, nv, up, spec) for i, (n, (c, nv, up)) in enumerate(faces())]
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    path = os.path.join(OUT, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, mesh_smooth_type="FACE",
                             colors_type="SRGB", apply_scale_options="FBX_SCALE_UNITS", add_leaf_bones=False, bake_anim=False)
    print("exported", path, sum(len(p.data.polygons) for p in parts), "faces")
    return parts


def render(path):
    """Both dice side by side from three turns, for a quick look."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for i, name in enumerate(DICE):
        for j, turn in enumerate((0, 35, 120)):
            before = set(bpy.data.objects)
            bpy.ops.import_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"))
            new = [o for o in bpy.data.objects if o not in before]
            pivot = bpy.data.objects.new("pivot", None)
            bpy.context.scene.collection.objects.link(pivot)
            for o in new:
                if o.parent is None:
                    o.parent = pivot
            pivot.location = (j * 1.6 - 1.6, 0, i * 1.6)
            pivot.rotation_euler = (math.radians(20 + turn / 4), math.radians(turn / 3), math.radians(turn))
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.color_type = "VERTEX"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.show_cavity = True
    scene.render.resolution_x, scene.render.resolution_y = 1200, 800
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 5.2
    cam.location = (0, -10, 0.8)
    cam.rotation_euler = (math.radians(90), 0, 0)
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


for name, spec in DICE.items():
    build(name, spec)
if RENDER:
    render(RENDER)
