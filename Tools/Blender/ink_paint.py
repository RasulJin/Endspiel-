"""The ink-style vertex paint shared by Ashen Gambit's Blender generators (board.py, and the props and surroundings that
follow). Import it from a script run by Blender and call finish(obj, palette) on each finished part before export.

What a part leaves with:
- RGB: the way the game-asset-pipeline's blender_palette_paint.py bakes it (base colour = palette[material name], times
  the wash in concave places by the mean signed dihedral angle of each welded vertex), but with the drybrush on convex
  edges near zero, since in the ink style the outline draws the edges, not a light rim. Faces turned straight up keep
  their base colour, so the wash stays in cracks, chips and joints instead of smudging across a top.
- Alpha: where AshenLit may hatch: 0 on faces narrower than HATCH_MIN, where ink lines 8 cm apart would only show as
  dashes, 1 elsewhere. Measured on the modelled faces, before triangulation, so slivers of a big face keep its hatching.
- Only triangles, none degenerate: Unity's own split of a notched n-gon can overlap itself and z-fight into dotted lines.
"""
import bmesh

WASH, DRYBRUSH = 0.4, 0.03   # concave places down to x0.6; convex edges up to only x1.03
HATCH_MIN = 0.08             # metres: narrower faces (tile sides, rail steps, studs) carry no hatching


def linear(h):   # "#RRGGBB" (sRGB) -> linear floats
    c = [int(h.lstrip("#")[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return [x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c]


def mark_hatch(o):
    """Face attribute "ink": 1 where the face is at least HATCH_MIN wide (a triangle's height over its longest edge, a
    bigger face's area over its longest edge), else 0."""
    me = o.data
    ink = me.attributes.get("ink") or me.attributes.new("ink", "FLOAT", "FACE")
    for poly in me.polygons:
        vs = [me.vertices[i].co for i in poly.vertices]
        longest = max((vs[i] - vs[(i + 1) % len(vs)]).length for i in range(len(vs)))
        width = (2 if len(vs) == 3 else 1) * poly.area / max(longest, 1e-9)
        ink.data[poly.index].value = 1.0 if width >= HATCH_MIN else 0.0


def tidy(o):
    """Only triangles, none degenerate (face attributes such as "ink" go with the pieces)."""
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-5, edges=bm.edges[:])
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="BEAUTY")
    bm.to_mesh(o.data); bm.free()


def paint(o, palette):
    """Corner colour attribute "Col": palette base x wash (x the near-zero drybrush), alpha from the "ink" face attribute
    (1 if it was never marked). A material outside the palette fails with a KeyError naming it."""
    me = o.data
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-5)
    key = lambda co: tuple(round(x * 1e4) for x in co)
    fac = {}
    for v in bm.verts:
        angs = [e.calc_face_angle_signed(0.0) if len(e.link_faces) == 2 else 0.0 for e in v.link_edges]
        c = (sum(angs) / len(angs) if angs else 0.0) / 0.5
        fac[key(v.co)] = (1 - WASH * min(max(-c, 0), 1)) * (1 + DRYBRUSH * min(max(c, 0), 1))
    bm.free()
    for ca in list(me.color_attributes):
        me.color_attributes.remove(ca)
    ca = me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    ink = me.attributes.get("ink")
    names = [m.name for m in me.materials]
    for poly in me.polygons:
        base = linear(palette[names[poly.material_index]])
        alpha = ink.data[poly.index].value if ink else 1.0
        for li in poly.loop_indices:
            f = fac[key(me.vertices[me.loops[li].vertex_index].co)]
            if poly.normal.z > 0.99:
                f = max(f, 1.0)
            ca.data[li].color = (*(min(1.0, x * f) for x in base), alpha)
    me.color_attributes.active_color = ca
    if ink:
        me.attributes.remove(ink)


def finish(o, palette):
    """Everything a part needs before export, in order: hatch mask, triangles, paint."""
    mark_hatch(o)
    tidy(o)
    paint(o, palette)
