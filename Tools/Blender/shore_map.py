# Fishy shore map: an original low-poly fishing cove, built from code.
#   python -I shore_map.py -- export <outdir>            writes <outdir>/World_Shore.fbx
#   python -I shore_map.py -- preview <png_prefix>       renders <prefix>-player.png, -wide.png, -shack.png, -sea.png
#
# Everything is written in the GAME's coordinates (Unity: +Y up, shore along X, sea toward +Z) and converted to
# Blender (Z up) with U() when the mesh is built. The FBX export settings (forward -Z, up Y) map it back, exactly
# like weapon_models.py. So: Unity (x, y, z) == Blender (-x, -z, y).
#
# Gameplay rules the map keeps (see Core/World.cs and GameBootstrap.cs):
#   * beach top at y = 0; the strip x in [-30, 30], z in [-8, 0.6] stays within +-0.3 (combat, yanked fish)
#   * sea at z > 0.6, water surface y = -0.35 (the game builds the water itself), a gentle slope under the water
#     from the shoreline, then a drop-off to the seabed (y ~ -4) before z = 4
#   * the fish zone x in [-30, 30], z in [4, 36] has nothing above y = -3.9
#   * the Bait Shack sits at ShackPosition (-3, 0, -12), its counter/window facing the beach (+Z)
#
# Objects in the FBX (the game adds colliders by name, see GameBootstrap.BuildShoreModel):
#   Ground        walkable terrain near the play area      -> MeshCollider
#   Ground_Far    hills, cliffs and the far side of the bay -> no collider
#   Col_###       invisible boxes for props players bump    -> BoxCollider from the mesh bounds, renderer off
#   everything else (Shack, Props, Pier, Rocks, Trees, Decor, Far) is visual only
# Materials are named C_<hex>; the game turns each into its toon material of that colour (FisherModel.ApplyToon).
import bpy, bmesh, math, sys, random, os
from mathutils import Vector, Matrix, noise

args = sys.argv[sys.argv.index("--") + 1:]
MODE, OUT = args[0], args[1]

SHACK = (-3.0, 0.0, -12.0)      # GameBootstrap.ShackPosition
SHORE_Z = 0.6
WATER_Y = -0.35
CAMPFIRE = (10.0, -10.5)
PIER_X = 33.0

def lin(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c] + [1]

def tint(h, f):
    c = [min(255, max(0, round(int(h[i:i + 2], 16) * f))) for i in (0, 2, 4)]
    return "%02X%02X%02X" % tuple(c)

TINTS = (0.92, 1.0, 1.07)
RNG = random.Random(11)

def vary(h, rnd=RNG):
    return tint(h, rnd.choice(TINTS))

def U(p):
    """Unity point -> Blender point (FBX export with forward -Z, up Y maps it back)."""
    return Vector((-p[0], -p[2], p[1]))

def smooth(t):
    t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)

def lerp(a, b, t): return a + (b - a) * t

def nz(x, z, f, seed):
    return noise.noise(Vector((x * f + seed * 17.31, z * f - seed * 7.7, seed * 3.1)))

# ---------------------------------------------------------------- palette
SAND = ["E3CF9E", "DCC592", "D8C08C"]
WET = ["BCA780", "B09C76"]
SAND_UNDER, SEABED = "9A8C6C", "6A685A"
ROCK = ["8E8A8E", "999389", "83808A"]
ROCK_DARK, ROCK_WET = "5E5B64", "5A6166"
GRASS = ["6E9150", "79995A", "658A4A", "82A35E"]
GRASS_DARK = ["57793F", "4E6F3C", "5C7D46"]
DRY = ["A9A467", "B8B078"]
DIRT = "A6885E"
LEAVES = ["2F4F35", "3A5E3C", "446B45", "355A3E"]
TRUNK = "5C4433"

# ---------------------------------------------------------------- the terrain
def path_dist(x, z):
    """Distance to the footpaths: shack porch -> beach, campfire -> beach."""
    best = 99.0
    for pts in (((-3.0, -8.4), (-2.4, -6.5), (-1.2, -4.8)),
                ((CAMPFIRE[0], CAMPFIRE[1] + 1.2), (9.0, -7.5), (8.0, -5.5))):
        for (ax, az), (bx, bz) in zip(pts, pts[1:]):
            dx, dz = bx - ax, bz - az
            t = max(0.0, min(1.0, ((x - ax) * dx + (z - az) * dz) / (dx * dx + dz * dz)))
            best = min(best, math.hypot(x - ax - dx * t, z - az - dz * t))
    return best

def headland(x, z):
    """(mask 0..1, top height) of the rocky headlands that frame both ends of the cove."""
    best = (0.0, 0.0)
    # left: inner edge pulls further out (-x) the further it reaches into the sea; tip near z = 30
    xe = -33.0 - 0.38 * max(0.0, z) + 1.4 * nz(0, z, 0.22, 7)
    inside = xe - x
    if inside > -4:
        tip = 1 - smooth((z - 24) / 7)
        top = (9.5 + 2.5 * nz(x, z, 0.12, 8)) * (0.55 + 0.45 * tip) + 0.25 * max(0, -z)
        m = smooth(inside / 3.2) * (1 if z < 24 else tip) * smooth((z + 34) / 14)
        best = max(best, (m, top))
    # right: a lower, longer headland that the lighthouse stands on; tip near z = 24
    xe = 40.0 + 0.32 * max(0.0, z) + 1.2 * nz(0, z, 0.25, 9)
    inside = x - xe
    if inside > -4:
        tip = 1 - smooth((z - 18) / 7)
        top = (7.0 + 2.0 * nz(x, z, 0.12, 10)) * (0.55 + 0.45 * tip) + 0.25 * max(0, -z)
        m = smooth(inside / 3.0) * (1 if z < 18 else tip) * smooth((z + 34) / 14)
        if m > best[0]: best = (m, top)
    return best

def land_h(x, z):
    d = SHORE_Z - z                                           # metres inland
    y = 0.05 * nz(x, z, 0.35, 1)                              # flat beach, +-0.05
    dune = smooth((d - 9.2) / 1.8) * (1 - smooth((d - 14.5) / 3.0))
    y += dune * (0.3 + 0.4 * (0.5 + 0.5 * nz(x, z, 0.19, 2)))
    y += smooth((d - 12) / 13) * 1.7                          # the grassy rise behind the beach
    y += smooth((d - 24) / 9) * 0.5 * nz(x, z, 0.11, 5)
    y += smooth((d - 27) / 30) * (11 + 6 * nz(x, z, 0.035, 4))   # wooded hills
    # flat pads: the shack and the campfire
    y = lerp(y, 0.0, 1 - smooth((math.hypot(x - SHACK[0], (z - SHACK[2]) * 1.2) - 5.2) / 3.0))
    y = lerp(y, 0.04, 1 - smooth((math.hypot(x - CAMPFIRE[0], z - CAMPFIRE[1]) - 2.6) / 2.2))
    return y

def sea_h(x, z):
    d = z - SHORE_Z
    if d <= 2.6: return -d * (1.2 / 2.6)                      # beach slope (about 25 degrees) under the water
    if d <= 3.4: return -1.2 - (d - 2.6) / 0.8 * 2.8           # the drop-off
    return -4.0 - 0.3 * smooth((d - 3.4) / 8) - 0.2 * abs(nz(x, z, 0.12, 3))

def ground_h(x, z):
    y = land_h(x, z) if z <= SHORE_Z else sea_h(x, z)
    if z > SHORE_Z and z < SHORE_Z + 1.0:                     # no crease at the shoreline
        y = lerp(land_h(x, SHORE_Z) * (1 - (z - SHORE_Z)), y, smooth(z - SHORE_Z))
    m, top = headland(x, z)
    if m > 0: y = lerp(y, max(y, top), m)
    # the sides of the bay close in past the water's edge (the game's sea ends at x = +-70)
    side = smooth((abs(x) - 60.0) / 7.0)
    if side > 0: y = lerp(y, max(y, 4.5 + 3 * nz(x, z, 0.06, 12) + 0.08 * (abs(x) - 60)), side)
    # the far side of the bay hides the end of the sea (it stops at z = 62)
    far = smooth((z - 52.0) / 10.0)
    if far > 0: y = lerp(y, max(y, 3.0 + 9 * smooth((z - 60) / 25) + 5 * nz(x, z, 0.04, 13)), far)
    return y

def axis(a, b, steps):
    """Grid lines from a to b; steps = [(until, step), ...]."""
    out, v = [a], a
    for until, st in steps:
        while v + st <= until + 1e-6:
            v += st; out.append(round(v, 4))
    if out[-1] < b: out.append(b)
    return out

def build_ground(near, far):
    rnd = random.Random(3)
    xs = axis(-104, 104, [(-52, 4), (-44, 2), (44, 1.25), (52, 2), (104, 4)])
    zs = axis(-76, 100, [(-44, 4), (-34, 2), (-0.65, 1.25), (0.6, 1.25), (3.2, 1.3), (4.0, 0.8), (16, 1.2), (44, 2), (100, 4)])
    zs = sorted(set(zs + [0.6, 3.2, 4.0]))
    fixed_z = {0.6, 3.2, 4.0}
    V = {}
    for i, x in enumerate(xs):
        for j, z in enumerate(zs):
            sx = (xs[min(i + 1, len(xs) - 1)] - xs[max(i - 1, 0)]) * 0.5
            sz = (zs[min(j + 1, len(zs) - 1)] - zs[max(j - 1, 0)]) * 0.5
            jx = x if i in (0, len(xs) - 1) else x + rnd.uniform(-0.28, 0.28) * sx
            jz = z if (z in fixed_z or j in (0, len(zs) - 1) or -1.0 < z < 4.8) else z + rnd.uniform(-0.28, 0.28) * sz
            V[i, j] = (jx, ground_h(jx, jz), jz)
    for i in range(len(xs) - 1):
        for j in range(len(zs) - 1):
            a, b, c, d = V[i, j], V[i + 1, j], V[i + 1, j + 1], V[i, j + 1]
            tris = [(a, b, c), (a, c, d)] if rnd.random() < 0.5 else [(a, b, d), (b, c, d)]
            for t in tris:
                cx = sum(p[0] for p in t) / 3; cz = sum(p[2] for p in t) / 3
                tgt = near if (-46 < cx < 46 and -36 < cz < 12) else far
                tgt.tri(t, ground_col(t, rnd), up=True)

def ground_col(t, rnd):
    p0, p1, p2 = (Vector(p) for p in t)
    n = (p1 - p0).cross(p2 - p0).normalized()
    if n.y < 0: n = -n
    c = (p0 + p1 + p2) / 3
    x, y, z = c
    slope = 1 - n.y
    hm, _ = headland(x, z)
    conc = (ground_h(x + 1.6, z) + ground_h(x - 1.6, z) + ground_h(x, z + 1.6) + ground_h(x, z - 1.6)) / 4 - ground_h(x, z)
    dark = conc > 0.35
    if z > SHORE_Z and y < -0.55 and hm < 0.3 and abs(x) < 58 and z < 56:
        col = ROCK_WET if slope > 0.5 else (SEABED if y < -3.5 else SAND_UNDER)
    elif slope > 0.42 or (hm > 0.45 and slope > 0.22) or (y > 3 and slope > 0.3):
        col = ROCK_DARK if (slope > 0.8 or dark or (z > SHORE_Z and y < 0.6)) else rnd.choice(ROCK)
    elif -1.2 < z and y < 0.08 and z < 2.0 and hm < 0.3:
        col = rnd.choice(WET)
    elif z < -6.8 and path_dist(x, z) < 0.85 + 0.25 * nz(x, z, 0.8, 21):
        col = DIRT
    elif hm > 0.45 or y > 5:
        col = rnd.choice(GRASS_DARK if rnd.random() < 0.6 else GRASS)
    else:
        d = SHORE_Z - z
        g = smooth((d - 9.0) / 4.5) + (0.25 * nz(x, z, 0.5, 22) if d > 8.5 else -1)
        if abs(x) > 56 or z > 50: g = 1
        if rnd.random() < g:
            col = rnd.choice(GRASS_DARK) if (y > 2.5 and rnd.random() < 0.5) else rnd.choice(GRASS)
        elif rnd.random() < 0.12 and d > 6:
            col = rnd.choice(DRY)
        else:
            col = rnd.choice(SAND)
    col = tint(col, rnd.choice((0.96, 1.0, 1.04)))
    return tint(col, 0.86) if dark else col

# ---------------------------------------------------------------- mesh building
class Part:
    """One exported mesh object. Shapes are built in Unity coordinates in a temporary bmesh, then copied in."""
    def __init__(self, name):
        self.name = name; self.bm = bmesh.new(); self.mats = []
    def mi(self, h):
        if h not in self.mats: self.mats.append(h)
        return self.mats.index(h)
    def tri(self, pts, col, up=False):
        a, b, c = (Vector(p) for p in pts)
        if up and (b - a).cross(c - a).y < 0: pts = (pts[0], pts[2], pts[1])
        self.add_face(pts, col)
    def add_face(self, pts, col):
        # U() is a reflection, so reverse the order to keep the face pointing the same way
        vs = [self.bm.verts.new(U(p)) for p in reversed(pts)]
        f = self.bm.faces.new(vs); f.material_index = self.mi(col); f.smooth = False
    def add(self, bm, col, closed=True):
        """col: hex, or f(center, normal) -> hex (Unity coords)."""
        if closed: bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.normal_update()
        vmap = {v: self.bm.verts.new(U(v.co)) for v in bm.verts}
        for f in bm.faces:
            h = col(f.calc_center_median(), f.normal) if callable(col) else vary(col)
            nf = self.bm.faces.new([vmap[v] for v in reversed(f.verts)])
            nf.material_index = self.mi(h); nf.smooth = False
        bm.free()
    def reduce(self, limit=32):
        """Merge the closest colours until the mesh has at most `limit` materials (one draw call each in Unity)."""
        rgb = lambda h: [int(h[i:i + 2], 16) for i in (0, 2, 4)]
        groups = [[h] for h in self.mats]
        while len(groups) > limit:
            best = None
            cen = [[sum(rgb(h)[k] for h in g) / len(g) for k in range(3)] for g in groups]
            for i in range(len(groups)):
                for j in range(i + 1, len(groups)):
                    d = sum((cen[i][k] - cen[j][k]) ** 2 for k in range(3))
                    if best is None or d < best[0]: best = (d, i, j)
            _, i, j = best
            groups[i] += groups.pop(j)
        remap = {}
        new = []
        for g in groups:
            c = [round(sum(rgb(h)[k] for h in g) / len(g)) for k in range(3)]
            hx = "%02X%02X%02X" % tuple(c)
            for h in g: remap[self.mats.index(h)] = len(new)
            new.append(hx)
        for f in self.bm.faces: f.material_index = remap[f.material_index]
        self.mats = new
    def object(self):
        self.reduce()
        me = bpy.data.meshes.new(self.name); self.bm.to_mesh(me); self.bm.free()
        for h in self.mats:
            m = bpy.data.materials.get("C_" + h) or bpy.data.materials.new("C_" + h)
            m.use_nodes = True
            bsdf = m.node_tree.nodes.get("Principled BSDF")
            bsdf.inputs[0].default_value = lin(h); bsdf.inputs["Roughness"].default_value = 0.9
            me.materials.append(m)
        ob = bpy.data.objects.new(self.name, me); bpy.context.scene.collection.objects.link(ob)
        return ob

COLS = []
def collider(lo, hi):
    """An invisible box (Unity min/max corners). The game turns it into a BoxCollider."""
    COLS.append((tuple(lo), tuple(hi)))

def rot(yaw=0.0, pitch=0.0, roll=0.0):
    return (Matrix.Rotation(math.radians(yaw), 3, 'Y') @ Matrix.Rotation(math.radians(pitch), 3, 'X')
            @ Matrix.Rotation(math.radians(roll), 3, 'Z'))

def xform(bm, c, R=None):
    for v in bm.verts:
        v.co = (R @ v.co if R else v.co) + Vector(c)
    return bm

def box(c, s, yaw=0.0, pitch=0.0, roll=0.0):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts: v.co = Vector((v.co.x * s[0], v.co.y * s[1], v.co.z * s[2]))
    return xform(bm, c, rot(yaw, pitch, roll))

def prism(a, b, r0, r1, sides, flat=1.0, twist=0.0):
    """Tapered n-sided rod from a to b."""
    a, b = Vector(a), Vector(b); ax = (b - a).normalized()
    side = Vector((0, 1, 0)) if abs(ax.y) < 0.9 else Vector((1, 0, 0))
    u = ax.cross(side).normalized(); w = ax.cross(u).normalized()
    bm = bmesh.new()
    ring = lambda c, r: [bm.verts.new(c + (u * math.cos(t) + w * math.sin(t) * flat) * r)
                         for t in [2 * math.pi * (i + 0.5 + twist) / sides for i in range(sides)]]
    A, B = ring(a, r0), ring(b, r1)
    for i in range(sides):
        j = (i + 1) % sides; bm.faces.new([A[i], A[j], B[j], B[i]])
    bm.faces.new(list(reversed(A))); bm.faces.new(B)
    return bm

def lathe(c, profile, sides, twist=0.0):
    """Solid of revolution about +Y: profile = [(y, r), ...] bottom to top."""
    bm = bmesh.new(); rings = []
    for y, r in profile:
        rings.append([bm.verts.new(Vector(c) + Vector((math.cos(t) * r, y, math.sin(t) * r)))
                      for t in [2 * math.pi * (i + twist) / sides for i in range(sides)]])
    for A, B in zip(rings, rings[1:]):
        for i in range(sides):
            j = (i + 1) % sides; bm.faces.new([A[i], A[j], B[j], B[i]])
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    return bm

def hull(c, s, rnd, n=14, yaw=None, bevel=0.0, squash=1.0):
    """A faceted rock / bush: convex hull of jittered points on an ellipsoid, optionally chamfered."""
    bm = bmesh.new()
    for i in range(n):
        d = Vector((rnd.gauss(0, 1), rnd.gauss(0, 1), rnd.gauss(0, 1))).normalized()
        r = rnd.uniform(0.78, 1.08)
        bm.verts.new(Vector((d.x * s[0] * r, d.y * s[1] * r * squash, d.z * s[2] * r)))
    res = bmesh.ops.convex_hull(bm, input=bm.verts[:])
    dead = list({g for g in res["geom_interior"] + res["geom_unused"] if isinstance(g, bmesh.types.BMVert)})
    if dead: bmesh.ops.delete(bm, geom=dead, context='VERTS')
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(9), verts=bm.verts[:], edges=bm.edges[:])
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel * min(s), segments=1, affect='EDGES', clamp_overlap=True)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    return xform(bm, c, rot(rnd.uniform(0, 360) if yaw is None else yaw))

def slab(pts2, thick, c, R):
    """A flat plate: 2D outline (a, b) in the local X-Y plane, thickness along local Z."""
    bm = bmesh.new()
    fr = [bm.verts.new(Vector((a, b, thick / 2))) for a, b in pts2]
    bk = [bm.verts.new(Vector((a, b, -thick / 2))) for a, b in pts2]
    bm.faces.new(fr); bm.faces.new(list(reversed(bk)))
    n = len(pts2)
    for i in range(n):
        j = (i + 1) % n; bm.faces.new([fr[i], bk[i], bk[j], fr[j]])
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4], quad_method='BEAUTY', ngon_method='EAR_CLIP')
    return xform(bm, c, R)

def hexa(top, thick):
    """A plate from 4 top corners (any quad), pushed down by thick along -Y."""
    bm = bmesh.new()
    T = [bm.verts.new(Vector(p)) for p in top]
    B = [bm.verts.new(Vector(p) - Vector((0, thick, 0))) for p in top]
    bm.faces.new(T); bm.faces.new(list(reversed(B)))
    for i in range(4):
        j = (i + 1) % 4; bm.faces.new([T[i], B[i], B[j], T[j]])
    return bm

def shade(base, under=None, top=None):
    """Colour by face direction: lighter on top, darker underneath."""
    def f(c, n):
        if n.y < -0.3: return vary(under or tint(base, 0.78))
        if n.y > 0.6 and top: return vary(top)
        return vary(base)
    return f

# ---------------------------------------------------------------- nature
def pine(P, x, z, s, rnd, far=False, y=None):
    y0 = (ground_h(x, z) if y is None else y) - 0.08
    leaf = rnd.choice(LEAVES)
    P.add(prism((x, y0 - 0.2, z), (x, y0 + 1.7 * s, z), 0.2 * s, 0.11 * s, 6, twist=rnd.random()), shade(TRUNK))
    tiers = 3 if far else 4
    sides = 7 if far else 9
    yaw = rnd.uniform(0, 6.28)
    for t in range(tiers):
        f = t / tiers
        r = (1.55 - 1.1 * f) * s * rnd.uniform(0.92, 1.08)
        yb = y0 + (0.95 + t * (1.05 if not far else 1.4)) * s
        yt = yb + (1.75 - 0.25 * f) * s * (1.2 if far else 1.0)
        bm = bmesh.new()
        rim = []
        for i in range(sides * 2 if not far else sides):
            a = yaw + t * 0.7 + 2 * math.pi * i / (sides * 2 if not far else sides)
            rr = r * (1.0 if (i % 2 == 0 or far) else 0.74)
            dy = 0.0 if (i % 2 == 0 or far) else 0.16 * s
            rim.append(bm.verts.new(Vector((x + math.cos(a) * rr, yb + dy + rnd.uniform(-0.04, 0.04) * s, z + math.sin(a) * rr))))
        apex = bm.verts.new(Vector((x + rnd.uniform(-0.05, 0.05) * s, yt, z)))
        under = bm.verts.new(Vector((x, yb + 0.4 * s, z)))
        n = len(rim)
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new([rim[i], rim[j], apex]); bm.faces.new([rim[j], rim[i], under])
        lc = tint(leaf, 1.0 + 0.05 * t)
        P.add(bm, lambda c, nn, lc=lc: vary(tint(lc, 0.7)) if nn.y < 0 else vary(lc))

def pines_collider(x, z, s):
    y = ground_h(x, z)
    collider((x - 0.28 * s, y - 0.2, z - 0.28 * s), (x + 0.28 * s, y + 3.0 * s, z + 0.28 * s))

def rock(P, c, s, rnd, solid=False, mossy=False, bevel=0.12, n=16, wet=False):
    base = rnd.choice(ROCK)
    if wet: base = tint(base, 0.85)
    top = rnd.choice(GRASS_DARK) if mossy else tint(base, 1.1)
    bm = hull(c, s, rnd, n=n, bevel=bevel)
    def col(cc, nn):
        if nn.y > 0.75: return vary(top)
        if nn.y < -0.2: return vary(ROCK_DARK)
        if nn.y < 0.25: return vary(tint(base, 0.9))
        return vary(base)
    P.add(bm, col)
    if solid:
        k = 0.75
        collider((c[0] - s[0] * k, c[1] - s[1], c[2] - s[2] * k), (c[0] + s[0] * k, c[1] + s[1] * 0.9, c[2] + s[2] * k))

def tuft(P, x, z, rnd, dry=False, y=None):
    y0 = ground_h(x, z) if y is None else y
    cols = DRY if dry else ["7FA55A", "6E9650", "8DAF62"]
    for k in range(rnd.randint(4, 7)):
        a = rnd.uniform(0, 6.28); r = rnd.uniform(0.0, 0.14)
        bx, bz = x + math.cos(a) * r, z + math.sin(a) * r
        h = rnd.uniform(0.28, 0.6) * (1.3 if dry else 1.0)
        lean = rnd.uniform(0.05, 0.22)
        tipp = (bx + math.cos(a) * lean, y0 + h, bz + math.sin(a) * lean)
        w = 0.035
        bm = bmesh.new()
        b = [bm.verts.new(Vector((bx + math.cos(a + q) * w, y0 - 0.03, bz + math.sin(a + q) * w))) for q in (0, 2.1, 4.2)]
        tv = bm.verts.new(Vector(tipp))
        bm.faces.new(b); bm.faces.new([b[0], b[1], tv]); bm.faces.new([b[1], b[2], tv]); bm.faces.new([b[2], b[0], tv])
        P.add(bm, rnd.choice(cols))

def bush(P, x, z, s, rnd):
    y = ground_h(x, z)
    leaf = rnd.choice(["4F7A42", "5A8448", "466E3C"])
    for k in range(3):
        c = (x + rnd.uniform(-0.4, 0.4) * s, y + 0.35 * s + k * 0.08, z + rnd.uniform(-0.4, 0.4) * s)
        P.add(hull(c, (0.55 * s, 0.45 * s, 0.55 * s), rnd, n=12), shade(leaf, under=tint(leaf, 0.7), top=tint(leaf, 1.12)))

def starfish(P, x, z, rnd):
    c = rnd.choice(["E8835A", "D9675E", "F0A060"]); y = ground_h(x, z) + 0.01
    pts = []
    for i in range(10):
        a = 2 * math.pi * i / 10; r = 0.16 if i % 2 == 0 else 0.065
        pts.append((math.cos(a) * r, math.sin(a) * r))
    P.add(slab(pts, 0.035, (x, y, z), rot(rnd.uniform(0, 360), 90)), c)

def shell(P, x, z, rnd):
    y = ground_h(x, z)
    P.add(lathe((x, y - 0.01, z), [(0, 0.07), (0.03, 0.06), (0.06, 0.0)], 6, twist=rnd.random()), rnd.choice(["F2E6D6", "E8CFC0", "D9C3A8"]))

def driftwood(P, x, z, yaw, L, r, rnd, solid=False):
    y = ground_h(x, z) + r * 0.55
    R = rot(yaw)
    a = Vector((x, y, z)) + R @ Vector((-L / 2, 0, 0)); b = Vector((x, y, z)) + R @ Vector((L / 2, 0, 0))
    wood = rnd.choice(["B8AC98", "A89C86", "C2B6A2"])
    P.add(prism(a, b, r, r * 0.75, 7, twist=rnd.random()), shade(wood))
    P.add(prism(a, a + R @ Vector((-0.25, 0.05, 0)), r * 1.25, r * 0.6, 7), shade(tint(wood, 0.92)))   # root flare
    m = a.lerp(b, 0.62)
    P.add(prism(m, m + R @ Vector((0.25, 0.32, 0.35)), r * 0.35, r * 0.15, 5), shade(wood))          # branch stub
    if solid:
        ext = [a, b]
        collider((min(p.x for p in ext) - r, y - r, min(p.z for p in ext) - r), (max(p.x for p in ext) + r, y + r, max(p.z for p in ext) + r))

# ---------------------------------------------------------------- the bait shack
WALL, WALL2, TRIM, ROOF, ROOF2 = "D98B58", "C97B4E", "F1E6D0", "A9473F", "93403A"
DWOOD, WOOD, PLANK = "5A3A2A", "8A5A32", "9C7A55"

def bait_text(P, c, size, col):
    """Extruded 'BAIT' letters, reading left-to-right for someone on the beach looking at the shack."""
    cu = bpy.data.curves.new("t", 'FONT'); cu.body = "BAIT"; cu.size = size; cu.extrude = 0.02
    cu.align_x = 'CENTER'; cu.align_y = 'CENTER'
    ob = bpy.data.objects.new("t", cu); bpy.context.scene.collection.objects.link(ob)
    dg = bpy.context.evaluated_depsgraph_get(); me = ob.evaluated_get(dg).to_mesh()
    bm = bmesh.new()
    # Blender text lies in X-Y reading along +X. Stand it up facing Blender -Y (= Unity +Z), then to Unity coords.
    vm = []
    for v in me.vertices:
        bx, by, bz = v.co.x, -v.co.z, v.co.y          # rotate +90 degrees about X
        vm.append(bm.verts.new(Vector((-bx, bz, -by)) + Vector(c)))   # Blender -> Unity
    for p in me.polygons:
        try: bm.faces.new([vm[i] for i in p.vertices])
        except ValueError: pass
    ob.evaluated_get(dg).to_mesh_clear(); bpy.data.objects.remove(ob); bpy.data.curves.remove(cu)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    P.add(bm, col)

def shack(P, rnd):
    sx, _, sz = SHACK
    x0, x1, z0, z1 = sx - 2.2, sx + 2.2, sz - 1.7, sz + 1.7        # walls: front (z1) faces the beach
    fl = 0.18                                                      # floor / porch deck height
    # stone-and-timber footing, floor
    P.add(box((sx, fl / 2 - 0.05, sz), (4.7, fl + 0.1, 3.7)), shade("77706A"))
    # a dark core so the gaps between planks read as shadow
    P.add(box((sx, 1.45, sz), (4.3, 2.6, 3.3)), "3E2D24")
    # vertical planks on all four walls
    def planks(a0, a1, fixed, along_x, out):
        n = int(round((a1 - a0) / 0.34)); w = (a1 - a0) / n
        for i in range(n):
            a = a0 + w * (i + 0.5); h = 2.7 - fl + rnd.uniform(-0.03, 0.02)
            col = [WALL, WALL2, tint(WALL, 1.05)][rnd.randrange(3)]
            c = (a, fl + h / 2, fixed + out * 0.04) if along_x else (fixed + out * 0.04, fl + h / 2, a)
            s = (w - 0.03, h, 0.07) if along_x else (0.07, h, w - 0.03)
            P.add(box(c, s), shade(col))
    planks(x0, x1, z1, True, 1); planks(x0, x1, z0, True, -1)
    planks(z0, z1, x0, False, -1); planks(z0, z1, x1, False, 1)
    for cx in (x0, x1):                                            # corner posts
        for cz in (z0, z1):
            P.add(box((cx, 1.45, cz), (0.2, 2.6, 0.2)), shade(DWOOD))
    # gables on the sides, following the long front roof
    ridge_y, ridge_z, eave_f, eave_b = 3.55, sz - 0.3, (sz + 3.9, 2.32), (sz - 2.15, 2.62)
    def roof_y(z):
        if z >= ridge_z: return ridge_y - (z - ridge_z) / (eave_f[0] - ridge_z) * (ridge_y - eave_f[1])
        return ridge_y - (ridge_z - z) / (ridge_z - eave_b[0]) * (ridge_y - eave_b[1])
    for gx in (x0 - 0.02, x1 + 0.02):
        pts = [(z0, 2.68), (ridge_z, ridge_y - 0.12), (z1, roof_y(z1) - 0.12), (z1, 2.68)]
        P.add(slab([(a, b) for a, b in pts], 0.1, (gx, 0, 0), Matrix(((0, 0, 1), (0, 1, 0), (1, 0, 0)))), shade(WALL2))
    P.add(box((sx, (2.68 + roof_y(z1)) / 2, z1 + 0.04), (4.4, roof_y(z1) - 2.62, 0.08)), shade(WALL2))
    # roof: corrugated strips (two tints), front slope runs long over the porch
    rx0, rx1 = x0 - 0.35, x1 + 0.35
    n = 14; w = (rx1 - rx0) / n
    for i in range(n):
        a, b = rx0 + i * w, rx0 + (i + 1) * w
        col = ROOF if i % 2 == 0 else ROOF2
        lift = 0.03 if i % 2 == 0 else 0.0
        for (za, ya), (zb, yb) in (((ridge_z, ridge_y), eave_f), ((ridge_z, ridge_y), eave_b)):
            top = [(a, ya + lift, za), (b, ya + lift, za), (b, yb + lift, zb), (a, yb + lift, zb)]
            P.add(hexa(top, 0.08), shade(col, under=tint(DWOOD, 0.9)))
    P.add(prism((rx0 - 0.05, ridge_y + 0.04, ridge_z), (rx1 + 0.05, ridge_y + 0.04, ridge_z), 0.09, 0.09, 4), shade("6E6A66"))   # ridge cap
    P.add(prism((x0 + 0.7, ridge_y - 0.35, sz - 1.0), (x0 + 0.7, ridge_y + 0.55, sz - 1.0), 0.11, 0.11, 7), shade("4A4A50"))  # stove pipe
    P.add(prism((x0 + 0.7, ridge_y + 0.55, sz - 1.0), (x0 + 0.7, ridge_y + 0.63, sz - 1.0), 0.17, 0.05, 7), shade("3A3A40"))
    # front: door (left), serving window with a propped shutter and a counter shelf (right of the door)
    fz = z1 + 0.09
    P.add(box((sx - 1.35, 1.12, fz), (1.0, 1.95, 0.06)), shade("3E6B73"))
    for dx in (-0.53, 0.53): P.add(box((sx - 1.35 + dx, 1.12, fz + 0.02), (0.08, 2.0, 0.08)), shade(TRIM))
    P.add(box((sx - 1.35, 2.12, fz + 0.02), (1.14, 0.08, 0.08)), shade(TRIM))
    P.add(box((sx - 1.0, 1.1, fz + 0.06), (0.08, 0.08, 0.06)), "D8B24A")                 # door knob
    wx = sx + 0.55
    P.add(box((wx, 1.55, fz), (1.7, 0.95, 0.04)), "2A211C")                               # window opening (dark)
    for dy in (1.06, 2.04): P.add(box((wx, dy, fz + 0.02), (1.86, 0.09, 0.09)), shade(TRIM))
    for dx in (-0.89, 0.89): P.add(box((wx + dx, 1.55, fz + 0.02), (0.09, 1.07, 0.09)), shade(TRIM))
    P.add(box((wx, 1.02, fz + 0.24), (2.0, 0.07, 0.5)), shade(PLANK))                     # counter shelf
    for dx in (-0.8, 0.8): P.add(box((wx + dx, 0.86, fz + 0.2), (0.06, 0.3, 0.06), pitch=-35), shade(DWOOD))
    P.add(box((wx, 2.32, fz + 0.38), (1.8, 0.06, 0.8), pitch=-58), shade(tint(WALL, 0.9)))  # propped shutter
    P.add(prism((wx - 0.8, 2.05, fz + 0.02), (wx - 0.8, 2.08, fz + 0.62), 0.02, 0.02, 4), shade(DWOOD))
    # goods on the counter: a bait bucket and a jar
    P.add(lathe((wx - 0.5, 1.055, fz + 0.24), [(0, 0.1), (0.17, 0.12)], 8), shade("6A8FA0", under="4E6E7C"))
    P.add(lathe((wx + 0.45, 1.055, fz + 0.2), [(0, 0.06), (0.14, 0.07), (0.17, 0.05)], 7), shade("B9D3C8"))
    # life ring on the wall between door and window
    ring = bmesh.new()
    for k in range(12):
        a0 = 2 * math.pi * k / 12
        pass
    for k in range(8):
        a0, a1 = 2 * math.pi * k / 8, 2 * math.pi * (k + 1) / 8
        rc = sx - 0.42
        p0 = (rc + math.cos(a0) * 0.27, 1.75 + math.sin(a0) * 0.27, fz + 0.06)
        p1 = (rc + math.cos(a1) * 0.27, 1.75 + math.sin(a1) * 0.27, fz + 0.06)
        P.add(prism(p0, p1, 0.065, 0.065, 6), "F2EEE6" if k % 2 == 0 else "D8453E")
    ring.free()
    # porch: boards running toward the beach, beams, posts, railings at the ends
    pz0, pz1 = z1, sz + 3.15
    for i in range(16):
        bx = x0 - 0.2 + (4.8 / 16) * (i + 0.5)
        P.add(box((bx, fl - 0.04, (pz0 + pz1) / 2), (4.8 / 16 - 0.03, 0.08, pz1 - pz0)), shade(vary(PLANK)))
    P.add(box((sx, fl - 0.13, pz1 - 0.08), (4.9, 0.12, 0.14)), shade(DWOOD))
    for px in (x0 - 0.05, x1 + 0.05):
        P.add(box((px, 1.25, pz1 - 0.15), (0.16, 2.2, 0.16)), shade(DWOOD))
        P.add(box((px, 0.75, (pz0 + pz1) / 2), (0.07, 0.07, pz1 - pz0)), shade(WOOD))
        P.add(box((px, 0.45, (pz0 + pz1) / 2), (0.06, 0.6, 0.06)), shade(WOOD))
    P.add(box((sx, 2.33, pz1 - 0.15), (4.7, 0.14, 0.14)), shade(DWOOD))                    # porch beam
    # hanging lanterns
    for lx in (x0 + 0.25, x1 - 0.25):
        top = roof_y(pz1 - 0.4) - 0.05
        P.add(prism((lx, top, pz1 - 0.4), (lx, top - 0.35, pz1 - 0.4), 0.012, 0.012, 4), "3A3A40")
        P.add(lathe((lx, top - 0.72, pz1 - 0.4), [(0, 0.09), (0.04, 0.09)], 6), shade("3A3A40"))
        P.add(lathe((lx, top - 0.68, pz1 - 0.4), [(0, 0.075), (0.2, 0.075)], 6), "FFD27A")
        P.add(lathe((lx, top - 0.48, pz1 - 0.4), [(0, 0.11), (0.12, 0.02)], 6), shade("3A3A40"))
    # the BAIT sign standing on the front roof slope
    sgz = sz + 2.4
    sy = roof_y(sgz)
    for dx in (-1.2, 1.2): P.add(box((sx + dx, sy + 0.35, sgz), (0.1, 0.8, 0.1)), shade(DWOOD))
    P.add(box((sx, sy + 0.85, sgz + 0.06), (3.2, 0.82, 0.08)), shade("E9DEC4"))
    P.add(box((sx, sy + 0.85, sgz + 0.03), (3.34, 0.96, 0.05)), shade(DWOOD))
    bait_text(P, (sx - 0.35, sy + 0.86, sgz + 0.11), 0.56, "8C2F2F")
    fish = [(0.42, 0), (0.18, 0.17), (-0.12, 0.14), (-0.3, 0.02), (-0.46, 0.17), (-0.42, 0), (-0.46, -0.17), (-0.3, -0.02), (-0.12, -0.14), (0.18, -0.17)]
    P.add(slab([(-a, b) for a, b in fish], 0.04, (sx + 1.02, sy + 0.85, sgz + 0.12), Matrix.Identity(3)), "F08A3C")
    P.add(box((sx + 0.75, sy + 0.9, sgz + 0.145), (0.05, 0.05, 0.02)), "1E1C24")             # fish eye
    # nets draped on the right wall, with cork floats
    nx = x1 + 0.12
    za, zb = z0 + 0.35, z1 - 0.35
    cols, rows = 9, 6
    def net_pt(i, j):
        u = i / cols; v = j / rows
        z = lerp(za, zb, u); sag = math.sin(math.pi * u) * 0.35 * (1 - v * 0.5)
        return (nx + 0.02 * math.sin(i * 1.3 + j), 2.45 - v * 1.5 - sag * (0.6 + v), z)
    for j in range(rows + 1):
        for i in range(cols):
            P.add(prism(net_pt(i, j), net_pt(i + 1, j), 0.014, 0.014, 4), "6E6450")
    for i in range(cols + 1):
        for j in range(rows):
            P.add(prism(net_pt(i, j), net_pt(i, j + 1), 0.014, 0.014, 4), "6E6450")
    for i in range(0, cols + 1, 2):
        p = net_pt(i, rows)
        P.add(hull(p, (0.07, 0.07, 0.07), rnd, n=10), "E0703C" if (i // 2) % 2 == 0 else "F2EEE6")
    # barrels on the left side, one on its side
    for (bx, bz, lying) in ((x0 - 0.5, sz - 0.6, False), (x0 - 0.55, sz + 0.2, False), (x0 - 0.9, sz + 1.2, True)):
        barrel(P, bx, bz, lying, rnd)
    collider((x0 - 1.5, 0, sz - 1.0), (x0, 1.0, sz + 1.6))
    # porch bench
    P.add(box((x0 + 0.5, 0.46, pz1 - 0.55), (0.9, 0.06, 0.4)), shade(PLANK))
    for dx in (-0.35, 0.35): P.add(box((x0 + 0.5 + dx, 0.3, pz1 - 0.55), (0.06, 0.28, 0.36)), shade(DWOOD))
    # fishing rods leaning on the wall next to the door
    for k, dx in enumerate((-2.05, -1.95)):
        P.add(prism((sx + dx, fl, z1 + 0.25), (sx + dx - 0.12 - k * 0.1, 2.6, z1 + 0.1), 0.02, 0.008, 4), "6B4A32")
    # colliders: the building and the porch deck (low enough to step onto)
    collider((x0 - 0.1, 0, z0 - 0.1), (x1 + 0.1, 2.9, z1 + 0.1))
    collider((x0 - 0.25, -0.2, pz0), (x1 + 0.25, fl, pz1))

def barrel(P, x, z, lying, rnd):
    y = ground_h(x, z)
    prof = [(0, 0.27), (0.12, 0.31), (0.45, 0.34), (0.78, 0.31), (0.9, 0.27)]
    bm = lathe((0, 0, 0), prof, 10, twist=rnd.random())
    R = rot(rnd.uniform(0, 90), 0, 90) if lying else rot(rnd.uniform(0, 90))
    c = (x, y + (0.34 if lying else 0.0), z)
    xform(bm, c, R)
    wood = rnd.choice(["7A5232", "845A38"])
    P.add(bm, lambda cc, nn: vary(tint(wood, 1.12)) if abs((R.transposed() @ nn).y) > 0.8 else vary(wood))
    for hy in (0.14, 0.76):
        b2 = lathe((0, 0, 0), [(hy - 0.035, 0.325), (hy + 0.035, 0.325)], 10)
        xform(b2, c, R); P.add(b2, "3A3A40")

def crate(P, x, z, yaw, s=0.8, y=None):
    y = ground_h(x, z) if y is None else y
    P.add(box((x, y + s / 2, z), (s * 0.96, s * 0.96, s * 0.96), yaw), shade("C48A4F"))
    R = rot(yaw)
    e = s / 2
    for a in (-1, 1):
        for b in (-1, 1):
            P.add(box(Vector((x, y + s / 2, z)) + R @ Vector((a * e, 0, b * e)), (0.1, s, 0.1), yaw), shade("9A6534"))
            P.add(box(Vector((x, y + s / 2 + a * e, z)) + R @ Vector((0, 0, b * e)), (s, 0.1, 0.1), yaw), shade("9A6534"))
            P.add(box(Vector((x, y + s / 2 + a * e, z)) + R @ Vector((b * e, 0, 0)), (0.1, 0.1, s), yaw), shade("9A6534"))
    return y

# ---------------------------------------------------------------- other props
def rowboat(P, x, z, yaw, rnd, y=None, roll=0.0, pitch=0.0):
    """A clinker-ish rowboat: blue outside with a white band, wood inside, two thwarts and oars."""
    L, W, D = 3.3, 1.25, 0.55
    st = 9
    R = rot(yaw, pitch, roll)
    y = (ground_h(x, z) + 0.12) if y is None else y
    C = Vector((x, y, z))
    def section(t):
        # t in [0, 1] along the boat (0 = stern, 1 = bow); half-width and depth shrink toward the bow
        w = W / 2 * (math.sin(math.pi * min(1.0, 0.12 + t * 0.95)) ** 0.6) * (1 - 0.15 * t)
        w = max(w, 0.05)
        rise = 0.18 * t ** 3
        return [(-w, D + rise), (-w * 0.82, 0.2), (0.0, 0.0 + rise * 0.3), (w * 0.82, 0.2), (w, D + rise)]
    bm = bmesh.new()
    outer, inner = [], []
    for i in range(st + 1):
        t = i / st; xl = -L / 2 + L * t
        sec = section(t)
        outer.append([bm.verts.new(C + R @ Vector((xl, py, px))) for px, py in sec])
        k = 0.82 if i not in (0, st) else 0.6
        inner.append([bm.verts.new(C + R @ Vector((xl * 0.96, py * 0.86 + 0.08, px * k))) for px, py in sec])
    for i in range(st):
        for k in range(4):
            bm.faces.new([outer[i][k], outer[i + 1][k], outer[i + 1][k + 1], outer[i][k + 1]])
            bm.faces.new([inner[i][k + 1], inner[i + 1][k + 1], inner[i + 1][k], inner[i][k]])
        for k in (0, 4):   # gunwale tops
            bm.faces.new([outer[i][k], inner[i][k], inner[i + 1][k], outer[i + 1][k]] if k == 0 else
                         [outer[i + 1][k], inner[i + 1][k], inner[i][k], outer[i][k]])
    for ring_o, ring_i in ((outer[0], inner[0]), (outer[st], inner[st])):   # transoms
        for k in range(4):
            bm.faces.new([ring_o[k], ring_o[k + 1], ring_i[k + 1], ring_i[k]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.normal_update()
    Rt = R.transposed()
    def col(c, n):
        lc = Rt @ (c - C)
        if lc.y > D * 0.78: return vary("F2EEE6")
        if (Rt @ n).y > 0.2 or abs(lc.z) < W * 0.3 and lc.y > 0.15: return vary("A9805A")
        return vary("3F6E8C")
    P.add(bm, col, closed=False)
    for tx in (-0.55, 0.45):
        P.add(box(C + R @ Vector((tx, D * 0.72, 0)), (0.26, 0.05, W * 0.78), yaw, pitch, roll), shade("9C7A55"))
    for sz_ in (-0.2, 0.2):
        a = C + R @ Vector((-1.2, D * 0.5, sz_)); b = C + R @ Vector((1.1, D * 0.62, sz_ * 0.5))
        P.add(prism(a, b, 0.03, 0.03, 5), "C49A6C")
        P.add(slab([(-0.1, 0), (0.1, 0), (0.08, 0.5), (-0.08, 0.5)], 0.03, a, R @ rot(0, 0, 90) @ rot(0, 90)), "C49A6C")

def campfire(P, rnd):
    cx, cz = CAMPFIRE
    y = ground_h(cx, cz)
    for k in range(9):
        a = 2 * math.pi * k / 9 + rnd.uniform(-0.1, 0.1)
        rock(P, (cx + math.cos(a) * 0.72, y + 0.06, cz + math.sin(a) * 0.72), (0.17, 0.13, 0.15), rnd, bevel=0.15, n=10)
    P.add(lathe((cx, y - 0.02, cz), [(0, 0.6), (0.04, 0.55)], 9), "3A302A")                  # ash
    for k in range(4):
        a = 2 * math.pi * k / 4 + 0.4
        P.add(prism((cx + math.cos(a) * 0.5, y + 0.02, cz + math.sin(a) * 0.5), (cx + math.cos(a) * 0.05, y + 0.55, cz + math.sin(a) * 0.05), 0.07, 0.05, 6), shade("6B4A32"))
    for (r, h, c, off) in ((0.32, 0.75, "E8603A", 0.0), (0.22, 0.95, "F59A3C", 0.9), (0.12, 0.6, "FFD27A", 2.0)):
        P.add(lathe((cx, y + 0.05, cz), [(0, r), (h * 0.4, r * 0.8), (h, 0.01)], 5, twist=off), c)
    # log benches and a stump
    for a, L in ((math.radians(200), 2.0), (math.radians(300), 1.8)):
        bx, bz = cx + math.cos(a) * 1.9, cz + math.sin(a) * 1.9
        yaw = -math.degrees(a) + 90
        R = rot(yaw)
        by = ground_h(bx, bz) + 0.22
        p0 = Vector((bx, by, bz)) + R @ Vector((-L / 2, 0, 0)); p1 = Vector((bx, by, bz)) + R @ Vector((L / 2, 0, 0))
        P.add(prism(p0, p1, 0.24, 0.22, 8, twist=rnd.random()), lambda c, n: vary("C9A77A") if abs((R.transposed() @ n).x) > 0.9 else vary("6E4C33"))
        collider((min(p0.x, p1.x) - 0.22, by - 0.3, min(p0.z, p1.z) - 0.22), (max(p0.x, p1.x) + 0.22, by + 0.24, max(p0.z, p1.z) + 0.22))
    sx_, sz_ = cx + 1.6, cz + 1.2
    P.add(lathe((sx_, ground_h(sx_, sz_) - 0.05, sz_), [(0, 0.32), (0.08, 0.27), (0.45, 0.26)], 8), lambda c, n: vary("C9A77A") if n.y > 0.8 else vary("6E4C33"))
    # a fish on a stick cooking over the fire
    P.add(prism((cx - 0.9, y + 0.0, cz - 0.2), (cx + 0.1, y + 0.85, cz + 0.05), 0.025, 0.02, 4), "6B4A32")
    P.add(hull((cx - 0.05, y + 0.78, cz + 0.02), (0.18, 0.08, 0.05), rnd, n=12, yaw=30), "B8C4C8")

def fence(P, pts, rnd):
    """Post-and-rail fence through (x, z) points; a post at each point."""
    for (ax, az), (bx, bz) in zip(pts, pts[1:]):
        ya, yb = ground_h(ax, az), ground_h(bx, bz)
        for h in (0.42, 0.78):
            P.add(prism((ax, ya + h, az), (bx, yb + h + rnd.uniform(-0.05, 0.05), bz), 0.045, 0.045, 5), shade("8A6A48"))
        collider((min(ax, bx) - 0.1, min(ya, yb), min(az, bz) - 0.1), (max(ax, bx) + 0.1, max(ya, yb) + 0.95, max(az, bz) + 0.1))
    for x, z in pts:
        y = ground_h(x, z)
        P.add(prism((x, y - 0.2, z), (x + rnd.uniform(-0.04, 0.04), y + 0.98, z), 0.08, 0.07, 5), shade("7A5A3C", top="9C7C5C"))

def pier(P, rnd):
    """A wooden jetty out into the bay, just past the east wall (visual only: it stays out of the fish zone)."""
    x, z0, z1, deck = PIER_X, -3.0, 19.0, 0.55
    wdt = 2.4
    n = int((z1 - z0) / 0.34)
    for i in range(n):
        z = z0 + (i + 0.5) * (z1 - z0) / n
        if rnd.random() < 0.03: continue                              # a missing board
        P.add(box((x + rnd.uniform(-0.04, 0.04), deck, z), (wdt + rnd.uniform(-0.1, 0.1), 0.08, (z1 - z0) / n - 0.05), rnd.uniform(-1.5, 1.5)), shade(vary("9C7A55")))
    for sx in (-1, 1):
        P.add(box((x + sx * (wdt / 2 - 0.15), deck - 0.12, (z0 + z1) / 2), (0.16, 0.16, z1 - z0)), shade(DWOOD))
    zz = z0 + 0.5
    while zz < z1:
        for sx in (-1, 1):
            px = x + sx * (wdt / 2 - 0.05)
            bottom = min(ground_h(px, zz), -0.2) - 0.3
            P.add(prism((px, bottom, zz), (px, deck + (0.75 if sx == 1 else 0.15), zz), 0.13, 0.12, 7, twist=rnd.random()), shade("5E4634", top="7A6048"))
        P.add(box((x, deck - 0.25, zz), (wdt, 0.14, 0.14)), shade(DWOOD))
        zz += 3.0
    # a rail along the east side, a lamp post and a bollard at the end, a crate and a coil of rope
    P.add(box((x + wdt / 2 - 0.05, deck + 0.7, (z0 + z1) / 2 + 0.5), (0.08, 0.08, z1 - z0 - 1)), shade(WOOD))
    P.add(prism((x + 0.9, deck, z1 - 0.3), (x + 0.9, deck + 2.6, z1 - 0.3), 0.06, 0.05, 6), shade("3A3A40"))
    P.add(lathe((x + 0.9, deck + 2.6, z1 - 0.3), [(0, 0.12), (0.3, 0.12)], 6), "FFD27A")
    P.add(lathe((x + 0.9, deck + 2.9, z1 - 0.3), [(0, 0.2), (0.15, 0.02)], 6), shade("3A3A40"))
    P.add(lathe((x - 0.8, deck, z1 - 0.5), [(0, 0.14), (0.35, 0.12), (0.42, 0.18), (0.48, 0.0)], 7), shade("3A3A40"))
    crate(P, x - 0.5, z1 - 2.5, 20, 0.6, y=deck + 0.04)
    for k in range(4):
        P.add(lathe((x - 0.6, deck + 0.04 + k * 0.05, z0 + 5.0), [(0, 0.28 - k * 0.02), (0.05, 0.28 - k * 0.02)], 9), "C8B27A")
    # a little boat moored at the end, floating on the water line
    rowboat(P, x + 2.7, z1 - 3.0, 84, rnd, y=WATER_Y - 0.18, roll=2)

def lighthouse(P, rnd):
    x, z = 49.0, 16.0
    y = ground_h(x, z) - 0.2
    H = 8.5
    for i in range(6):
        a, b = i / 6, (i + 1) / 6
        P.add(lathe((x, y + H * a, z), [(0, 1.5 - 0.5 * a), (H / 6, 1.5 - 0.5 * b)], 10), "F2EEE6" if i % 2 == 0 else "C8423A")
    top = y + H
    P.add(lathe((x, top, z), [(0, 1.45), (0.18, 1.45)], 10), shade("3A3A40"))
    P.add(lathe((x, top + 0.18, z), [(0, 0.75), (1.0, 0.75)], 8), "FFE08A")
    P.add(lathe((x, top + 1.18, z), [(0, 0.95), (0.7, 0.1)], 8), "B23A32")
    for k in range(8):
        a = 2 * math.pi * k / 8
        P.add(prism((x + math.cos(a) * 1.35, top + 0.18, z + math.sin(a) * 1.35), (x + math.cos(a) * 1.35, top + 0.75, z + math.sin(a) * 1.35), 0.04, 0.04, 4), "3A3A40")
    # keeper's hut
    hx, hz = x + 3.5, z - 3.0
    hy = ground_h(hx, hz)
    P.add(box((hx, hy + 0.9, hz), (2.6, 2.0, 2.0)), shade("E8E0D0"))
    P.add(hexa([(hx - 1.5, hy + 2.6, hz), (hx + 1.5, hy + 2.6, hz), (hx + 1.5, hy + 1.8, hz + 1.25), (hx - 1.5, hy + 1.8, hz + 1.25)], 0.1), shade("8C3A34"))
    P.add(hexa([(hx + 1.5, hy + 2.6, hz), (hx - 1.5, hy + 2.6, hz), (hx - 1.5, hy + 1.8, hz - 1.25), (hx + 1.5, hy + 1.8, hz - 1.25)], 0.1), shade("8C3A34"))

def island(P, T, cx, cz, r, h, rnd):
    """A small rocky island with a grassy cap and a few pines."""
    bm = bmesh.new()
    segs = 14
    rings = [(1.25, -4.5), (1.0, -0.2), (0.85, h * 0.45), (0.55, h * 0.85), (0.0, h)]
    R = []
    for ri, (f, y) in enumerate(rings):
        if f == 0: R.append([bm.verts.new(Vector((cx, y, cz)))]); continue
        ring = []
        for k in range(segs):
            a = 2 * math.pi * k / segs + ri * 0.2
            rr = r * f * rnd.uniform(0.82, 1.12)
            ring.append(bm.verts.new(Vector((cx + math.cos(a) * rr * 1.3, y + rnd.uniform(-0.3, 0.3) * (ri > 0), cz + math.sin(a) * rr))))
        R.append(ring)
    for A, B in zip(R, R[1:]):
        for k in range(segs):
            j = (k + 1) % segs
            if len(B) == 1: bm.faces.new([A[k], A[j], B[0]])
            else: bm.faces.new([A[k], A[j], B[j], B[k]])
    bm.faces.new(list(reversed(R[0])))
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    P.add(bm, lambda c, n: vary(rnd.choice(GRASS_DARK)) if (n.y > 0.55 and c.y > 0.3) else vary(ROCK_DARK if c.y < 0.2 else rnd.choice(ROCK)))
    for k in range(int(r * 0.9)):
        a = rnd.uniform(0, 6.28); rr = rnd.uniform(0, 0.45) * r
        px, pz = cx + math.cos(a) * rr * 1.3, cz + math.sin(a) * rr
        py = h * (1 - (rr / r) / 0.55 * 0.15) * 0.92
        pine(T, px, pz, rnd.uniform(0.8, 1.3), rnd, far=True, y=py)

# ---------------------------------------------------------------- the map
def build():
    rnd = random.Random(5)
    G, GF = Part("Ground"), Part("Ground_Far")
    build_ground(G, GF)
    Rk, Tr, TrF, Sh, Pr, Pi, Dc, Fa = (Part(n) for n in ("Rocks", "Trees", "Trees_Far", "Shack", "Props", "Pier", "Decor", "Far"))

    shack(Sh, rnd)
    # crates by the path (where the old ones were)
    crate(Pr, 3.5, -6.0, 8); crate(Pr, 4.35, -6.55, -12)
    yb = ground_h(3.9, -6.2)
    crate(Pr, 3.9, -6.25, 30, 0.7, y=yb + 0.8)
    collider((3.0, 0, -6.6), (4.1, 1.55, -5.5)); collider((3.9, 0, -7.05), (4.85, 0.8, -6.05))
    campfire(Pr, rnd)
    rowboat(Pr, 15.5, -3.6, 22, rnd, roll=7, pitch=-3)
    collider((13.9, -0.2, -4.6), (17.1, 0.75, -2.6))
    # fences along the back of the beach, in broken runs
    fence(Pr, [(-27.0, -9.2), (-25.0, -9.0), (-23.0, -9.3), (-21.0, -9.1), (-19.0, -9.4)], rnd)
    fence(Pr, [(-15.5, -9.6), (-13.5, -9.3), (-11.5, -9.5)], rnd)
    fence(Pr, [(16.0, -9.3), (18.0, -9.1), (20.0, -9.4), (22.0, -9.2)], rnd)
    fence(Pr, [(24.5, -9.0), (26.5, -9.3)], rnd)
    # driftwood (the small ones sit low enough to step over)
    driftwood(Pr, -13.5, -2.2, 18, 2.6, 0.13, rnd)
    driftwood(Pr, 8.5, -1.0, -30, 1.8, 0.1, rnd)
    driftwood(Pr, 24.0, -5.0, 75, 3.0, 0.2, rnd, solid=True)
    driftwood(Pr, -22.5, -6.5, -60, 2.2, 0.12, rnd)
    driftwood(Pr, 36.0, -1.5, 10, 2.4, 0.14, rnd)
    pier(Pi, rnd)
    lighthouse(Fa, rnd)

    # rocks on the beach (solid) and at the foot of the cliffs
    for (x, z, s) in ((7.0, -3.0, 1.0), (-6.5, -2.5, 0.75), (22.0, -1.2, 1.5), (-20.0, -4.0, 1.3), (-27.5, -1.0, 1.8), (27.5, -6.0, 1.2), (-10.5, -7.0, 0.6)):
        y = ground_h(x, z)
        rock(Rk, (x, y + 0.25 * s, z), (0.95 * s, 0.7 * s, 0.8 * s), rnd, solid=True, mossy=z < -5)
        for k in range(rnd.randint(1, 3)):
            a = rnd.uniform(0, 6.28); d = s * rnd.uniform(1.0, 1.5)
            px, pz = x + math.cos(a) * d, z + math.sin(a) * d
            ss = s * rnd.uniform(0.2, 0.35)
            rock(Rk, (px, ground_h(px, pz) + ss * 0.2, pz), (ss, ss * 0.7, ss * 0.9), rnd, n=10)
    # boulders piled along the cliff feet and in the surf, sea stacks off the headland tips
    for side in (-1, 1):
        for k in range(26):
            z = rnd.uniform(-18, 26 if side < 0 else 20)
            if side < 0: xe = -33.0 - 0.38 * max(0.0, z)
            else: xe = 40.0 + 0.32 * max(0.0, z)
            x = xe + side * rnd.uniform(-1.5, 1.0)
            s = rnd.uniform(0.9, 2.4)
            y = ground_h(x, z)
            rock(Rk, (x, y + s * 0.3, z), (s, s * rnd.uniform(0.6, 1.1), s * 0.9), rnd, wet=z > 0.6, mossy=z < -4 and rnd.random() < 0.5)
    for (x, z, s, h) in ((-38.0, 31.0, 2.2, 7.0), (-34.5, 35.5, 1.4, 4.0), (-42.0, 34.0, 1.8, 5.0), (44.0, 26.0, 3.0, 5.0), (41.0, 30.0, 1.3, 3.2)):
        rock(Rk, (x, -3.0 + h / 2, z), (s, h / 2 + 1.5, s * 0.85), rnd, n=18, bevel=0.08, mossy=True)
    # pebbles along the tide line
    for k in range(70):
        x = rnd.uniform(-45, 45); z = rnd.uniform(-1.6, 1.0)
        ss = rnd.uniform(0.06, 0.2)
        rock(Dc, (x, ground_h(x, z) + ss * 0.2, z), (ss, ss * 0.6, ss * 0.8), rnd, n=8, bevel=0.0)

    # trees: a few around the play area (solid), the wood along the back, the hills and headlands beyond
    near = [(-14.0, -12.5), (-17.5, -10.5), (-11.5, -16.5), (-20.0, -15.5), (-25.5, -12.0), (-8.5, -17.5),
            (13.5, -13.5), (6.5, -15.0), (18.0, -12.0), (21.5, -16.0), (26.0, -12.5), (15.5, -18.0), (3.5, -19.5)]
    for x, z in near:
        s = rnd.uniform(0.95, 1.35); pine(Tr, x, z, s, rnd); pines_collider(x, z, s)
    x = -34.0
    while x < 34.0:
        z = rnd.uniform(-20.5, -23.5)
        s = rnd.uniform(1.0, 1.6); pine(Tr, x, z, s, rnd)
        if abs(x) < 31: pines_collider(x, z, s)
        x += rnd.uniform(1.6, 2.6)
    placed = 0
    while placed < 260:
        x = rnd.uniform(-95, 95); z = rnd.uniform(-72, 60)
        y = ground_h(x, z)
        inside = (abs(x) < 33 and z > -24.5)
        if inside or y < 0.6: continue
        if -60 < x < 60 and z > -8 and headland(x, z)[0] < 0.6: continue
        if z > 52 and abs(x) < 60 and y < 2: continue
        # no trees on steep cliff faces
        slope = abs(ground_h(x + 1, z) - ground_h(x - 1, z)) + abs(ground_h(x, z + 1) - ground_h(x, z - 1))
        if slope > 2.2: continue
        if math.hypot(x - 49, z - 16) < 5.5: continue
        s = rnd.uniform(1.0, 1.9)
        pine(TrF if (z < -34 or abs(x) > 50 or z > 40) else Tr, x, z, s, rnd, far=(z < -34 or abs(x) > 50 or z > 40))
        placed += 1
    # islands inside the bay (beyond the fish zone)
    island(Fa, TrF, -18.0, 49.0, 6.5, 4.2, rnd)
    island(Fa, TrF, 14.0, 53.0, 4.5, 3.0, rnd)
    island(Fa, TrF, 30.0, 46.0, 2.6, 1.8, rnd)

    # grass tufts, bushes, shells and starfish
    for k in range(520):
        x = rnd.uniform(-40, 40); z = rnd.uniform(-26, -5.5)
        if math.hypot(x - SHACK[0], (z - SHACK[2]) * 1.2) < 4.4 or math.hypot(x - CAMPFIRE[0], z - CAMPFIRE[1]) < 1.6 or path_dist(x, z) < 1.0:
            continue
        d = SHORE_Z - z
        if d < 9 and rnd.random() < 0.75: continue
        tuft(Dc, x, z, rnd, dry=(d < 13 and rnd.random() < 0.6))
    for (x, z) in ((-8.0, -9.2), (-11.0, -11.0), (3.2, -10.5), (6.5, -12.2), (19.5, -10.5), (-23.0, -11.5), (12.5, -8.6), (-16.0, -14.0), (25.0, -16.0)):
        bush(Dc, x, z, rnd.uniform(0.8, 1.2), rnd)
    for k in range(14):
        x = rnd.uniform(-28, 28); z = rnd.uniform(-6.5, -0.2)
        if math.hypot(x, z + 3) < 2.0: continue
        (starfish if k % 3 == 0 else shell)(Dc, x, z, rnd)

    obs = [p.object() for p in (G, GF, Rk, Tr, TrF, Sh, Pr, Pi, Dc, Fa)]
    # invisible collider boxes
    for i, (lo, hi) in enumerate(COLS):
        bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
        c = [(a + b) / 2 for a, b in zip(lo, hi)]; s = [abs(b - a) for a, b in zip(lo, hi)]
        for v in bm.verts: v.co = U((c[0] + v.co.x * s[0], c[1] + v.co.y * s[1], c[2] + v.co.z * s[2]))
        me = bpy.data.meshes.new("Col_%03d" % i); bm.to_mesh(me); bm.free()
        m = bpy.data.materials.get("C_FF00FF") or bpy.data.materials.new("C_FF00FF"); me.materials.append(m)
        ob = bpy.data.objects.new("Col_%03d" % i, me); bpy.context.scene.collection.objects.link(ob); obs.append(ob)
    return obs

def checks():
    """The gameplay rules, tested on the height function the terrain is built from."""
    bad = []
    for xi in range(-30, 31):
        for zi in range(-32, 3):
            z = zi * 0.25
            if -8.0 <= z <= 0.6 and abs(ground_h(xi, z)) > 0.3: bad.append(("flat strip", xi, z, ground_h(xi, z)))
        for zi in range(4, 37):
            if ground_h(xi, zi) > -3.9: bad.append(("fish zone", xi, zi, ground_h(xi, zi)))
    for dx in (-2, 0, 2):
        for dz in (-1.5, 0, 1.5, 2.2):
            if abs(ground_h(SHACK[0] + dx, SHACK[2] + dz)) > 0.05: bad.append(("shack pad", dx, dz, ground_h(SHACK[0] + dx, SHACK[2] + dz)))
    print("CHECKS", "OK" if not bad else "FAILED %d" % len(bad), bad[:8])
    print("PROFILE x=0:", [(z, round(ground_h(0, z), 2)) for z in (-24, -20, -14, -11, -8, -4, 0, 0.6, 1.5, 2.5, 3.2, 3.6, 4.0, 6, 20)])

bpy.ops.wm.read_factory_settings(use_empty=True)
checks()
obs = build()
for o in obs:
    if o.type == 'MESH' and not o.name.startswith("Col_"):
        print("MESH", o.name, len(o.data.polygons), "faces", len(o.data.materials), "materials")
print("COLLIDERS", len(COLS))

if MODE == "export":
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    path = os.path.join(OUT, "World_Shore.fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE', bake_anim=False)
    print("EXPORTED", path)
else:
    sc = bpy.context.scene
    for o in obs:
        if o.name.startswith("Col_"): o.hide_render = True
    # the game's water: a flat plane at Unity y = -0.35 from z = -0.4 to 62, x +-70 (Look.BuildSea)
    bm = bmesh.new()
    vs = [bm.verts.new(U(p)) for p in ((-70, WATER_Y, -0.4), (70, WATER_Y, -0.4), (70, WATER_Y, 62), (-70, WATER_Y, 62))]
    bm.faces.new(vs); me = bpy.data.meshes.new("Water"); bm.to_mesh(me)
    wm = bpy.data.materials.new("water"); wm.use_nodes = True
    wm.node_tree.nodes["Principled BSDF"].inputs[0].default_value = lin("4F86A6"); wm.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.35
    me.materials.append(wm); wo = bpy.data.objects.new("Water", me); sc.collection.objects.link(wo)
    # reference fishers: 1.3 m capsules (player spawn, shop counter, and one on the far beach)
    ref = bpy.data.materials.new("ref"); ref.use_nodes = True; ref.node_tree.nodes["Principled BSDF"].inputs[0].default_value = lin("FFD84A")
    for p in ((0, 0, -3), (SHACK[0], 0.18, SHACK[2] + 2.9), (18, 0, -1.5)):
        bpy.ops.mesh.primitive_cylinder_add(radius=0.3, depth=0.7, location=U((p[0], p[1] + 0.65, p[2])))
        cyl = bpy.context.object; cyl.data.materials.append(ref)
        for hy in (0.3, 1.0):
            bpy.ops.mesh.primitive_uv_sphere_add(radius=0.3, location=U((p[0], p[1] + hy, p[2]))); bpy.context.object.data.materials.append(ref)
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = lin("BCD3DF"); w.node_tree.nodes["Background"].inputs[1].default_value = 1.0
    # the game's sun: Unity Euler(48, -35, 0) shines along (-0.384, -0.743, 0.548)
    d = U((-0.384, -0.743, 0.548)).normalized()
    bpy.ops.object.light_add(type='SUN'); sun = bpy.context.object
    sun.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler(); sun.data.energy = 3.6; sun.data.angle = math.radians(2)
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 20; sc.cycles.device = 'CPU'
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.render.resolution_x = 1280; sc.render.resolution_y = 720
    sc.view_settings.view_transform = 'Standard'
    # mist so the far side reads like the game's fog (linear 40..110 m)
    views = {
        "player": ((0, 3.6, -9.2), (0, 0.98, -1.1), 55),
        "wide": ((-34, 30, -46), (4, -1, 4), 50),
        "shack": ((1.5, 2.3, -3.6), (-3.2, 1.7, -11.5), 55),
        "sea": ((4, 5.5, 22), (0, 1.0, -8), 55),
        "east": ((14, 3.5, -5), (34, 0.5, 8), 55),
    }
    only = args[2].split(",") if len(args) > 2 else list(views)
    bpy.ops.object.camera_add(); cam = bpy.context.object; sc.camera = cam
    cam.data.sensor_fit = 'VERTICAL'; cam.data.clip_end = 250
    for name in only:
        loc, tgt, fov = views[name]
        cam.location = U(loc)
        cam.rotation_euler = (U(tgt) - U(loc)).to_track_quat('-Z', 'Y').to_euler()
        cam.data.angle_y = math.radians(fov)
        sc.render.filepath = "%s-%s.png" % (OUT, name)
        bpy.ops.render.render(write_still=True)
        print("RENDERED", sc.render.filepath)
