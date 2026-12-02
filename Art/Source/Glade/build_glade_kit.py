# Clay-style nature kit for the birch glade (same soft, hand-sculpted look as Lisa's Tripo characters).
#   blender --background --factory-startup --python Art/Source/Glade/build_glade_kit.py -- [--previews]
# Every piece is a light mesh with vertex colours (RGB = colour incl. baked soft occlusion, A = how much the
# wind moves that vertex), exported to Assets/_Project/Resources/Glade/<name>.fbx.
import bpy, bmesh, math, os, random, sys
from mathutils import Vector, noise, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(PROJECT, "Assets", "_Project", "Resources", "Glade")
PREV = os.path.join(PROJECT, "Docs", "Screenshots", "glade_kit")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
os.makedirs(OUT, exist_ok=True)


def log(*a): print("[glade]", *a, flush=True)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def lin(c): return tuple((v / 255.0) for v in c)


def mix(a, b, t): return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def select_only(o):
    for x in bpy.context.scene.objects: x.select_set(False)
    o.select_set(True); bpy.context.view_layer.objects.active = o


def apply_all(o):
    select_only(o)
    for m in list(o.modifiers): bpy.ops.object.modifier_apply(modifier=m.name)


def blob(bm, center, radii, lumps=0.25, seed=0.0, subdiv=3):
    """A lumpy clay drop added to bm."""
    r = bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    for v in r["verts"]:
        n = v.co.normalized()
        d = 1.0 + lumps * noise.noise(n * 2.3 + Vector((seed, seed * 0.7, seed * 1.3))) \
            + lumps * 0.45 * noise.noise(n * 5.1 + Vector((seed * 2, 1, 3)))
        v.co = Vector((n.x * radii[0], n.y * radii[1], n.z * radii[2])) * d + Vector(center)
    return r["verts"]


def tube(bm, pts, r0, r1, seg=10):
    """Tapered tube through points (branches, trunks)."""
    rings = []
    for i, p in enumerate(pts):
        p = Vector(p)
        d = (Vector(pts[min(i + 1, len(pts) - 1)]) - Vector(pts[max(i - 1, 0)])).normalized()
        side = d.orthogonal().normalized(); up = d.cross(side).normalized()
        rr = r0 + (r1 - r0) * i / (len(pts) - 1)
        ring = [bm.verts.new(p + (side * math.cos(a) + up * math.sin(a)) * rr)
                for a in (k / seg * 2 * math.pi for k in range(seg))]
        rings.append(ring)
    for a, b in zip(rings, rings[1:]):
        for k in range(seg):
            bm.faces.new((a[k], a[(k + 1) % seg], b[(k + 1) % seg], b[k]))
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])


def finish(name, bm, voxel=None, smooth=6, target=None, colour_fn=None, wind_fn=None):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    if voxel:
        rm = o.modifiers.new("v", "REMESH"); rm.mode = "VOXEL"; rm.voxel_size = voxel
        sm = o.modifiers.new("s", "SMOOTH"); sm.factor = 0.7; sm.iterations = smooth
        apply_all(o)
    if target and len(o.data.polygons) > target:
        dm = o.modifiers.new("d", "DECIMATE"); dm.ratio = target / len(o.data.polygons); apply_all(o)
    me = o.data
    for p in me.polygons: p.use_smooth = True
    ca = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    bb_min = Vector((min(v.co.x for v in me.vertices), min(v.co.y for v in me.vertices), min(v.co.z for v in me.vertices)))
    bb_max = Vector((max(v.co.x for v in me.vertices), max(v.co.y for v in me.vertices), max(v.co.z for v in me.vertices)))
    for v in me.vertices:
        c = colour_fn(v.co, v.normal, bb_min, bb_max) if colour_fn else (0.5, 0.5, 0.5)
        w = wind_fn(v.co, bb_min, bb_max) if wind_fn else 0.0
        ca.data[v.index].color = (c[0], c[1], c[2], w)
    return o


def export(objs, name):
    for x in bpy.context.scene.objects: x.select_set(x in objs)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, object_types={"MESH"},
                             apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                             mesh_smooth_type="FACE", colors_type="LINEAR", bake_anim=False)
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)
    log("exported", name, "tris", tris)


def leaf(bm, pos, normal, size, rnd):
    """One small cupped pointed leaf (6 triangles) facing outwards from the crown."""
    n = Vector(normal).normalized()
    t = n.orthogonal().normalized()
    t = (Matrix.Rotation(rnd.uniform(0, 2 * math.pi), 3, n) @ t)
    b = n.cross(t)
    tilt = Matrix.Rotation(rnd.uniform(-0.6, 0.6), 3, b)
    t = tilt @ t; nn = tilt @ n
    L, W = size, size * 0.42
    p = Vector(pos)
    pts = [p - t * L * 0.15,
           p + t * L * 0.25 + b * W * 0.5 + nn * L * 0.05,
           p + t * L * 0.6 + b * W * 0.42 + nn * L * 0.08,
           p + t * L * 1.0 + nn * L * 0.02,
           p + t * L * 0.6 - b * W * 0.42 + nn * L * 0.08,
           p + t * L * 0.25 - b * W * 0.5 + nn * L * 0.05,
           p + t * L * 0.45 + nn * L * 0.13]                 # raised midrib point
    v = [bm.verts.new(q) for q in pts]
    for a, c in ((0, 1), (1, 2), (2, 3), (3, 4), (4, 5), (5, 0)):
        bm.faces.new((v[a], v[c], v[6]))


def leafy_clumps(clumps, leaf_size, density, seed, core_shrink=0.82):
    """Returns (core bmesh, leaves bmesh) for a list of (centre, radius) clumps."""
    rnd = random.Random(seed)
    core, leaves = bmesh.new(), bmesh.new()
    for i, (c, r) in enumerate(clumps):
        c = Vector(c)
        blob(core, tuple(c), (r * core_shrink, r * core_shrink, r * core_shrink * 0.85), 0.25, seed + i)
        count = int(density * 4 * math.pi * r * r)
        for k in range(count):
            # spread evenly over the sphere, more on the top and the outside of the tree
            z = rnd.uniform(-0.55, 1.0); a = rnd.uniform(0, 2 * math.pi)
            d = Vector((math.sqrt(max(0, 1 - z * z)) * math.cos(a), math.sqrt(max(0, 1 - z * z)) * math.sin(a), z))
            pos = c + Vector((d.x * r, d.y * r, d.z * r * 0.88)) * rnd.uniform(0.86, 1.04)
            leaf(leaves, pos, d, leaf_size * rnd.uniform(0.8, 1.2), rnd)
    return core, leaves


def branches_to(bm, base_pts, clumps, r0):
    """Thin branches from the trunk line to each clump."""
    for (c, r) in clumps:
        c = Vector(c)
        root = min((Vector(p) for p in base_pts), key=lambda p: abs(p.z - (c.z - r * 0.9)))
        mid = root.lerp(c, 0.55) + Vector((0, 0, r * 0.25))
        tube(bm, [tuple(root), tuple(mid), tuple(c.lerp(root, 0.25))], r0, r0 * 0.35, seg=6)


# ───────────────────────── colours ─────────────────────────
LEAF_DARK, LEAF_MID, LEAF_LIGHT, LEAF_SUN = lin((48, 98, 34)), lin((86, 146, 48)), lin((138, 190, 70)), lin((186, 214, 92))


def foliage_colour(seed, dark=LEAF_DARK, mid=LEAF_MID, light=LEAF_LIGHT, sun=LEAF_SUN):
    def f(co, n, lo, hi):
        h = (co.z - lo.z) / max(1e-4, hi.z - lo.z)
        centre = Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z + (hi.z - lo.z) * 0.45))
        size = max(hi.x - lo.x, hi.y - lo.y, hi.z - lo.z) * 0.5
        outer = min(1.0, (co - centre).length / max(1e-4, size))          # inner parts darker (soft occlusion)
        up = max(0.0, n.z)                                                  # tops catch the sky
        patch = 0.5 + 0.5 * noise.noise(co * 0.9 + Vector((seed, seed, seed)))
        t = 0.25 + 0.45 * h + 0.25 * up + 0.2 * (patch - 0.5)
        t *= 0.55 + 0.45 * outer
        c = mix(dark, mid, min(1, t * 1.6)) if t < 0.62 else mix(mid, light, min(1, (t - 0.62) * 2.6))
        if up > 0.75 and patch > 0.62 and h > 0.55: c = mix(c, sun, 0.45)
        return c
    return f


def foliage_wind(co, lo, hi):
    h = (co.z - lo.z) / max(1e-4, hi.z - lo.z)
    return 0.35 + 0.65 * h


def bark_birch(co, n, lo, hi):
    # white birch bark with dark horizontal lenticels and darker patches near the base
    white, grey, black = lin((236, 232, 220)), lin((196, 190, 176)), lin((40, 36, 32))
    ang = math.atan2(co.y, co.x)
    marks = noise.noise(Vector((ang * 1.6, co.z * 7.0, 0.3)))
    band = noise.noise(Vector((ang * 0.8, co.z * 1.3, 4.2)))
    c = mix(white, grey, max(0.0, band) * 0.6)
    if marks > 0.22: c = mix(c, black, min(1.0, (marks - 0.22) * 4.0))
    if co.z < 0.9 and noise.noise(Vector((ang * 2.0, co.z * 3.0, 9.0))) > 0.0: c = mix(c, black, 0.35 * (1 - co.z / 0.9))
    return c


def bark_brown(co, n, lo, hi):
    a, b = lin((86, 60, 40)), lin((120, 86, 58))
    return mix(a, b, 0.5 + 0.5 * noise.noise(co * 3.0))


# ───────────────────────── pieces ─────────────────────────
def birch_bg(name, height, seed, leaf_size=0.34, density=8):
    """Birch: slim white trunk with black marks, up-swept branches, airy drooping leaf clumps."""
    rnd = random.Random(seed)
    lean = Vector((rnd.uniform(-0.25, 0.25), rnd.uniform(-0.25, 0.25), 0))
    pts = [lean * (k / 30) ** 2 + Vector((0, 0, height * 0.88 * k / 30)) for k in range(31)]
    clumps = []
    n_cl = rnd.randint(13, 16)
    for k in range(n_cl):
        # an oval, slightly lopsided crown: overlapping clumps spread by the golden angle, wider in the middle
        z = height * (0.44 + 0.5 * (k + rnd.uniform(-0.4, 0.4)) / n_cl)
        u = (z - height * 0.44) / (height * 0.5)
        a_ = k * 2.399 + rnd.uniform(-0.3, 0.3)
        r = height * rnd.uniform(0.1, 0.135) * (1.1 - 0.35 * u)
        off = Vector((math.cos(a_), math.sin(a_), 0)) * rnd.uniform(0.45, 1.0) * height * 0.17 * math.sin(math.pi * min(1, u * 0.85 + 0.15))
        clumps.append((tuple(lean * (z / height) ** 2 + off + Vector((0, 0, z))), r))
    bm = bmesh.new()
    tube(bm, [tuple(p) for p in pts], 0.16 * height / 10, 0.04 * height / 10, seg=18)
    branches_to(bm, pts, clumps, 0.045 * height / 10)
    trunk = finish(name + "_trunk", bm, colour_fn=bark_birch)
    core, lv = leafy_clumps(clumps, leaf_size * height / 10, density, seed)
    core_o = finish(name + "_core", core, voxel=height * 0.02, smooth=6, target=900,
                    colour_fn=lambda co, n, lo, hi: mix(LEAF_DARK, LEAF_MID, 0.25), wind_fn=foliage_wind)
    leaves = finish(name + "_leaves", lv, colour_fn=foliage_colour(seed), wind_fn=foliage_wind)
    export([trunk, core_o, leaves], name)


def leafy_bg(name, height, seed):
    rnd = random.Random(seed)
    pts = [(0, 0, 0), (0.05, 0, height * 0.25), (0, 0.04, height * 0.5)]
    clumps = []
    for k in range(10):
        a_ = rnd.uniform(0, 2 * math.pi)
        r = height * rnd.uniform(0.13, 0.18)
        off = Vector((math.cos(a_), math.sin(a_), 0)) * rnd.uniform(0.2, 1.0) * height * 0.22
        clumps.append((tuple(off + Vector((0, 0, height * rnd.uniform(0.55, 0.85)))), r))
    bm = bmesh.new()
    tube(bm, pts, 0.32 * height / 10, 0.16 * height / 10, seg=12)
    branches_to(bm, [Vector(p) for p in pts], clumps, 0.07 * height / 10)
    trunk = finish(name + "_trunk", bm, colour_fn=bark_brown)
    dark, midc, light = lin((40, 86, 32)), lin((74, 128, 44)), lin((118, 170, 62))
    core, lv = leafy_clumps(clumps, 0.34 * height / 10, 11, seed)
    core_o = finish(name + "_core", core, voxel=height * 0.02, smooth=6, target=900,
                    colour_fn=lambda co, n, lo, hi: mix(dark, midc, 0.2), wind_fn=foliage_wind)
    leaves = finish(name + "_leaves", lv, colour_fn=foliage_colour(seed, dark=dark, mid=midc, light=light), wind_fn=foliage_wind)
    export([trunk, core_o, leaves], name)


def spruce_bg(name, height, seed):
    rnd = random.Random(seed)
    bm = bmesh.new()
    tube(bm, [(0, 0, 0), (0, 0, height * 0.95)], 0.22 * height / 10, 0.03 * height / 10, seg=10)
    trunk = finish(name + "_trunk", bm, colour_fn=bark_brown)
    core, lv = bmesh.new(), bmesh.new()
    tiers = 7
    for k in range(tiers):
        z = height * (0.16 + 0.8 * k / tiers)
        w = height * 0.24 * (1 - k / (tiers + 0.5))
        blob(core, (0, 0, z), (w * 0.8, w * 0.8, height * 0.075), 0.18, seed + k)
        count = int(70 * w * w)
        for i in range(count):
            a_ = rnd.uniform(0, 2 * math.pi); rr = w * math.sqrt(rnd.uniform(0.05, 1.0))
            droop = -0.6 * (rr / w) ** 2
            pos = Vector((math.cos(a_) * rr, math.sin(a_) * rr, z + height * 0.04 * (1 - rr / w) + droop * height * 0.04))
            nrm = Vector((math.cos(a_) * 0.6, math.sin(a_) * 0.6, 1.0 - rr / w * 0.7))
            leaf(lv, pos, nrm, height * 0.022 * rnd.uniform(0.8, 1.2), rnd)
    leaf(lv, (0, 0, height * 0.96), (0, 0, 1), height * 0.05, rnd)
    dark, midc, light, sun = lin((22, 56, 34)), lin((38, 86, 50)), lin((64, 118, 66)), lin((98, 146, 80))
    core_o = finish(name + "_core", core, voxel=height * 0.016, smooth=6, target=800,
                    colour_fn=lambda co, n, lo, hi: dark, wind_fn=lambda co, lo, hi: 0.15)
    leaves = finish(name + "_leaves", lv, colour_fn=foliage_colour(seed, dark=dark, mid=midc, light=light, sun=sun),
                    wind_fn=lambda co, lo, hi: 0.3 * foliage_wind(co, lo, hi))
    export([trunk, core_o, leaves], name)


def bush(name, size, seed):
    rnd = random.Random(seed)
    clumps = []
    for k in range(5):
        a_ = rnd.uniform(0, 2 * math.pi); d = rnd.uniform(0, 0.4) * size
        r = size * rnd.uniform(0.32, 0.45)
        clumps.append(((math.cos(a_) * d, math.sin(a_) * d, r * 0.75), r))
    dark, midc, light = lin((34, 78, 30)), lin((70, 128, 44)), lin((120, 176, 66))
    core, lv = leafy_clumps(clumps, 0.13 * size, 60, seed)
    core_o = finish(name + "_core", core, voxel=size * 0.05, smooth=6, target=600,
                    colour_fn=lambda co, n, lo, hi: mix(dark, midc, 0.25), wind_fn=lambda co, lo, hi: 0.2)
    leaves = finish(name + "_leaves", lv, colour_fn=foliage_colour(seed, dark=dark, mid=midc, light=light),
                    wind_fn=lambda co, lo, hi: 0.5 * foliage_wind(co, lo, hi))
    export([core_o, leaves], name)


def stone(name, size, seed):
    bm = bmesh.new()
    blob(bm, (0, 0, size * 0.25), (size, size * 0.8, size * 0.55), 0.22, seed, subdiv=3)
    g1, g2 = lin((128, 126, 118)), lin((168, 164, 152))
    o = finish(name, bm, voxel=size * 0.08, smooth=4, target=500,
               colour_fn=lambda co, n, lo, hi: mix(g1, g2, 0.5 + 0.5 * n.z + 0.2 * noise.noise(co * 4)))
    export([o], name)


def grass_clump(name, seed, blades=11, h=0.32):
    rnd = random.Random(seed)
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Col") if False else None
    base_d, base_l, tip = lin((52, 104, 30)), lin((92, 150, 46)), lin((168, 204, 88))
    verts_info = []
    for b in range(blades):
        a = rnd.uniform(0, 2 * math.pi); d = rnd.uniform(0, 0.07)
        root = Vector((math.cos(a) * d, math.sin(a) * d, 0))
        bend = Vector((math.cos(a), math.sin(a), 0)) * rnd.uniform(0.05, 0.14)
        hh = h * rnd.uniform(0.6, 1.15); w = rnd.uniform(0.018, 0.028)
        face_dir = Vector((-math.sin(a), math.cos(a), 0))
        segs = 4
        left, right = [], []
        for s_ in range(segs + 1):
            t = s_ / segs
            p = root + Vector((0, 0, hh * t)) + bend * t * t
            ww = w * (1 - t) ** 0.8
            left.append(bm.verts.new(p - face_dir * ww)); right.append(bm.verts.new(p + face_dir * ww))
            verts_info += [(left[-1], t), (right[-1], t)]
        for s_ in range(segs):
            bm.faces.new((left[s_], right[s_], right[s_ + 1], left[s_ + 1]))
    me = bpy.data.meshes.new(name); bm.to_mesh(me)
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    ca = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    lo = min(v.co.z for v in me.vertices); hi = max(v.co.z for v in me.vertices)
    for v in me.vertices:
        t = (v.co.z - lo) / max(1e-4, hi - lo)
        c = mix(base_d, base_l, min(1, t * 1.8)) if t < 0.55 else mix(base_l, tip, (t - 0.55) / 0.45)
        ca.data[v.index].color = (c[0], c[1], c[2], t * t)
    bm.free()
    export([o], name)


def flower(name, petal, centre, seed, petals=6, h=0.16, r=0.035):
    rnd = random.Random(seed)
    bm = bmesh.new()
    tube(bm, [(0, 0, 0), (0.01, 0, h * 0.5), (0, 0.005, h)], 0.004, 0.003, seg=5)
    stem = finish(name + "_stem", bm, colour_fn=lambda *a: lin((70, 128, 42)),
                  wind_fn=lambda co, lo, hi: (co.z - lo.z) / max(1e-4, hi.z - lo.z))
    bm = bmesh.new()
    for k in range(petals):
        a = k / petals * 2 * math.pi
        blob(bm, (math.cos(a) * r, math.sin(a) * r, h), (r * 0.75, r * 0.38, r * 0.16), 0.08, seed + k, subdiv=2)
        # orient petal along its direction
    blob(bm, (0, 0, h + r * 0.12), (r * 0.42, r * 0.42, r * 0.3), 0.05, seed, subdiv=2)
    head = finish(name + "_head", bm, colour_fn=lambda co, n, lo, hi:
                  lin(centre) if Vector((co.x, co.y)).length < r * 0.45 else lin(petal),
                  wind_fn=lambda co, lo, hi: 1.0)
    export([stem, head], name)


def birch_main_crown(name, seed=7):
    """Crown of the gameplay birch (trunk itself is built in the game, up to 10 m): dense leaves seen close up,
    branches from the trunk line, and long drooping strands of leaves — the weeping look of a birch."""
    rnd = random.Random(seed)
    axis = [Vector((0, 0, z)) for z in (4.2, 5.5, 7.0, 8.5, 10.0)]
    clumps = []
    for k in range(26):
        z = rnd.uniform(5.2, 10.6)
        u = (z - 5.2) / 5.4
        a_ = k * 2.399 + rnd.uniform(-0.25, 0.25)                    # golden-angle spread: no gaps
        reach = (0.35 + 1.15 * math.sin(math.pi * min(1.0, 0.18 + u * 0.85))) * rnd.uniform(0.75, 1.05)
        clumps.append(((math.cos(a_) * reach, math.sin(a_) * reach, z), rnd.uniform(0.95, 1.25) * (1.12 - 0.35 * u)))
    bm = bmesh.new()
    branches_to(bm, axis, clumps, 0.06)
    for o in range(5):                                   # top shoot
        pass
    br = finish(name + "_branches", bm, colour_fn=bark_birch)
    core, lv = leafy_clumps(clumps, 0.2, 22, seed, core_shrink=0.88)
    # weeping strands hanging from the outer clumps
    for (c, r) in clumps:
        c = Vector(c)
        if c.xy.length < 0.8: continue
        for s_ in range(3):
            a_ = rnd.uniform(0, 2 * math.pi)
            start = c + Vector((math.cos(a_) * r * 0.7, math.sin(a_) * r * 0.7, -r * 0.4))
            out = Vector((c.x, c.y, 0)).normalized() * 0.15
            length = rnd.uniform(0.9, 1.6)
            for t in range(9):
                f = t / 8
                pos = start + out * f + Vector((0, 0, -length * f))
                leaf(lv, pos, Vector((out.x, out.y, 0.2)) + Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0)) * 0.5,
                     0.14 * rnd.uniform(0.8, 1.2), rnd)
    core_o = finish(name + "_core", core, voxel=0.18, smooth=6, target=1400,
                    colour_fn=lambda co, n, lo, hi: mix(LEAF_DARK, LEAF_MID, 0.25), wind_fn=foliage_wind)
    leaves = finish(name + "_leaves", lv, colour_fn=foliage_colour(seed), wind_fn=lambda co, lo, hi: 0.5 + 0.5 * foliage_wind(co, lo, hi))
    export([br, core_o, leaves], name)


reset()
birch_main_crown("birch_main_crown"); reset()
birch_bg("birch_bg_a", 11.0, 3); reset()
birch_bg("birch_bg_b", 9.5, 17); reset()
birch_bg("birch_bg_c", 12.5, 29); reset()
leafy_bg("leafy_bg_a", 10.0, 41); reset()
spruce_bg("spruce_bg_a", 12.0, 53); reset()
bush("bush_a", 1.3, 61); reset()
bush("bush_b", 1.0, 67); reset()
stone("stone_a", 0.35, 71); reset()
stone("stone_b", 0.6, 73); reset()
grass_clump("grass_a", 81); reset()
grass_clump("grass_b", 83, blades=8, h=0.24); reset()
flower("flower_daisy", (246, 244, 236), (246, 198, 52), 91); reset()
flower("flower_yellow", (250, 206, 58), (214, 128, 30), 93, petals=5, h=0.13); reset()
flower("flower_bell", (150, 132, 222), (240, 236, 250), 95, petals=5, h=0.18, r=0.03)
log("kit done")
