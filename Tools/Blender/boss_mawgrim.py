# Mawgrim, the Drowned King: the first boss, and deliberately NOT low-poly. A Dark Souls style monster.
# The joke of the bosses is contrast: everything else in Fishy is chunky flat-shaded low-poly, the bosses are
# smooth, detailed and realistic. A 4.2 m northern pike: duck-bill snout with an underbite, hundreds of teeth,
# a scaled body with the pale bean-shaped pike markings, fins far back, old rusty hooks and snapped lines
# hanging from its jaw (every angler who lost to it), and a crown of barnacles.
#
# Textures (albedo and normal maps) are painted procedurally with numpy, so everything is still made from code.
# Same skeleton names as the regular fish (Body, Spine, Tail) plus a Jaw bone, so the game's swim wag works.
# Blender: Z up, fish faces -Y.
#   python -I boss_mawgrim.py -- export <fish_dir> <texture_dir>
#   python -I boss_mawgrim.py -- preview <out_dir> <texture_dir>      (renders stills with the textures)
import bpy, bmesh, math, sys, os
import numpy as np
from mathutils import Vector, Matrix, Euler

args = sys.argv[sys.argv.index("--") + 1:]
MODE, OUT, TEX = args[0], args[1], args[2]
os.makedirs(TEX, exist_ok=True)
L = 6.5
rng = np.random.default_rng(5)

def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0); return t * t * (3 - 2 * t)
def sstep(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a))); return t * t * (3 - 2 * t)

# ---------------------------------------------------------------- body shape
# s: 0 at the nose, 1 at the root of the tail. Half-width and half-height in units of L.
KEY = [(0.00, 0.020, 0.010), (0.03, 0.040, 0.020), (0.08, 0.054, 0.030), (0.14, 0.064, 0.042), (0.20, 0.072, 0.056),
       (0.27, 0.079, 0.068), (0.36, 0.083, 0.078), (0.48, 0.086, 0.083), (0.60, 0.082, 0.080), (0.72, 0.068, 0.070),
       (0.84, 0.047, 0.054), (0.93, 0.031, 0.040), (1.00, 0.024, 0.033)]
def interp(s, col):
    xs = [k[0] for k in KEY]; ys = [k[col] for k in KEY]
    for i in range(len(xs) - 1):
        if xs[i] <= s <= xs[i + 1]:
            t = (s - xs[i]) / (xs[i + 1] - xs[i]); t = t * t * (3 - 2 * t)
            return ys[i] + (ys[i + 1] - ys[i]) * t
    return ys[-1]
def W(s): return interp(s, 1) * L
def H(s): return interp(s, 2) * L * 1.12
def Y(s): return -0.5 * L + s * 0.82 * L
MOUTH_END = 0.25                       # the mouth runs back to here
def mouth_z(s): return -0.12 * H(s)   # the line between the jaws
def snout_cut(s): return 1.0 - sstep(0.17, 0.30, s)   # how much of the body's underside the lower jaw replaces

# ---------------------------------------------------------------- textures
def save_png(path, arr):
    img = bpy.data.images.new(os.path.basename(path), arr.shape[1], arr.shape[0], alpha=False, float_buffer=False)
    a = np.concatenate([arr, np.ones(arr.shape[:2] + (1,))], axis=2)[::-1]   # Blender images start at the bottom
    img.pixels.foreach_set(a.astype(np.float32).ravel())
    img.filepath_raw = path; img.file_format = 'PNG'; img.save()
    return img

def periodic_noise(h, w, scale, seed):
    """Smooth noise that tiles in both directions (filtered white noise via FFT)."""
    r = np.random.default_rng(seed)
    f = np.fft.fft2(r.standard_normal((h, w)))
    ky = np.fft.fftfreq(h)[:, None] * h; kx = np.fft.fftfreq(w)[None, :] * w
    f *= np.exp(-(kx ** 2 + ky ** 2) / (2 * scale ** 2))
    n = np.real(np.fft.ifft2(f)); return (n - n.mean()) / (n.std() + 1e-9)

def normal_from_height(hgt, strength):
    dy, dx = np.gradient(hgt)
    n = np.stack([-dx * strength, dy * strength, np.ones_like(hgt)], axis=2)   # +Y up (OpenGL / Unity)
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return n * 0.5 + 0.5

def body_textures(res=2048):
    """u (columns) runs around the body, starting under the belly; v (rows) runs nose to tail root."""
    hgt_rows, wid = res, res
    v = (np.arange(hgt_rows)[:, None] + 0.5) / hgt_rows * np.ones((1, wid))
    u = (np.arange(wid)[None, :] + 0.5) / wid * np.ones((hgt_rows, 1))
    a = u * 2 * np.pi
    up = (1 - np.cos(a)) / 2          # 0 under the belly, 1 along the back
    belly = np.array([0.42, 0.40, 0.33]); flank = np.array([0.10, 0.12, 0.07]); back = np.array([0.025, 0.03, 0.022])
    col = belly * (1 - smoothstep(0.18, 0.42, up))[..., None] + flank * (smoothstep(0.18, 0.42, up) * (1 - smoothstep(0.62, 0.92, up)))[..., None] \
        + back * smoothstep(0.62, 0.92, up)[..., None]
    mott = periodic_noise(hgt_rows, wid, 22, 1) * 0.5 + periodic_noise(hgt_rows, wid, 70, 2) * 0.25
    col *= (1 + 0.12 * mott)[..., None]
    height = np.zeros((hgt_rows, wid))
    head = 1 - smoothstep(0.24, 0.30, v)     # the head has no scales

    # Scales: offset rows of overlapping scales, each a low dome with a raised rear edge.
    NU, NV = 128, 210
    gu = u * NU; gv = v * NV
    row = np.floor(gv); gu2 = gu + 0.5 * (row % 2)
    fu = gu2 - np.floor(gu2) - 0.5; fv = gv - row - 0.5
    d = np.sqrt((fu * 1.0) ** 2 + (fv * 1.15) ** 2)
    dome = np.clip(1 - d * 2.0, 0, 1)
    rim = np.exp(-((d - 0.46) ** 2) / 0.004) * (fv > -0.1)
    scale_h = dome * 0.6 + rim * 0.5
    height += scale_h * (1 - head)
    col *= (1 - 0.05 * rim * (1 - head))[..., None]
    col *= (1 + 0.03 * dome * (1 - head))[..., None]

    # Pike markings: rows of pale, bean-shaped spots along the flanks.
    spots = np.zeros_like(u)
    r = np.random.default_rng(9)
    for i in range(420):
        sv = r.uniform(0.28, 0.97); su = r.uniform(0.0, 1.0)
        su_up = (1 - math.cos(su * 2 * math.pi)) / 2
        if not (0.36 < su_up < 0.86): continue
        ru, rv = r.uniform(0.004, 0.008), r.uniform(0.014, 0.03)
        du = (u - su + 0.5) % 1.0 - 0.5; dv = v - sv
        bend = 0.25 * np.sin(dv / rv * 1.6)     # bean-shaped, not round
        spots = np.maximum(spots, np.clip(1.0 - np.sqrt(((du - bend * ru) / ru) ** 2 + (dv / rv) ** 2), 0, 1) * r.uniform(0.6, 1.0))
    spots = np.clip(spots * 2.2, 0, 1) * (1 - head) * (1 + 0.15 * periodic_noise(res, res, 90, 12)).clip(0, 1.2)
    spot_col = np.array([0.36, 0.38, 0.24])     # ghostly, faded pike markings
    col = col * (1 - spots[..., None] * 0.6) + spot_col * spots[..., None] * 0.6

    # Head: dark, finely pitted, with sensory pores along the jaw.
    pits = np.clip(periodic_noise(hgt_rows, wid, 260, 3), 1.6, 3) - 1.6
    height -= pits * 0.4 * head
    col *= (1 - 0.18 * head * smoothstep(0.5, 0.9, up))[..., None]

    # Gill cover: a curved groove where the head meets the body.
    gill_v = 0.262 + 0.018 * np.cos(a)
    gill = np.exp(-((v - gill_v) ** 2) / 0.00002) * smoothstep(0.12, 0.3, up)
    height -= gill * 2.0
    col *= (1 - 0.45 * gill)[..., None]

    # Lateral line: a thin pale dotted line along the side, both sides.
    for side_u in (0.30, 0.70):
        du = (u - side_u)
        line = np.exp(-(du ** 2) / 0.000004) * (np.sin(v * 900) > 0.2) * smoothstep(0.3, 0.34, v)
        col = col * (1 - line[..., None] * 0.5) + np.array([0.75, 0.72, 0.55]) * line[..., None] * 0.5

    # Old scars: pale gouges with a groove, from a lifetime of fights.
    r = np.random.default_rng(13)
    for i in range(7):
        x0, y0 = r.uniform(0.25, 0.75), r.uniform(0.3, 0.8)
        ang = r.uniform(-0.6, 0.6); ln = r.uniform(0.04, 0.1)
        for t in np.linspace(0, 1, 60):
            cx = x0 + math.cos(ang) * ln * t * 0.4; cy = y0 + math.sin(ang) * ln * t
            d2 = ((u - cx) * 2.2) ** 2 + (v - cy) ** 2
            m = np.exp(-d2 / 0.000012)
            height -= m * 0.08
            col = col * (1 - m[..., None] * 0.04) + np.array([0.66, 0.62, 0.52]) * m[..., None] * 0.04

    # Rot: blotches of grey-green decay all over.
    rot = np.clip(periodic_noise(hgt_rows, wid, 18, 41) - 1.0, 0, 1.5)
    col = col * (1 - 0.5 * rot[..., None]) + np.array([0.22, 0.24, 0.17]) * 0.5 * rot[..., None]
    height -= rot * 0.3
    # The wound: a torn-open patch of the right flank, raw and dark, where the ribs show through.
    du = (u - 0.25) / 0.085; dv = (v - 0.49) / 0.13
    edge_noise = periodic_noise(hgt_rows, wid, 60, 42) * 0.18
    d = np.sqrt(du ** 2 + dv ** 2) + edge_noise
    wound = 1 - smoothstep(0.85, 1.0, d)
    lip = np.exp(-((d - 1.0) ** 2) / 0.004)
    flesh = np.array([0.16, 0.02, 0.02]) * (1 + 0.4 * periodic_noise(hgt_rows, wid, 120, 43))[..., None]
    col = col * (1 - wound[..., None]) + flesh * wound[..., None]
    col = col * (1 - 0.6 * lip[..., None]) + np.array([0.45, 0.40, 0.33]) * 0.6 * lip[..., None]
    height = height * (1 - wound) - wound * 1.5 + lip * 0.8
    # The skull: bone shows through the skin on top of the snout and head.
    skull = (1 - smoothstep(0.15, 0.24, v)) * smoothstep(0.75, 0.95, up) * smoothstep(0.02, 0.05, v)
    skull *= np.clip(0.6 + periodic_noise(hgt_rows, wid, 40, 44) * 0.5, 0, 1)
    col = col * (1 - skull[..., None]) + np.array([0.52, 0.48, 0.38]) * skull[..., None]
    height += skull * 0.6
    height += periodic_noise(hgt_rows, wid, 300, 4) * 0.05
    col = np.clip(col, 0, 1)
    save_png(f"{TEX}/Mawgrim_Body_Albedo.png", col ** (1 / 2.2))
    save_png(f"{TEX}/Mawgrim_Body_Normal.png", normal_from_height(height, 2.5))

def fin_textures(res=512):
    """u runs across the fin's rays, v from the base out to the edge."""
    v = (np.arange(res)[:, None] + 0.5) / res * np.ones((1, res))
    u = (np.arange(res)[None, :] + 0.5) / res * np.ones((res, 1))
    base = np.array([0.04, 0.045, 0.03]); edge = np.array([0.30, 0.05, 0.03])   # near-black, bleeding red at the edges
    t = smoothstep(0.35, 1.0, v)
    col = base * (1 - t[..., None]) + edge * t[..., None]
    rays = np.exp(-(((u * 15) % 1.0 - 0.5) ** 2) / 0.002)
    col *= (1 - 0.3 * rays)[..., None]
    blot = np.clip(periodic_noise(res, res, 40, 6), 1.2, 3) - 1.2
    col *= (1 - 0.6 * np.clip(blot * 2, 0, 1))[..., None]
    col *= (1 + 0.08 * periodic_noise(res, res, 60, 7))[..., None]
    height = rays * 1.0 + periodic_noise(res, res, 120, 8) * 0.05
    save_png(f"{TEX}/Mawgrim_Fin_Albedo.png", np.clip(col, 0, 1) ** (1 / 2.2))
    save_png(f"{TEX}/Mawgrim_Fin_Normal.png", normal_from_height(height, 4.0))

# ---------------------------------------------------------------- mesh
MATS = ["Boss_Body", "Boss_Fin", "Boss_Eye", "Boss_Pupil", "Boss_Teeth", "Boss_Mouth", "Boss_Barnacle", "Boss_Rust", "Boss_Line",
        "Boss_Bone", "Boss_Steel", "Boss_Weed"]
def mi(name): return MATS.index(name)

def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    ad = bpy.data.armatures.new("MawgrimSkel"); ao = bpy.data.objects.new("Mawgrim_Armature", ad)
    sc.collection.objects.link(ao)
    bpy.context.view_layer.objects.active = ao
    bpy.ops.object.mode_set(mode='EDIT')
    # A full skeleton for keyframed animation: Body (root, the chest), Head and Jaw forward,
    # a four-bone spine/tail chain back, the tail fin, and the two pectoral fins.
    # (Spine and Tail keep the regular fish's names, so the game's swim code still finds them.)
    def bone(name, a, b, parent=None):
        e = ad.edit_bones.new(name); e.head = a; e.tail = b
        if parent: e.parent = ad.edit_bones[parent]
        return e
    bone("Body", (0, Y(0.32), 0), (0, Y(0.46), 0))
    bone("Head", (0, Y(0.32), 0), (0, Y(0.08), 0.02 * L), "Body")
    bone("Jaw", (0, Y(0.27), mouth_z(0.27)), (0, Y(0.02), mouth_z(0.05) - 0.01 * L), "Head")
    bone("Spine", (0, Y(0.46), 0), (0, Y(0.61), 0), "Body")
    bone("Spine2", (0, Y(0.61), 0), (0, Y(0.76), 0), "Spine")
    bone("Tail", (0, Y(0.76), 0), (0, Y(0.9), 0), "Spine2")
    bone("Tail2", (0, Y(0.9), 0), (0, Y(1.0) + 0.22 * L, 0), "Tail")
    for side, nm in ((1, "FinL"), (-1, "FinR")):
        bone(nm, (side * W(0.29) * 0.8, Y(0.29), -H(0.29) * 0.55), (side * W(0.29) * 0.8, Y(0.29) + 0.11 * L, -H(0.29) * 0.6), "Body")
    bpy.ops.object.mode_set(mode='OBJECT')
    G = ["Body", "Head", "Jaw", "Spine", "Spine2", "Tail", "Tail2", "FinL", "FinR"]

    bm = bmesh.new(); dl = bm.verts.layers.deform.verify(); uvl = bm.loops.layers.uv.verify()
    CHAIN = [("Head", 0.16), ("Body", 0.38), ("Spine", 0.54), ("Spine2", 0.69), ("Tail", 0.84), ("Tail2", 0.99)]
    def wbody(y):
        """Smooth skin weights along the chain: each part of the body follows the bones either side of it."""
        s = (y + 0.5 * L) / (0.82 * L)
        if s <= CHAIN[0][1]: return {CHAIN[0][0]: 1.0}
        if s >= CHAIN[-1][1]: return {CHAIN[-1][0]: 1.0}
        for (na, sa), (nb, sb) in zip(CHAIN, CHAIN[1:]):
            if sa <= s <= sb:
                t = sstep(sa, sb, s); return {na: 1 - t, nb: t}
    def weigh(verts, wfn):
        for v in verts:
            for g, w in wfn(v.co).items():
                if w > 1e-4: v[dl][G.index(g)] = w
    def paint(faces, mat, smooth=True):
        for f in faces: f.material_index = mi(mat); f.smooth = smooth
    def finish(verts, mat, wfn=None, smooth=True):
        fs = set()
        for v in verts:
            for f in v.link_faces: fs.add(f)
        paint(fs, mat, smooth)
        weigh(verts, wfn or (lambda co: wbody(co.y)))

    # --- body: rings around Y, seam under the belly
    R, S = 110, 56
    rings = []
    for i in range(R + 1):
        s = (i / R) ** 1.15   # more rings at the head, where the detail is
        y = Y(s); w = W(s); h = H(s)
        cut = snout_cut(s)
        row = []
        for j in range(S):
            a = j / S * 2 * math.pi          # 0 = straight down
            x = math.sin(a) * w
            c = -math.cos(a)                 # -1 bottom, +1 top
            top = max(c, 0.0) ** 0.9; bot = -max(-c, 0.0)
            # flat-topped head (pike), rounder body
            flat = 1 - 0.18 * (1 - sstep(0.1, 0.35, s))
            z = h * (top * flat + bot)
            if c < 0:   # the underside of the snout is the roof of the mouth: lift it to the mouth line
                z = z * (1 - cut) + mouth_z(s) * cut + (z - mouth_z(s)) * cut * 0.05
            x *= 1 + 0.04 * math.sin(2 * a) ** 2
            row.append(bm.verts.new((x, y, z)))
        rings.append(row)
    bodyf = []
    for i in range(R):
        for j in range(S):
            a, b = rings[i][j], rings[i][(j + 1) % S]
            c, d = rings[i + 1][(j + 1) % S], rings[i + 1][j]
            f = bm.faces.new((a, b, c, d)); bodyf.append(f)
            for lp, (ii, jj) in zip(f.loops, ((i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j))):
                lp[uvl].uv = (jj / S, 1 - (ii / R) ** 1.15)
    nose = bm.verts.new((0, Y(0) - 0.004 * L, mouth_z(0) + 0.004 * L))
    for j in range(S):
        f = bm.faces.new((nose, rings[0][(j + 1) % S], rings[0][j])); bodyf.append(f)
        for lp in f.loops: lp[uvl].uv = (j / S, 1.0)
    tailc = bm.verts.new((0, Y(1) + 0.01 * L, 0))
    for j in range(S):
        f = bm.faces.new((tailc, rings[-1][j], rings[-1][(j + 1) % S])); bodyf.append(f)
        for lp in f.loops: lp[uvl].uv = (j / S, 0.0)
    paint(bodyf, "Boss_Body")
    # roof of the mouth: faces under the snout, ahead of the mouth's end
    for f in bodyf:
        c = f.calc_center_median()
        s = (c.y + 0.5 * L) / (0.82 * L)
        if 0.025 < s < MOUTH_END - 0.02 and c.z < mouth_z(s) + 0.01 * L and abs(c.x) < W(s) * 0.82: f.material_index = mi("Boss_Mouth")
    weigh([v for row in rings for v in row] + [nose, tailc], lambda co: wbody(co.y))

    # --- lower jaw: a long trough under the snout, slightly longer than the top (the pike underbite)
    JR, JS = 40, 24
    jrows = []
    for i in range(JR + 1):
        s = i / JR * 0.30
        y = Y(s) - 0.012 * L * (1 - i / JR)
        w = W(max(s, 0.008)) * 0.94
        depth = H(max(s, 0.01)) * 0.55 * (0.55 + 0.45 * sstep(0.0, 0.12, s))
        zt = mouth_z(s) - 0.003 * L
        row = []
        for j in range(JS + 1):
            a = j / JS * math.pi     # half circle under the mouth line
            row.append(bm.verts.new((-math.cos(a) * w, y, zt - math.sin(a) * depth)))
        jrows.append(row)
    jawf = []
    for i in range(JR):
        for j in range(JS):
            f = bm.faces.new((jrows[i][j], jrows[i + 1][j], jrows[i + 1][j + 1], jrows[i][j + 1])); jawf.append(f)
            for lp, (ii, jj) in zip(f.loops, ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))):
                # reuse the belly/head part of the body texture
                lp[uvl].uv = ((jj / JS - 0.5) * 0.45, 1 - ii / JR * 0.3)
    paint(jawf, "Boss_Body")
    # top of the jaw: the mouth floor (and tongue)
    for i in range(JR):
        f = bm.faces.new((jrows[i][0], jrows[i][JS], jrows[i + 1][JS], jrows[i + 1][0])); f.material_index = mi("Boss_Mouth"); f.smooth = True
    tip = bm.verts.new((0, Y(0) - 0.016 * L, mouth_z(0) - 0.008 * L))
    for j in range(JS):
        f = bm.faces.new((tip, jrows[0][j + 1], jrows[0][j])); f.material_index = mi("Boss_Body"); f.smooth = True
    jawv = [v for row in jrows for v in row] + [tip]
    weigh(jawv, lambda co: {"Jaw": 1.0})

    def cone(base, direction, r0, length, segs, mat, wfn, curve=0.0):
        """A curved tooth/spike: rings shrinking to a point, bending by `curve` toward -Y (backwards)."""
        d = Vector(direction).normalized(); side = d.cross(Vector((0, 1, 0)))
        if side.length < 1e-3: side = Vector((1, 0, 0))
        side.normalize(); up = side.cross(d)
        rings_, n = [], 5
        verts = []
        for k in range(n):
            t = k / n
            c = Vector(base) + d * length * t + Vector((0, 1, 0)) * curve * length * t * t
            r = r0 * (1 - t) ** 0.8
            row = [bm.verts.new(c + (side * math.cos(q / segs * 2 * math.pi) + up * math.sin(q / segs * 2 * math.pi)) * r) for q in range(segs)]
            rings_.append(row); verts += row
        tipv = bm.verts.new(Vector(base) + d * length + Vector((0, 1, 0)) * curve * length); verts.append(tipv)
        for k in range(n - 1):
            for q in range(segs):
                bm.faces.new((rings_[k][q], rings_[k][(q + 1) % segs], rings_[k + 1][(q + 1) % segs], rings_[k + 1][q]))
        for q in range(segs): bm.faces.new((rings_[-1][q], rings_[-1][(q + 1) % segs], tipv))
        finish(verts, mat, wfn)
        return verts

    # --- teeth: big fangs along the lower jaw, a row along the upper jaw, needles on the roof of the mouth
    r = np.random.default_rng(21)
    jw = lambda co: {"Jaw": 1.0}; bw = lambda co: {"Head": 1.0}
    for side in (1, -1):
        # lower jaw: two rows of jagged fangs, every one a different size, some snapped off
        for row_, inset in ((0, 0.88), (1, 0.62)):
            for k in range(20 if row_ == 0 else 14):
                s_ = 0.01 + k / 20 * 0.23
                big = r.uniform(0.5, 1.7) * (1.0 if row_ == 0 else 0.6)
                if r.random() < 0.12: big *= 0.35   # broken
                x = side * W(max(s_, 0.01)) * inset
                cone((x, Y(s_) - 0.01 * L, mouth_z(s_) - 0.004 * L), (side * r.uniform(-0.35, 0.1), r.uniform(-0.3, 0.1), 1), 0.005 * L * big,
                     0.026 * L * big, 6, "Boss_Teeth", jw, curve=r.uniform(0.1, 0.45))
        # tusks: huge fangs at the front of the lower jaw that reach up outside the snout even with the mouth shut
        for k, s_ in enumerate((0.015, 0.05, 0.09)):
            x = side * W(max(s_, 0.012)) * 1.0
            cone((x, Y(s_) - 0.012 * L, mouth_z(s_) - 0.01 * L), (side * 0.35, -0.15, 1), 0.008 * L, (0.075 - 0.012 * k) * L, 7, "Boss_Teeth", jw, curve=0.35)
        # upper jaw: a ragged overhanging row
        for k in range(24):
            s_ = 0.015 + k / 24 * 0.22
            big = r.uniform(0.5, 1.4)
            x = side * W(max(s_, 0.01)) * 0.92
            cone((x, Y(s_), mouth_z(s_) + 0.006 * L), (side * r.uniform(-0.1, 0.25), -0.1, -1), 0.0042 * L * big, 0.022 * L * big, 5, "Boss_Teeth", bw, curve=0.25)
        for k in range(14):
            s_ = 0.04 + k / 14 * 0.17
            x = side * W(s_) * 0.4
            cone((x, Y(s_), mouth_z(s_) + 0.008 * L), (0, 0.4, -1), 0.0028 * L, 0.014 * L, 5, "Boss_Teeth", bw, curve=0.4)

    def ellip(center, radii, mat, wfn, rot=(0, 0, 0), segu=24, segv=16):
        res = bmesh.ops.create_uvsphere(bm, u_segments=segu, v_segments=segv, radius=1)
        M = Matrix.Translation(center) @ Euler([math.radians(x) for x in rot]).to_matrix().to_4x4() @ Matrix.Diagonal((*radii, 1))
        bmesh.ops.transform(bm, matrix=M, verts=res["verts"]); finish(res["verts"], mat, wfn); return res["verts"]

    # --- eyes: high on the head, set in, gold iris with a black pupil and a wet shine (from the material)
    for side in (1, -1):
        for k, (se, zf, size) in enumerate(((0.19, 0.5, 1.0), (0.155, 0.32, 0.7), (0.225, 0.3, 0.6))):
            ex, ey, ez = side * (W(se) * 0.84 - 0.004 * L), Y(se), H(se) * zf
            ellip((ex, ey, ez), (0.008 * L * size, 0.02 * L * size, 0.017 * L * size), "Boss_Pupil", bw)                 # deep socket
            ellip((ex + side * 0.0015 * L, ey, ez), (0.0075 * L * size, 0.016 * L * size, 0.0135 * L * size), "Boss_Eye", bw)  # burning iris
            ellip((ex + side * 0.0045 * L * size, ey, ez), (0.004 * L * size, 0.003 * L * size, 0.012 * L * size), "Boss_Pupil", bw)  # slit

    # --- the crown: a ring of tall, jagged bone spikes on the skull, crusted with barnacles
    for k in range(7):
        t = (k + 0.5) / 7
        s_ = 0.2 + 0.02 * math.sin(t * math.pi)
        x = (t - 0.5) * W(s_) * 1.3
        zt = H(s_) * max(0.2, 1 - (x / W(s_)) ** 2) ** 0.5 * 0.9
        tall = (0.035 + 0.055 * math.sin(t * math.pi) ** 2) * L
        cone((x, Y(s_), zt), (x / W(s_) * 0.6, 0.15, 1), 0.012 * L, tall, 7, "Boss_Bone", bw, curve=0.15)
    # --- armour: a row of jagged bone plates down the spine, to the dorsal fin
    for k in range(13):
        s_ = 0.27 + k * 0.034
        tall = (0.06 - 0.025 * (k / 12)) * L * (1.15 if k % 2 == 0 else 0.8)
        cone((0, Y(s_), H(s_) * 0.88), (0, 0.45, 1), 0.016 * L, tall, 4, "Boss_Bone", lambda co: wbody(co.y), curve=0.35)
        for side in (1, -1):   # smaller plates either side
            cone((side * W(s_) * 0.45, Y(s_) + 0.01 * L, H(s_) * 0.75), (side * 0.6, 0.4, 0.7), 0.009 * L, tall * 0.4, 4, "Boss_Bone", lambda co: wbody(co.y), curve=0.3)
    # --- ribs through the wound on the right flank
    def tube(points, radius, mat, wfn, segs=6):
        verts, prev = [], None
        for i, p in enumerate(points):
            p = Vector(p)
            d = (Vector(points[min(i + 1, len(points) - 1)]) - Vector(points[max(i - 1, 0)])).normalized()
            side = d.cross(Vector((0, 0, 1)))
            if side.length < 1e-3: side = d.cross(Vector((1, 0, 0)))
            side.normalize(); up = side.cross(d)
            row = [bm.verts.new(p + (side * math.cos(q / segs * 6.283) + up * math.sin(q / segs * 6.283)) * radius) for q in range(segs)]
            if prev:
                for q in range(segs): bm.faces.new((prev[q], prev[(q + 1) % segs], row[(q + 1) % segs], row[q]))
            prev = row; verts += row
        finish(verts, mat, wfn); return verts
    for k in range(7):
        s_ = 0.415 + k * 0.024
        pts = []
        for q in range(11):
            a = math.pi * (0.33 + 0.34 * q / 10)        # around the side
            out = 1.0 + 0.03 * math.sin(q / 10 * math.pi)
            pts.append((math.sin(a) * W(s_) * out * 0.99, Y(s_) + 0.004 * L * math.sin(q), -math.cos(a) * H(s_) * 0.95 * out))
        tube(pts, 0.006 * L, "Boss_Bone", lambda co: wbody(co.y))
    # --- the weapons of every fisher who lost: stuck in its back, rusted, trailing chains and kelp
    def box(center, size, rot, mat, wfn):
        res = bmesh.ops.create_cube(bm, size=1)
        M = Matrix.Translation(center) @ rot.to_4x4() @ Matrix.Diagonal((*size, 1))
        bmesh.ops.transform(bm, matrix=M, verts=res["verts"]); finish(res["verts"], mat, wfn, smooth=False); return res["verts"]
    def stuck(s_, xoff, tilt, kind):
        base = Vector((xoff * W(s_), Y(s_), H(s_) * (0.9 - 0.4 * abs(xoff))))
        R_ = Euler([math.radians(a) for a in tilt]).to_matrix()
        up = R_ @ Vector((0, 0, 1))
        wf = lambda co: wbody(co.y)
        if kind == "sword":
            blade = 0.16 * L
            box(base + up * blade * 0.3, (0.012 * L, 0.003 * L, blade), R_, "Boss_Steel", wf)
            box(base + up * (blade * 0.8 + 0.004 * L), (0.045 * L, 0.008 * L, 0.006 * L), R_, "Boss_Rust", wf)   # crossguard
            box(base + up * (blade * 0.8 + 0.022 * L), (0.006 * L, 0.006 * L, 0.03 * L), R_, "Boss_Line", wf)   # wrapped grip
        elif kind == "harpoon":
            shaft = 0.26 * L
            tube([base + up * (-0.04 * L + shaft * t) for t in np.linspace(0, 1, 6)], 0.004 * L, "Boss_Rust", wf)
            # a chain hanging from the end of the shaft
            end = base + up * (shaft - 0.04 * L)
            chain = [end + Vector((0.0, 0.01 * L * t, -0.006 * L * t * t * 3)) + Vector((0.02 * L * math.sin(t), 0, 0)) for t in np.linspace(0, 4, 16)]
            for i in range(0, len(chain) - 1, 1):
                a_, b_ = Vector(chain[i]), Vector(chain[i + 1])
                tube([a_, (a_ + b_) / 2 + Vector((0.003 * L * (1 if i % 2 else -1), 0, 0)), b_], 0.0018 * L, "Boss_Steel", wf, segs=4)
        else:   # a rusted anchor, driven into its back
            shank = 0.2 * L
            tube([base + up * (-0.03 * L + shank * t) for t in np.linspace(0, 1, 6)], 0.007 * L, "Boss_Rust", wf)
            top = base + up * (shank - 0.03 * L)
            box(top, (0.07 * L, 0.006 * L, 0.006 * L), R_, "Boss_Rust", wf)   # stock
            ring = [top + up * 0.012 * L + (R_ @ Vector((math.cos(q), 0, math.sin(q)))) * 0.012 * L for q in np.linspace(0, 6.283, 10)]
            tube(ring, 0.002 * L, "Boss_Rust", wf, segs=4)
    stuck(0.36, 0.25, (-25, 20, 0), "sword")
    stuck(0.47, -0.35, (-35, -30, 0), "harpoon")
    stuck(0.58, 0.2, (-15, 25, 0), "anchor")
    stuck(0.66, -0.15, (-40, -10, 0), "sword")
    stuck(0.31, -0.4, (-55, -35, 0), "harpoon")
    # kelp streaming from the jaw and the weapons
    def kelp(start, length, wfn, sway):
        verts, prev = [], None
        n = 10
        for i in range(n + 1):
            t = i / n
            c = Vector(start) + Vector((sway * math.sin(t * 5) * 0.03 * L, 0.03 * L * t, -length * t))
            wdt = 0.012 * L * (1 - 0.6 * t)
            o = Vector((0.0015 * L, 0, 0))   # two thin sides, so it shows from both directions
            row = [bm.verts.new(c + Vector((0, -wdt, 0)) + o), bm.verts.new(c + Vector((0, wdt, 0)) + o),
                   bm.verts.new(c + Vector((0, -wdt, 0)) - o), bm.verts.new(c + Vector((0, wdt, 0)) - o)]
            if prev:
                for f_ in (bm.faces.new((prev[0], prev[1], row[1], row[0])), bm.faces.new((row[2], row[3], prev[3], prev[2]))):
                    f_.material_index = mi("Boss_Weed"); f_.smooth = True
            prev = row; verts += row
        weigh(verts, wfn)
    # (a couple of short strands trail from the weapons in its back)
    for k, (s_, xo) in enumerate(((0.47, -0.35), (0.31, -0.4))):
        kelp((xo * W(s_) - 0.02 * L, Y(s_) + 0.02 * L, H(s_) * 0.95), 0.05 * L, lambda co: wbody(co.y), 1)

    # --- barnacles on the crown
    r = np.random.default_rng(31)
    for k in range(26):
        t = r.uniform(0.05, 0.95)
        s = 0.215 + 0.025 * math.sin(t * math.pi) + r.uniform(-0.018, 0.018)
        x = (t - 0.5) * W(s) * 1.1
        zt = H(s) * (1 - (x / W(s)) ** 2) ** 0.5 * 0.97
        hgt = (0.006 + 0.012 * math.sin(t * math.pi)) * L * r.uniform(0.7, 1.2)
        rad = 0.008 * L * r.uniform(0.7, 1.3)
        # a barnacle: a ridged cone with an open top and a dark hole
        segs = 10; base = Vector((x, Y(s), zt - 0.004 * L))
        ring0 = [bm.verts.new(base + Vector((math.cos(q / segs * 6.283) * rad * (1 + 0.12 * (q % 2)), math.sin(q / segs * 6.283) * rad, 0))) for q in range(segs)]
        ring1 = [bm.verts.new(base + Vector((math.cos(q / segs * 6.283) * rad * 0.55, math.sin(q / segs * 6.283) * rad * 0.55, hgt))) for q in range(segs)]
        ring2 = [bm.verts.new(base + Vector((math.cos(q / segs * 6.283) * rad * 0.3, math.sin(q / segs * 6.283) * rad * 0.3, hgt * 0.85))) for q in range(segs)]
        fs = []
        for q in range(segs):
            fs.append(bm.faces.new((ring0[q], ring0[(q + 1) % segs], ring1[(q + 1) % segs], ring1[q])))
            fs.append(bm.faces.new((ring1[q], ring1[(q + 1) % segs], ring2[(q + 1) % segs], ring2[q])))
        hole = bm.faces.new(list(reversed(ring2)))
        paint(fs, "Boss_Barnacle", smooth=False); paint([hole], "Boss_Mouth")
        weigh(ring0 + ring1 + ring2, bw)

    # --- old hooks stuck in the jaw, with snapped line hanging off them
    for side, s, jawhook, drop in ((1, 0.06, True, 0.5), (-1, 0.13, True, 0.8), (1, 0.18, False, 0.35)):
        w = W(s); zc = mouth_z(s) - (0.02 * L if jawhook else -0.01 * L)
        cx = side * w * 0.95
        pts = []
        for k in range(12):   # the hook's bend, through the lip
            a = k / 11 * math.pi * 1.25
            pts.append((cx + side * math.sin(a) * 0.012 * L, Y(s) + math.cos(a) * 0.012 * L, zc - 0.012 * L + 0.002 * L * k))
        wf = jw if jawhook else bw
        tube(pts, 0.0016 * L, "Boss_Rust", wf)
        eye = Vector(pts[-1])
        line = [(eye.x + side * 0.003 * L * k ** 0.7, eye.y + 0.008 * L * k, eye.z - drop * 0.012 * L * k) for k in range(10)]
        tube(line, 0.0006 * L, "Boss_Line", wf, segs=4)

    # --- fins: membranes between rays, with a scalloped edge; textured with the fin map
    def fin(base_a, base_b, tip_fn, rays, wfn, thickness=0.0025 * L, mirror_x=0.0, tilt=None):
        K = 8
        grid = []
        for i in range(rays):
            t = i / (rays - 1)
            b = Vector(base_a).lerp(Vector(base_b), t)
            tip = Vector(tip_fn(t))
            if i % 2 == 1: tip = b.lerp(tip, 0.93)   # scallops between rays
            if TORN.random() < 0.3: tip = b.lerp(tip, TORN.uniform(0.45, 0.8))   # torn, ragged edges
            col = []
            for k in range(K + 1):
                q = k / K
                p = b.lerp(tip, q)
                p.x += mirror_x + math.sin(t * 9 + q * 2) * 0.004 * L * q
                col.append(p)
            grid.append(col)
        allv = []
        for sgn in (1, -1):
            vs = [[bm.verts.new((p.x + sgn * thickness * (1 - 0.7 * (k / K)), p.y, p.z)) for k, p in enumerate(col)] for col in grid]
            for i in range(rays - 1):
                for k in range(K):
                    quad = (vs[i][k], vs[i + 1][k], vs[i + 1][k + 1], vs[i][k + 1])
                    f = bm.faces.new(quad if sgn > 0 else tuple(reversed(quad)))
                    f.material_index = mi("Boss_Fin"); f.smooth = True
                    uvq = ((i / (rays - 1), k / K), ((i + 1) / (rays - 1), k / K), ((i + 1) / (rays - 1), (k + 1) / K), (i / (rays - 1), (k + 1) / K))
                    for lp, uv in zip(f.loops, uvq if sgn > 0 else tuple(reversed(uvq))): lp[uvl].uv = uv
            allv += [v for c in vs for v in c]
        if tilt is not None:
            cent, mat = tilt
            bmesh.ops.rotate(bm, verts=allv, cent=cent, matrix=mat)
        weigh(allv, wfn)
        return allv

    import random as _rnd; global TORN; TORN = _rnd.Random(17)
    tw = lambda co: {"Tail2": 1.0}
    def topz(s): return H(s) * 0.92
    def botz(s): return -H(s) * 0.92
    # tail: a big forked caudal fin
    ys = Y(1.0) - 0.01 * L
    fin((0, ys, H(1) * 0.9), (0, ys, -H(1) * 0.9),
        lambda t: (0, ys + (0.2 + 0.08 * abs(math.cos(t * math.pi))) * L - 0.1 * L * (1 - abs(2 * t - 1)) ** 1.5,
                   (0.5 - t) * 0.42 * L), 17, tw)
    # dorsal and anal fins, far back like a real pike
    fin((0, Y(0.70), topz(0.70) - 0.006 * L), (0, Y(0.90), topz(0.90) - 0.006 * L),
        lambda t: (0, Y(0.70 + 0.2 * t) + 0.05 * L, topz(0.70 + 0.2 * t) + (0.13 - 0.07 * t) * L), 13,
        lambda co: wbody(co.y))
    fin((0, Y(0.72), botz(0.72) + 0.006 * L), (0, Y(0.90), botz(0.90) + 0.006 * L),
        lambda t: (0, Y(0.72 + 0.18 * t) + 0.05 * L, botz(0.72 + 0.18 * t) - (0.11 - 0.06 * t) * L), 12,
        lambda co: wbody(co.y))
    # pectoral fins (low behind the gills) and pelvic fins (under the middle)
    for side in (1, -1):
        sp_ = 0.29
        base = Vector((side * W(sp_) * 0.8, Y(sp_), -H(sp_) * 0.55))
        fin(base, base + Vector((0, 0.035 * L, 0.012 * L)),
            lambda t, b=base: (b.x, b.y + 0.1 * L + 0.03 * L * t, b.z - 0.035 * L - 0.01 * L * t), 9, (lambda co: {"FinL": 1.0}) if side > 0 else (lambda co: {"FinR": 1.0}),
            tilt=(base, Matrix.Rotation(math.radians(-50 * side), 3, 'Y')))
        sv_ = 0.55
        base = Vector((side * W(sv_) * 0.45, Y(sv_), -H(sv_) * 0.85))
        fin(base, base + Vector((0, 0.04 * L, 0)),
            lambda t, b=base: (b.x, b.y + 0.09 * L + 0.02 * L * t, b.z - 0.05 * L), 9, lambda co: wbody(co.y),
            tilt=(base, Matrix.Rotation(math.radians(-25 * side), 3, 'Y')))

    me = bpy.data.meshes.new("Mawgrim"); bm.normal_update(); bm.to_mesh(me); bm.free()
    for name in MATS:
        m = bpy.data.materials.new(name); m.use_nodes = True
        me.materials.append(m)
    mo = bpy.data.objects.new("Body", me); sc.collection.objects.link(mo)
    for g in G: mo.vertex_groups.new(name=g)
    mo.parent = ao
    md = mo.modifiers.new("Skeleton", 'ARMATURE'); md.object = ao
    print("MESH", len(me.vertices), "verts", len(me.polygons), "faces")
    return ao, mo


# ---------------------------------------------------------------- animation
# Every move the boss makes, keyframed. Poses are written as turns about the WORLD axes at rest
# (X = pitch: + lifts the front up; Z = yaw: + turns toward +X; Y = roll), converted to each bone's own axes,
# so they read the same whatever way a bone points. 30 fps.
FPS = 30
def make_actions(ao):
    from mathutils import Quaternion
    bones = ao.data.bones
    for pb in ao.pose.bones: pb.rotation_mode = 'QUATERNION'
    def q_for(bname, turns):
        rest = bones[bname].matrix_local.to_3x3()
        q = Quaternion()
        forward = bones[bname].vector.y < 0   # Head and Jaw point forward
        for axis, deg in turns:
            w = Vector({"x": (1, 0, 0), "y": (0, 1, 0), "z": (0, 0, 1)}[axis])
            # pitch: + always lifts the bone's far end. For bones pointing back that's a + turn about X,
            # for bones pointing forward (head, jaw) it's the opposite turn. So jaw -40 = open wide.
            if axis == "x" and forward: deg = -deg
            q = Quaternion((rest.inverted() @ w).normalized(), math.radians(deg)) @ q
        return q
    actions = {}
    def act(name, frames, pose_fn, loop):
        a = bpy.data.actions.new(name); a.use_fake_user = True
        ao.animation_data_create(); ao.animation_data.action = a
        for f in range(0, frames + 1):
            t = f / frames
            pose = pose_fn(t)
            for pb in ao.pose.bones:
                turns = pose.get(pb.name, [])
                pb.rotation_quaternion = q_for(pb.name, turns) if turns else Quaternion()
                pb.keyframe_insert("rotation_quaternion", frame=f + 1)
                if pb.name == "Body":
                    pb.location = pose.get("lift", (0, 0, 0))
                    pb.keyframe_insert("location", frame=f + 1)
        for fc in a.fcurves:
            for kp in fc.keyframe_points: kp.interpolation = 'BEZIER'
        actions[name] = a
    S, C, P = math.sin, math.cos, math.pi
    def ease(t): return t * t * (3 - 2 * t)
    def env(t, a, b): return max(0.0, min(1.0, (t - a) / (b - a))) if b > a else (1.0 if t >= a else 0.0)
    def wave(t, amp, freq=1.0, lag=0.0):
        return [("z", amp[i] * S(2 * P * (t * freq) - lag * i)) for i in range(len(amp))]
    chain = ["Head", "Spine", "Spine2", "Tail", "Tail2"]
    def s_wave(t, amps, lag, freq=1.0, extra=None):
        d = {}
        for i, b in enumerate(chain):
            sign = -1 if b == "Head" else 1
            d[b] = [("z", sign * amps[i] * S(2 * P * t * freq - lag * i))] + (extra.get(b, []) if extra else [])
        return d
    def fins(t, amp, freq=1.0):
        return {"FinL": [("y", amp * S(2 * P * t * freq)), ("z", -amp * 0.5)], "FinR": [("y", -amp * S(2 * P * t * freq)), ("z", amp * 0.5)]}

    # Idle: heavy breathing, a slow sway, the jaw working, fins fanning.
    def idle(t):
        d = s_wave(t, [3, 2, 4, 8, 12], 0.9)
        d["Jaw"] = [("x", -(5 + 4 * S(2 * P * t)))]
        d["Head"].append(("x", 2 * S(2 * P * t)))
        d.update(fins(t, 18, 2))
        d["lift"] = (0, 0, 0.01 * L * S(2 * P * t))
        return d
    act("Idle", 60, idle, True)

    # Stalk: drags itself along the sand with a big S-wave through its whole body.
    def stalk(t):
        d = s_wave(t, [7, 9, 14, 20, 28], 1.1)
        d["Jaw"] = [("x", -8)]
        d.update(fins(t, 30, 1))
        d["lift"] = (0, 0, 0.012 * L * abs(S(2 * P * t)))
        return d
    act("Stalk", 36, stalk, True)

    # Swim: for the water and on the line: a quick tail beat.
    def swim(t):
        d = s_wave(t, [2, 4, 9, 18, 26], 1.3, 1.0)
        d.update(fins(t, 20, 1))
        d["Jaw"] = [("x", -4)]
        return d
    act("Swim", 24, swim, True)

    # Roar: rears its head, the jaw gapes open, the whole body shudders, the tail lashes.
    def roar(t):
        up = ease(env(t, 0.0, 0.25)) * (1 - ease(env(t, 0.82, 1.0)))
        shake = S(t * 2 * P * 14) * up
        d = {"Head": [("x", 28 * up), ("z", 4 * shake)], "Jaw": [("x", -42 * up - 3 * shake)],
             "Spine": [("x", -6 * up), ("z", -3 * shake)], "Spine2": [("x", -4 * up)],
             "Tail": [("x", 14 * up), ("z", 12 * S(t * 2 * P * 3) * up)], "Tail2": [("x", 18 * up), ("z", 20 * S(t * 2 * P * 3 - 1) * up)]}
        d.update(fins(t * 6, 35 * up))
        d["lift"] = (0, 0, 0.04 * L * up)
        return d
    act("Roar", 60, roar, False)

    # BiteWind: coils back, lifts its head, the jaw stretches wide. Holds at the end.
    def bitewind(t):
        k = ease(t)
        tremble = S(t * 2 * P * 10) * k
        d = {"Head": [("x", 16 * k), ("z", 1.5 * tremble)], "Jaw": [("x", -46 * k)], "Body": [("x", 4 * k)],
             "Spine": [("x", -5 * k), ("z", 6 * k)], "Spine2": [("z", -10 * k)], "Tail": [("z", 16 * k)], "Tail2": [("z", -22 * k)]}
        d.update(fins(0.25, 40 * k))
        d["lift"] = (0, 0.05 * L * k, 0.02 * L * k)
        return d
    act("BiteWind", 24, bitewind, False)

    # Bite: the head drives forward and down and the jaw slams shut (closed by 30%), with a recoil.
    def bite(t):
        drive = ease(env(t, 0.0, 0.2)); back = ease(env(t, 0.45, 1.0))
        shut = ease(env(t, 0.0, 0.3))
        head = 16 - 30 * drive + 14 * back
        d = {"Head": [("x", head)], "Jaw": [("x", -46 * (1 - shut) - 6 * back)], "Body": [("x", -6 * drive * (1 - back))],
             "Spine": [("x", 5 * drive * (1 - back))], "Tail": [("z", 10 * S(t * P * 2))], "Tail2": [("z", -18 * S(t * P * 2 - 0.6))]}
        d["lift"] = (0, -0.06 * L * drive * (1 - back), 0)
        return d
    act("Bite", 18, bite, False)

    # SweepWind: curls into a C, tail cocked to one side.
    def sweepwind(t):
        k = ease(t)
        d = {"Head": [("z", -26 * k)], "Spine": [("z", 14 * k)], "Spine2": [("z", 20 * k)], "Tail": [("z", 26 * k)], "Tail2": [("z", 30 * k)], "Jaw": [("x", -14 * k)]}
        return d
    act("SweepWind", 18, sweepwind, False)

    # Sweep: whips the whole tail around the other way (the body spins in the game as well).
    def sweep(t):
        k = ease(env(t, 0.0, 0.45)); back = ease(env(t, 0.6, 1.0))
        swing = 1 - 2 * k
        d = {"Head": [("z", -26 * swing * (1 - back))], "Spine": [("z", 14 * swing * (1 - back))], "Spine2": [("z", 20 * swing * (1 - back))],
             "Tail": [("z", 30 * swing * (1 - back))], "Tail2": [("z", 40 * swing * (1 - back) - 15 * S(t * 2 * P * 2) * (1 - back))], "Jaw": [("x", -14)]}
        return d
    act("Sweep", 15, sweep, False)

    # LeapWind: crouches low and arches, the tail curling under to spring.
    def leapwind(t):
        k = ease(t)
        d = {"Head": [("x", -14 * k)], "Jaw": [("x", -18 * k)], "Spine": [("x", 10 * k)], "Spine2": [("x", 14 * k)],
             "Tail": [("x", -18 * k)], "Tail2": [("x", -26 * k)]}
        d.update(fins(0.75, 30 * k))
        d["lift"] = (0, 0, -0.05 * L * k)
        return d
    act("LeapWind", 28, leapwind, False)

    # Leap: airborne, bent like a bow, jaws open, fins spread.
    def leap(t):
        k = ease(env(t, 0, 0.3))
        flop = S(t * 2 * P * 1.5)
        d = {"Head": [("x", 18 * k - 8 * env(t, 0.6, 1.0))], "Jaw": [("x", -36 * k)], "Spine": [("x", -6 * k)], "Spine2": [("x", -8 * k)],
             "Tail": [("x", 20 * k), ("z", 8 * flop)], "Tail2": [("x", 26 * k), ("z", 14 * flop)]}
        d.update(fins(0.25, 45 * k))
        return d
    act("Leap", 30, leap, False)

    # Slam: crashes down: everything squashes into the sand, then the head comes up snarling.
    def slam(t):
        hit = 1 - ease(env(t, 0.0, 0.5))
        d = {"Head": [("x", -22 * hit + 6 * env(t, 0.5, 1.0))], "Jaw": [("x", -30 * hit - 8)], "Spine": [("x", 8 * hit)],
             "Tail": [("x", -20 * hit), ("z", 10 * S(t * 2 * P * 2) * hit)], "Tail2": [("x", -26 * hit)]}
        d.update(fins(0.75, 40 * hit))
        d["lift"] = (0, 0, -0.06 * L * hit)
        return d
    act("Slam", 24, slam, False)

    # Recover: the opening. Head low, panting hard, the jaw hanging open, the tail twitching.
    def recover(t):
        p = S(2 * P * t * 2)
        d = {"Head": [("x", -10 + 3 * p)], "Jaw": [("x", -22 - 10 * p)], "Spine": [("x", 2 * p)],
             "Tail": [("z", 5 * S(2 * P * t))], "Tail2": [("z", 9 * S(2 * P * t - 1))]}
        d.update(fins(t, 8, 2))
        d["lift"] = (0, 0, -0.015 * L + 0.012 * L * p)
        return d
    act("Recover", 40, recover, True)

    # Stagger: its head is knocked aside and it reels, wobbling back.
    def stagger(t):
        k = math.exp(-t * 3.5) * C(t * 2 * P * 2.5)
        d = {"Head": [("z", 34 * k), ("y", 22 * k), ("x", -8 * abs(k))], "Jaw": [("x", -30 + 10 * t)], "Body": [("y", 16 * k)],
             "Spine": [("z", -16 * k)], "Spine2": [("z", -12 * k)], "Tail": [("z", 22 * k)], "Tail2": [("z", 28 * k)]}
        d.update(fins(t * 3, 30 * abs(k)))
        return d
    act("Stagger", 40, stagger, False)

    # Death: rolls onto its side, the jaw falls slack, a last few twitches.
    def death(t):
        roll = ease(env(t, 0.0, 0.45))
        tw = S(t * 2 * P * 5) * (1 - env(t, 0.4, 0.9))
        d = {"Body": [("y", 95 * roll)], "Head": [("x", -10 * roll), ("z", 6 * tw)], "Jaw": [("x", -36 * roll)],
             "Spine": [("z", 6 * tw)], "Tail": [("z", 14 * tw)], "Tail2": [("z", 20 * tw)]}
        d.update(fins(t * 4, 20 * (1 - roll)))
        d["lift"] = (0, 0, -0.06 * L * roll)
        return d
    act("Death", 60, death, False)

    ao.animation_data.action = actions["Idle"]
    return actions

def hook_textures_for_preview():
    """So the Blender renders show the same look as the game: textures and the same material values."""
    def img(n): return bpy.data.images.load(f"{TEX}/{n}.png", check_existing=True)
    flat = {"Boss_Bone": ((0.25, 0.22, 0.16), 0.55), "Boss_Steel": ((0.25, 0.25, 0.26), 0.35), "Boss_Weed": ((0.03, 0.06, 0.02), 0.4),
            "Boss_Eye": ((1.0, 0.25, 0.02), 0.1), "Boss_Pupil": ((0.01, 0.01, 0.01), 0.05), "Boss_Teeth": ((0.62, 0.56, 0.42), 0.35),
            "Boss_Mouth": ((0.24, 0.05, 0.05), 0.45), "Boss_Barnacle": ((0.46, 0.45, 0.40), 0.85), "Boss_Rust": ((0.22, 0.07, 0.03), 0.75),
            "Boss_Line": ((0.75, 0.75, 0.7), 0.5)}
    for m in bpy.data.materials:
        if not m.name.startswith("Boss_"): continue
        nt = m.node_tree; p = nt.nodes["Principled BSDF"]
        if m.name in ("Boss_Body", "Boss_Fin"):
            part = "Body" if m.name == "Boss_Body" else "Fin"
            t = nt.nodes.new("ShaderNodeTexImage"); t.image = img(f"Mawgrim_{part}_Albedo")
            nt.links.new(t.outputs[0], p.inputs["Base Color"])
            n = nt.nodes.new("ShaderNodeTexImage"); n.image = img(f"Mawgrim_{part}_Normal"); n.image.colorspace_settings.name = "Non-Color"
            nm = nt.nodes.new("ShaderNodeNormalMap"); nm.inputs["Strength"].default_value = 1.0
            nt.links.new(n.outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], p.inputs["Normal"])
            p.inputs["Roughness"].default_value = 0.38 if part == "Body" else 0.5
        else:
            c, rough = flat[m.name]
            p.inputs["Base Color"].default_value = (*c, 1); p.inputs["Roughness"].default_value = rough
            if m.name == "Boss_Eye":   # the eyes burn
                p.inputs["Emission Color"].default_value = (1.0, 0.3, 0.03, 1); p.inputs["Emission Strength"].default_value = 12.0
            if m.name == "Boss_Steel": p.inputs["Metallic"].default_value = 0.9

if MODE == "export":
    body_textures(); fin_textures()
    ao, mo = build()
    make_actions(ao)
    for o in bpy.data.objects: o.select_set(True)
    bpy.context.view_layer.objects.active = ao
    path = os.path.join(OUT, "Fish_Mawgrim.fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                             bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
                             bake_anim_simplify_factor=0.0, axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                             primary_bone_axis='Y', secondary_bone_axis='X', armature_nodetype='NULL', path_mode='STRIP')
    print("EXPORTED", path)
else:
    os.makedirs(OUT, exist_ok=True)
    ao, mo = build()
    hook_textures_for_preview()
    ACTS = make_actions(ao) if MODE == "anim" else None
    sc = bpy.context.scene
    for pb in ao.pose.bones: pb.rotation_mode = 'XYZ'
    ao.location = (0, 0, H(0.48) * 1.05)
    def lin(h):
        c = [int(h[i:i+2], 16) / 255 for i in (0, 2, 4)]
        return [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c] + [1]
    g = bpy.data.objects.new("Ground", bpy.data.meshes.new("G")); sc.collection.objects.link(g)
    gbm = bmesh.new(); bmesh.ops.create_grid(gbm, x_segments=1, y_segments=1, size=40); gbm.to_mesh(g.data); gbm.free()
    gm = bpy.data.materials.new("Sand"); gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin("D9C38E"); g.data.materials.append(gm)
    w = bpy.data.worlds.new("Sky"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = lin("A9CBE0")
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sc.collection.objects.link(sun)
    sun.data.energy = 3.6; sun.data.angle = math.radians(4); sun.rotation_euler = (math.radians(50), 0, math.radians(-35))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
    sc.render.engine = 'CYCLES'; sc.cycles.samples = int(os.environ.get("SAMPLES", "24")); sc.cycles.use_denoising = True
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x, sc.render.resolution_y = 1280, 720
    jaw = ao.pose.bones["Jaw"]
    k = L / 4.2
    if os.environ.get("MOOD") == "dark":     # a boss-arena look: dim, cold sky, a hot rim light behind it
        w.node_tree.nodes["Background"].inputs[0].default_value = lin("2A3340"); w.node_tree.nodes["Background"].inputs[1].default_value = 0.6
        sun.data.energy = 1.6; sun.rotation_euler = (math.radians(70), 0, math.radians(-60))
        rim = bpy.data.objects.new("Rim", bpy.data.lights.new("Rim", 'SUN')); sc.collection.objects.link(rim)
        rim.data.energy = 5.0; rim.data.color = (1.0, 0.45, 0.25); rim.rotation_euler = (math.radians(75), 0, math.radians(160))
        gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin("6E6250")
    # a fisher for scale
    fisher = os.environ.get("FISHER")
    if fisher and os.path.exists(fisher):
        before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=fisher)
        for o in set(bpy.data.objects) - before:
            if o.name.startswith("Hat_"): o.hide_render = True
            if o.parent is None: o.location = (-3.0, -L * 0.78, 0); o.rotation_euler[2] = math.radians(200); o.scale = (0.76, 0.76, 0.76)
            if o.type == 'ARMATURE' and "Armature|Armature|FightReady" in bpy.data.actions:
                o.animation_data_create(); o.animation_data.action = bpy.data.actions["Armature|Armature|FightReady"]
        sc.frame_set(8)
    shots = {
        "side": ((7.5 * k, -1.2 * k, 1.3 * k), (0.0, 0.2 * k, 0.55 * k), 32, 6),
        "head": ((2.1 * k, -3.4 * k, 1.15 * k), (0.0, -1.55 * k, 0.5 * k), 40, 24),
        "front": ((-1.6 * k, -5.0 * k, 0.55 * k), (0.0, -1.4 * k, 0.7 * k), 30, 30),
    }
    if MODE == "anim":
        sc.render.resolution_x, sc.render.resolution_y = (int(v) for v in os.environ.get("RES", "960x540").split("x"))
        loc, aim = Vector((4.4 * k, -5.2 * k, 2.6 * k)), Vector((0.0, -0.6 * k, 0.45 * k))
        cam.location = loc; cam.data.lens = 26
        cam.rotation_euler = (aim - loc).to_track_quat('-Z', 'Y').to_euler()
        want = os.environ.get("ACTIONS")
        for name, a in ACTS.items():
            if want and name not in want.split(","): continue
            ao.animation_data.action = a
            f0, f1 = (int(x) for x in a.frame_range)
            if os.environ.get("REST"):   # diagnose: the rest pose, no animation
                ao.animation_data.action = None
                for pb in ao.pose.bones: pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0)
                f1 = f0
            os.makedirs(f"{OUT}/{name}", exist_ok=True)
            step = int(os.environ.get("FSTEP", "1"))
            for f in range(f0, f1 + 1, step):
                sc.frame_set(f)
                sc.render.filepath = f"{OUT}/{name}/f_{f:04d}.png"; bpy.ops.render.render(write_still=True)
            print("ACTION", name, f1 - f0 + 1)
        raise SystemExit
    only = os.environ.get("SHOT")
    for name, (loc, aim, lens, jaw_open) in shots.items():
        if only and name not in only.split(","): continue
        jaw.rotation_euler = (math.radians(jaw_open), 0, 0)
        cam.location = loc; cam.data.lens = lens
        cam.rotation_euler = (Vector(aim) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = f"{OUT}/{name}.png"; bpy.ops.render.render(write_still=True)
