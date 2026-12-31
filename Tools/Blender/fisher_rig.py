# Fishy fishers: one smooth skinned mesh, a skeleton with knees and elbows, and the animation set.
# Blender coordinates: Z up, character faces -Y. Run:  python -I rig.py -- <kind> <out.fbx> [preview_dir action,action...]
import bpy, bmesh, math, sys
from mathutils import Vector, Matrix, Quaternion, Euler

args = sys.argv[sys.argv.index("--") + 1:]
KIND, OUT_FBX = args[0], args[1]
PREVIEW = args[2] if len(args) > 2 else None
PREVIEW_ACTIONS = args[3].split(",") if len(args) > 3 else []

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.fps = 24

def lin(h):
    c = [int(h[i:i+2], 16) / 255 for i in (0, 2, 4)]
    return [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c] + [1]

STYLE = {
  "Harpooner": dict(coat="FFD84A", trim="E0A800", pants="3D4A8A", boot="2F6B4F", skin="FFD7B0", hair="E0772E", H=1.1, W=0.92, HD=1.0),
  "Gutter":    dict(coat="2EC4A6", trim="17907A", pants="3B3550", boot="5A3A2A", skin="E8B48C", hair="2B2230", H=0.9, W=1.06, HD=1.05),
  "Anchor":    dict(coat="FF6FA8", trim="D9437E", pants="2E3A6E", boot="3A3346", skin="F2C29B", hair="EDEDED", H=1.0, W=1.3, HD=0.95),
}
st = STYLE[KIND]; H, W, HD = st["H"], st["W"], st["HD"]
INK, WHITE = "23202E", "FFFFFF"

# ---------------- skeleton ----------------
hipZ = 0.52 * H
chestZ = hipZ + 0.18 * H
neckZ = hipZ + 0.5 * H
headR = 0.42 * HD
headZ = neckZ - 0.07
shX, shZ = 0.3 * W, hipZ + 0.42 * H
armLen = 0.42
legX = 0.12 * W
kneeZ = hipZ * 0.5
ankleZ = 0.1

BONES = [  # name, head, tail, parent
    ("Hips", (0, 0, hipZ), (0, 0, chestZ), None),
    ("Chest", (0, 0, chestZ), (0, 0, neckZ), "Hips"),
    ("Head", (0, 0, neckZ), (0, 0, neckZ + 0.5), "Chest"),
]
for s, n in ((1, "L"), (-1, "R")):
    x = shX * s
    BONES += [
        (f"UpperArm.{n}", (x, 0, shZ), (x + 0.03 * s, 0, shZ - armLen * 0.5), "Chest"),
        (f"ForeArm.{n}", (x + 0.03 * s, 0, shZ - armLen * 0.5), (x + 0.04 * s, 0, shZ - armLen), f"UpperArm.{n}"),
        (f"Hand.{n}", (x + 0.04 * s, 0, shZ - armLen), (x + 0.045 * s, 0, shZ - armLen - 0.12), f"ForeArm.{n}"),
        (f"Thigh.{n}", (legX * s, 0, hipZ), (legX * s, 0, kneeZ), "Hips"),
        (f"Shin.{n}", (legX * s, 0, kneeZ), (legX * s, 0, ankleZ), f"Thigh.{n}"),
        (f"Foot.{n}", (legX * s, 0, ankleZ), (legX * s, -0.17, 0.03), f"Shin.{n}"),
    ]
# Note: Blender's X+ is the character's LEFT when it faces -Y.

arm_data = bpy.data.armatures.new("FisherSkeleton")
arm_obj = bpy.data.objects.new("Armature", arm_data)
sc.collection.objects.link(arm_obj)
bpy.context.view_layer.objects.active = arm_obj
bpy.ops.object.mode_set(mode='EDIT')
for name, h, t, p in BONES:
    b = arm_data.edit_bones.new(name)
    b.head, b.tail = Vector(h), Vector(t)
    if p: b.parent = arm_data.edit_bones[p]; b.use_connect = False
    b.roll = 0
bpy.ops.object.mode_set(mode='OBJECT')
GROUPS = [b[0] for b in BONES]

# ---------------- mesh ----------------
bm = bmesh.new()
dl = bm.verts.layers.deform.verify()
MATS = []
def mat_index(h):
    if h not in MATS: MATS.append(h)
    return MATS.index(h)

def smoothstep(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)

def add(geom_fn, color, weight_fn):
    """geom_fn(bm) -> new verts; weight_fn(co) -> {bone: w}."""
    before = set(bm.verts)
    geom_fn(bm)
    new = [v for v in bm.verts if v not in before]
    mi = mat_index(color)
    faces = set()
    for v in new:
        for f in v.link_faces: faces.add(f)
        ws = weight_fn(v.co)
        tot = sum(ws.values()) or 1
        for bn, w in ws.items():
            if w > 0: v[dl][GROUPS.index(bn)] = w / tot
    for f in faces:
        f.material_index = mi; f.smooth = True

def ellipsoid(center, radii, rot=(0, 0, 0), segs=(32, 16)):
    def g(bm):
        r = bmesh.ops.create_uvsphere(bm, u_segments=segs[0], v_segments=segs[1], radius=1.0)
        M = Matrix.Translation(center) @ Euler([math.radians(a) for a in rot]).to_matrix().to_4x4() @ Matrix.Diagonal((*radii, 1))
        bmesh.ops.transform(bm, matrix=M, verts=r["verts"])
    return g

def capsule(a, b, r, segs=24, rings=10):
    a, b = Vector(a), Vector(b)
    def g(bm):
        res = bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings * 2, radius=r)
        L = (b - a).length
        for v in res["verts"]:
            v.co.z += L / 2 if v.co.z > 1e-5 else (-L / 2 if v.co.z < -1e-5 else 0)
        d = (b - a).normalized()
        q = Vector((0, 0, 1)).rotation_difference(d)
        M = Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4()
        bmesh.ops.transform(bm, matrix=M, verts=res["verts"])
    return g

def cylinder(center, radius, depth, radii2=None, rot=(0, 0, 0), segs=32):
    def g(bm):
        r = bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=radius, radius2=radii2 if radii2 else radius, depth=depth)
        M = Matrix.Translation(center) @ Euler([math.radians(x) for x in rot]).to_matrix().to_4x4()
        bmesh.ops.transform(bm, matrix=M, verts=r["verts"])
    return g

def box(center, size, rot=(0, 0, 0)):
    def g(bm):
        r = bmesh.ops.create_cube(bm, size=1.0)
        M = Matrix.Translation(center) @ Euler([math.radians(x) for x in rot]).to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1))
        bmesh.ops.transform(bm, matrix=M, verts=r["verts"])
    return g

one = lambda bone: (lambda co: {bone: 1})
def limb(upper, lower, top_z, bottom_z):
    """Smooth bend at the middle joint: weights blend over the knee/elbow."""
    mid = (top_z + bottom_z) / 2
    span = abs(top_z - bottom_z) * 0.18
    def w(co):
        k = smoothstep(mid + span, mid - span, co.z) if top_z > bottom_z else 0
        return {upper: 1 - k, lower: k}
    return w
def body_w(co):
    k = smoothstep(chestZ - 0.08, chestZ + 0.12, co.z)
    return {"Hips": 1 - k, "Chest": k}

for s, n in ((1, "L"), (-1, "R")):
    x = legX * s
    # Trousers: one capsule hip to ankle, bending smoothly at the knee
    add(capsule((x, 0, hipZ + 0.02), (x, 0, ankleZ + 0.12), 0.095), st["pants"], limb(f"Thigh.{n}", f"Shin.{n}", hipZ, ankleZ))
    # Rubber boot with a white band, round toe
    add(cylinder((x, 0, ankleZ + 0.1), 0.105, 0.22, radii2=0.112), st["boot"], one(f"Shin.{n}"))
    add(cylinder((x, 0, ankleZ + 0.215), 0.116, 0.03), WHITE, one(f"Shin.{n}"))
    add(ellipsoid((x, -0.05, 0.065), (0.115, 0.16, 0.075)), st["boot"], one(f"Foot.{n}"))
    # Sleeve: shoulder to wrist with a smooth elbow, cuff, mitten and thumb
    sx = shX * s
    add(capsule((sx, 0, shZ - 0.02), (sx + 0.04 * s, 0, shZ - armLen + 0.04), 0.078), st["coat"], limb(f"UpperArm.{n}", f"ForeArm.{n}", shZ, shZ - armLen))
    add(cylinder((sx + 0.04 * s, 0, shZ - armLen + 0.05), 0.086, 0.05), st["trim"], one(f"ForeArm.{n}"))
    add(ellipsoid((sx + 0.045 * s, 0, shZ - armLen - 0.05), (0.085, 0.08, 0.095)), st["trim"], one(f"Hand.{n}"))
    add(ellipsoid((sx + 0.01 * s, -0.04, shZ - armLen - 0.02), (0.035, 0.035, 0.045)), st["trim"], one(f"Hand.{n}"))

# Raincoat: pear-shaped body, flared hem, collar, buttons
add(ellipsoid((0, 0, hipZ + 0.18 * H), (0.31 * W, 0.26 * W, 0.26 * H)), st["coat"], body_w)
add(ellipsoid((0, 0, hipZ + 0.34 * H), (0.25 * W, 0.21 * W, 0.18 * H)), st["coat"], body_w)
add(cylinder((0, 0, hipZ + 0.02), 0.27 * W, 0.08, radii2=0.3 * W), st["coat"], one("Hips"))
add(cylinder((0, 0, neckZ - 0.03), 0.2 * W, 0.06, radii2=0.17 * W), st["trim"], one("Chest"))
for i in range(3):
    z = hipZ + 0.38 * H - i * 0.12 * H
    # place on the coat surface
    add(ellipsoid((0, -0.262 * W * math.sqrt(max(0.05, 1 - ((z - hipZ - 0.18 * H) / (0.26 * H)) ** 2)) - 0.005, z), (0.03, 0.015, 0.03)), st["trim"], body_w)

# Head
hc = Vector((0, 0, headZ + headR))
add(ellipsoid(hc, (headR, headR * 0.95, headR * 0.95)), st["skin"], one("Head"))
for s in (1, -1):
    add(ellipsoid(hc + Vector((headR * 0.97 * s, 0, -0.02)), (0.05, 0.04, 0.08)), st["skin"], one("Head"))
# Hair tufts under the hat
for x, y, z in ((-0.3, 0.1, 0.05), (0.3, 0.1, 0.05), (0, 0.33, 0.02), (-0.2, 0.28, 0.0), (0.2, 0.28, 0.0)):
    add(ellipsoid(hc + Vector((x * HD, y * HD, z)), (0.1, 0.1, 0.09)), st["hair"], one("Head"))
# Face (front is -Y)
fy = -headR * 0.9
for s in (1, -1):
    add(ellipsoid(hc + Vector((0.14 * s * HD, fy, 0.02)), (0.075, 0.035, 0.1)), WHITE, one("Head"))
    add(ellipsoid(hc + Vector((0.14 * s * HD, fy - 0.03, 0.0)), (0.043, 0.02, 0.06)), INK, one("Head"))
    add(ellipsoid(hc + Vector((0.14 * s * HD + 0.015, fy - 0.045, 0.03)), (0.015, 0.008, 0.015)), WHITE, one("Head"))
    tilt = (20 if KIND == "Gutter" else -8) * s
    add(box(hc + Vector((0.15 * s * HD, fy - 0.01, 0.17)), (0.13, 0.03, 0.035), (0, tilt, 0)), st["hair"] if KIND != "Anchor" else "BDBDBD", one("Head"))
    add(ellipsoid(hc + Vector((0.26 * s * HD, fy * 0.88, -0.1)), (0.05, 0.02, 0.025)), "FF9FB8", one("Head"))
add(ellipsoid(hc + Vector((0, fy - 0.04, -0.06)), (0.055, 0.05, 0.045)), "F5A97F", one("Head"))
add(box(hc + Vector((0, fy + 0.0, -0.19)), (0.08, 0.02, 0.025)), INK, one("Head"))
for s in (1, -1):
    add(box(hc + Vector((0.06 * s, fy + 0.01, -0.175)), (0.05, 0.02, 0.025), (0, -30 * s, 0)), INK, one("Head"))
if KIND == "Anchor":
    add(ellipsoid(hc + Vector((0, -0.12, -0.26)), (0.31, 0.21, 0.21)), st["hair"], one("Head"))
    add(ellipsoid(hc + Vector((0, -0.15, -0.4)), (0.19, 0.15, 0.15)), st["hair"], one("Head"))
    add(capsule(hc + Vector((-0.07, fy - 0.02, -0.12)), hc + Vector((0.07, fy - 0.02, -0.12)), 0.03), st["hair"], one("Head"))
if KIND == "Gutter":
    add(box(hc + Vector((-0.22, fy * 0.95, 0.08)), (0.12, 0.02, 0.04), (0, 35, 0)), "F2E3C6", one("Head"))
if KIND == "Harpooner":
    for x, z in ((-0.2, -0.04), (-0.25, 0.0), (0.2, -0.04), (0.25, 0.0)):
        add(ellipsoid(hc + Vector((x, fy * 0.95, z)), (0.013, 0.006, 0.013)), "D9823F", one("Head"))

me = bpy.data.meshes.new(f"Fisher_{KIND}")
bm.to_mesh(me); bm.free()
for h in MATS:
    m = bpy.data.materials.new(f"C_{h}"); m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin(h)
    m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.5
    m.diffuse_color = lin(h)
    me.materials.append(m)
body_obj = bpy.data.objects.new(f"Body", me)
sc.collection.objects.link(body_obj)
for g in GROUPS: body_obj.vertex_groups.new(name=g)
body_obj.parent = arm_obj
mod = body_obj.modifiers.new("Skeleton", 'ARMATURE'); mod.object = arm_obj

# The rain hat is its own mesh ("Hat") so the game can hide it when another hat is worn.
bm = bmesh.new(); dl = bm.verts.layers.deform.verify()
hatc = hc + Vector((0, 0.02, 0.2 * HD))
add(ellipsoid(hatc + Vector((0, 0, 0.04)), (0.43 * HD, 0.43 * HD, 0.28 * HD)), st["coat"], one("Head"))
add(cylinder(hatc + Vector((0, 0, -0.04)), 0.44 * HD, 0.03), st["trim"], one("Head"))
add(ellipsoid(hatc + Vector((0, 0.04, -0.06)), (0.56 * HD, 0.6 * HD, 0.015), rot=(-8, 0, 0)), st["coat"], one("Head"))
hme = bpy.data.meshes.new("Hat"); bm.to_mesh(hme); bm.free()
for h in MATS: hme.materials.append(bpy.data.materials[f"C_{h}"])
hat_obj = bpy.data.objects.new("Hat", hme); sc.collection.objects.link(hat_obj)
for g in GROUPS: hat_obj.vertex_groups.new(name=g)
hat_obj.parent = arm_obj
hm = hat_obj.modifiers.new("Skeleton", 'ARMATURE'); hm.object = arm_obj

# ---------------- animation ----------------
pb = arm_obj.pose.bones
for b in pb: b.rotation_mode = 'XYZ'

def key(frame, pose):
    """pose: {bone: (rx, ry, rz) degrees, optional 'loc': (x,y,z)} — rotations in bone-local space."""
    for b in pb:
        r = pose.get(b.name, (0, 0, 0))
        b.rotation_euler = Euler([math.radians(a) for a in r])
        b.keyframe_insert("rotation_euler", frame=frame)
        if b.name == "Hips":
            b.location = Vector(pose.get("loc", (0, 0, 0)))
            b.keyframe_insert("location", frame=frame)

def action(name, frames, fn, cyclic=False):
    act = bpy.data.actions.new(name); act.use_fake_user = True
    arm_obj.animation_data_create(); arm_obj.animation_data.action = act
    for f in range(frames + 1):
        key(f, fn(f / frames))
    act.frame_range = (0, frames)
    if cyclic:
        try: act.use_cyclic = True
        except Exception: pass
    return act

S = math.sin; C = math.cos; TAU = math.tau
# Sign guide (bones point down the limb): +X rotation swings a down-pointing limb BACKWARD; for the spine (+Z bones) +X leans BACK.
# Z rotation on arms: +Z on the left arm (X+) raises it outward... checked in previews.

def legs_walk(p, amp, knee, lift):
    pose = {}
    for side, ph in (("L", 0.0), ("R", 0.5)):
        a = TAU * (p + ph)
        thigh = -amp * S(a)                          # forward when negative
        swing = max(0.0, S(a + 0.9))                 # swing phase lifts the shin
        shin = knee * swing + 4
        foot = -thigh * 0.6 - shin * 0.5             # keep the sole roughly flat
        pose[f"Thigh.{side}"] = (thigh, 0, 0)
        pose[f"Shin.{side}"] = (shin, 0, 0)
        pose[f"Foot.{side}"] = (foot * 0.6, 0, 0)
    return pose

def walk(p):
    pose = legs_walk(p, 32, 62, 0.05)
    a = TAU * p
    pose["loc"] = (0, 0, abs(C(a)) * -0.035 + 0.01)   # Hips location is in bone space: Y is up the bone
    pose["loc"] = (0, abs(S(a)) * 0.035 - 0.02, 0)
    pose["Hips"] = (-4, 0, 6 * S(a))
    pose["Chest"] = (-3 + 2 * S(2 * a), 0, -9 * S(a))
    pose["Head"] = (4 - 2 * S(2 * a), 0, 4 * S(a))
    for side, sg in (("L", 1), ("R", -1)):
        sw = 24 * S(a) * sg
        pose[f"UpperArm.{side}"] = (sw, 0, 6 * sg)
        pose[f"ForeArm.{side}"] = (-18 - max(0, -sw) * 0.6, 0, 0)
        pose[f"Hand.{side}"] = (-5, 0, 0)
    return pose

def run(p):
    pose = legs_walk(p, 42, 85, 0.1)
    a = TAU * p
    pose["loc"] = (0, abs(S(a)) * 0.07 - 0.04, 0)
    pose["Hips"] = (-12, 0, 8 * S(a))
    pose["Chest"] = (-6, 0, -12 * S(a))
    pose["Head"] = (12, 0, 5 * S(a))
    for side, sg in (("L", 1), ("R", -1)):
        sw = 45 * S(a) * sg
        pose[f"UpperArm.{side}"] = (sw, 0, 10 * sg)
        pose[f"ForeArm.{side}"] = (-80, 0, 0)
    return pose

def idle(p):
    a = TAU * p
    b = S(a)
    return {"loc": (0, -0.008 + b * 0.006, 0), "Chest": (-1 + b * 1.5, 0, 0), "Head": (b * -1.5, 0, S(a * 2) * 1.5),
            "UpperArm.L": (b * 2, 0, 6), "UpperArm.R": (-b * 2, 0, -6), "ForeArm.L": (-8, 0, 0), "ForeArm.R": (-8, 0, 0),
            "Thigh.L": (0, 0, 2), "Thigh.R": (0, 0, -2)}

# Upper body: right arm holds things out in front (rod / weapon). Hand.R is the grip.
def rod_hold(p):
    a = TAU * p
    return {"UpperArm.R": (-40 + S(a) * 2, 0, -8), "ForeArm.R": (-50, 0, 0), "Hand.R": (-10, 0, 0),
            "UpperArm.L": (-20, 0, 8), "ForeArm.L": (-60, 0, 0), "Chest": (0, 0, 4)}

def lerp_pose(A, B, t):
    out = {}
    for k in set(A) | set(B):
        a = A.get(k, (0, 0, 0)); b = B.get(k, (0, 0, 0))
        out[k] = tuple(x + (y - x) * t for x, y in zip(a, b))
    return out

def ease(t): return t * t * (3 - 2 * t)

def cast(p):
    # 0..0.45 wind back over the shoulder, 0.45..0.6 whip forward, 0.6..1 follow through and settle
    back = {"UpperArm.R": (-170, 0, -15), "ForeArm.R": (-70, 0, 0), "Hand.R": (25, 0, 0), "Chest": (6, 0, -25), "Head": (0, 0, 10),
            "UpperArm.L": (-40, 0, 20), "ForeArm.L": (-50, 0, 0), "Thigh.R": (10, 0, 0), "Thigh.L": (-8, 0, 0), "Shin.R": (8, 0, 0)}
    whip = {"UpperArm.R": (-75, 0, -5), "ForeArm.R": (-15, 0, 0), "Hand.R": (-30, 0, 0), "Chest": (-12, 0, 15), "Head": (6, 0, -6),
            "UpperArm.L": (10, 0, 15), "ForeArm.L": (-30, 0, 0), "Thigh.L": (-15, 0, 0), "Shin.L": (10, 0, 0), "Thigh.R": (12, 0, 0), "loc": (0, -0.04, 0)}
    hold = rod_hold(0)
    if p < 0.45: return lerp_pose(hold, back, ease(p / 0.45))
    if p < 0.6: return lerp_pose(back, whip, ease((p - 0.45) / 0.15))
    return lerp_pose(whip, hold, ease((p - 0.6) / 0.4))

def cast_windup(p):
    # sampled by charge 0..1 in game
    return cast(p * 0.45)

def reel(p):
    a = TAU * p
    pose = rod_hold(0)
    pose["UpperArm.L"] = (-45 + S(a) * 12, 0, 18 + C(a) * 6)
    pose["ForeArm.L"] = (-70 + C(a) * 20, 0, 0)
    pose["Chest"] = (-4, 0, 6 + S(a) * 2)
    pose["UpperArm.R"] = (-35 + S(a * 2) * 3, 0, -8)
    return pose

def yank(p):
    up = {"UpperArm.R": (-160, 0, -10), "ForeArm.R": (-40, 0, 0), "Hand.R": (20, 0, 0), "UpperArm.L": (-150, 0, 15), "ForeArm.L": (-40, 0, 0),
          "Chest": (18, 0, 0), "Hips": (8, 0, 0), "Head": (-10, 0, 0), "Thigh.L": (-20, 0, 0), "Thigh.R": (15, 0, 0), "Shin.L": (15, 0, 0), "loc": (0, -0.05, 0)}
    hold = rod_hold(0)
    if p < 0.35: return lerp_pose(hold, up, ease(p / 0.35))
    return lerp_pose(up, hold, ease((p - 0.35) / 0.65))

def fight_ready(p):
    a = TAU * p
    return {"UpperArm.R": (-30, 0, -10), "ForeArm.R": (-70, 0, 0), "Hand.R": (-10, 0, 0), "UpperArm.L": (-35, 0, 15), "ForeArm.L": (-80, 0, 0),
            "Thigh.L": (-10, 0, 4), "Thigh.R": (12, 0, -4), "Shin.L": (10, 0, 0), "Shin.R": (14, 0, 0), "Chest": (-4 + S(a) * 1.5, 0, 10),
            "Hips": (0, 0, -6), "loc": (0, -0.03 + S(a) * 0.006, 0), "Head": (2, 0, -8)}

def attack_light(p):
    wind = {"UpperArm.R": (-130, 0, -40), "ForeArm.R": (-60, 0, 0), "Hand.R": (20, 0, 0), "Chest": (0, 0, -30), "UpperArm.L": (-30, 0, 20), "ForeArm.L": (-80, 0, 0)}
    hit = {"UpperArm.R": (-60, 0, 20), "ForeArm.R": (-10, 0, 0), "Hand.R": (-30, 0, 0), "Chest": (-8, 0, 30), "UpperArm.L": (10, 0, 15), "ForeArm.L": (-60, 0, 0),
           "Thigh.R": (-14, 0, 0), "Shin.R": (10, 0, 0), "Thigh.L": (12, 0, 0), "loc": (0, -0.03, 0)}
    rest = fight_ready(0)
    if p < 0.3: return lerp_pose(rest, wind, ease(p / 0.3))
    if p < 0.45: return lerp_pose(wind, hit, ease((p - 0.3) / 0.15))
    return lerp_pose(hit, rest, ease((p - 0.45) / 0.55))

def attack_heavy(p):
    wind = {"UpperArm.R": (-175, 0, -10), "ForeArm.R": (-60, 0, 0), "Hand.R": (30, 0, 0), "UpperArm.L": (-170, 0, 10), "ForeArm.L": (-60, 0, 0),
            "Chest": (15, 0, -10), "Hips": (6, 0, 0), "Head": (-8, 0, 0), "Thigh.R": (14, 0, 0), "Thigh.L": (-6, 0, 0), "loc": (0, 0.03, 0)}
    slam = {"UpperArm.R": (-50, 0, 0), "ForeArm.R": (-5, 0, 0), "Hand.R": (-40, 0, 0), "UpperArm.L": (-55, 0, 0), "ForeArm.L": (-10, 0, 0),
            "Chest": (-30, 0, 5), "Hips": (-10, 0, 0), "Head": (15, 0, 0), "Thigh.L": (-35, 0, 0), "Shin.L": (40, 0, 0), "Thigh.R": (25, 0, 0), "Shin.R": (30, 0, 0),
            "Foot.L": (-5, 0, 0), "loc": (0, -0.12, 0)}
    rest = fight_ready(0)
    if p < 0.45: return lerp_pose(rest, wind, ease(p / 0.45))
    if p < 0.55: return lerp_pose(wind, slam, ease((p - 0.45) / 0.1))
    if p < 0.7: return slam
    return lerp_pose(slam, rest, ease((p - 0.7) / 0.3))

def block(p):
    a = TAU * p
    return {"UpperArm.R": (-80, 0, -30), "ForeArm.R": (-90, 0, 0), "UpperArm.L": (-85, 0, 35), "ForeArm.L": (-100, 0, 0), "Chest": (-10, 0, 0),
            "Head": (12, 0, 0), "Thigh.L": (-14, 0, 0), "Thigh.R": (14, 0, 0), "Shin.L": (14, 0, 0), "Shin.R": (18, 0, 0),
            "loc": (0, -0.06 + S(a) * 0.004, 0)}

def dodge(p):
    # forward roll: tuck and spin the hips a full turn
    tuck = {"Thigh.L": (-100, 0, 0), "Thigh.R": (-100, 0, 0), "Shin.L": (120, 0, 0), "Shin.R": (120, 0, 0), "Chest": (-40, 0, 0), "Head": (-30, 0, 0),
            "UpperArm.L": (-120, 0, 10), "UpperArm.R": (-120, 0, -10), "ForeArm.L": (-90, 0, 0), "ForeArm.R": (-90, 0, 0)}
    k = S(min(1, p * 1.15) * math.pi)
    pose = lerp_pose({}, tuck, k)
    pose["Hips"] = (-360 * ease(min(1, p * 1.1)), 0, 0)
    pose["loc"] = (0, -0.25 * k, 0)
    return pose

def hit(p):
    k = S(p * math.pi) * (1 - p * 0.3)
    return lerp_pose({}, {"Chest": (20, 0, 8), "Head": (-20, 0, -6), "UpperArm.L": (-30, 0, 40), "UpperArm.R": (-30, 0, -40),
                          "ForeArm.L": (-40, 0, 0), "ForeArm.R": (-40, 0, 0), "loc": (0, -0.04, 0.06)}, k)

def death(p):
    k = ease(min(1, p * 1.3))
    pose = lerp_pose({}, {"Chest": (25, 0, 0), "Head": (-30, 0, 15), "UpperArm.L": (-10, 0, 80), "UpperArm.R": (-10, 0, -80),
                          "Thigh.L": (-30, 0, 10), "Thigh.R": (-10, 0, -10), "Shin.L": (40, 0, 0)}, k)
    pose["Hips"] = (90 * k, 0, 0)
    pose["loc"] = (0, -hipZ * 0.7 * k, 0.25 * k)
    return pose

def eat(p):
    a = TAU * p * 3
    return {"UpperArm.L": (-60, 0, 25), "ForeArm.L": (-115 + S(a) * 10, 0, 0), "Hand.L": (-20, 0, 0), "Head": (-6 + S(a) * 4, 0, 0)}

ACTIONS = [("Idle", 48, idle, True), ("Walk", 24, walk, True), ("Run", 16, run, True),
           ("RodHold", 48, rod_hold, True), ("Cast", 24, cast, False), ("CastWindup", 24, cast_windup, False), ("Reel", 12, reel, True), ("Yank", 18, yank, False),
           ("FightReady", 36, fight_ready, True), ("AttackLight", 14, attack_light, False), ("AttackHeavy", 28, attack_heavy, False),
           ("Block", 36, block, True), ("Dodge", 12, dodge, False), ("Hit", 8, hit, False), ("Death", 30, death, False), ("Eat", 24, eat, True)]
made = {}
for name, n, fn, cyc in ACTIONS:
    made[name] = action(name, n, fn, cyc)

# ---------------- grip bones ----------------
# Place a grip in the right mitten so that in the RodHold pose the rod points forward and 40 degrees up.
# Unity attaches rods and weapons along Grip -> GripTip (their +Y), with GripUp giving the roll.
arm_obj.animation_data.action = made["RodHold"]; sc.frame_set(0)
bpy.context.view_layer.update()
hand_pose = arm_obj.matrix_world @ pb["Hand.R"].matrix
hand_rest = arm_obj.matrix_world @ arm_data.bones["Hand.R"].matrix_local
d_world = Vector((0, -math.cos(math.radians(40)), math.sin(math.radians(40))))
u_world = Vector((0, -math.sin(math.radians(40)), -math.cos(math.radians(40))))  # perpendicular, pointing forward-down
to_rest = hand_rest.to_3x3() @ hand_pose.to_3x3().inverted()
d_rest = (to_rest @ d_world).normalized()
u_rest = (to_rest @ u_world).normalized()
palm = Vector(arm_data.bones["Hand.R"].head_local) + Vector((0, 0, -0.05))
bpy.ops.object.mode_set(mode='EDIT')
eb = arm_data.edit_bones
g = eb.new("Grip.R"); g.head = palm; g.tail = palm + d_rest * 0.1; g.parent = eb["Hand.R"]
gt = eb.new("GripTip.R"); gt.head = palm + d_rest * 0.3; gt.tail = palm + d_rest * 0.35; gt.parent = g
gu = eb.new("GripUp.R"); gu.head = palm + u_rest * 0.3; gu.tail = palm + u_rest * 0.35; gu.parent = g
bpy.ops.object.mode_set(mode='OBJECT')
GRIP_DIR = d_rest

# ---------------- export ----------------
for o in bpy.data.objects: o.select_set(o in (arm_obj, body_obj, hat_obj))
bpy.context.view_layer.objects.active = arm_obj
arm_obj.animation_data.action = made["Idle"]
bpy.ops.export_scene.fbx(filepath=OUT_FBX, use_selection=True, object_types={'ARMATURE', 'MESH'},
    add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
    axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', apply_unit_scale=True,
    primary_bone_axis='Y', secondary_bone_axis='X', armature_nodetype='NULL', mesh_smooth_type='FACE')
print("EXPORTED", OUT_FBX, len(me.vertices), "verts", len(MATS), "materials")

# ---------------- optional preview render ----------------
if PREVIEW:
    import os
    os.makedirs(PREVIEW, exist_ok=True)
    g = bpy.data.objects.new("Ground", bpy.data.meshes.new("G")); sc.collection.objects.link(g)
    gbm = bmesh.new(); bmesh.ops.create_grid(gbm, x_segments=1, y_segments=1, size=40); gbm.to_mesh(g.data); gbm.free()
    gm = bpy.data.materials.new("Sand"); gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin("FFE39A"); g.data.materials.append(gm)
    w = bpy.data.worlds.new("Sky"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = lin("A8DDFF")
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sc.collection.objects.link(sun)
    sun.data.energy = 3.2; sun.data.angle = math.radians(6); sun.rotation_euler = (math.radians(45), 0, math.radians(35))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 45
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 12; sc.cycles.use_denoising = True
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x, sc.render.resolution_y = 640, 480
    sc.render.use_freestyle = True; sc.render.line_thickness_mode = 'ABSOLUTE'; sc.render.line_thickness = 1.6
    fs = sc.view_layers[0].freestyle_settings
    ls = fs.linesets.new("Ink") if len(fs.linesets) == 0 else fs.linesets[0]
    if ls.linestyle is None: ls.linestyle = bpy.data.linestyles.new("InkStyle")
    ls.linestyle.color = lin(INK)[:3]
    rodm = bpy.data.meshes.new("Rod"); rbm = bmesh.new()
    bmesh.ops.create_cone(rbm, cap_ends=True, segments=12, radius1=0.02, radius2=0.008, depth=1.5)
    bmesh.ops.translate(rbm, vec=(0, 0, 0.6), verts=rbm.verts); rbm.to_mesh(rodm); rbm.free()
    rm = bpy.data.materials.new("RodWood"); rm.use_nodes = True
    rm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin("8A5A32"); rodm.materials.append(rm)
    rod = bpy.data.objects.new("Rod", rodm); sc.collection.objects.link(rod)
    rod.parent = arm_obj; rod.parent_type = 'BONE'; rod.parent_bone = "Grip.R"
    # bone-parented objects sit at the bone tail, along the bone's Y axis
    rod.matrix_parent_inverse = Matrix.Identity(4)
    rod.location = (0, -0.1, 0); rod.rotation_euler = (math.radians(-90), 0, 0)
    speeds = {"Walk": 1.15, "Run": 4.8}
    fr = 0
    for an in PREVIEW_ACTIONS:
        act = made[an]; arm_obj.animation_data.action = act
        n = int(act.frame_range[1])
        reps = max(1, 48 // n) if an in ("Walk", "Run", "Reel", "Idle") else 1
        travel = 0.0
        for r in range(reps):
            for f in range(n):
                sc.frame_set(f)
                travel += speeds.get(an, 0) / 24.0
                arm_obj.location = (0, -travel, 0)
                base = Vector((0, -travel, 0.95))
                import os as _os
                cam.location = base + (Vector((4.5, 0, 0.1)) if _os.environ.get("SIDE") else Vector((3.4, -2.9, 0.45)))
                cam.rotation_euler = (base - cam.location).to_track_quat('-Z', 'Y').to_euler()
                sc.render.filepath = f"{PREVIEW}/f_{fr:04d}.png"
                bpy.ops.render.render(write_still=True)
                fr += 1
        print("previewed", an, flush=True)
