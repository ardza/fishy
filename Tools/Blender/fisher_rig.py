# Fishy fishers, low-poly look: adult proportions, long limbs, hands with fingers, bulging eyes,
# flat-shaded facets. One skinned mesh, a skeleton with knees and elbows, and the animation set.
# Blender coordinates: Z up, character faces -Y. Run:  python -I rig_lp.py -- <kind> <out.fbx> [preview_dir action,action...]
import bpy, bmesh, math, sys, os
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

# coat = the outfit colour the game recolours (shirt / sweater); shirt2 = second top colour
STYLE = {
  # Tall and lanky: green waders with straps over a long-sleeved shirt, ginger tuft, rain hat
  "Harpooner": dict(coat="D9A93B", pants="4F6B3A", strap="3E5530", boot="2E3A2A", skin="EDC2A0", hair="C4652E",
                    H=1.06, W=0.9, sleeve="long", hat="rain", hatc="E8C547", hair_style="tuft", brows="C4652E"),
  # Shorter and stocky: flannel shirt, rolled sleeves, work trousers, beanie, stubble
  "Gutter":    dict(coat="B5453A", pants="5A4A3A", strap="3A2E26", boot="2B2622", skin="C99772", hair="2B2420",
                    H=0.94, W=1.06, sleeve="rolled", hat="beanie", hatc="3B4252", hair_style="none", brows="2B2420", stubble="8A6A55"),
  # Big and broad: knitted sweater, white beard, flat cap
  "Anchor":    dict(coat="3B4A6B", pants="5B5E66", strap="2C3448", boot="2A2A2E", skin="E3B08E", hair="E6E2DA",
                    H=1.0, W=1.28, sleeve="long", hat="cap", hatc="7A6A55", hair_style="beard", brows="D8D4CC"),
}
st = STYLE[KIND]; H, W = st["H"], st["W"]
INK, WHITE = "1E1C24", "F4F1EA"
SMOOTH = {st["skin"], WHITE, INK, st.get("stubble", "")}   # skin and eyes are smooth; clothes keep the low-poly facets

# ---------------- skeleton ----------------
ankleZ = 0.085
hipZ = 0.92 * H
kneeZ = (hipZ + ankleZ) * 0.5 + 0.02
chestZ = hipZ + 0.2 * H
neckZ = hipZ + 0.52 * H
shX, shZ = 0.19 * W + 0.02, neckZ - 0.06
upLen, foreLen = 0.3 * H, 0.27 * H
legX = 0.095 * W
headBase = neckZ + 0.1           # chin height
HS = 1.35                        # head scale: big heads, like the reference
headTop = headBase + 0.4 * HS

BONES = [  # name, head, tail, parent
    ("Hips", (0, 0, hipZ), (0, 0, chestZ), None),
    ("Chest", (0, 0, chestZ), (0, 0, neckZ), "Hips"),
    ("Head", (0, 0, neckZ), (0, 0, headTop), "Chest"),
]
for s, n in ((1, "L"), (-1, "R")):
    x = shX * s
    BONES += [
        (f"UpperArm.{n}", (x, 0, shZ), (x + 0.03 * s, 0, shZ - upLen), "Chest"),
        (f"ForeArm.{n}", (x + 0.03 * s, 0, shZ - upLen), (x + 0.045 * s, 0, shZ - upLen - foreLen), f"UpperArm.{n}"),
        (f"Hand.{n}", (x + 0.045 * s, 0, shZ - upLen - foreLen), (x + 0.05 * s, 0, shZ - upLen - foreLen - 0.17), f"ForeArm.{n}"),
        (f"Thigh.{n}", (legX * s, 0, hipZ), (legX * s, 0, kneeZ), "Hips"),
        (f"Shin.{n}", (legX * s, 0, kneeZ), (legX * s, 0, ankleZ), f"Thigh.{n}"),
        (f"Foot.{n}", (legX * s, 0, ankleZ), (legX * s, -0.2, 0.03), f"Shin.{n}"),
    ]
BONES.append(("HatPoint", (0, 0.01, headTop - 0.02), (0, 0.01, headTop + 0.1), "Head"))
# The propeller cap's blades turn on their own bone (the game spins it).
BONES.append(("Propeller", (0, 0.012, headTop + 0.15 * HS), (0, 0.012, headTop + 0.22 * HS), "Head"))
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

# ---------------- mesh helpers ----------------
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
    """geom_fn(bm) -> builds geometry; weight_fn(co) -> {bone: w}. Faces stay flat-shaded (faceted look)."""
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
    smooth = color in SMOOTH
    for f in faces:
        f.material_index = mi; f.smooth = smooth

def M_of(center, rot=(0, 0, 0), scale=(1, 1, 1)):
    return Matrix.Translation(center) @ Euler([math.radians(a) for a in rot]).to_matrix().to_4x4() @ Matrix.Diagonal((*scale, 1))

def ellipsoid(center, radii, rot=(0, 0, 0), segs=(10, 6)):
    def g(bm):
        r = bmesh.ops.create_uvsphere(bm, u_segments=segs[0], v_segments=segs[1], radius=1.0)
        bmesh.ops.transform(bm, matrix=M_of(center, rot, radii), verts=r["verts"])
    return g

def box(center, size, rot=(0, 0, 0), M=None):
    def g(bm):
        r = bmesh.ops.create_cube(bm, size=1.0)
        T = (M if M is not None else Matrix.Identity(4)) @ M_of(center, rot, size)
        bmesh.ops.transform(bm, matrix=T, verts=r["verts"])
    return g

def loft(rings, segs=8, cap_top=True, cap_bottom=True, axis_pts=None):
    """rings: list of (z, rx, ry, cx, cy) from bottom to top, each an ellipse around a vertical axis."""
    def g(bm):
        rows = []
        for (z, rx, ry, cx, cy) in rings:
            row = []
            for j in range(segs):
                a = (j + 0.5) / segs * math.tau
                row.append(bm.verts.new((cx + math.cos(a) * rx, cy + math.sin(a) * ry, z)))
            rows.append(row)
        for i in range(len(rows) - 1):
            for j in range(segs):
                bm.faces.new((rows[i][j], rows[i][(j + 1) % segs], rows[i + 1][(j + 1) % segs], rows[i + 1][j]))
        if cap_bottom: bm.faces.new(list(reversed(rows[0])))
        if cap_top: bm.faces.new(rows[-1])
    return g

def tube(points, radii, segs=7):
    """A tube through 3D points (for arms and legs that bend along their length)."""
    def g(bm):
        rows = []
        for i, (p, r) in enumerate(zip(points, radii)):
            p = Vector(p)
            d = (Vector(points[min(i + 1, len(points) - 1)]) - Vector(points[max(i - 1, 0)])).normalized()
            q = Vector((0, 0, 1)).rotation_difference(d)
            rx, ry = (r, r) if not isinstance(r, tuple) else r
            row = []
            for j in range(segs):
                a = (j + 0.5) / segs * math.tau
                row.append(bm.verts.new(p + q @ Vector((math.cos(a) * rx, math.sin(a) * ry, 0))))
            rows.append(row)
        for i in range(len(rows) - 1):
            for j in range(segs):
                bm.faces.new((rows[i][j], rows[i][(j + 1) % segs], rows[i + 1][(j + 1) % segs], rows[i + 1][j]))
        bm.faces.new(list(reversed(rows[0]))); bm.faces.new(rows[-1])
    return g

one = lambda bone: (lambda co: {bone: 1})
def limb(upper, lower, joint_z, span=0.05):
    def w(co):
        k = smoothstep(joint_z + span, joint_z - span, co.z)
        return {upper: 1 - k, lower: k}
    return w
def body_w(co):
    k = smoothstep(chestZ - 0.1, chestZ + 0.1, co.z)
    return {"Hips": 1 - k, "Chest": k}
def neck_w(co):
    k = smoothstep(neckZ - 0.02, neckZ + 0.06, co.z)
    return {"Chest": 1 - k, "Head": k}

# ---------------- legs and boots ----------------
for s, n in ((1, "L"), (-1, "R")):
    x = legX * s
    legw = limb(f"Thigh.{n}", f"Shin.{n}", kneeZ)
    add(tube([(x, 0.0, hipZ + 0.06), (x, -0.005, (hipZ + kneeZ) / 2), (x, -0.01, kneeZ + 0.02), (x, 0.0, kneeZ - 0.06),
              (x, 0.005, ankleZ + 0.2), (x, 0.0, ankleZ + 0.1)],
             [0.088 * W ** 0.5, 0.075 * W ** 0.5, 0.062, 0.06, 0.055, 0.058], segs=8), st["pants"], legw)
    # boot: shaft, foot and sole, angular
    add(tube([(x, 0, ankleZ + 0.16), (x, 0, ankleZ - 0.01)], [0.066, 0.07], segs=8), st["boot"], one(f"Shin.{n}"))
    add(box((x, -0.055, 0.045), (0.11, 0.24, 0.085)), st["boot"], one(f"Foot.{n}"))
    add(box((x, -0.165, 0.035), (0.1, 0.06, 0.065), rot=(-12, 0, 0)), st["boot"], one(f"Foot.{n}"))
    add(box((x, -0.06, 0.008), (0.118, 0.27, 0.018)), "2A2522", one(f"Foot.{n}"))

# ---------------- torso ----------------
pW = W
add(loft([(hipZ - 0.1, 0.17 * pW, 0.12 * pW ** 0.7, 0, 0.0),
          (hipZ + 0.02, 0.165 * pW, 0.115 * pW ** 0.7, 0, 0.0),
          (hipZ + 0.12, 0.15 * pW, 0.11 * pW ** 0.7, 0, -0.005),
          (chestZ + 0.05, 0.17 * pW, 0.125 * pW ** 0.7, 0, -0.01),
          (shZ - 0.04, 0.195 * pW, 0.12 * pW ** 0.7, 0, 0.0),
          (neckZ - 0.02, 0.15 * pW, 0.09 * pW ** 0.7, 0, 0.01),
          (neckZ + 0.005, 0.06, 0.055, 0, 0.01)], segs=10), st["coat"], body_w)
# trousers waist and belt
add(loft([(hipZ - 0.11, 0.175 * pW, 0.125 * pW ** 0.7, 0, 0), (hipZ + 0.0, 0.172 * pW, 0.122 * pW ** 0.7, 0, 0)], segs=10), st["pants"], one("Hips"))
add(loft([(hipZ - 0.005, 0.176 * pW, 0.126 * pW ** 0.7, 0, 0), (hipZ + 0.035, 0.174 * pW, 0.124 * pW ** 0.7, 0, 0)], segs=10), "3A2A20", one("Hips"))
add(box((0, -0.124 * pW ** 0.7, hipZ + 0.015), (0.05, 0.012, 0.04)), "B8A15A", one("Hips"))
# collar
add(loft([(neckZ - 0.035, 0.075, 0.068, 0, 0.012), (neckZ + 0.0, 0.07, 0.064, 0, 0.012)], segs=8), st["coat"], one("Chest"))
fy = lambda z: -0.12 * pW ** 0.7   # front of the chest, roughly
if KIND == "Harpooner":
    # waders bib + straps + chest pocket
    add(box((0, fy(0) + 0.005, chestZ + 0.0), (0.2 * pW, 0.02, 0.24)), st["pants"], body_w)
    add(box((0, fy(0) - 0.006, chestZ + 0.02), (0.09, 0.012, 0.07)), st["strap"], body_w)
    for s in (1, -1):
        add(box((0.075 * s, -0.01, shZ - 0.02), (0.035, 0.27 * pW ** 0.7, 0.03)), st["strap"], one("Chest"))
        add(box((0.075 * s, fy(0) + 0.0, chestZ + 0.17), (0.035, 0.02, 0.16)), st["strap"], one("Chest"))
        add(box((0.075 * s, fy(0) - 0.006, chestZ + 0.11), (0.03, 0.014, 0.03)), "B8A15A", one("Chest"))
if KIND == "Gutter":
    # flannel: dark stripes across the shirt, open collar, buttons, breast pockets
    for z in (hipZ + 0.08, chestZ + 0.02, chestZ + 0.13, chestZ + 0.24):
        add(loft([(z, 0.178 * pW, 0.128 * pW ** 0.7, 0, -0.008), (z + 0.03, 0.18 * pW, 0.129 * pW ** 0.7, 0, -0.008)], segs=10, cap_top=False, cap_bottom=False), "7A2A26", body_w)
    for i in range(4):
        add(box((0, fy(0) - 0.012, hipZ + 0.06 + i * 0.09), (0.016, 0.01, 0.016)), "E8DCC6", body_w)
    for s in (1, -1):
        add(box((0.085 * s, fy(0) - 0.012, chestZ + 0.16), (0.07, 0.012, 0.07)), "8E3530", one("Chest"))
if KIND == "Anchor":
    # knitted sweater: ribbed hem and cable stripes, roll neck
    add(loft([(hipZ - 0.05, 0.18 * pW, 0.13 * pW ** 0.7, 0, 0), (hipZ + 0.01, 0.178 * pW, 0.128 * pW ** 0.7, 0, 0)], segs=10), st["strap"], one("Hips"))
    for x in (-0.06, 0.0, 0.06):
        add(box((x * pW, fy(0) - 0.004, chestZ + 0.06), (0.025, 0.012, 0.3)), st["strap"], body_w)
    add(loft([(neckZ - 0.04, 0.085, 0.078, 0, 0.012), (neckZ + 0.03, 0.075, 0.07, 0, 0.012)], segs=8), st["strap"], neck_w)

# ---------------- arms and hands ----------------
def rod_piece(T):
    """A rounded finger segment: a short capsule-ish sphere stretched by T (unit size along Z)."""
    def g(bm):
        r = bmesh.ops.create_uvsphere(bm, u_segments=8, v_segments=6, radius=0.5)
        bmesh.ops.transform(bm, matrix=T, verts=r["verts"])
    return g

def finger_chain(base, down, inward, side_dir, length, width, curl, segs=(0.55, 0.45)):
    """Two flat boxes for a finger, bending toward the palm by `curl` degrees at each joint."""
    pieces = []
    p = Vector(base); d = Vector(down)
    for i, frac in enumerate(segs):
        ln = length * frac
        d = (Matrix.Rotation(math.radians(curl), 3, side_dir) @ d).normalized()
        c = p + d * ln / 2
        # orient box: Z along d
        q = Vector((0, 0, 1)).rotation_difference(d)
        T = Matrix.Translation(c) @ q.to_matrix().to_4x4() @ Matrix.Diagonal((width, width * 0.9, ln * 1.05, 1))
        pieces.append(T)
        p = p + d * ln
    return pieces

for s, n in ((1, "L"), (-1, "R")):
    x0 = shX * s
    elbow = Vector((x0 + 0.03 * s, 0, shZ - upLen))
    wrist = Vector((x0 + 0.045 * s, 0, shZ - upLen - foreLen))
    sh = Vector((x0, 0, shZ))
    armw = limb(f"UpperArm.{n}", f"ForeArm.{n}", elbow.z, 0.045)
    ar = W ** 0.5
    if st["sleeve"] == "long":
        add(tube([sh + Vector((0, 0, 0.03)), sh + Vector((0.005 * s, 0, -0.08)), elbow + Vector((0, 0, 0.02)), elbow - Vector((0, 0, 0.03)), wrist + Vector((0, 0, 0.03))],
                 [0.06 * ar, 0.055 * ar, 0.048 * ar, 0.046 * ar, 0.042 * ar]), st["coat"], armw)
        add(tube([wrist + Vector((0, 0, 0.035)), wrist - Vector((0, 0, 0.005))], [0.046 * ar, 0.045 * ar]), st["strap"] if KIND == "Anchor" else st["coat"], one(f"ForeArm.{n}"))
        add(tube([wrist + Vector((0, 0, 0.01)), wrist - Vector((0, 0, 0.03))], [0.034, 0.032], segs=12), st["skin"], one(f"ForeArm.{n}"))
    else:
        add(tube([sh + Vector((0, 0, 0.03)), sh + Vector((0.005 * s, 0, -0.08)), elbow + Vector((0, 0, 0.04))], [0.062 * ar, 0.058 * ar, 0.054 * ar]), st["coat"], armw)
        add(tube([elbow + Vector((0, 0, 0.06)), elbow + Vector((0, 0, 0.02))], [0.057 * ar, 0.057 * ar]), "7A2A26", armw)
        add(tube([elbow + Vector((0, 0, 0.03)), elbow - Vector((0, 0, 0.03)), wrist + Vector((0, 0, 0.02)), wrist - Vector((0, 0, 0.03))],
                 [0.044 * ar, 0.043 * ar, 0.034, 0.032], segs=12), st["skin"], armw)
    # hand: palm, four fingers and a thumb. Palm faces the body (-X*s). Right hand closes into a grip, left is relaxed.
    hw = one(f"Hand.{n}")
    palm_c = wrist + Vector((0.005 * s, 0, -0.055))
    add(ellipsoid(palm_c, (0.02, 0.046, 0.05), segs=(12, 8)), st["skin"], hw)
    curl = 75 if n == "R" else 62      # right grips the rod, left loosely closed so it can hold the reel crank
    side_axis = Vector((0, 1, 0)) * (-s)           # rotating about this tips fingers toward the palm (-X*s)
    for k, (dy, ln) in enumerate(((-0.03, 0.085), (-0.01, 0.092), (0.01, 0.088), (0.03, 0.074))):
        base = palm_c + Vector((0, dy, -0.045))
        for T in finger_chain(base, (0, 0, -1), None, side_axis, ln, 0.019, curl):
            add(rod_piece(T), st["skin"], hw)
    # thumb: from the palm's front edge, pointing forward and down
    tb = palm_c + Vector((-0.012 * s, -0.045, -0.005))
    # thumb wraps across the front of the closed fingers
    for T in finger_chain(tb, (-0.35 * s, -0.55, -0.75), None, Vector((0, 0, 1)) * s, 0.065, 0.022, 38):
        add(rod_piece(T), st["skin"], hw)

# ---------------- neck and head ----------------
add(tube([(0, 0.01, neckZ - 0.03), (0, 0.005, neckZ + 0.06), (0, -0.005, headBase + 0.04)], [0.048, 0.045, 0.05], segs=16), st["skin"], neck_w)
hb = headBase
# tall, slightly pear-shaped head: narrow jaw, wide cranium, domed top
key_rings = [(hb - 0.005, 0.045, 0.045, 0, -0.02),
             (hb + 0.03, 0.085, 0.085, 0, -0.012),
             (hb + 0.09, 0.105, 0.11, 0, 0.0),
             (hb + 0.17, 0.118, 0.125, 0, 0.008),
             (hb + 0.25, 0.125, 0.13, 0, 0.012),
             (hb + 0.32, 0.115, 0.12, 0, 0.012),
             (hb + 0.37, 0.085, 0.09, 0, 0.01),
             (hb + 0.398, 0.035, 0.04, 0, 0.008)]
def catmull(rings, steps=3):
    """Smooth the head profile: Catmull-Rom between key rings."""
    out = []
    for i in range(len(rings) - 1):
        p0 = rings[max(i - 1, 0)]; p1 = rings[i]; p2 = rings[i + 1]; p3 = rings[min(i + 2, len(rings) - 1)]
        for k in range(steps):
            t = k / steps
            out.append(tuple(0.5 * ((2 * b) + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (-a + 3 * b - 3 * c + d) * t ** 3)
                             for a, b, c, d in zip(p0, p1, p2, p3)))
    out.append(rings[-1])
    return out
head_rings = catmull(key_rings)
add(loft(head_rings + [(hb + 0.402, 0.008, 0.008, 0, 0.008)], segs=24), st["skin"], one("Head"))
fz = lambda z: -0.125 + 0.0  # face plane depth (front is -Y)
# ears
for s in (1, -1):
    add(ellipsoid((0.122 * s, 0.015, hb + 0.17), (0.022, 0.04, 0.055), rot=(0, 0, 15 * s), segs=(14, 8)), st["skin"], one("Head"))
# big bulging eyes with small pupils (a little cross-eyed and worried)
eyeZ = hb + 0.225
for s in (1, -1):
    ec = Vector((0.052 * s, -0.115, eyeZ))
    add(ellipsoid(ec, (0.05, 0.045, 0.052), segs=(20, 12)), WHITE, one("Head"))
    add(ellipsoid(ec + Vector((-0.012 * s, -0.043, 0.004)), (0.013, 0.008, 0.013), segs=(12, 8)), INK, one("Head"))
    # eyelid hint and brows
    add(box(ec + Vector((0, -0.01, 0.06)), (0.075, 0.02, 0.018), rot=(0, (-14 if KIND == "Gutter" else 10) * s, 0)), st["brows"], one("Head"))
# nose: a long angular wedge
add(lambda b: None, st["skin"], one("Head"))
def nose(bm):
    r = bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=1.0)
    bmesh.ops.transform(bm, matrix=M_of((0, -0.135, eyeZ - 0.075), (-20, 0, 0), (0.026, 0.045, 0.03)), verts=r["verts"])
    return
    bmesh.ops.transform(bm, matrix=M_of((0, -0.15, eyeZ - 0.065), (100, 0, 0), (1, 1, 1)), verts=r["verts"])
add(nose, st["skin"], one("Head"))
# mouth: a small flat line, slightly off-centre
add(box((0.008, -0.112, hb + 0.075), (0.05, 0.012, 0.01), rot=(0, 4, 0)), "6E3B33", one("Head"))
if st["hair_style"] == "tuft":
    for x, y, z in ((0, 0.02, hb + 0.4), (0.03, -0.02, hb + 0.395), (-0.03, 0.04, hb + 0.39)):
        add(ellipsoid((x, y, z), (0.04, 0.04, 0.03), segs=(7, 4)), st["hair"], one("Head"))
    for s in (1, -1):  # sideburns
        add(box((0.115 * s, -0.01, hb + 0.2), (0.02, 0.05, 0.08)), st["hair"], one("Head"))
if st["hair_style"] == "beard":
    add(loft([(hb - 0.07, 0.03, 0.03, 0, -0.08), (hb - 0.02, 0.09, 0.07, 0, -0.06), (hb + 0.05, 0.12, 0.1, 0, -0.035),
              (hb + 0.12, 0.125, 0.11, 0, -0.01)], segs=10), st["hair"], one("Head"))
    add(box((0, -0.14, hb + 0.115), (0.11, 0.03, 0.025)), st["hair"], one("Head"))  # moustache
    for s in (1, -1):
        add(box((0.11 * s, 0.03, hb + 0.18), (0.03, 0.12, 0.08)), st["hair"], one("Head"))
if st.get("stubble"):
    # stubble: the jaw part of the head, 4% bigger, on the front half only
    jaw = [(z, rx * 1.04 + 0.002, ry * 1.04 + 0.002, cx, cy - 0.001) for (z, rx, ry, cx, cy) in head_rings if z < hb + 0.12]
    before = set(bm.verts)
    add(loft(jaw, segs=24, cap_top=False), st["stubble"], one("Head"))
    back = [v for v in bm.verts if v not in before and v.co.y > 0.02]
    bmesh.ops.delete(bm, geom=back, context='VERTS')

def scale_head(bm, everything=False):
    hi = GROUPS.index("Head")
    piv = Vector((0, 0, headBase))
    for v in bm.verts:
        if everything or (v.co.z > headBase - 0.12 and v[dl].get(hi, 0) > 0.999):
            v.co = piv + (v.co - piv) * HS
scale_head(bm)
me = bpy.data.meshes.new(f"Fisher_{KIND}")
bm.to_mesh(me); bm.free()
for h in MATS:
    m = bpy.data.materials.get(f"C_{h}") or bpy.data.materials.new(f"C_{h}"); m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin(h)
    m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.8
    m.diffuse_color = lin(h)
    me.materials.append(m)
body_obj = bpy.data.objects.new("Body", me)
sc.collection.objects.link(body_obj)
for g in GROUPS: body_obj.vertex_groups.new(name=g)
body_obj.parent = arm_obj
mod = body_obj.modifiers.new("Skeleton", 'ARMATURE'); mod.object = arm_obj

# The default hat is its own mesh ("Hat") so the game can hide it when another hat is worn.
bm = bmesh.new(); dl = bm.verts.layers.deform.verify(); MATS_HAT_START = len(MATS)
top = headBase + 0.4
if st["hat"] == "rain":
    add(loft([(top - 0.1, 0.135, 0.14, 0, 0.012), (top - 0.02, 0.13, 0.135, 0, 0.012), (top + 0.04, 0.1, 0.105, 0, 0.012), (top + 0.065, 0.04, 0.045, 0, 0.012)], segs=10), st["hatc"], one("Head"))
    add(loft([(top - 0.12, 0.2, 0.22, 0, 0.035), (top - 0.095, 0.15, 0.16, 0, 0.02)], segs=10), st["hatc"], one("Head"))
elif st["hat"] == "beanie":
    add(loft([(top - 0.12, 0.13, 0.136, 0, 0.012), (top - 0.07, 0.132, 0.138, 0, 0.012)], segs=10), "2F3542", one("Head"))
    add(loft([(top - 0.075, 0.127, 0.133, 0, 0.012), (top - 0.01, 0.12, 0.126, 0, 0.012), (top + 0.04, 0.085, 0.09, 0, 0.012), (top + 0.06, 0.03, 0.03, 0, 0.012)], segs=10), st["hatc"], one("Head"))
else:  # flat cap
    add(loft([(top - 0.09, 0.13, 0.136, 0, 0.012), (top - 0.03, 0.128, 0.135, 0, 0.0), (top + 0.01, 0.1, 0.12, 0, -0.01), (top + 0.025, 0.04, 0.05, 0, 0.0)], segs=10), st["hatc"], one("Head"))
    add(box((0, -0.15, top - 0.075), (0.2, 0.08, 0.018), rot=(-14, 0, 0)), st["hatc"], one("Head"))
scale_head(bm, everything=True)
hme = bpy.data.meshes.new("Hat"); bm.to_mesh(hme); bm.free()
for h in MATS:
    m = bpy.data.materials.get(f"C_{h}")
    if m is None:
        m = bpy.data.materials.new(f"C_{h}"); m.use_nodes = True
        m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin(h)
        m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.8
    hme.materials.append(m)
hat_obj = bpy.data.objects.new("Hat", hme); sc.collection.objects.link(hat_obj)
for g in GROUPS: hat_obj.vertex_groups.new(name=g)
hat_obj.parent = arm_obj
hm = hat_obj.modifiers.new("Skeleton", 'ARMATURE'); hm.object = arm_obj

# Shop hats, each its own mesh "Hat_<name>" shaped to this fisher's head; the game shows the one worn.
# Written before the head is scaled up (like the default hat): head radius ~0.135 near the top, front is -Y.
def shop_hat(name):
    global bm, dl
    bm = bmesh.new(); dl = bm.verts.layers.deform.verify()
    H = one("Head")
    if name == "bucket":
        add(loft([(top - 0.085, 0.142, 0.147, 0, 0.01), (top + 0.01, 0.125, 0.13, 0, 0.01), (top + 0.07, 0.11, 0.122, 0, 0.01)], segs=10), "C8B27A", H)
        add(loft([(top - 0.07, 0.148, 0.153, 0, 0.01), (top - 0.065, 0.235, 0.24, 0, 0.01), (top - 0.072, 0.235, 0.24, 0, 0.01), (top - 0.077, 0.148, 0.153, 0, 0.01)], segs=10, cap_top=False, cap_bottom=False), "B39D66", H)
        add(loft([(top - 0.07, 0.145, 0.15, 0, 0.01), (top - 0.04, 0.141, 0.148, 0, 0.01)], segs=10), "5A4E3A", H)
    elif name == "captain":
        add(loft([(top - 0.115, 0.141, 0.146, 0, 0.01), (top - 0.075, 0.141, 0.146, 0, 0.01)], segs=10), "22252C", H)
        add(loft([(top - 0.078, 0.138, 0.143, 0, 0.01), (top - 0.0, 0.15, 0.162, 0, 0.0), (top + 0.04, 0.165, 0.175, 0, -0.01), (top + 0.055, 0.15, 0.16, 0, -0.01)], segs=10), "EDEAE2", H)
        add(box((0, -0.165, top - 0.11), (0.2, 0.09, 0.016), rot=(-16, 0, 0)), "22252C", H)
        add(box((0, -0.157, top - 0.045), (0.06, 0.012, 0.045)), "D9B44A", H)
    elif name == "pirate":
        add(loft([(top - 0.11, 0.145, 0.148, 0, 0.0), (top - 0.07, 0.25, 0.12, 0, 0.0), (top + 0.03, 0.23, 0.08, 0, 0.0), (top + 0.085, 0.11, 0.04, 0, 0.0)], segs=12), "24232A", H)
        add(loft([(top - 0.076, 0.252, 0.122, 0, 0.0), (top - 0.064, 0.252, 0.122, 0, 0.0)], segs=12, cap_top=False, cap_bottom=False), "D9B44A", H)
        add(ellipsoid((0, -0.085, top + 0.01), (0.035, 0.012, 0.032)), "EDEAE2", H)
        for sx in (-1, 1): add(ellipsoid((sx * 0.012, -0.096, top + 0.016), (0.007, 0.005, 0.008)), "24232A", H)
    elif name == "fish":
        add(ellipsoid((0, 0.02, top + 0.035), (0.115, 0.2, 0.085), segs=(10, 6)), "D9773A", H)
        add(ellipsoid((0, 0.01, top + 0.005), (0.1, 0.17, 0.05), segs=(10, 6)), "E8C9A0", H)
        add(box((0, 0.25, top + 0.06), (0.018, 0.08, 0.15), rot=(-20, 0, 0)), "B85A2A", H)
        add(box((0, 0.01, top + 0.12), (0.014, 0.12, 0.05), rot=(10, 0, 0)), "B85A2A", H)
        for sx in (-1, 1):
            add(ellipsoid((sx * 0.07, -0.13, top + 0.07), (0.03, 0.03, 0.03)), "F4F1EA", H)
            add(ellipsoid((sx * 0.08, -0.152, top + 0.072), (0.011, 0.011, 0.011)), "1E1C24", H)
        add(ellipsoid((0, -0.2, top + 0.025), (0.035, 0.015, 0.018)), "B23A2E", H)
    elif name == "propeller":
        add(loft([(top - 0.105, 0.14, 0.145, 0, 0.01), (top - 0.02, 0.133, 0.138, 0, 0.01), (top + 0.04, 0.1, 0.105, 0, 0.01), (top + 0.066, 0.04, 0.045, 0, 0.01)], segs=10), "B23A2E", H)
        add(box((0, -0.17, top - 0.09), (0.17, 0.08, 0.014), rot=(-12, 0, 0)), "D9B44A", H)
        add(loft([(top + 0.06, 0.012, 0.012, 0, 0.012), (top + 0.15, 0.012, 0.012, 0, 0.012)], segs=6), "1E1C24", H)
        P = one("Propeller")
        add(box((0, 0.012, top + 0.155), (0.26, 0.03, 0.008), rot=(0, 8, 0)), "3E8A86", P)
        add(box((0, 0.012, top + 0.155), (0.03, 0.26, 0.008), rot=(8, 0, 0)), "D9B44A", P)
    elif name == "crown":
        add(loft([(top - 0.085, 0.145, 0.15, 0, 0.01), (top - 0.005, 0.152, 0.157, 0, 0.01)], segs=10, cap_top=False, cap_bottom=False), "D9B44A", H)
        add(loft([(top - 0.005, 0.152, 0.157, 0, 0.01), (top - 0.012, 0.14, 0.145, 0, 0.01), (top - 0.078, 0.138, 0.143, 0, 0.01), (top - 0.085, 0.145, 0.15, 0, 0.01)], segs=10, cap_top=False, cap_bottom=False), "B8952F", H)
        for i in range(5):
            a = i * math.tau / 5
            x, y = math.sin(a) * 0.15, -math.cos(a) * 0.155 + 0.01
            add(box((x, y, top + 0.02), (0.045, 0.045, 0.045), rot=(0, 45, math.degrees(-a))), "D9B44A", H)
            add(ellipsoid((x * 1.04, y * 1.04, top - 0.045), (0.018, 0.018, 0.018), segs=(6, 4)), "B23A2E" if i % 2 == 0 else "3E8A86", H)
    scale_head(bm, everything=True)
    me_ = bpy.data.meshes.new("Hat_" + name); bm.to_mesh(me_); bm.free()
    for h in MATS:
        m = bpy.data.materials.get(f"C_{h}")
        if m is None:
            m = bpy.data.materials.new(f"C_{h}"); m.use_nodes = True
            m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin(h)
            m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.8
        me_.materials.append(m)
    o = bpy.data.objects.new("Hat_" + name, me_); sc.collection.objects.link(o)
    for g in GROUPS: o.vertex_groups.new(name=g)
    o.parent = arm_obj
    mo = o.modifiers.new("Skeleton", 'ARMATURE'); mo.object = arm_obj
    o.hide_render = os.environ.get("HAT") != name
    if os.environ.get("HAT") == name: hat_obj.hide_render = True
    return o
SHOP_HATS = [shop_hat(n) for n in ("bucket", "captain", "pirate", "fish", "propeller", "crown")]

# ---------------- animation ----------------
pb = arm_obj.pose.bones
for b in pb: b.rotation_mode = 'XYZ'

SPINE = ("Hips", "Chest", "Head")
def key(frame, pose):
    """pose: {bone: (rx, ry, rz) degrees, optional 'loc': (x,y,z)} — rotations in bone-local space."""
    for b in pb:
        r = pose.get(b.name, (0, 0, 0))
        if b.name in SPINE:
            # The poses below were written with "negative X = lean forward" for the spine and head;
            # on this rig +X tips them forward (checked in side renders), so flip it here.
            r = (-r[0], r[1], r[2])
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
# Sign guide (bones point down the limb): +X rotation swings a down-pointing limb BACKWARD.
# Spine and head are written as "negative X = lean forward" (key() converts that for the rig).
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
    pose["loc"] = (0, abs(S(a)) * 0.07 - 0.06, 0)
    # lean the whole upper body forward into the run; the head looks ahead
    pose["Hips"] = (-16, 0, 8 * S(a))
    pose["Chest"] = (-10 - 3 * S(2 * a), 0, -12 * S(a))
    pose["Head"] = (20, 0, 5 * S(a))
    # undo the hip tilt on the legs so the feet still land under the body
    for side in ("L", "R"):
        t = pose[f"Thigh.{side}"]; pose[f"Thigh.{side}"] = (t[0] - 16, t[1], t[2])
    for side, sg in (("L", 1), ("R", -1)):
        sw = 50 * S(a) * sg
        pose[f"UpperArm.{side}"] = (sw + 10, 0, 10 * sg)
        pose[f"ForeArm.{side}"] = (-85, 0, 0)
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
    back = {"UpperArm.R": (-192, 0, 45), "ForeArm.R": (-50, 0, 0), "Hand.R": (20, 0, 0), "Chest": (8, 0, -25), "Head": (0, 0, 10),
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

import os as _os
def reel(p):
    # Rod held in close at the hip, shoulders turned toward it; the left arm is solved onto the crank later.
    a = TAU * p
    pose = rod_hold(0)
    ct = float(_os.environ.get("REEL_CT", "0")); ua = float(_os.environ.get("REEL_UA", "-15")); fa = float(_os.environ.get("REEL_FA", "-85"))
    pose["UpperArm.L"] = (-45, 0, 18)
    pose["ForeArm.L"] = (-70, 0, 0)
    pose["Chest"] = (4, 0, ct + S(a) * 1.5)
    pose["UpperArm.R"] = (ua + S(a * 2) * 2, 0, float(_os.environ.get("REEL_UZ", "-55")))
    pose["ForeArm.R"] = (fa, 0, 0)
    return pose

def yank(p):
    up = {"UpperArm.R": (-170, 0, 32), "ForeArm.R": (-40, 0, 0), "Hand.R": (20, 0, 0), "UpperArm.L": (-160, 0, -34), "ForeArm.L": (-45, 0, 0),
          "Chest": (18, 0, 0), "Hips": (8, 0, 0), "Head": (-10, 0, 0), "Thigh.L": (-20, 0, 0), "Thigh.R": (15, 0, 0), "Shin.L": (15, 0, 0), "loc": (0, -0.05, 0)}
    hold = rod_hold(0)
    if p < 0.35: return lerp_pose(hold, up, ease(p / 0.35))
    return lerp_pose(up, hold, ease((p - 0.35) / 0.65))

def fight_ready(p):
    a = TAU * p
    return {"UpperArm.R": (-30, 0, -10), "ForeArm.R": (-70, 0, 0), "Hand.R": (-10, 0, 0), "UpperArm.L": (-35, 0, 15), "ForeArm.L": (-80, 0, 0),
            "Thigh.L": (-10, 0, 4), "Thigh.R": (12, 0, -4), "Shin.L": (10, 0, 0), "Shin.R": (14, 0, 0), "Chest": (-4 + S(a) * 1.5, 0, 10),
            "Hips": (0, 0, -6), "loc": (0, -0.03 + S(a) * 0.006, 0), "Head": (2, 0, -8)}

def seq(p, keys):
    """Plays through a list of (time, pose) keys with eased blends, so a swing follows an arc through
    its in-between poses instead of cutting a straight line from wind-up to hit."""
    for (t0, a), (t1, b) in zip(keys, keys[1:]):
        if p <= t1:
            k = (p - t0) / max(1e-6, t1 - t0)
            return lerp_pose(a, b, ease(max(0.0, min(1.0, k))))
    return dict(keys[-1][1])

TWO_HANDED = KIND == "Anchor"   # the greatsword is swung with both hands

def attack_light(p):
    # A horizontal slash: load up over the right shoulder with the chest turned away, whip across at
    # shoulder height stepping into it, carry through past the left side, then settle back to guard.
    rest = fight_ready(0)
    load = {"UpperArm.R": (-175, 0, -50), "ForeArm.R": (-65, 0, 0), "Hand.R": (35, 0, 0), "Chest": (10, 0, -34), "Hips": (2, 0, -12),
            "Head": (-6, 0, 18), "UpperArm.L": (-55, 0, 35), "ForeArm.L": (-85, 0, 0),
            "Thigh.R": (14, 0, -4), "Shin.R": (22, 0, 0), "Thigh.L": (-10, 0, 4), "Shin.L": (12, 0, 0), "loc": (0, -0.05, 0)}
    mid = {"UpperArm.R": (-115, 0, -12), "ForeArm.R": (-25, 0, 0), "Hand.R": (5, 0, 0), "Chest": (-6, 0, 0), "Hips": (-4, 0, 0),
           "Head": (2, 0, 4), "UpperArm.L": (-30, 0, 25), "ForeArm.L": (-70, 0, 0),
           "Thigh.L": (-26, 0, 2), "Shin.L": (18, 0, 0), "Thigh.R": (16, 0, -2), "Shin.R": (12, 0, 0), "loc": (0, -0.08, 0)}
    hit = {"UpperArm.R": (-50, 0, 32), "ForeArm.R": (-5, 0, 0), "Hand.R": (-40, 0, 0), "Chest": (-16, 0, 30), "Hips": (-6, 0, 12),
           "Head": (10, 0, -16), "UpperArm.L": (-5, 0, 30), "ForeArm.L": (-55, 0, 0),
           "Thigh.L": (-34, 0, 2), "Shin.L": (26, 0, 0), "Thigh.R": (22, 0, -2), "Shin.R": (12, 0, 0), "Foot.L": (-6, 0, 0), "loc": (0, -0.11, 0)}
    over = {"UpperArm.R": (-32, 0, 48), "ForeArm.R": (-22, 0, 0), "Hand.R": (-45, 0, 0), "Chest": (-14, 0, 38), "Hips": (-5, 0, 15),
            "Head": (8, 0, -20), "UpperArm.L": (0, 0, 28), "ForeArm.L": (-50, 0, 0),
            "Thigh.L": (-30, 0, 2), "Shin.L": (22, 0, 0), "Thigh.R": (20, 0, -2), "Shin.R": (10, 0, 0), "loc": (0, -0.09, 0)}
    if TWO_HANDED:   # the left hand follows the right on the grip
        for pose, l in ((load, (-165, 0, -20)), (mid, (-110, 0, 8)), (hit, (-55, 0, 20)), (over, (-40, 0, 30))):
            pose["UpperArm.L"] = l; pose["ForeArm.L"] = (-45, 0, 0)
    return seq(p, [(0.0, rest), (0.26, load), (0.31, load), (0.38, mid), (0.45, hit), (0.6, over), (1.0, rest)])

def attack_heavy(p):
    # An overhead slam: crouch, rise up onto the toes with the weapon high behind the head and the back arched,
    # bring it over in a big arc into a deep lunge, hold the impact, then haul it back up to guard.
    rest = fight_ready(0)
    crouch = {"UpperArm.R": (-80, 0, -30), "ForeArm.R": (-80, 0, 0), "Hand.R": (10, 0, 0), "UpperArm.L": (-70, 0, 30), "ForeArm.L": (-80, 0, 0),
              "Chest": (-14, 0, -12), "Hips": (-6, 0, -6), "Head": (10, 0, 6), "Thigh.L": (-30, 0, 4), "Thigh.R": (18, 0, -4),
              "Shin.L": (40, 0, 0), "Shin.R": (38, 0, 0), "loc": (0, -0.12, 0)}
    wind = {"UpperArm.R": (-148, 0, 25), "ForeArm.R": (-55, 0, 0), "Hand.R": (10, 0, 0), "UpperArm.L": (-142, 0, -25), "ForeArm.L": (-60, 0, 0),
            "Chest": (22, 0, -8), "Hips": (8, 0, -4), "Head": (-14, 0, 4), "Thigh.R": (16, 0, -2), "Thigh.L": (-10, 0, 2),
            "Shin.R": (6, 0, 0), "Foot.R": (-12, 0, 0), "loc": (0, 0.04, 0)}
    arc = {"UpperArm.R": (-168, 0, 10), "ForeArm.R": (-15, 0, 0), "Hand.R": (-35, 0, 0), "UpperArm.L": (-162, 0, -10), "ForeArm.L": (-18, 0, 0),
           "Chest": (-6, 0, 0), "Hips": (-2, 0, 0), "Head": (4, 0, 0), "Thigh.L": (-28, 0, 0), "Shin.L": (22, 0, 0),
           "Thigh.R": (20, 0, 0), "Shin.R": (16, 0, 0), "loc": (0, -0.03, 0)}
    slam = {"UpperArm.R": (-45, 0, 0), "ForeArm.R": (-5, 0, 0), "Hand.R": (-45, 0, 0), "UpperArm.L": (-50, 0, 0), "ForeArm.L": (-10, 0, 0),
            "Chest": (-36, 0, 4), "Hips": (-14, 0, 0), "Head": (20, 0, 0), "Thigh.L": (-48, 0, 0), "Shin.L": (55, 0, 0),
            "Thigh.R": (30, 0, 0), "Shin.R": (36, 0, 0), "Foot.L": (-8, 0, 0), "loc": (0, -0.18, 0)}
    settle = dict(slam); settle["Chest"] = (-30, 0, 4); settle["loc"] = (0, -0.16, 0); settle["Head"] = (14, 0, 0)
    if not TWO_HANDED:   # one-handers keep the free arm out for balance instead of on the grip
        for pose in (wind, arc, slam, settle):
            pose["UpperArm.L"] = (-40, 0, 45); pose["ForeArm.L"] = (-50, 0, 0)
    return seq(p, [(0.0, rest), (0.14, crouch), (0.42, wind), (0.47, wind), (0.51, arc), (0.55, slam), (0.7, settle), (1.0, rest)])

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

# ---------------- left hand on the reel ----------------
# The game puts the reel 0.15 up the rod from the grip, under it (toward GripUp), with the crank
# handle on the fisher's left. Here the left arm is solved (IK) onto that handle on every Reel frame
# and baked, so the hand really turns the crank.
REEL_UP, REEL_UNDER, REEL_SIDE, CRANK_R = 0.15, 0.10, 0.07, 0.03
def grip_frame():
    mw = arm_obj.matrix_world
    g = mw @ pb["Grip.R"].head
    d = ((mw @ pb["GripTip.R"].head) - g).normalized()
    u = ((mw @ pb["GripUp.R"].head) - g).normalized()
    side = d.cross(u).normalized()
    if side.x < 0: side = -side          # Blender +X is the fisher's left
    return g, d, u, side
def handle_point(phase=None):
    g, d, u, side = grip_frame()
    hp = g + d * REEL_UP + u * REEL_UNDER + side * REEL_SIDE
    if phase is not None:
        hp += (d * math.cos(phase) + u * math.sin(phase)) * CRANK_R
    return hp
act = made["Reel"]; arm_obj.animation_data.action = act
n = int(act.frame_range[1])
tgt = bpy.data.objects.new("ReelTarget", None); sc.collection.objects.link(tgt)
ik = pb["ForeArm.L"].constraints.new('IK'); ik.target = tgt; ik.chain_count = 2; ik.use_tail = True
ik.mute = True
for f in range(n + 1):
    sc.frame_set(f); bpy.context.view_layer.update()
    hp = handle_point(TAU * f / n)
    sh = arm_obj.matrix_world @ pb["UpperArm.L"].head
    wrist = hp + (sh - hp).normalized() * 0.07        # the palm, not the wrist, goes on the handle
    tgt.location = wrist; tgt.keyframe_insert("location", frame=f)
ik.mute = False
sc.frame_set(0); bpy.context.view_layer.update()
_w = arm_obj.matrix_world @ pb["ForeArm.L"].tail
_sh = arm_obj.matrix_world @ pb["UpperArm.L"].head
print("REEL-DBG before bake: wrist-to-target %.3f, shoulder-to-target %.3f, arm length %.3f" % ((_w - tgt.matrix_world.translation).length, (_sh - tgt.matrix_world.translation).length, pb["UpperArm.L"].length + pb["ForeArm.L"].length))
bpy.context.view_layer.objects.active = arm_obj
bpy.ops.object.mode_set(mode='POSE')
for b in arm_data.bones: b.select = b.name in ("UpperArm.L", "ForeArm.L", "Hand.L")
bpy.ops.nla.bake(frame_start=0, frame_end=n, only_selected=True, visual_keying=True, clear_constraints=True,
                 use_current_action=True, bake_types={'POSE'})
bpy.ops.object.mode_set(mode='OBJECT')
arm_obj.animation_data.action = made["Reel"]
made["Reel"] = arm_obj.animation_data.action
bpy.data.objects.remove(tgt)
sc.frame_set(0); bpy.context.view_layer.update()
for f in range(0, n + 1, 3):
    sc.frame_set(f); bpy.context.view_layer.update()
    hb_ = arm_obj.matrix_world @ pb["Hand.L"].head; ht_ = arm_obj.matrix_world @ pb["Hand.L"].tail
    palm_ = hb_ + (ht_ - hb_).normalized() * 0.055
    print("REEL frame %d: palm-to-handle %.3f m, wrist-to-handle %.3f m" % (f, (handle_point(TAU * f / n) - palm_).length, (handle_point(TAU * f / n) - hb_).length))

# ---------------- export ----------------
for o in bpy.data.objects: o.select_set(o in (arm_obj, body_obj, hat_obj) or o in SHOP_HATS)
bpy.context.view_layer.objects.active = arm_obj
arm_obj.animation_data.action = made["Idle"]
bpy.ops.export_scene.fbx(filepath=OUT_FBX, use_selection=True, object_types={'ARMATURE', 'MESH'},
    add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
    axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', apply_unit_scale=True,
    primary_bone_axis='Y', secondary_bone_axis='X', armature_nodetype='NULL', mesh_smooth_type='FACE')
print("EXPORTED", OUT_FBX, len(me.vertices), "verts", len(MATS), "materials")


# ---------------- optional preview render (Blender preview: stand-in grass, lake and rod) ----------------
if PREVIEW:
    import os
    os.makedirs(PREVIEW, exist_ok=True)
    def flat_mat(name, h, rough=0.9):
        m = bpy.data.materials.new(name); m.use_nodes = True
        m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin(h)
        m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = rough
        return m
    g = bpy.data.objects.new("Ground", bpy.data.meshes.new("G")); sc.collection.objects.link(g)
    gbm = bmesh.new(); bmesh.ops.create_grid(gbm, x_segments=1, y_segments=1, size=40); gbm.to_mesh(g.data); gbm.free()
    g.data.materials.append(flat_mat("Grass", "6F8F4E"))
    lake = bpy.data.objects.new("Lake", bpy.data.meshes.new("L")); sc.collection.objects.link(lake)
    lbm = bmesh.new(); bmesh.ops.create_grid(lbm, x_segments=1, y_segments=1, size=60); lbm.to_mesh(lake.data); lbm.free()
    lake.location = (-70, 0, 0.02); lake.data.materials.append(flat_mat("Lake", "4F7FA0", 0.2))
    # a few low-poly pines in the distance
    for i, (px, py) in enumerate(((-14, 9), (-12, 14), (6, 16), (9, 12), (14, 18), (-4, 20), (2, 24), (18, 8))):
        tb = bmesh.new()
        bmesh.ops.create_cone(tb, cap_ends=True, segments=6, radius1=1.3, radius2=0, depth=4.5)
        bmesh.ops.translate(tb, vec=(0, 0, 3.0), verts=tb.verts)
        r = bmesh.ops.create_cone(tb, cap_ends=True, segments=5, radius1=0.25, radius2=0.2, depth=1.2)
        bmesh.ops.translate(tb, vec=(0, 0, 0.6), verts=r["verts"])
        tm = bpy.data.meshes.new(f"Pine{i}"); tb.to_mesh(tm); tb.free()
        tm.materials.append(flat_mat(f"PineM{i}", "35553A"))
        to = bpy.data.objects.new(f"Pine{i}", tm); sc.collection.objects.link(to); to.location = (px, py, 0)
    w = bpy.data.worlds.new("Sky"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = lin("9FC3DA")
    w.node_tree.nodes["Background"].inputs[1].default_value = 0.9
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sc.collection.objects.link(sun)
    sun.data.energy = 2.6; sun.data.angle = math.radians(8); sun.rotation_euler = (math.radians(50), 0, math.radians(35))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 45
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = int(os.environ.get("SAMPLES", "10")); sc.cycles.use_denoising = True
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x, sc.render.resolution_y = (int(v) for v in os.environ.get("RES", "640x480").split("x"))
    rodm = bpy.data.meshes.new("Rod"); rbm = bmesh.new()
    bmesh.ops.create_cone(rbm, cap_ends=True, segments=6, radius1=0.018, radius2=0.006, depth=1.6)
    bmesh.ops.translate(rbm, vec=(0, 0, 0.65), verts=rbm.verts)
    r = bmesh.ops.create_cone(rbm, cap_ends=True, segments=8, radius1=0.035, radius2=0.035, depth=0.05)
    bmesh.ops.transform(rbm, matrix=M_of((0.04, 0, 0.1), (0, 90, 0)), verts=r["verts"])
    rbm.to_mesh(rodm); rbm.free()
    rodm.materials.append(flat_mat("RodM", "2C2C30", 0.4))
    rod = bpy.data.objects.new("Rod", rodm); sc.collection.objects.link(rod)
    # reel and crank handle placed where the game puts them (see "left hand on the reel")
    reel_objs = []
    for nm, size in (("ReelSpool", (0.1, 0.1, 0.035)), ("ReelHandle", (0.022, 0.022, 0.06))):
        o = bpy.data.objects.new(nm, bpy.data.meshes.new(nm)); sc.collection.objects.link(o)
        obm = bmesh.new(); bmesh.ops.create_cube(obm, size=1.0); bmesh.ops.scale(obm, vec=size, verts=obm.verts); obm.to_mesh(o.data); obm.free()
        o.data.materials.append(flat_mat(nm + "M", "6B737B" if nm == "ReelSpool" else "1E1C24", 0.4))
        o.parent = arm_obj; o.parent_type = 'BONE'; o.parent_bone = "Grip.R"; o.matrix_parent_inverse = Matrix.Identity(4)
        reel_objs.append(o)
    arm_obj.animation_data.action = made["RodHold"]; sc.frame_set(0); bpy.context.view_layer.update()
    gg, dd, uu, ss = grip_frame()
    reel_objs[0].matrix_world = Matrix.Translation(gg + dd * REEL_UP + uu * 0.07 + ss * 0.02)
    reel_objs[1].matrix_world = Matrix.Translation(handle_point())
    rod.parent = arm_obj; rod.parent_type = 'BONE'; rod.parent_bone = "Grip.R"
    rod.matrix_parent_inverse = Matrix.Identity(4)
    rod.location = (0, -0.1, 0); rod.rotation_euler = (math.radians(-90), 0, 0)
    WEAPON = os.environ.get("WEAPON")
    if WEAPON:
        # Put a weapon FBX in the hand exactly as the game does: Unity attach +Y along Grip->GripTip,
        # +Z toward GripUp, sized in world metres while the fisher is shown at 1/ModelScale.
        rod.hide_render = True
        for o in reel_objs: o.hide_render = True
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=WEAPON, axis_forward='-Z', axis_up='Y')
        wob = [o for o in bpy.data.objects if o not in before and o.type == 'MESH'][0]
        for m in wob.data.materials:
            h = m.name.split("C_")[-1][:6]
            m.use_nodes = True; m.node_tree.nodes["Principled BSDF"].inputs[0].default_value = lin(h)
            m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.85
        arm_obj.animation_data.action = made["RodHold"]; sc.frame_set(0); bpy.context.view_layer.update()
        g0, d0, u0, _ = grip_frame()
        d0 = d0.normalized(); u0 = (u0 - d0 * u0.dot(d0)).normalized(); s0 = u0.cross(d0)
        k = 1.0 / 0.76
        Mw = Matrix.Identity(4)
        for r in range(3):
            Mw[r][0] = -s0[r] * k; Mw[r][1] = -u0[r] * k; Mw[r][2] = d0[r] * k; Mw[r][3] = g0[r]
        wob.parent = arm_obj; wob.parent_type = 'BONE'; wob.parent_bone = "Grip.R"
        wob.matrix_world = Mw
    speeds = {"Walk": 1.25, "Run": 5.0}
    fr = 0
    STILL = os.environ.get("STILL")
    MARK = os.environ.get("MARK")
    marks = []
    if MARK:
        for nm, h in (("MarkHandle", "FF0000"), ("MarkPalm", "0040FF")):
            o = bpy.data.objects.new(nm, bpy.data.meshes.new(nm)); sc.collection.objects.link(o)
            obm = bmesh.new(); bmesh.ops.create_uvsphere(obm, u_segments=12, v_segments=8, radius=0.015); obm.to_mesh(o.data); obm.free()
            mm = flat_mat(nm + "M", h); mm.node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = lin(h)
            mm.node_tree.nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 3.0
            o.data.materials.append(mm); marks.append(o)
    for an in PREVIEW_ACTIONS:
        act = made[an]; arm_obj.animation_data.action = act
        n = int(act.frame_range[1])
        reps = max(1, 48 // n) if an in ("Walk", "Run", "Reel", "Idle") else 1
        SHEET = int(os.environ.get("SHEET", "0"))
        frames = [int(STILL)] if STILL else ([round(i * (n - 1) / (SHEET - 1)) for i in range(SHEET)] if SHEET else [f for r in range(reps) for f in range(n)])
        travel = 0.0
        for f in frames:
            sc.frame_set(f)
            if marks:
                bpy.context.view_layer.update()
                hb_ = arm_obj.matrix_world @ pb["Hand.L"].head; ht_ = arm_obj.matrix_world @ pb["Hand.L"].tail
                marks[0].location = handle_point(TAU * f / max(1, n)); marks[1].location = hb_ + (ht_ - hb_).normalized() * 0.055
            travel += 0 if SHEET else speeds.get(an, 0) / 24.0
            arm_obj.location = (0, -travel, 0)
            base = Vector((0, -travel, 1.2))
            off = Vector((1.6, 4.2, 0.9)) if os.environ.get("BACK") else Vector((5.0, 0, 0.1)) if os.environ.get("SIDE") else (Vector((0.0, -4.6, 0.1)) if os.environ.get("FRONT") else Vector((2.9, -3.7, 0.1)))
            if os.environ.get("CLOSE"):   # close-up on the hands
                base = Vector((0.0, -travel - 0.25, 1.5)); off = Vector((float(os.environ.get("CLOSE")), -2.1, 0.12))
            cam.location = base + off
            cam.rotation_euler = (base - cam.location).to_track_quat('-Z', 'Y').to_euler()
            sc.render.filepath = f"{PREVIEW}/{an}_{fr:04d}.png" if (STILL or SHEET) else f"{PREVIEW}/f_{fr:04d}.png"
            bpy.ops.render.render(write_still=True)
            fr += 1
        print("previewed", an, flush=True)
