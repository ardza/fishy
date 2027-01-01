# Re-imports World_Shore.fbx and prints each object's bounds in GAME (Unity) coordinates, to check axes and scale.
#   python -I verify_map_fbx.py -- ../../Assets/Fishy/Resources/World/World_Shore.fbx
import bpy, sys
from mathutils import Vector
f = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=f)          # default import undoes the export's axis conversion
def unity(v): return Vector((-v.x, v.z, -v.y))   # Blender -> Unity (same mapping as U() in shore_map.py, inverted)
cols = 0
for o in sorted(bpy.data.objects, key=lambda o: o.name):
    if o.type != 'MESH': continue
    pts = [unity(o.matrix_world @ v.co) for v in o.data.vertices]
    lo = Vector([min(p[i] for p in pts) for i in range(3)]); hi = Vector([max(p[i] for p in pts) for i in range(3)])
    if o.name.startswith("Col_"):
        cols += 1
        if cols > 4: continue
    print("%-12s verts %6d  mats %2d  min (%7.2f %6.2f %7.2f)  max (%7.2f %6.2f %7.2f)" % (o.name, len(o.data.vertices), len(o.data.materials), *lo, *hi))
print("COLLIDER BOXES", cols)
g = bpy.data.objects["Ground"]
def height_at(x, z):
    best = None
    for p in g.data.polygons:
        c = unity(g.matrix_world @ p.center)
        if abs(c.x - x) < 0.8 and abs(c.z - z) < 0.8: best = c.y if best is None else max(best, c.y)
    return best
for x, z in ((0, -3), (0, 0.3), (0, 2.0), (0, 3.6), (0, 6), (-3, -9.8), (-3, -12), (20, -20)):
    print("ground near (%g, %g): y = %s" % (x, z, None if height_at(x, z) is None else round(height_at(x, z), 2)))
print("MATERIALS e.g.", sorted(m.name for m in bpy.data.materials)[:5])
