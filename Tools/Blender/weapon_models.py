# Fishy weapons: low-poly, flat-shaded props to match the fishers.
# Written in the game's own frame (Unity: +Y along the handle away from the fist, +Z the grip's "up",
# flat faces in the Y-Z plane), converted to Blender (Z up, -Y forward) when the mesh is built.
#   python -I weapon_models.py -- export <outdir>          one FBX per weapon: Weapon_<name>.fbx
#   python -I weapon_models.py -- preview <png> [front|three|profile]
import bpy, bmesh, math, sys, random
from mathutils import Vector, Matrix

args = sys.argv[sys.argv.index("--") + 1:]
MODE, OUT = args[0], args[1]
VIEW = args[2] if len(args) > 2 else "three"

def lin(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c] + [1]

INK, WHITE = "1E1C24", "F4F1EA"
SMOOTH = {INK, WHITE}          # eyes are smooth; everything else is faceted

def U(x, y, z):
    """Unity point -> Blender point (FBX export with forward -Z, up Y maps it back)."""
    return Vector((-x, -z, y))

class Mesh:
    def __init__(self):
        self.bm = bmesh.new(); self.mats = []
    def mi(self, h):
        if h not in self.mats: self.mats.append(h)
        return self.mats.index(h)
    def face(self, pts, color):
        vs = [self.bm.verts.new(p) for p in pts]
        f = self.bm.faces.new(vs); f.material_index = self.mi(color); f.smooth = color in SMOOTH
        return f
    def merge(self, other_bm, color):
        """Copy a temporary bmesh in with one colour."""
        idx = self.mi(color); vmap = {}
        for v in other_bm.verts: vmap[v] = self.bm.verts.new(v.co)
        for f in other_bm.faces:
            nf = self.bm.faces.new([vmap[v] for v in f.verts]); nf.material_index = idx; nf.smooth = color in SMOOTH
        other_bm.free()

    # ---- shapes (all positions in Unity coordinates) ----
    def prism(self, a, b, r0, r1, sides, color, flat=1.0, twist=0.0):
        """Tapered n-sided rod from a to b (Unity points), cross-section squashed by `flat` along Unity Z."""
        a, b = Vector(a), Vector(b)
        ax = (b - a).normalized()
        side = Vector((0, 0, 1)) if abs(ax.z) < 0.9 else Vector((1, 0, 0))
        u = ax.cross(side).normalized(); v = ax.cross(u).normalized()
        ring = lambda c, r: [c + (u * math.cos(t) + v * math.sin(t) * flat) * r
                             for t in [2 * math.pi * (i + 0.5 + twist) / sides for i in range(sides)]]
        A = [U(*p) for p in ring(a, r0)]; B = [U(*p) for p in ring(b, r1)]
        for i in range(sides):
            j = (i + 1) % sides
            self.face([A[i], A[j], B[j], B[i]], color)
        self.face(list(reversed(A)), color); self.face(B, color)
    def sweep(self, pts, r, sides, color, closed=False):
        """A tube through Unity points with shared rings (smooth bends, no gaps)."""
        n = len(pts); P = [Vector(p) for p in pts]; rings = []
        for i in range(n):
            if closed: t = (P[(i + 1) % n] - P[i - 1]).normalized()
            else: t = (P[min(i + 1, n - 1)] - P[max(i - 1, 0)]).normalized()
            side = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
            u = t.cross(side).normalized(); v = t.cross(u).normalized()
            rings.append([U(*(P[i] + (u * math.cos(2 * math.pi * k / sides) + v * math.sin(2 * math.pi * k / sides)) * r)) for k in range(sides)])
        for i in range(n if closed else n - 1):
            A, B = rings[i], rings[(i + 1) % n]
            for k in range(sides):
                j = (k + 1) % sides
                self.face([A[k], A[j], B[j], B[k]], color)
        if not closed:
            self.face(list(reversed(rings[0])), color); self.face(rings[-1], color)
    def box(self, c, s, color, rz=0.0, rx=0.0):
        c = Vector(c); hx, hy, hz = s[0] / 2, s[1] / 2, s[2] / 2
        R = Matrix.Rotation(math.radians(rz), 3, 'Z') @ Matrix.Rotation(math.radians(rx), 3, 'X')
        P = [c + R @ Vector((x, y, z)) for x in (-hx, hx) for y in (-hy, hy) for z in (-hz, hz)]
        P = [U(*p) for p in P]
        for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            self.face([P[i] for i in q], color)
    def blob(self, c, s, color, segs=8, rings=5):
        """Low-poly ellipsoid, diameters s (Unity)."""
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=0.5)
        for v in bm.verts:
            p = Vector((v.co.x * s[0], v.co.y * s[1], v.co.z * s[2])) + Vector(c)
            v.co = U(*p)
        self.merge(bm, color)
    def slab(self, outline, thick, color, plane="YZ", offset=0.0):
        """Extrude a 2D outline [(a, b, edge_thickness_factor)] into a flat plate.
        plane YZ: (a, b) = (y, z), thin along X.  plane XY: (a, b) = (x, y), thin along Z."""
        bm = bmesh.new()
        def P(a, b, d):
            return U(d, a, b) if plane == "YZ" else U(a, b, d)
        fr = [bm.verts.new(P(a, b, offset + thick * k / 2)) for a, b, k in outline]
        bk = [bm.verts.new(P(a, b, offset - thick * k / 2)) for a, b, k in outline]
        bm.faces.new(fr); bm.faces.new(list(reversed(bk)))
        n = len(outline)
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new([fr[i], bk[i], bk[j], fr[j]])
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4], ngon_method='EAR_CLIP')
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        self.merge(bm, color)
    def eye(self, c, d, look=(1, 0, 0)):
        self.blob(c, (d, d, d), WHITE, 12, 8)
        lx = Vector(look).normalized()
        self.blob(Vector(c) + lx * d * 0.42, (d * 0.38,) * 3, INK, 10, 6)

    def object(self, name):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        me = bpy.data.meshes.new(name); self.bm.to_mesh(me); self.bm.free()
        for h in self.mats:
            m = bpy.data.materials.get("C_" + h) or bpy.data.materials.new("C_" + h)
            m.use_nodes = True
            bsdf = m.node_tree.nodes.get("Principled BSDF")
            bsdf.inputs[0].default_value = lin(h); bsdf.inputs["Roughness"].default_value = 0.85
            me.materials.append(m)
        ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
        return ob

# ---------------------------------------------------------------- the weapons

def fish_body(M, L, g, back, belly, fin, stripes=False, finlets=False, frost=None):
    """A frozen fish held by the tail: fork below the fist, body up +Y, snout at the far end, back toward +Z.
    g is the body's width (diameter); it is a little deeper than wide."""
    rnd = random.Random(int(L * 100))
    rings, segs = 10, 8
    def prof(s):          # 0 at the tail root, 1 at the snout
        return (0.28 + 0.72 * math.sin(math.pi * min(1.0, 0.15 + s * 0.85)) ** 0.7) * (1 - 0.55 * max(0, s - 0.82) / 0.18)
    y0, y1 = 0.08 * L, 0.98 * L
    R = []
    for i in range(rings + 1):
        s = i / rings; y = y0 + (y1 - y0) * s
        w = g * 0.5 * prof(s); d = g * 0.6 * prof(s)
        R.append([(w * math.cos(2 * math.pi * k / segs), y, d * math.sin(2 * math.pi * k / segs) + d * 0.08) for k in range(segs)])
    for i in range(rings):
        for k in range(segs):
            j = (k + 1) % segs
            q = [R[i][k], R[i][j], R[i + 1][j], R[i + 1][k]]
            cz = sum(p[2] for p in q) / 4; cy = sum(p[1] for p in q) / 4
            col = belly if cz < -g * 0.12 else back
            if stripes and col == back and cz > g * 0.1 and math.sin(cy / L * 70 + abs(sum(p[0] for p in q)) * 40) > 0.35 and 0.22 * L < cy < 0.8 * L: col = "3C5A6C"
            if frost and col == back and rnd.random() < 0.07: col = frost
            M.face([U(*p) for p in q], col)
    tip = U(0, y1 + 0.06 * L, R[-1][0][2] * 0 + g * 0.02)
    for k in range(segs):
        j = (k + 1) % segs
        M.face([U(*R[-1][k]), U(*R[-1][j]), tip], back if R[-1][k][2] > -g * 0.1 else belly)
    tail = U(0, y0 - 0.01, 0)
    for k in range(segs):
        j = (k + 1) % segs
        M.face([U(*R[0][j]), U(*R[0][k]), tail], back)
    # forked tail below the fist (flat in Y-Z)
    M.slab([(y0 + 0.01, -0.012, 1), (-0.13 * L, -0.09 * L, 0.4), (-0.08 * L, -0.02 * L, 0.6), (-0.06 * L, 0, 0.6),
            (-0.08 * L, 0.02 * L, 0.6), (-0.13 * L, 0.09 * L, 0.4), (y0 + 0.01, 0.012, 1)], 0.018, fin)
    # dorsal fin on the back (+Z), pectorals on the sides
    M.slab([(0.42 * L, g * 0.5, 1), (0.6 * L, g * 0.52, 1), (0.47 * L, g * 0.95, 0.3)], 0.014, fin)
    M.slab([(0.4 * L, -g * 0.5, 1), (0.52 * L, -g * 0.55, 1), (0.42 * L, -g * 0.78, 0.3)], 0.012, fin)
    for sx in (-1, 1):
        M.slab([(0.72 * L, 0.0, 1), (0.66 * L, -g * 0.15, 0.5), (0.6 * L, -g * 0.05, 0.5)], 0.01, fin, offset=sx * g * 0.42)
    if finlets:
        for i in range(4):
            y = (0.16 + i * 0.05) * L
            for sz in (1, -1):
                M.slab([(y, sz * g * 0.22 * prof(0.1 + i * 0.05), 1), (y + 0.03 * L, sz * g * 0.24 * prof(0.1 + i * 0.05), 1),
                        (y + 0.005 * L, sz * (g * 0.24 * prof(0.1) + 0.035 * L), 0.3)], 0.01, "E0B84A")
    # eyes near the snout, mouth line
    ey = 0.86 * L; ew = g * 0.5 * prof((ey - y0) / (y1 - y0))
    for sx in (-1, 1):
        M.eye((sx * ew * 0.85, ey, g * 0.12), g * 0.24, (sx, 0.2, 0.1))

def build(name):
    M = Mesh()
    STEEL, DSTEEL, WOOD, DWOOD, ROPE = "A7B0B8", "3A3F47", "9A6B3F", "5A3A2A", "C8B27A"
    if name == "pan":
        M.prism((0, -0.02, 0), (0, 0.3, 0), 0.026, 0.021, 6, DWOOD)
        M.prism((0, 0.28, 0), (0, 0.34, 0), 0.02, 0.02, 6, DSTEEL)
        # the pan: a 10-sided disc facing along Z (the way it swings), so it lands face-first. BONG.
        M.prism((0, 0.53, -0.032), (0, 0.53, 0.032), 0.2, 0.2, 10, "2E3238")
        M.prism((0, 0.53, 0.03), (0, 0.53, 0.036), 0.168, 0.168, 10, "4F555D")
        M.prism((0, 0.53, -0.036), (0, 0.53, -0.03), 0.12, 0.12, 10, "3A3F47")
    elif name == "oar":
        M.prism((0, -0.02, 0), (0, 1.62, 0), 0.03, 0.028, 6, "C49A6C")
        M.blob((0, -0.07, 0), (0.09, 0.1, 0.09), "C49A6C", 6, 4)
        M.prism((0, 1.5, 0), (0, 1.58, 0), 0.034, 0.034, 6, "B23A2E")
        # blade flat across the swing (X-Y plane), so it smacks fish with the full face
        M.slab([(-0.03, 1.58, 1), (-0.115, 1.76, 0.5), (-0.115, 2.16, 0.4), (0, 2.22, 0.35), (0.115, 2.16, 0.4),
                (0.115, 1.76, 0.5), (0.03, 1.58, 1)], 0.032, "D2AE74", plane="XY")
        M.slab([(-0.116, 1.86, 1), (-0.116, 1.92, 1), (0.116, 1.92, 1), (0.116, 1.86, 1)], 0.036, "B23A2E", plane="XY")
    elif name == "mackerel":
        fish_body(M, 0.75, 0.12, "6F93A8", "DDE8EC", "5A7A8E", stripes=True, frost="8FB0C2")
    elif name == "tuna":
        fish_body(M, 1.5, 0.26, "3E5A78", "CFD8DC", "34506B", finlets=True, frost="5F7D98")
    elif name == "swordfish":
        M.prism((0, -0.02, 0), (0, 0.24, 0), 0.03, 0.03, 6, "2A2A33")
        for y in (0.04, 0.12, 0.2):
            M.prism((0, y, 0), (0, y + 0.03, 0), 0.034, 0.034, 6, ROPE)
        M.blob((0, 0.36, 0.0), (0.15, 0.24, 0.17), "4A5E7A", 8, 5)
        M.blob((0, 0.37, -0.03), (0.12, 0.2, 0.12), "C9D3D8", 8, 5)
        M.slab([(0.3, 0.07, 1), (0.42, 0.07, 1), (0.31, 0.2, 0.3)], 0.012, "3B4D66")
        for sx in (-1, 1):
            M.eye((sx * 0.06, 0.42, 0.03), 0.045, (sx, 0.3, 0.1))
        M.prism((0, 0.44, 0), (0, 1.92, 0), 0.034, 0.003, 5, "D8D0BC", flat=0.55)
    elif name == "own_Harpooner":
        M.prism((0, -0.15, 0), (0, 1.56, 0), 0.028, 0.026, 6, WOOD)
        for a, b in ((0.0, 0.18), (0.3, 0.38)):
            M.prism((0, a, 0), (0, b, 0), 0.036, 0.036, 6, ROPE)
        M.prism((0, 1.5, 0), (0, 1.62, 0), 0.034, 0.03, 6, STEEL)
        M.slab([(0, 2.02, 0.2), (0.07, 1.8, 0.5), (0.14, 1.62, 0.3), (0.045, 1.69, 0.8), (0.035, 1.58, 1),
                (-0.035, 1.58, 1), (-0.045, 1.69, 0.8), (-0.14, 1.62, 0.3), (-0.07, 1.8, 0.5)], 0.034, STEEL, plane="XY")
    elif name == "own_Gutter":
        M.prism((0, -0.02, 0), (0, 0.26, 0), 0.032, 0.028, 8, "6B4A32")
        for y in (0.06, 0.18):
            for sx in (-1, 1): M.blob((sx * 0.03, y, 0), (0.012, 0.022, 0.022), "D9D2C2", 6, 4)
        M.prism((0, 0.24, 0), (0, 0.29, 0), 0.036, 0.034, 8, DSTEEL)
        M.slab([(0.26, -0.05, 1), (0.6, -0.05, 1), (0.63, -0.01, 1), (0.63, 0.25, 0.25), (0.59, 0.28, 0.2),
                (0.27, 0.28, 0.2), (0.26, 0.2, 0.6)], 0.042, "BFC6CC")
        M.slab([(0.53, 0.0, 1), (0.57, 0.0, 1), (0.57, 0.04, 1), (0.53, 0.04, 1)], 0.046, "2A2D33")
    elif name == "own_Anchor":
        M.prism((0, -0.04, 0), (0, 1.66, 0), 0.055, 0.05, 6, DSTEEL)
        # ring at the pommel (flat in X-Y)
        M.sweep([(0.085 * math.cos(2 * math.pi * i / 10), -0.13 + 0.085 * math.sin(2 * math.pi * i / 10), 0) for i in range(10)], 0.022, 5, DSTEEL, closed=True)
        M.prism((0, 0.02, 0), (0, 0.24, 0), 0.068, 0.068, 6, ROPE)
        M.box((0, 0.34, 0), (0.64, 0.075, 0.075), DWOOD)
        # curved arms bulging away from the fist, flukes pointing back at it
        arc = [(0.4 * math.cos(math.radians(a)), 1.34 + 0.36 * math.sin(math.radians(a)), 0) for a in range(15, 166, 15)]
        M.sweep(arc, 0.05, 6, DSTEEL)
        for sx in (-1, 1):
            ex, ey = sx * 0.4 * math.cos(math.radians(15)), 1.34 + 0.36 * math.sin(math.radians(15))
            M.slab([(ex, ey + 0.06, 1), (ex + sx * 0.13, ey - 0.02, 0.5), (ex + sx * 0.02, ey - 0.2, 0.3), (ex - sx * 0.07, ey - 0.02, 0.7)], 0.05, DSTEEL, plane="XY")
        M.blob((0, 1.72, 0), (0.12, 0.12, 0.12), DSTEEL, 6, 4)
    return M.object("Weapon_" + name)

NAMES = ["pan", "oar", "mackerel", "tuna", "swordfish", "own_Harpooner", "own_Gutter", "own_Anchor"]

bpy.ops.wm.read_factory_settings(use_empty=True)
if MODE == "export":
    import os
    os.makedirs(OUT, exist_ok=True)
    for n in NAMES:
        for o in list(bpy.data.objects): bpy.data.objects.remove(o)
        ob = build(n)
        bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
        path = os.path.join(OUT, "Weapon_" + n + ".fbx")
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                                 apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE', bake_anim=False)
        print("EXPORTED", path, len(ob.data.vertices), "verts", len(ob.data.materials), "materials")
else:
    sc = bpy.context.scene
    labels = {"pan": "Cast-Iron Pan", "oar": "Canoe Oar", "mackerel": "Frozen Mackerel", "tuna": "Frozen Tuna", "swordfish": "Swordfish Bill",
              "own_Harpooner": "Harpoon (Harpooner)", "own_Gutter": "Cleaver (Gutter)", "own_Anchor": "Anchor (Anchor)"}
    for i, n in enumerate(NAMES):
        ob = build(n); ob.location = (i * 0.85, 0, 0.0)
        for p in ob.data.polygons: p.use_smooth = ob.data.materials[p.material_index].name[2:] in SMOOTH
        bpy.ops.object.text_add(location=(i * 0.85 - 0.3, -0.5, -0.32)); t = bpy.context.object
        t.data.body = labels[n]; t.data.size = 0.075; t.rotation_euler = (math.radians(70), 0, 0)
        m = bpy.data.materials.new("lbl"); m.use_nodes = True; m.node_tree.nodes["Principled BSDF"].inputs[0].default_value = lin(INK); t.data.materials.append(m)
    bpy.ops.mesh.primitive_plane_add(size=30, location=(3, 0, -0.35))
    g = bpy.data.materials.new("grass"); g.use_nodes = True; g.node_tree.nodes["Principled BSDF"].inputs[0].default_value = lin("6F8F4E")
    bpy.context.object.data.materials.append(g)
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = lin("9FC3DA"); w.node_tree.nodes["Background"].inputs[1].default_value = 0.9
    bpy.ops.object.light_add(type='SUN', rotation=(math.radians(50), math.radians(10), math.radians(35))); bpy.context.object.data.energy = 3.2
    tgt = Vector((3.0, 0, 0.75))
    loc = {"front": (3.0, -7.5, 1.1), "three": (-0.8, -6.2, 2.0), "profile": (9.0, -3.5, 1.6)}[VIEW]
    bpy.ops.object.camera_add(location=loc); cam = bpy.context.object; sc.camera = cam
    cam.rotation_euler = (tgt - Vector(loc)).to_track_quat('-Z', 'Y').to_euler(); cam.data.lens = 38
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.cycles.device = 'CPU'
    sc.render.resolution_x = 1400; sc.render.resolution_y = 700; sc.render.filepath = OUT
    bpy.ops.render.render(write_still=True)
