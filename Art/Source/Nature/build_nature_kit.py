# Clay-style props for the six new locations (same soft hand-sculpted look and helpers as the birch glade kit,
# Art/Source/Glade/build_glade_kit.py): mushrooms, fallen leaves, acorns, petals, flowering bushes, snowy bushes,
# acacias, savanna grass and rocks, lily pads.
#   blender --background --factory-startup --python Art/Source/Nature/build_nature_kit.py
# Each piece: light mesh, vertex colours (RGB = colour with soft occlusion, A = wind weight) →
# Assets/_Project/Resources/Nature/<name>.fbx (drawn with the OMB_Foliage shader, mostly GPU-instanced).
# Also: Lisa's cattails (Art/Source/Meshy/Cattails) → Resources/Nature/cattails.fbx + its textures (TreeLit).
import bpy, bmesh, math, os, random, sys, shutil
from mathutils import Vector, noise, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
GLADE = os.path.join(HERE, "..", "Glade", "build_glade_kit.py")
src = open(GLADE, encoding="utf-8").read()
helpers = src[:src.index("\nreset()\nbirch_main_crown(")]
exec(compile(helpers, GLADE, "exec"))                    # blob, tube, finish, leaf, leafy_clumps, colours …
OUT = os.path.join(PROJECT, "Assets", "_Project", "Resources", "Nature")
os.makedirs(OUT, exist_ok=True)


def log(*a): print("[nature]", *a, flush=True)


def export(objs, name):
    for x in bpy.context.scene.objects: x.select_set(x in objs)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, object_types={"MESH"},
                             apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                             mesh_smooth_type="FACE", colors_type="LINEAR", bake_anim=False)
    log("exported", name, "tris", sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs))


def flat_leaf(bm, pos, yaw, size, cup=0.15, lobes=0):
    """A leaf lying on the ground (maple-ish when lobes > 0)."""
    t = Vector((math.cos(yaw), math.sin(yaw), 0)); b = Vector((-t.y, t.x, 0)); up = Vector((0, 0, 1))
    p = Vector(pos)
    if lobes:
        pts = [p]
        for k in range(10):
            a = k / 10 * 2 * math.pi
            rr = size * (1.0 if k % 2 == 0 else 0.55)
            pts.append(p + (t * math.cos(a) + b * math.sin(a)) * rr + up * size * cup * (0.5 + 0.5 * math.cos(a * 2)))
        v = [bm.verts.new(q) for q in pts]
        for k in range(10): bm.faces.new((v[0], v[1 + k], v[1 + (k + 1) % 10]))
    else:
        L, W = size, size * 0.45
        pts = [p - t * L * 0.5, p + b * W * 0.5 + up * L * cup, p + t * L * 0.5, p - b * W * 0.5 + up * L * cup, p + up * L * cup * 0.3]
        v = [bm.verts.new(q) for q in pts]
        for a, c in ((0, 1), (1, 2), (2, 3), (3, 0)): bm.faces.new((v[a], v[c], v[4]))


def colour_per_vertex(o, fn):
    me = o.data
    ca = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    for v in me.vertices:
        c, w = fn(v.co, v.normal)
        ca.data[v.index].color = (c[0], c[1], c[2], w)


# ───────────────────────── autumn (maple) ─────────────────────────
def leaf_litter(name, seed, palette, count=34, spread=0.45, size=0.05):
    """A patch of fallen leaves for the forest floor (instanced by the thousand)."""
    rnd = random.Random(seed)
    bm = bmesh.new()
    marks = []
    for i in range(count):
        a = rnd.uniform(0, 2 * math.pi); d = spread * math.sqrt(rnd.random())
        flat_leaf(bm, (math.cos(a) * d, math.sin(a) * d, 0.004 + rnd.uniform(0, 0.012)), rnd.uniform(0, 6.3),
                  size * rnd.uniform(0.7, 1.3), cup=rnd.uniform(0.05, 0.25), lobes=1 if rnd.random() < 0.7 else 0)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    for p in me.polygons: p.use_smooth = False
    # one colour per leaf (each leaf = 10 or 4 faces in a row)
    ca = me.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    cols = [lin(palette[rnd.randrange(len(palette))]) for _ in range(len(me.polygons))]
    fi = 0; li = 0
    for p in me.polygons:
        c = cols[p.index // 10]
        for l in p.loop_indices: ca.data[l].color = (c[0], c[1], c[2], 0.05)
    export([o], name)


def mushroom(name, seed, cap_col, dots, stem_h=0.09, cap_r=0.06):
    rnd = random.Random(seed)
    bm = bmesh.new()
    tube(bm, [(0, 0, 0), (0.004, 0, stem_h * 0.5), (0, 0.003, stem_h)], cap_r * 0.32, cap_r * 0.26, seg=10)
    stem = finish(name + "_stem", bm, voxel=cap_r * 0.08, smooth=3,
                  colour_fn=lambda co, n, lo, hi: mix(lin((222, 214, 196)), lin((245, 240, 228)), (co.z - lo.z) / max(1e-4, hi.z - lo.z)))
    bm = bmesh.new()
    blob(bm, (0, 0, stem_h), (cap_r, cap_r, cap_r * 0.55), 0.06, seed, subdiv=3)
    for v in bm.verts:
        if v.co.z < stem_h: v.co.z = stem_h - (stem_h - v.co.z) * 0.25       # flat underside
    spots = [Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0)).normalized() * rnd.uniform(0.2, 0.75) for _ in range(9)]

    def capc(co, n, lo, hi):
        if co.z < stem_h + cap_r * 0.08: return lin((232, 222, 200))
        if dots:
            q = Vector((co.x, co.y, 0)) / cap_r
            if any((q - s).length < 0.17 for s in spots) and n.z > 0.2: return lin((250, 248, 240))
        return mix(lin(cap_col), mix(lin(cap_col), (1, 1, 1), 0.25), max(0, n.z) * 0.5)
    cap = finish(name + "_cap", bm, voxel=cap_r * 0.07, smooth=3, colour_fn=capc)
    export([stem, cap], name)


# ───────────────────────── oak ─────────────────────────
def acorns(name, seed, count=5):
    rnd = random.Random(seed)
    nut, cup = bmesh.new(), bmesh.new()
    for i in range(count):
        a = rnd.uniform(0, 2 * math.pi); d = rnd.uniform(0, 0.12) if i else 0
        c = Vector((math.cos(a) * d, math.sin(a) * d, 0.012))
        tilt = Matrix.Rotation(rnd.uniform(0.9, 1.5), 3, Vector((math.cos(a + 1.2), math.sin(a + 1.2), 0)))
        s = rnd.uniform(0.85, 1.15)
        vs = blob(nut, (0, 0, 0), (0.011 * s, 0.011 * s, 0.017 * s), 0.03, seed + i, subdiv=2)
        for v in vs: v.co = tilt @ v.co + c
        vs = blob(cup, (0, 0, 0.012 * s), (0.013 * s, 0.013 * s, 0.007 * s), 0.12, seed + i * 3, subdiv=2)
        for v in vs: v.co = tilt @ v.co + c
    n_o = finish(name + "_nut", nut, colour_fn=lambda co, n, lo, hi: mix(lin((150, 104, 44)), lin((196, 150, 70)), max(0, n.z)))
    c_o = finish(name + "_cup", cup, colour_fn=lambda co, n, lo, hi: mix(lin((96, 72, 44)), lin((128, 100, 62)), 0.5 + 0.5 * noise.noise(co * 300)))
    export([n_o, c_o], name)


# ───────────────────────── winter ─────────────────────────
def snowy_bush(name, size, seed):
    rnd = random.Random(seed)
    clumps = []
    for k in range(5):
        a_ = rnd.uniform(0, 2 * math.pi); d = rnd.uniform(0, 0.4) * size
        r = size * rnd.uniform(0.32, 0.45)
        clumps.append(((math.cos(a_) * d, math.sin(a_) * d, r * 0.7), r))
    dark, midc = lin((26, 58, 40)), lin((46, 88, 58))
    snow, shade = lin((244, 248, 252)), lin((196, 212, 232))
    core, lv = leafy_clumps(clumps, 0.12 * size, 55, seed)

    def col(co, n, lo, hi):
        up = n.z
        if up > 0.35 + 0.25 * noise.noise(co * 3.0): return mix(shade, snow, min(1, (up - 0.35) * 2.5))
        return mix(dark, midc, 0.3 + 0.3 * noise.noise(co * 2))
    core_o = finish(name + "_core", core, voxel=size * 0.05, smooth=6, target=600, colour_fn=col, wind_fn=lambda co, lo, hi: 0.1)
    leaves = finish(name + "_leaves", lv, colour_fn=col, wind_fn=lambda co, lo, hi: 0.15)
    export([core_o, leaves], name)


def snow_mound(name, size, seed):
    bm = bmesh.new()
    blob(bm, (0, 0, -size * 0.25), (size, size * 0.85, size * 0.42), 0.18, seed, subdiv=3)
    o = finish(name, bm, voxel=size * 0.07, smooth=5, target=500,
               colour_fn=lambda co, n, lo, hi: mix(lin((190, 206, 228)), lin((250, 252, 255)), max(0, n.z) ** 0.7))
    export([o], name)


# ───────────────────────── spring (sakura) ─────────────────────────
def blossom_bush(name, size, seed, petal=(250, 196, 214), petal2=(255, 236, 242)):
    rnd = random.Random(seed)
    clumps = []
    for k in range(5):
        a_ = rnd.uniform(0, 2 * math.pi); d = rnd.uniform(0, 0.4) * size
        r = size * rnd.uniform(0.32, 0.45)
        clumps.append(((math.cos(a_) * d, math.sin(a_) * d, r * 0.75), r))
    dark, midc, light = lin((52, 98, 40)), lin((92, 146, 58)), lin((140, 186, 82))
    core, lv = leafy_clumps(clumps, 0.12 * size, 50, seed)
    # flowers: little five-petal blobs on the surface
    fl = bmesh.new()
    for (c, r) in clumps:
        for k in range(int(26 * r / size * 3)):
            z = rnd.uniform(-0.2, 1.0); a = rnd.uniform(0, 2 * math.pi)
            d = Vector((math.sqrt(max(0, 1 - z * z)) * math.cos(a), math.sqrt(max(0, 1 - z * z)) * math.sin(a), z))
            p = Vector(c) + d * r * 1.02
            blob(fl, tuple(p), (size * 0.045, size * 0.045, size * 0.03), 0.3, seed + k, subdiv=1)
    core_o = finish(name + "_core", core, voxel=size * 0.05, smooth=6, target=600,
                    colour_fn=lambda co, n, lo, hi: mix(dark, midc, 0.25), wind_fn=lambda co, lo, hi: 0.2)
    leaves = finish(name + "_leaves", lv, colour_fn=foliage_colour(seed, dark=dark, mid=midc, light=light),
                    wind_fn=lambda co, lo, hi: 0.5 * foliage_wind(co, lo, hi))
    flowers = finish(name + "_flowers", fl, colour_fn=lambda co, n, lo, hi: mix(lin(petal), lin(petal2), 0.5 + 0.5 * noise.noise(co * 9)),
                     wind_fn=lambda co, lo, hi: 0.5)
    export([core_o, leaves, flowers], name)


PETAL_OUTLINE = [(0.0, -0.5), (0.16, -0.38), (0.3, -0.12), (0.36, 0.12), (0.32, 0.32), (0.2, 0.46), (0.07, 0.5), (0.0, 0.4),
                 (-0.07, 0.5), (-0.2, 0.46), (-0.32, 0.32), (-0.36, 0.12), (-0.3, -0.12), (-0.16, -0.38)]


def sakura_petal(bm, pos, yaw, size, cup=0.12, tilt=0.0):
    """One sakura petal: narrow at the base, round at the top with the little notch at its tip, gently cupped."""
    t = Vector((math.cos(yaw), math.sin(yaw), 0)); b = Vector((-t.y, t.x, 0)); up = Vector((0, 0, 1))
    p = Vector(pos)
    ring = []
    for (x, y) in PETAL_OUTLINE:
        lift = cup * (abs(x) / 0.36) ** 2 + tilt * (y + 0.5)
        ring.append(bm.verts.new(p + (b * x + t * y) * size + up * lift * size))
    c = bm.verts.new(p + t * 0.02 * size + up * 0.01 * size)
    for k in range(len(ring)):
        bm.faces.new((c, ring[k], ring[(k + 1) % len(ring)]))


def petals(name, seed, count=24, spread=0.6):
    """Fallen sakura petals: pink, pale pink and soft white, sizes a little different, lying at random."""
    rnd = random.Random(seed)
    bm = bmesh.new()
    for i in range(count):
        a = rnd.uniform(0, 2 * math.pi); d = spread * math.sqrt(rnd.random())
        sakura_petal(bm, (math.cos(a) * d, math.sin(a) * d, 0.004 + rnd.uniform(0, 0.008)), rnd.uniform(0, 6.3),
                     0.12 * rnd.uniform(0.8, 1.25), cup=rnd.uniform(0.06, 0.18), tilt=rnd.uniform(-0.05, 0.12))
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    ca = me.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    per = len(PETAL_OUTLINE)
    palette = [(238, 132, 172), (246, 172, 200), (252, 208, 224), (255, 240, 244), (250, 224, 232)]
    cols = [lin(palette[rnd.randrange(len(palette))]) for _ in range(count)]
    for pidx, poly in enumerate(me.polygons):
        c = cols[pidx // per]
        for li in poly.loop_indices:
            # a deeper pink towards the base of the petal
            ca.data[li].color = (c[0], c[1], c[2], 0.05)
    export([o], name)


def tulip(name, colour, seed, h=0.2):
    bm = bmesh.new()
    tube(bm, [(0, 0, 0), (0.008, 0, h * 0.5), (0, 0.004, h)], 0.005, 0.004, seg=5)
    stem = finish(name + "_stem", bm, colour_fn=lambda *a: lin((74, 136, 50)),
                  wind_fn=lambda co, lo, hi: (co.z - lo.z) / max(1e-4, hi.z - lo.z))
    bm = bmesh.new()
    for k in range(5):
        a = k / 5 * 2 * math.pi
        vs = blob(bm, (0, 0, 0), (0.016, 0.009, 0.03), 0.05, seed + k, subdiv=2)
        for v in vs: v.co = Matrix.Rotation(a, 3, "Z") @ (Matrix.Rotation(0.25, 3, "Y") @ v.co + Vector((0.012, 0, 0))) + Vector((0, 0, h + 0.02))
    head = finish(name + "_head", bm, colour_fn=lambda co, n, lo, hi: mix(lin(colour), (1, 1, 1), 0.2 * max(0, n.z)),
                  wind_fn=lambda co, lo, hi: 1.0)
    # two leaves
    bm = bmesh.new()
    for k in range(2):
        leaf(bm, (0, 0, 0.02), (math.cos(k * 3.1), math.sin(k * 3.1), 0.9), 0.12, random.Random(seed + k))
    lv = finish(name + "_leaf", bm, colour_fn=lambda *a: lin((86, 150, 60)), wind_fn=lambda co, lo, hi: 0.4)
    export([stem, head, lv], name)


# ───────────────────────── savanna ─────────────────────────
def acacia(name, height, seed):
    """Flat-topped umbrella acacia: leaning trunk forking into a few branches, a wide thin crown."""
    rnd = random.Random(seed)
    lean = Vector((rnd.uniform(-0.6, 0.6), rnd.uniform(-0.6, 0.6), 0)) * height * 0.08
    fork = Vector((0, 0, height * 0.45)) + lean
    bm = bmesh.new()
    tube(bm, [(0, 0, 0), tuple(lean * 0.4 + Vector((0, 0, height * 0.22))), tuple(fork)], height * 0.035, height * 0.025, seg=10)
    clumps = []
    for k in range(4):
        a = k / 4 * 2 * math.pi + rnd.uniform(-0.4, 0.4)
        tip = fork + Vector((math.cos(a), math.sin(a), 0)) * height * rnd.uniform(0.25, 0.4) + Vector((0, 0, height * rnd.uniform(0.3, 0.42)))
        tube(bm, [tuple(fork), tuple(fork.lerp(tip, 0.5) + Vector((0, 0, height * 0.04))), tuple(tip)], height * 0.02, height * 0.008, seg=7)
        for j in range(3):
            off = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0)) * height * 0.12
            clumps.append((tuple(tip + off + Vector((0, 0, height * 0.03))), height * rnd.uniform(0.16, 0.22)))
    trunk = finish(name + "_trunk", bm, colour_fn=lambda co, n, lo, hi: mix(lin((84, 66, 52)), lin((122, 100, 78)), 0.5 + 0.5 * noise.noise(co * 2)))
    core, lv = bmesh.new(), bmesh.new()
    for i, (c, r) in enumerate(clumps):
        blob(core, c, (r, r, r * 0.28), 0.2, seed + i)
        for k in range(int(70 * r * r)):
            a = rnd.uniform(0, 2 * math.pi); d = r * math.sqrt(rnd.random())
            p = Vector(c) + Vector((math.cos(a) * d, math.sin(a) * d, r * 0.26 * (1 - (d / r) ** 2) * rnd.uniform(0.7, 1.1)))
            leaf(lv, p, Vector((math.cos(a) * 0.3, math.sin(a) * 0.3, 1)), height * 0.03, rnd)
    dark, midc, light, sun = lin((70, 86, 40)), lin((110, 126, 56)), lin((150, 160, 76)), lin((184, 184, 96))
    core_o = finish(name + "_core", core, voxel=height * 0.02, smooth=5, target=700,
                    colour_fn=lambda co, n, lo, hi: dark, wind_fn=lambda co, lo, hi: 0.25)
    leaves = finish(name + "_leaves", lv, colour_fn=foliage_colour(seed, dark=dark, mid=midc, light=light, sun=sun),
                    wind_fn=lambda co, lo, hi: 0.4)
    export([trunk, core_o, leaves], name)


def savanna_grass(name, seed, blades=14, h=0.7):
    rnd = random.Random(seed)
    bm = bmesh.new()
    for b in range(blades):
        a = rnd.uniform(0, 2 * math.pi); d = rnd.uniform(0, 0.1)
        root = Vector((math.cos(a) * d, math.sin(a) * d, 0))
        bend = Vector((math.cos(a), math.sin(a), 0)) * rnd.uniform(0.1, 0.3)
        hh = h * rnd.uniform(0.6, 1.15); w = rnd.uniform(0.012, 0.02)
        face_dir = Vector((-math.sin(a), math.cos(a), 0))
        left, right = [], []
        for s_ in range(6):
            t = s_ / 5
            p = root + Vector((0, 0, hh * t)) + bend * t * t
            ww = w * (1 - t) ** 0.7
            left.append(bm.verts.new(p - face_dir * ww)); right.append(bm.verts.new(p + face_dir * ww))
        for s_ in range(5): bm.faces.new((left[s_], right[s_], right[s_ + 1], left[s_ + 1]))
        if rnd.random() < 0.4:      # seed head
            blob(bm, tuple(root + Vector((0, 0, hh)) + bend), (0.012, 0.012, 0.05), 0.1, b, subdiv=1)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    lo = min(v.co.z for v in me.vertices); hi = max(v.co.z for v in me.vertices)
    base, midc, tip = lin((150, 120, 52)), lin((208, 170, 82)), lin((236, 210, 128))
    colour_per_vertex(o, lambda co, n: ((mix(base, midc, min(1, (co.z - lo) / (hi - lo) * 1.8)) if (co.z - lo) / (hi - lo) < 0.55
                                         else mix(midc, tip, ((co.z - lo) / (hi - lo) - 0.55) / 0.45)), ((co.z - lo) / (hi - lo)) ** 2))
    export([o], name)


def rock(name, size, seed, c1=(150, 96, 70), c2=(196, 140, 102)):
    bm = bmesh.new()
    blob(bm, (0, 0, size * 0.2), (size, size * 0.75, size * 0.6), 0.3, seed, subdiv=3)
    o = finish(name, bm, voxel=size * 0.07, smooth=3, target=600,
               colour_fn=lambda co, n, lo, hi: mix(lin(c1), lin(c2), 0.5 + 0.35 * n.z + 0.25 * noise.noise(co * 3 / size)))
    export([o], name)


def dry_bush(name, size, seed):
    rnd = random.Random(seed)
    bm = bmesh.new()
    for k in range(16):
        a = rnd.uniform(0, 2 * math.pi); e = rnd.uniform(0.35, 1.1)
        tip = Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e))) * size
        mid = tip * 0.5 + Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0.3)) * size * 0.12
        tube(bm, [(0, 0, 0), tuple(mid), tuple(tip)], size * 0.03, size * 0.008, seg=5)
    tw = finish(name + "_twigs", bm, colour_fn=lambda co, n, lo, hi: lin((104, 78, 58)), wind_fn=lambda co, lo, hi: 0.2)
    clumps = [(tuple(Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(0.6, 1.0))) * size * 0.6), size * rnd.uniform(0.22, 0.3)) for _ in range(5)]
    core, lv = leafy_clumps(clumps, 0.1 * size, 30, seed, core_shrink=0.6)
    dark, midc, light = lin((86, 96, 44)), lin((126, 130, 62)), lin((168, 164, 86))
    leaves = finish(name + "_leaves", lv, colour_fn=foliage_colour(seed, dark=dark, mid=midc, light=light), wind_fn=lambda co, lo, hi: 0.4)
    bpy.data.objects.remove(bpy.data.objects.new("tmp", bpy.data.meshes.new("tmp")))
    core.free()
    export([tw, leaves], name)


# ───────────────────────── lake ─────────────────────────
def lily_pads(name, seed, count=5, flower_p=0.35, petal=(250, 236, 244), heart=(246, 186, 210), r_range=(0.12, 0.22), pad=((58, 110, 46), (96, 150, 64))):
    rnd = random.Random(seed)
    bm = bmesh.new(); fl = bmesh.new()
    for i in range(count):
        a = rnd.uniform(0, 2 * math.pi); d = rnd.uniform(0, 0.5) if i else 0
        c = Vector((math.cos(a) * d, math.sin(a) * d, 0.0))
        r = rnd.uniform(*r_range)
        notch = rnd.uniform(0, 2 * math.pi)
        centre = bm.verts.new(c + Vector((0, 0, 0.004)))
        ring = []
        for k in range(18):
            ang = notch + 0.35 + k / 17 * (2 * math.pi - 0.7)
            ring.append(bm.verts.new(c + Vector((math.cos(ang), math.sin(ang), 0)) * r))
        for k in range(17): bm.faces.new((centre, ring[k], ring[k + 1]))
        bm.faces.new((centre, ring[17], ring[0])) if False else None
        if rnd.random() < flower_p:
            blob(fl, tuple(c + Vector((0, 0, 0.03))), (0.04, 0.04, 0.025), 0.4, i, subdiv=1)
    pads = finish(name + "_pads", bm, colour_fn=lambda co, n, lo, hi: mix(lin(pad[0]), lin(pad[1]), 0.5 + 0.5 * noise.noise(co * 6)),
                  wind_fn=lambda co, lo, hi: 0.05)
    objs = [pads]
    if len(fl.verts):
        objs.append(finish(name + "_flowers", fl, colour_fn=lambda co, n, lo, hi: mix(lin(petal), lin(heart), max(0, -n.z + 0.3)),
                           wind_fn=lambda co, lo, hi: 0.05))
    else:
        fl.free()
    export(objs, name)


def cattails():
    """Lisa's Meshy cattails (2k triangles, light already): copied as they are, textures alongside."""
    d = os.path.join(PROJECT, "Art", "Source", "Meshy", "Cattails")
    fbx = next(f for f in os.listdir(d) if f.lower().endswith(".fbx"))
    reset()
    bpy.ops.import_scene.fbx(filepath=os.path.join(d, fbx))
    o = next(x for x in bpy.context.scene.objects if x.type == "MESH")
    me = o.data; me.transform(o.matrix_world); o.matrix_world = Matrix.Identity(4)
    zs = [v.co.z for v in me.vertices]; zmin, zmax = min(zs), max(zs)
    s = 1.6 / (zmax - zmin)                      # cattails ~1.6 m tall: taller than the beaver, by the water
    me.transform(Matrix.Scale(s, 4) @ Matrix.Translation((0, 0, -zmin)))
    ca = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    for v in me.vertices:
        ca.data[v.index].color = (1, 1, 1, min(1.0, (v.co.z / 1.6) ** 1.5))
    o.name = "cattails"
    export([o], "cattails")
    for f in os.listdir(d):
        if f.endswith("_texture.png"): shutil.copyfile(os.path.join(d, f), os.path.join(OUT, "cattails_albedo.png"))
        if f.endswith("_texture_normal.png"): shutil.copyfile(os.path.join(d, f), os.path.join(OUT, "cattails_normal.png"))


reset(); leaf_litter("litter_a", 1, [(214, 96, 34), (232, 150, 40), (196, 58, 30), (240, 186, 64), (150, 70, 36)])
reset(); leaf_litter("litter_b", 2, [(226, 120, 36), (248, 196, 70), (176, 52, 32), (200, 110, 40)], count=26, spread=0.38)
reset(); mushroom("mushroom_red", 3, (206, 40, 32), True)
reset(); mushroom("mushroom_brown", 5, (140, 86, 44), False, stem_h=0.07, cap_r=0.055)
reset(); acorns("acorns_a", 7)
reset(); acorns("acorns_b", 9, count=3)
reset(); snowy_bush("snowy_bush_a", 1.3, 11)
reset(); snowy_bush("snowy_bush_b", 1.0, 13)
reset(); snow_mound("snow_mound", 0.8, 15)
reset(); blossom_bush("blossom_bush_a", 1.2, 17)
reset(); blossom_bush("blossom_bush_b", 0.95, 19, petal=(255, 232, 240), petal2=(250, 200, 220))
reset(); petals("petals_a", 21)
reset(); petals("petals_b", 22, count=18, spread=0.35)
reset(); tulip("tulip_pink", (240, 140, 180), 23)
reset(); tulip("tulip_white", (250, 246, 236), 25, h=0.17)
reset(); acacia("acacia_a", 8.0, 27)
reset(); acacia("acacia_b", 6.5, 29)
reset(); savanna_grass("savanna_grass_a", 31)
reset(); savanna_grass("savanna_grass_b", 33, blades=10, h=0.5)
reset(); rock("rock_red_a", 0.5, 35)
reset(); rock("rock_red_b", 1.1, 37, c1=(132, 92, 72), c2=(180, 136, 106))
reset(); dry_bush("dry_bush", 0.9, 39)
reset(); lily_pads("lily_pads", 41)
reset(); lily_pads("lily_pads_b", 43, count=3, flower_p=0.8, petal=(252, 250, 240), heart=(250, 214, 90), r_range=(0.18, 0.3), pad=((46, 96, 40), (82, 132, 52)))
reset(); lily_pads("lily_pads_c", 45, count=7, flower_p=0.25, petal=(246, 150, 190), heart=(250, 220, 120), r_range=(0.08, 0.15), pad=((84, 124, 50), (128, 164, 74)))
cattails()
log("kit done")
