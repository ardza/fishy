import bpy, sys
f = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=f)
arms = [o for o in bpy.data.objects if o.type == 'ARMATURE']
meshes = [o.name for o in bpy.data.objects if o.type == 'MESH']
print("ARMATURES", [a.name for a in arms], "BONES", len(arms[0].data.bones))
print("GRIP", [b for b in ("Grip.R", "GripTip.R", "GripUp.R", "Chest", "Head", "Hand.R") if b in arms[0].data.bones])
print("MESHES", meshes)
print("ACTIONS", len(bpy.data.actions), sorted(a.name.split("|")[-1] for a in bpy.data.actions))
print("MATERIALS", sorted(m.name for m in bpy.data.materials)[:4], "...")
