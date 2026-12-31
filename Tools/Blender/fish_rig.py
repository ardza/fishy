# Fishy regular fish: smooth body swept along its length, fins, two-joint tail, cartoon face.
# Blender: Z up, fish faces -Y.  python -I fish_rig.py -- export <outdir>   |   preview <frames_dir>
import bpy, bmesh, math, sys
from mathutils import Vector, Matrix, Euler

args = sys.argv[sys.argv.index("--") + 1:]
MODE, OUT = args[0], args[1]

def lin(h):
    c = [int(h[i:i+2], 16) / 255 for i in (0, 2, 4)]
    return [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c] + [1]

FISH = {
    "PebblePerch":   dict(L=0.5,  body="FF9E3D", belly="FFE0B5", fin="FF6F3D", stripe="FFC46B", angry=False, chunky=1.0),
    "GrumpyGrouper": dict(L=0.95, body="6FA86B", belly="D9EFC4", fin="4E7F4B", stripe="5A9157", angry=True,  chunky=1.15),
    "BruiserBass":   dict(L=1.6,  body="5C6FB8", belly="CFD8FF", fin="3D4A8A", stripe="4A5CA0", angry=True,  chunky=1.1),
}
INK, WHITE = "23202E", "FFFFFF"

def smoothstep(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a))); return t * t * (3 - 2 * t)

def build(name, at=(0, 0, 0), collection=None):
    sp = FISH[name]; L = sp["L"]; ch = sp["chunky"]
    sc = bpy.context.scene
    # Skeleton: Body (front), Spine (back half), Tail (fin). Bones run from nose (-Y) to tail (+Y).
    ad = bpy.data.armatures.new(name + "Skel"); ao = bpy.data.objects.new(name + "_Armature", ad)
    sc.collection.objects.link(ao); ao.location = at
    bpy.context.view_layer.objects.active = ao
    bpy.ops.object.mode_set(mode='EDIT')
    b0 = ad.edit_bones.new("Body"); b0.head = (0, -0.1 * L, 0); b0.tail = (0, 0.1 * L, 0)
    b1 = ad.edit_bones.new("Spine"); b1.head = (0, 0.1 * L, 0); b1.tail = (0, 0.33 * L, 0); b1.parent = b0
    b2 = ad.edit_bones.new("Tail"); b2.head = (0, 0.33 * L, 0); b2.tail = (0, 0.6 * L, 0); b2.parent = b1
    bpy.ops.object.mode_set(mode='OBJECT')
    G = ["Body", "Spine", "Tail"]

    bm = bmesh.new(); dl = bm.verts.layers.deform.verify()
    MATS = []
    def mi(h):
        if h not in MATS: MATS.append(h)
        return MATS.index(h)
    def weights(y):
        s = (y / L) + 0.5            # 0 at nose, 1 at tail tip
        k1 = smoothstep(0.45, 0.62, s); k2 = smoothstep(0.72, 0.84, s)
        return {"Body": 1 - k1, "Spine": k1 * (1 - k2), "Tail": k2}
    def finish(verts, color, wfn=None):
        idx = mi(color); fs = set()
        for v in verts:
            for f in v.link_faces: fs.add(f)
            for g, w in (wfn(v.co) if wfn else weights(v.co.y)).items():
                if w > 1e-4: v[dl][G.index(g)] = w
        for f in fs: f.material_index = idx; f.smooth = True

    # Body: rings of ellipses along Y with a fishy radius profile; belly colour on the lower half.
    rings, segs = 28, 32
    def prof(s):  # s 0 nose .. 1 tail root
        return (math.sin(math.pi * min(1, s ** 0.75)) ** 0.8) * (1 - 0.65 * smoothstep(0.6, 1.0, s)) + 0.02
    ring_verts = []
    for i in range(rings + 1):
        s = i / rings
        y = -0.5 * L + s * 0.82 * L
        r = prof(s)
        rw, rh = 0.21 * L * r * ch, 0.29 * L * r * ch
        row = []
        for j in range(segs):
            a = j / segs * math.tau
            row.append(bm.verts.new((math.cos(a) * rw, y, math.sin(a) * rh - 0.02 * L * r)))
        ring_verts.append(row)
    nose = bm.verts.new((0, -0.5 * L - 0.01 * L, -0.01 * L)); tailc = bm.verts.new((0, 0.32 * L + 0.01, 0))
    body_faces = []
    for i in range(rings):
        for j in range(segs):
            a, b = ring_verts[i][j], ring_verts[i][(j + 1) % segs]
            c, d = ring_verts[i + 1][(j + 1) % segs], ring_verts[i + 1][j]
            body_faces.append(bm.faces.new((a, b, c, d)))
    for j in range(segs):
        body_faces.append(bm.faces.new((nose, ring_verts[0][(j + 1) % segs], ring_verts[0][j])))
        body_faces.append(bm.faces.new((tailc, ring_verts[-1][j], ring_verts[-1][(j + 1) % segs])))
    allv = [v for row in ring_verts for v in row] + [nose, tailc]
    for v in allv:
        for g, w in weights(v.co.y).items():
            if w > 1e-4: v[dl][G.index(g)] = w
    cb, cl, cs = mi(sp["body"]), mi(sp["belly"]), mi(sp["stripe"])
    for f in body_faces:
        cz = sum(v.co.z for v in f.verts) / len(f.verts); cy = sum(v.co.y for v in f.verts) / len(f.verts)
        stripe = abs(((cy / L) * 6.0) % 1.0 - 0.5) < 0.12 and cz > 0 and -0.2 * L < cy < 0.2 * L
        f.material_index = cl if cz < -0.05 * L else (cs if stripe else cb); f.smooth = True

    def ellip(center, radii, rot=(0, 0, 0), segsu=20, segsv=10):
        r = bmesh.ops.create_uvsphere(bm, u_segments=segsu, v_segments=segsv, radius=1)
        M = Matrix.Translation(center) @ Euler([math.radians(x) for x in rot]).to_matrix().to_4x4() @ Matrix.Diagonal((*radii, 1))
        bmesh.ops.transform(bm, matrix=M, verts=r["verts"]); return r["verts"]
    def fin(points, thick, color, wfn=None):
        # A flat fin from an outline in the YZ plane (x = 0), slightly puffy.
        top = [bm.verts.new((thick, p[0], p[1])) for p in points]
        bot = [bm.verts.new((-thick, p[0], p[1])) for p in points]
        bm.faces.new(top); bm.faces.new(list(reversed(bot)))
        n = len(points)
        for i in range(n):
            bm.faces.new((top[i], bot[i], bot[(i + 1) % n], top[(i + 1) % n]))
        finish(top + bot, color, wfn); return top + bot

    # Tail fin: a big fan with a notch.
    tw = lambda co: {"Tail": 1}
    fin([(0.3 * L, 0), (0.56 * L, 0.24 * L), (0.5 * L, 0.02 * L), (0.5 * L, -0.02 * L), (0.56 * L, -0.24 * L)], 0.012 * L, sp["fin"], tw)
    # Dorsal fin with spikes (spikier when angry)
    spikes = 4 if sp["angry"] else 3
    pts = [(-0.18 * L, 0.2 * L * ch)]
    for k in range(spikes):
        y0 = -0.18 * L + (k + 0.5) / spikes * 0.4 * L
        pts.append((y0, (0.38 if sp["angry"] else 0.33) * L * ch))
        pts.append((y0 + 0.2 / spikes * L, 0.29 * L * ch))
    pts.append((0.24 * L, 0.17 * L * ch))
    fin(pts, 0.01 * L, sp["fin"])
    # Belly fin
    fin([(0.05 * L, -0.2 * L), (0.2 * L, -0.3 * L), (0.22 * L, -0.15 * L)], 0.01 * L, sp["fin"])
    # Side fins (rotated outward)
    for s in (1, -1):
        v = fin([(-0.12 * L, -0.06 * L), (0.02 * L, -0.12 * L), (0.0, -0.03 * L)], 0.008 * L, sp["fin"], lambda co: {"Body": 1})
        bmesh.ops.rotate(bm, verts=v, cent=(0, -0.05 * L, -0.06 * L), matrix=Matrix.Rotation(math.radians(55 * s), 3, 'Y'))
        bmesh.ops.translate(bm, verts=v, vec=(0.19 * L * s * ch, 0, 0))
    # Eyes: big whites, pupils looking forward, a shine; brows when angry
    bw = lambda co: {"Body": 1}
    for s in (1, -1):
        ex = 0.15 * L * s * ch
        finish(ellip((ex, -0.3 * L, 0.07 * L), (0.07 * L, 0.075 * L, 0.085 * L)), WHITE, bw)
        finish(ellip((ex + 0.035 * L * s, -0.33 * L, 0.06 * L), (0.035 * L, 0.04 * L, 0.048 * L)), INK, bw)
        finish(ellip((ex + 0.055 * L * s, -0.345 * L, 0.08 * L), (0.012 * L, 0.012 * L, 0.014 * L)), WHITE, bw)
        if sp["angry"]:
            v = ellip((ex + 0.01 * L * s, -0.31 * L, 0.165 * L), (0.075 * L, 0.03 * L, 0.018 * L))
            bmesh.ops.rotate(bm, verts=v, cent=(ex, -0.31 * L, 0.165 * L), matrix=Matrix.Rotation(math.radians(-28 * s), 3, 'Y'))
            finish(v, INK, bw)
    # Lips and teeth
    finish(ellip((0, -0.5 * L, -0.03 * L), (0.07 * L, 0.035 * L, 0.035 * L)), "FF5D73", bw)
    if sp["angry"]:
        for s in (1, -1):
            r = bmesh.ops.create_cube(bm, size=1)
            bmesh.ops.transform(bm, matrix=Matrix.Translation((0.028 * L * s, -0.515 * L, -0.06 * L)) @ Matrix.Diagonal((0.022 * L, 0.012 * L, 0.03 * L, 1)), verts=r["verts"])
            finish(r["verts"], WHITE, bw)
    else:
        # Cheeky blush for the small one
        for s in (1, -1):
            finish(ellip((0.16 * L * s, -0.38 * L, -0.04 * L), (0.02 * L, 0.03 * L, 0.018 * L)), "FF9FB8", bw)

    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for h in MATS:
        m = bpy.data.materials.get("C_" + h) or bpy.data.materials.new("C_" + h)
        m.use_nodes = True
        m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin(h)
        m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.45
        me.materials.append(m)
    mo = bpy.data.objects.new("Body", me); sc.collection.objects.link(mo)
    for g in G: mo.vertex_groups.new(name=g)
    mo.parent = ao
    md = mo.modifiers.new("Skeleton", 'ARMATURE'); md.object = ao
    return ao, mo

if MODE == "export":
    import os
    for name in FISH:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        ao, mo = build(name)
        for o in bpy.data.objects: o.select_set(True)
        bpy.context.view_layer.objects.active = ao
        path = os.path.join(OUT, f"Fish_{name}.fbx")
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                                 bake_anim=False, axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                                 primary_bone_axis='Y', secondary_bone_axis='X', armature_nodetype='NULL')
        print("EXPORTED", path, len(mo.data.vertices))
else:
    import os
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    fish = [build("PebblePerch", (-1.7, 0.2, 0.32)), build("GrumpyGrouper", (-0.45, 0, 0.5)), build("BruiserBass", (1.35, 0.3, 0.75))]
    for ao, _ in fish:
        for b in ao.pose.bones: b.rotation_mode = 'XYZ'
    g = bpy.data.objects.new("Ground", bpy.data.meshes.new("G")); sc.collection.objects.link(g)
    gbm = bmesh.new(); bmesh.ops.create_grid(gbm, x_segments=1, y_segments=1, size=30); gbm.to_mesh(g.data); gbm.free()
    gm = bpy.data.materials.new("Sand"); gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin("FFE39A"); g.data.materials.append(gm)
    w = bpy.data.worlds.new("Sky"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = lin("A8DDFF")
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sc.collection.objects.link(sun)
    sun.data.energy = 3.2; sun.data.angle = math.radians(6); sun.rotation_euler = (math.radians(45), 0, math.radians(30))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 50
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 10; sc.cycles.use_denoising = True
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x, sc.render.resolution_y = 854, 480
    sc.render.use_freestyle = True; sc.render.line_thickness_mode = 'ABSOLUTE'; sc.render.line_thickness = 1.6
    fs = sc.view_layers[0].freestyle_settings
    ls = fs.linesets.new("Ink") if len(fs.linesets) == 0 else fs.linesets[0]
    if ls.linestyle is None: ls.linestyle = bpy.data.linestyles.new("InkStyle")
    ls.linestyle.color = lin(INK)[:3]
    import os as _o; N = int(_o.environ.get("FRAMES", "60"))
    for fr in range(N):
        t = fr / 24.0
        for i, (ao, _) in enumerate(fish):
            # Swim wiggle: body sways a little, spine and tail more (the same wag the game uses)
            wag = math.sin(t * 9 + i)
            ao.rotation_euler = (0, 0, math.radians(wag * 6 + [70, -105, 75][i]))
            ao.location.z = [0.32, 0.5, 0.75][i] + abs(math.sin(t * 3 + i)) * 0.04
            ao.pose.bones["Spine"].rotation_euler = (0, 0, math.radians(wag * 14))
            ao.pose.bones["Tail"].rotation_euler = (0, 0, math.radians(math.sin(t * 9 + i - 0.9) * 28))
        cam.location = (math.sin(t * 0.25) * 0.6 - 0.1, -6.4, 1.6)
        cam.rotation_euler = (Vector((-0.1, 0, 0.5)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = f"{OUT}/f_{fr:04d}.png"
        bpy.ops.render.render(write_still=True)
