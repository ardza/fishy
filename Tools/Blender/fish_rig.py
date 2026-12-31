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
    "PebblePerch":   dict(L=0.5,  body="C98A3E", belly="E6D3A8", fin="A8652F", stripe="8E6A35", angry=False, chunky=0.85),
    "GrumpyGrouper": dict(L=0.95, body="7C8A55", belly="CFC9A0", fin="5E6B40", stripe="5B6A3E", angry=True,  chunky=0.95),
    "BruiserBass":   dict(L=1.6,  body="56704F", belly="D6D2B4", fin="3F5539", stripe="445A3E", angry=True,  chunky=0.9),
    # Lake fish: a slim zig-zagging trout with a pink side line, and a long low spotted pike.
    "SilverTrout":   dict(L=0.6,  body="8E9C86", belly="E8E2D0", fin="77836C", stripe="C98A86", angry=False, chunky=0.85, deep=0.19, pattern="lateral"),
    # Boss: Mawgrim, the Drowned King. A huge armoured pike: plated back, a ridge of bone spikes,
    # small burning eyes, a barnacle crown and a jaw full of teeth.
    "Mawgrim":       dict(L=4.2,  body="3A4436", belly="8C8A6E", fin="2A3128", stripe="566150", angry=True,  chunky=0.9, deep=0.17, pattern="plates", boss=True),
    "SnappyPike":    dict(L=1.25, body="66743F", belly="D8D2A6", fin="525C35", stripe="ADAA72", angry=True,  chunky=0.85, deep=0.15, pattern="spots"),
}
INK, WHITE = "1E1C24", "F4F1EA"
SMOOTH = {INK, WHITE}   # eyes are smooth, everything else low-poly facets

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
        for f in fs: f.material_index = idx; f.smooth = color in SMOOTH

    # Body: rings of ellipses along Y with a fishy radius profile; belly colour on the lower half.
    rings, segs = 11, 9
    def prof(s):  # s 0 nose .. 1 tail root
        return (math.sin(math.pi * min(1, s ** 0.75)) ** 0.8) * (1 - 0.65 * smoothstep(0.6, 1.0, s)) + 0.02
    ring_verts = []
    for i in range(rings + 1):
        s = i / rings
        y = -0.5 * L + s * 0.82 * L
        r = prof(s)
        rw, rh = 0.15 * L * r * ch, sp.get("deep", 0.26) * L * r * ch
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
    import random as _r; spot_rng = _r.Random(7)
    for f in body_faces:
        cz = sum(v.co.z for v in f.verts) / len(f.verts); cy = sum(v.co.y for v in f.verts) / len(f.verts)
        pat = sp.get("pattern", "bands")
        if pat == "lateral":     # a pink line along each side
            # the faces a line just above the middle of each side passes through
            zs = [v.co.z for v in f.verts]
            stripe = min(zs) < 0.012 * L < max(zs) and -0.32 * L < cy < 0.3 * L
        elif pat == "plates":    # armour: alternating plates across the back
            ry = int((cy / L + 0.5) * 11); rz = int((cz / L + 0.2) * 14)
            stripe = cz > -0.01 * L and (ry + rz) % 2 == 0 and -0.4 * L < cy < 0.3 * L
        elif pat == "spots":     # pale spots scattered over the back and sides
            stripe = cz > -0.02 * L and spot_rng.random() < 0.15 and -0.35 * L < cy < 0.28 * L
        else:
            stripe = abs(((cy / L) * 6.0) % 1.0 - 0.5) < 0.12 and cz > 0 and -0.2 * L < cy < 0.2 * L
        f.material_index = cl if cz < -0.05 * L else (cs if stripe else cb); f.smooth = False

    def ellip(center, radii, rot=(0, 0, 0), segsu=20, segsv=10):
        r = bmesh.ops.create_uvsphere(bm, u_segments=segsu, v_segments=segsv, radius=1)
        M = Matrix.Translation(center) @ Euler([math.radians(x) for x in rot]).to_matrix().to_4x4() @ Matrix.Diagonal((*radii, 1))
        bmesh.ops.transform(bm, matrix=M, verts=r["verts"]); return r["verts"]
    def fin(points, thick, color, wfn=None):
        # A flat fin from an outline in the YZ plane (x = 0), slightly puffy.
        top = [bm.verts.new((thick, p[0], p[1])) for p in points]
        bot = [bm.verts.new((-thick, p[0], p[1])) for p in points]
        f1 = bm.faces.new(top); f2 = bm.faces.new(list(reversed(bot)))
        bmesh.ops.triangulate(bm, faces=[f1, f2], quad_method='BEAUTY', ngon_method='EAR_CLIP')
        n = len(points)
        for i in range(n):
            bm.faces.new((top[i], bot[i], bot[(i + 1) % n], top[(i + 1) % n]))
        finish(top + bot, color, wfn); return top + bot

    # Tail fin: a big fan with a notch.
    tw = lambda co: {"Tail": 1}
    fin([(0.3 * L, 0), (0.56 * L, 0.24 * L), (0.5 * L, 0.02 * L), (0.5 * L, -0.02 * L), (0.56 * L, -0.24 * L)], 0.012 * L, sp["fin"], tw)
    # Dorsal fin with spikes (spikier when angry)
    spikes = 7 if sp.get("boss") else (4 if sp["angry"] else 3)
    # The fin's base follows the top of the body and sinks a little into it, so it is always attached.
    def body_r(y):
        return prof(max(0.0, min(1.0, (y + 0.5 * L) / (0.82 * L))))
    dp = sp.get("deep", 0.26)
    top = lambda y: L * body_r(y) * (dp * ch - 0.02) * 0.82
    bottom = lambda y: -L * body_r(y) * (dp * ch + 0.02) * 0.82
    y_a, y_b = (-0.3 * L, 0.24 * L) if sp.get("boss") else (-0.16 * L, 0.2 * L)
    pts = []
    for k in range(spikes):
        y0 = y_a + k / spikes * (y_b - y_a)
        y1 = y_a + (k + 0.6) / spikes * (y_b - y_a)
        pts.append((y0, top(y0) + (0.02 if k else 0.0) * L))
        pts.append((y1, top(y1) + (0.09 if sp.get("boss") else 0.13 if sp["angry"] else 0.1) * L * (1 - 0.25 * k / spikes)))
    pts.append((y_b, top(y_b)))
    # back along the base, inside the body
    for k in range(6, -1, -1):
        y = y_a + k / 6 * (y_b - y_a)
        pts.append((y, top(y) - 0.04 * L))
    fin(pts, 0.01 * L, sp["fin"])
    # Belly fin, hanging from the underside
    fin([(0.04 * L, bottom(0.04 * L) + 0.03 * L), (0.2 * L, bottom(0.2 * L) - 0.08 * L), (0.22 * L, bottom(0.22 * L) + 0.02 * L)], 0.01 * L, sp["fin"])
    # Side fins (rotated outward)
    for s in (1, -1):
        v = fin([(-0.12 * L, -0.06 * L), (0.02 * L, -0.12 * L), (0.0, -0.03 * L)], 0.008 * L, sp["fin"], lambda co: {"Body": 1})
        bmesh.ops.rotate(bm, verts=v, cent=(0, -0.05 * L, -0.06 * L), matrix=Matrix.Rotation(math.radians(55 * s), 3, 'Y'))
        bmesh.ops.translate(bm, verts=v, vec=(0.13 * L * s * ch, 0, 0))
    # Eyes: big whites, pupils looking forward, a shine; brows when angry
    bw = lambda co: {"Body": 1}
    for s in (1, -1):
        ex = 0.15 * L * s * ch
        ex = 0.085 * L * s * ch
        if sp.get("boss"):   # sockets, not big cartoon whites
            # sunk into the skull: only a sliver stands proud of the head
            finish(ellip((0.092 * L * s, -0.3 * L, 0.06 * L), (0.035 * L, 0.04 * L, 0.032 * L), segsu=12, segsv=8), INK, bw)
        else:
            finish(ellip((ex + 0.01 * L * s, -0.29 * L, 0.07 * L), (0.075 * L, 0.075 * L, 0.078 * L), segsu=20, segsv=12), WHITE, bw)
        if sp.get("boss"):   # small, deep-set, burning eyes
            finish(ellip((0.118 * L * s, -0.305 * L, 0.06 * L), (0.01 * L, 0.024 * L, 0.02 * L), segsu=10, segsv=6), "FFB020", bw)
            finish(ellip((0.125 * L * s, -0.31 * L, 0.06 * L), (0.005 * L, 0.006 * L, 0.014 * L), segsu=8, segsv=6), INK, bw)   # a slit pupil
        else:
            finish(ellip((ex + 0.08 * L * s, -0.31 * L, 0.066 * L), (0.012 * L, 0.015 * L, 0.015 * L), segsu=10, segsv=6), INK, bw)
        if sp["angry"]:
            if sp.get("boss"):   # a heavy bony ridge over each eye, flush with the skull, slanting down to the snout
                bx, bz = 0.09 * L * s, 0.088 * L
                v = ellip((bx, -0.3 * L, bz), (0.04 * L, 0.06 * L, 0.014 * L), segsu=6, segsv=4)
                bmesh.ops.rotate(bm, verts=v, cent=(bx, -0.3 * L, bz), matrix=Matrix.Rotation(math.radians(-18), 3, 'X') @ Matrix.Rotation(math.radians(-20 * s), 3, 'Y'))
            else:
                bz = 0.155 * L
                v = ellip((ex + 0.02 * L * s, -0.29 * L, bz), (0.06 * L, 0.02 * L, 0.014 * L), segsu=6, segsv=4)
                bmesh.ops.rotate(bm, verts=v, cent=(ex, -0.29 * L, bz), matrix=Matrix.Rotation(math.radians(-28 * s), 3, 'Y'))
            finish(v, INK, bw)
    # Lips and teeth
    finish(ellip((0, -0.5 * L, -0.03 * L), (0.06 * L, 0.03 * L, 0.025 * L), segsu=8, segsv=4), "6E4A3A", bw)
    if sp.get("boss"):
        # A long pike jaw lined with teeth, and a crown of barnacles on the head.
        for k in range(6):
            for s in (1, -1):
                r = bmesh.ops.create_cone(bm, cap_ends=True, segments=4, radius1=0.012 * L, radius2=0.0, depth=0.04 * L)
                M = Matrix.Translation((0.045 * L * s, -0.49 * L + k * 0.025 * L, -0.055 * L)) @ Matrix.Rotation(math.radians(180), 4, 'X')
                bmesh.ops.transform(bm, matrix=M, verts=r["verts"]); finish(r["verts"], "E8E0C4", bw)
        import random as _rr; crng = _rr.Random(3)
        for k in range(9):
            a = k / 9 * math.pi - math.pi / 2
            p = (math.sin(a) * 0.06 * L, -0.22 * L + crng.uniform(-0.04, 0.04) * L, top(-0.22 * L) - 0.005 * L)
            r = bmesh.ops.create_cone(bm, cap_ends=True, segments=6, radius1=0.022 * L, radius2=0.012 * L, depth=crng.uniform(0.035, 0.06) * L)
            bmesh.ops.transform(bm, matrix=Matrix.Translation(p) @ Matrix.Rotation(math.radians(crng.uniform(-15, 15)), 4, 'Y'), verts=r["verts"])
            finish(r["verts"], "C9C2A6" if k % 2 else "A69E80", bw)
    elif sp["angry"]:
        for s in (1, -1):
            r = bmesh.ops.create_cube(bm, size=1)
            bmesh.ops.transform(bm, matrix=Matrix.Translation((0.028 * L * s, -0.515 * L, -0.06 * L)) @ Matrix.Diagonal((0.022 * L, 0.012 * L, 0.03 * L, 1)), verts=r["verts"])
            finish(r["verts"], WHITE, bw)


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

def _o_env(k):
    import os; return os.environ.get(k)

if MODE == "export":
    import os
    for name in FISH:
        if FISH[name].get("boss"): continue   # bosses are detailed models with their own scripts (boss_mawgrim.py)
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
    LINE = [("PebblePerch", (-3.0, 0.2, 0.32), 70), ("SilverTrout", (-2.0, 0.1, 0.35), 75), ("GrumpyGrouper", (-0.85, 0, 0.5), -105),
            ("SnappyPike", (0.6, 0.2, 0.45), 72), ("BruiserBass", (2.4, 0.3, 0.75), 75)]
    if _o_env("BOSS"): LINE = [("Mawgrim", (0.6, 2.2, 0.9), 70), ("BruiserBass", (-2.4, 0.3, 0.75), 75)]
    fish = [build(n, at) for n, at, _ in LINE]
    for ao, _ in fish:
        for b in ao.pose.bones: b.rotation_mode = 'XYZ'
    g = bpy.data.objects.new("Ground", bpy.data.meshes.new("G")); sc.collection.objects.link(g)
    gbm = bmesh.new(); bmesh.ops.create_grid(gbm, x_segments=1, y_segments=1, size=30); gbm.to_mesh(g.data); gbm.free()
    gm = bpy.data.materials.new("Sand"); gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin("6F8F4E"); g.data.materials.append(gm)
    w = bpy.data.worlds.new("Sky"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = lin("9FC3DA")
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sc.collection.objects.link(sun)
    sun.data.energy = 3.2; sun.data.angle = math.radians(6); sun.rotation_euler = (math.radians(45), 0, math.radians(30))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 50
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 10; sc.cycles.use_denoising = True
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x, sc.render.resolution_y = 854, 480
    sc.render.use_freestyle = False; sc.render.line_thickness_mode = 'ABSOLUTE'; sc.render.line_thickness = 1.6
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
            ao.rotation_euler = (0, 0, math.radians(wag * 6 + LINE[i][2]))
            ao.location.z = LINE[i][1][2] + abs(math.sin(t * 3 + i)) * 0.04
            ao.pose.bones["Spine"].rotation_euler = (0, 0, math.radians(wag * 14))
            ao.pose.bones["Tail"].rotation_euler = (0, 0, math.radians(math.sin(t * 9 + i - 0.9) * 28))
        cam.location = (math.sin(t * 0.25) * 0.6 - 0.2, -8.6, 1.9)
        aim = Vector((-0.2, 0, 0.5))
        if _o.environ.get("FOCUS"):      # "x,dist": a close look at one spot of the line-up
            fx, fd = (float(v) for v in _o.environ["FOCUS"].split(","))
            aim = Vector((fx, 0.15, 0.45)); cam.location = (fx + 0.3, -fd, 0.75)
        cam.rotation_euler = (aim - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = f"{OUT}/f_{fr:04d}.png"
        bpy.ops.render.render(write_still=True)
