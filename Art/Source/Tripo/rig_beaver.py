# Rigs and animates Lisa's light Tripo beaver and exports it for the game.
#   blender --background --factory-startup --python Art/Source/Tripo/rig_beaver.py -- [--previews]
# Input : Art/Source/Tripo/Beaver/beaver_light.blend  (made by optimize_tripo.py)
# Output: Assets/_Project/Resources/Beaver/Beaver.fbx + beaver_albedo.png (A = smoothness) + beaver_normal.png
#         Art/Source/Tripo/Beaver/beaver_rigged.blend, previews in Docs/Screenshots/tripo_beaver/
# Bone names / clip names are the ones BeaverRig.cs expects (Idle, Walk, Run, Bite, Jump; lid.L/R for blinking).
import bpy, bmesh, sys, os, math
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT_DIR = os.path.join(PROJECT, "Assets", "_Project", "Resources", "Beaver")
OUT_FBX = os.path.join(OUT_DIR, "Beaver.fbx")
PREVIEWS = os.path.join(PROJECT, "Docs", "Screenshots", "tripo_beaver")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FPS = 30

bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, "Beaver", "beaver_light.blend"))
scene = bpy.context.scene
scene.render.fps = FPS
body = bpy.data.objects["beaver"]
mat = body.data.materials[0]
mat.name = "beaver_mat"
os.makedirs(OUT_DIR, exist_ok=True)


def log(*a): print("[rig_beaver]", *a, flush=True)


def select_only(objs, active):
    for o in scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = active


# ───────────────────────── textures for Unity ─────────────────────────
def img_of(kind):
    return [n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image and kind in n.image.name][0]

base, rough, nrm = img_of("basecolor"), img_of("roughness"), img_of("normal")
W = base.size[0]
px = np.array(base.pixels[:], dtype=np.float32).reshape(-1, 4)
rg = np.array(rough.pixels[:], dtype=np.float32).reshape(-1, 4)
px[:, 3] = np.clip(1.0 - rg[:, 0], 0, 1)          # URP Lit: smoothness from albedo alpha
alb = bpy.data.images.new("beaver_albedo", W, W, alpha=True)
alb.pixels[:] = px.ravel()
alb.filepath_raw = os.path.join(OUT_DIR, "beaver_albedo.png"); alb.file_format = "PNG"; alb.save()
import shutil
shutil.copyfile(bpy.path.abspath(nrm.filepath), os.path.join(OUT_DIR, "beaver_normal.png"))
base_px = np.array(base.pixels[:], dtype=np.float32).reshape(W, W, 4)
log("textures written")


def uv_colour_point(target):
    """UV of the body vertex nearest to a world point (to give small extra parts a solid texture colour)."""
    me = body.data
    best, bi = 1e9, 0
    for v in me.vertices:
        d = (v.co - target).length
        if d < best: best, bi = d, v.index
    for poly in me.polygons:
        for li, vi in zip(poly.loop_indices, poly.vertices):
            if vi == bi: return me.uv_layers[0].data[li].uv.copy()
    return Vector((0.5, 0.5))


# ───────────────────────── landmarks (measured with landmarks.py) ─────────────────────────
EYE = {"L": Vector((0.100, -0.296, 0.691)), "R": Vector((-0.101, -0.296, 0.691))}
# Blender front = −Y; +X = beaver's left side.

# ───────────────────────── eyelids (the Tripo eyes have none) ─────────────────────────
def make_lid(side):
    c = EYE[side]
    bm = bmesh.new(); bm.from_mesh(body.data)
    bm.faces.ensure_lookup_table()
    keep = [f for f in bm.faces if all((v.co - c).length < 0.041 for v in f.verts)]
    others = [f for f in bm.faces if f not in set(keep)]
    bmesh.ops.delete(bm, geom=others, context="FACES")
    for v in bm.verts: v.co += v.normal * 0.0025          # sits just over the eye
    me = bpy.data.meshes.new("Lid." + side); bm.to_mesh(me); bm.free()
    uv = uv_colour_point(c + Vector((0, 0.012, 0.055)))  # fur just above the eye
    for l in me.uv_layers[0].data: l.uv = uv
    ob = bpy.data.objects.new("Lid." + side, me); scene.collection.objects.link(ob)
    top = max(v.co.z for v in me.vertices)
    log("lid", side, "verts", len(me.vertices), "top", round(top, 3))
    return ob, top

lidL, topL = make_lid("L")
lidR, topR = make_lid("R")
select_only([lidL, lidR], lidL)
bpy.ops.object.join()
lids = lidL; lids.name = "Lids"; lids.data.name = "Lids"
for p in lids.data.polygons: p.use_smooth = True

# ───────────────────────── helper tuft (hidden on the main beaver) ─────────────────────────
def make_tuft():
    # a soft, rounded clay curl (not spikes): a few fused drops on top of the head, the last one curling forward
    bm = bmesh.new()
    blobs = [  # centre, radii (x, y, z)
        ((0.000, -0.185, 0.790), (0.046, 0.042, 0.030)),   # base, half sunk into the head
        ((0.000, -0.200, 0.822), (0.036, 0.033, 0.034)),   # body of the curl
        ((0.000, -0.232, 0.846), (0.027, 0.028, 0.024)),   # rounded tip, leaning forward
        ((0.000, -0.258, 0.840), (0.017, 0.017, 0.016)),   # the curl turning down
        ((0.026, -0.178, 0.808), (0.024, 0.024, 0.022)),   # soft side tufts
        ((-0.026, -0.178, 0.808), (0.024, 0.024, 0.022)),
    ]
    for c, r in blobs:
        res = bmesh.ops.create_uvsphere(bm, u_segments=24, v_segments=14, radius=1.0)
        bmesh.ops.scale(bm, vec=Vector(r), verts=res["verts"])
        bmesh.ops.translate(bm, vec=Vector(c), verts=res["verts"])
    me = bpy.data.meshes.new("Tuft"); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new("Tuft", me); scene.collection.objects.link(ob)
    select_only([ob], ob)
    rm = ob.modifiers.new("fuse", "REMESH"); rm.mode = "VOXEL"; rm.voxel_size = 0.0045
    bpy.ops.object.modifier_apply(modifier=rm.name)
    sm = ob.modifiers.new("soft", "SMOOTH"); sm.factor = 0.8; sm.iterations = 12
    bpy.ops.object.modifier_apply(modifier=sm.name)
    dec = ob.modifiers.new("dec", "DECIMATE"); dec.ratio = min(1.0, 700 / max(1, len(ob.data.polygons)))
    bpy.ops.object.modifier_apply(modifier=dec.name)
    me = ob.data
    me.uv_layers.new(name="UVMap")
    uv = uv_colour_point(Vector((0.150, -0.125, 0.728)))  # dark brown of the ears
    for l in me.uv_layers[0].data: l.uv = uv
    for p in me.polygons: p.use_smooth = True
    return ob

tuft = make_tuft()
for o in (lids, tuft):
    o.data.materials.clear(); o.data.materials.append(mat)

# ───────────────────────── limbs (measured) ─────────────────────────
def _limbs(x):
    return [  # name, head, tail, parent
        ("upperArm", (x * 0.190, -0.160, 0.470), (x * 0.215, -0.170, 0.355), "chest"),
        ("foreArm", (x * 0.215, -0.170, 0.355), (x * 0.125, -0.285, 0.325), "upperArm"),
        ("hand", (x * 0.125, -0.285, 0.325), (x * 0.070, -0.315, 0.290), "foreArm"),
        ("thigh", (x * 0.170, -0.090, 0.210), (x * 0.160, -0.110, 0.060), "hips"),
        ("foot", (x * 0.160, -0.110, 0.045), (x * 0.155, -0.240, 0.012), "thigh"),
    ]
LIMBS = {s: [(f"{n}.{s}", h, t, (f"{p}.{s}" if p not in ("chest", "hips") else p)) for n, h, t, p in _limbs(x)]
         for s, x in (("L", 1), ("R", -1))}
# capsule radii around each limb bone: full weight inside r_in, fading to none at r_out — so a limb moves its own
# clay and only a narrow seam where it is sculpted onto the body, never the belly behind it
LIMB_R = {"upperArm": (0.040, 0.062), "foreArm": (0.036, 0.056), "hand": (0.030, 0.046),
          "thigh": (0.055, 0.090), "foot": (0.030, 0.050)}

# ───────────────────────── armature ─────────────────────────
arm = bpy.data.armatures.new("BeaverRig")
rig = bpy.data.objects.new("BeaverRig", arm); scene.collection.objects.link(rig)
select_only([rig], rig)
bpy.ops.object.mode_set(mode="EDIT")
eb = arm.edit_bones


def bone(name, head, tail, parent=None, deform=True, roll=0.0):
    b = eb.new(name); b.head = head; b.tail = tail; b.roll = roll
    if parent: b.parent = eb[parent]
    b.use_deform = deform
    return b

bone("root", (0, 0, 0), (0, 0, 0.1), deform=False)
bone("hips", (0, -0.07, 0.13), (0, -0.09, 0.30), "root")
bone("spine", (0, -0.09, 0.30), (0, -0.12, 0.44), "hips")
bone("chest", (0, -0.12, 0.44), (0, -0.15, 0.54), "spine")
bone("head", (0, -0.15, 0.54), (0, -0.17, 0.80), "chest")
bone("jaw", (0, -0.27, 0.53), (0, -0.37, 0.47), "head")
for s, x in (("L", 1), ("R", -1)):
    bone(f"ear.{s}", (x * 0.135, -0.12, 0.70), (x * 0.16, -0.125, 0.765), "head")
    e = EYE[s]
    bone(f"lid.{s}", (e.x, e.y + 0.004, (topL if s == "L" else topR)), (e.x, e.y - 0.006, e.z - 0.04), "head", deform=False)
    # arm/leg joints measured on orthographic front/side views with a 2 cm grid: the arm hangs down the side
    # of the body to the elbow, the forearm lies across the belly to the dark hands
    for name, head, tail, parent in LIMBS[s]:
        bone(name, head, tail, parent)
bone("tail.1", (0, 0.06, 0.07), (0, 0.20, 0.06), "hips")
bone("tail.2", (0, 0.20, 0.06), (0, 0.37, 0.055), "tail.1")
bone("tail.3", (0, 0.37, 0.055), (0, 0.55, 0.06), "tail.2")
bpy.ops.object.mode_set(mode="OBJECT")

# ───────────────────────── skinning ─────────────────────────
# 1) torso / head / tail / ears / jaw: heat weights on a clean voxel proxy (limb bones switched off for this)
limb_bones = [n for s_ in "LR" for n, *_ in LIMBS[s_]]
for n in limb_bones: arm.bones[n].use_deform = False
proxy = body.copy(); proxy.data = body.data.copy(); proxy.name = "proxy"
scene.collection.objects.link(proxy)
rm = proxy.modifiers.new("vox", "REMESH"); rm.mode = "VOXEL"; rm.voxel_size = 0.007
select_only([proxy], proxy); bpy.ops.object.modifier_apply(modifier=rm.name)
select_only([proxy, rig], rig)
bpy.ops.object.parent_set(type="ARMATURE_AUTO")
log("proxy groups", len(proxy.vertex_groups), "verts", len(proxy.data.vertices))
for g in proxy.vertex_groups: body.vertex_groups.new(name=g.name)
dt = body.modifiers.new("wt", "DATA_TRANSFER")
dt.object = proxy; dt.use_vert_data = True; dt.data_types_verts = {"VGROUP_WEIGHTS"}
dt.vert_mapping = "POLYINTERP_NEAREST"
dt.layers_vgroup_select_src = "ALL"; dt.layers_vgroup_select_dst = "NAME"
select_only([body], body); bpy.ops.object.modifier_apply(modifier=dt.name)
bpy.ops.object.mode_set(mode="WEIGHT_PAINT")
bpy.ops.object.vertex_group_smooth(group_select_mode="ALL", factor=0.5, repeat=2)
bpy.ops.object.vertex_group_normalize_all(lock_active=False)
bpy.ops.object.mode_set(mode="OBJECT")
bpy.data.objects.remove(proxy, do_unlink=True)
for n in limb_bones: arm.bones[n].use_deform = True

# 2) limbs: capsule weights around the measured bones; the dark hands / feet move rigidly with their bone
def seg_dist(p, a, b):
    a = Vector(a); b = Vector(b); ab = b - a
    t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
    return (p - (a + ab * t)).length

def vert_colours(obj):
    me = obj.data; uvl = me.uv_layers[0].data; out = [None] * len(me.vertices)
    for poly in me.polygons:
        for li, vi in zip(poly.loop_indices, poly.vertices):
            if out[vi] is None:
                u, v = uvl[li].uv
                out[vi] = base_px[min(W - 1, max(0, int(v * W))), min(W - 1, max(0, int(u * W)))][:3]
    return out

cols = vert_colours(body)
groups = {g.name: g for g in body.vertex_groups}
for n in limb_bones:
    if n not in groups: groups[n] = body.vertex_groups.new(name=n)
moved = 0
for v in body.data.vertices:
    side = "L" if v.co.x > 0 else "R"
    p = v.co
    c = cols[v.index]
    dark = (0.3 * c[0] + 0.59 * c[1] + 0.11 * c[2]) < 0.16
    ws = {}
    for n, h, t, _ in LIMBS[side]:
        r_in, r_out = LIMB_R[n.split(".")[0]]
        d = seg_dist(p, h, t)
        k = 1.0 - max(0.0, min(1.0, (d - r_in) / (r_out - r_in)))
        k = k * k * (3 - 2 * k)
        if k > 0: ws[n] = k
    # dark paws: all on the hand / foot bone (no smeared fingers)
    if dark and p.z > 0.24 and p.z < 0.36 and abs(p.x) < 0.16 and p.y < -0.25: ws = {f"hand.{side}": 1.0}
    if dark and p.z < 0.05 and p.y < -0.02: ws = {f"foot.{side}": 1.0}
    if not ws: continue
    total = min(1.0, max(ws.values()))
    ssum = sum(ws.values())
    keep = 1.0 - total
    for g in v.groups:
        gname = body.vertex_groups[g.group].name
        if gname not in limb_bones: g.weight *= keep
    for n, k in ws.items(): groups[n].add([v.index], total * k / ssum, "REPLACE")
    moved += 1
select_only([body], body)
bpy.ops.object.vertex_group_normalize_all(lock_active=False)
log("limb-weighted verts", moved)

# 3) the belly right behind the hands was baked with the hands' dark colour (it was hidden by them in the
#    original). Now the paws lift off the belly, so repaint that hidden patch in the surrounding fur colour.
hand_g = {groups["hand.L"].index, groups["hand.R"].index, groups["foreArm.L"].index, groups["foreArm.R"].index}
def limb_w(v): return sum(g.weight for g in v.groups if g.group in hand_g)
me = body.data
hidden = set()
for v in me.vertices:
    c = cols[v.index]; p = v.co
    lum = 0.3 * c[0] + 0.59 * c[1] + 0.11 * c[2]
    near_hand = (Vector((abs(p.x), p.y, p.z)) - Vector((0.088, -0.298, 0.302))).length < 0.08
    if lum < 0.24 and near_hand and limb_w(v) < 0.5: hidden.add(v.index)
if hidden:
    ring = [v.index for v in me.vertices
            if v.index not in hidden and limb_w(v) < 0.2 and abs(v.co.x) < 0.2 and 0.18 < v.co.z < 0.42 and v.co.y < -0.15
            and (0.3 * cols[v.index][0] + 0.59 * cols[v.index][1] + 0.11 * cols[v.index][2]) >= 0.26]
    fur = np.median(np.array([cols[i] for i in ring]), axis=0)
    uvl = me.uv_layers[0].data
    mask = np.zeros((W, W), dtype=bool)
    for poly in me.polygons:
        if not any(vi in hidden for vi in poly.vertices): continue
        uv = np.array([uvl[li].uv[:] for li in poly.loop_indices]) * W
        x0, y0 = np.floor(uv.min(0)).astype(int) - 2; x1, y1 = np.ceil(uv.max(0)).astype(int) + 2
        xs, ys = np.meshgrid(np.arange(max(0, x0), min(W, x1)), np.arange(max(0, y0), min(W, y1)))
        pts = np.stack([xs.ravel() + 0.5, ys.ravel() + 0.5], 1)
        inside = np.zeros(len(pts), dtype=bool)
        for i in range(1, len(uv) - 1):                 # fan triangles, 2 px tolerance
            a, b, c = uv[0], uv[i], uv[i + 1]
            def edge(p0, p1): return (p1[0] - p0[0]) * (pts[:, 1] - p0[1]) - (p1[1] - p0[1]) * (pts[:, 0] - p0[0])
            e0, e1, e2 = edge(a, b), edge(b, c), edge(c, a)
            area = abs(edge(a, b)[0] if False else (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]))
            tol = 2.0 * max(1e-6, max(np.linalg.norm(b - a), np.linalg.norm(c - b), np.linalg.norm(a - c)))
            inside |= ((e0 >= -tol) & (e1 >= -tol) & (e2 >= -tol)) | ((e0 <= tol) & (e1 <= tol) & (e2 <= tol))
        mask[ys.ravel()[inside], xs.ravel()[inside]] = True
    # keep the clay variation: fur colour × the patch's own relative brightness, softly
    lum = base_px[..., :3].mean(-1)
    shade = np.clip(lum / max(1e-4, lum[mask].mean()), 0.85, 1.15)
    for ch in range(3): base_px[..., ch][mask] = (fur[ch] * shade[mask])
    px2 = base_px.reshape(-1, 4).copy()
    px2[:, 3] = px.reshape(-1, 4)[:, 3]
    alb.pixels[:] = px2.ravel(); alb.save()
    log("repainted hidden belly patch: verts", len(hidden), "pixels", int(mask.sum()), "fur", np.round(fur, 3))

def rigid(obj, group_by_vertex):
    for v in obj.data.vertices:
        g = group_by_vertex(v)
        vg = obj.vertex_groups.get(g) or obj.vertex_groups.new(name=g)
        vg.add([v.index], 1.0, "REPLACE")

rigid(lids, lambda v: "lid.L" if v.co.x > 0 else "lid.R")
rigid(tuft, lambda v: "head")
for o in (body, lids, tuft):
    m = o.modifiers.new("Armature", "ARMATURE"); m.object = rig
    o.parent = rig
for n in ("lid.L", "lid.R"): arm.bones[n].use_deform = True
body.name = "Beaver"; body.data.name = "Beaver"

# ───────────────────────── animations ─────────────────────────
pb = rig.pose.bones
for b in pb: b.rotation_mode = "XYZ"
rig.animation_data_create()


def clear_pose():
    for b in pb:
        b.location = (0, 0, 0); b.rotation_euler = (0, 0, 0); b.scale = (1, 1, 1)
    for s in "LR": pb[f"lid.{s}"].scale = (1, 0.02, 1)   # lids open (Unity drives the blink)


def key_all(frame):
    for b in pb:
        b.keyframe_insert("location", frame=frame)
        b.keyframe_insert("rotation_euler", frame=frame)
        b.keyframe_insert("scale", frame=frame)


def R(x=0, y=0, z=0): return (math.radians(x), math.radians(y), math.radians(z))
def smooth(a, b, x):
    x = max(0.0, min(1.0, (x - a) / (b - a))); return x * x * (3 - 2 * x)
TAU = 2 * math.pi


def make_action(name, frames, pose):
    act = bpy.data.actions.new(name); act.use_fake_user = True
    rig.animation_data.action = act
    for f in range(frames + 1):
        clear_pose(); pose(f / frames); key_all(f)
    act.frame_range = (0, frames)
    return act


# +X on hips/spine/chest/head = lean forward; thigh +X swings the foot back; upperArm +X swings the arm back.
def idle(t):
    s = math.sin(t * TAU)
    pb["chest"].scale = (1 + 0.03 * s, 1 + 0.015 * s, 1 + 0.03 * s)          # breathing
    pb["spine"].scale = (1 + 0.015 * s, 1, 1 + 0.015 * s)
    pb["spine"].rotation_euler = R(1.2 * s)
    look = math.sin(t * TAU + 0.6)
    pb["head"].rotation_euler = R(-1.2 * s + 2 * math.sin(t * TAU * 2), 7 * look, 2.5 * math.sin(t * TAU + 1))
    pb["tail.1"].rotation_euler = R(0, 0, 3 * math.sin(t * TAU + 0.5))
    pb["tail.2"].rotation_euler = R(1.5 * math.sin(t * TAU * 2), 0, 4 * math.sin(t * TAU + 1.2))
    pb["tail.3"].rotation_euler = R(2 * math.sin(t * TAU * 2 + 0.7), 0, 4 * math.sin(t * TAU + 1.8))
    for side, sx in (("L", 1), ("R", -1)):
        fidget = math.exp(-((t - (0.30 if sx > 0 else 0.36)) * 14) ** 2)
        pb[f"foreArm.{side}"].rotation_euler = R(2.5 * s - 10 * fidget)
        pb[f"hand.{side}"].rotation_euler = R(-12 * fidget)
        twitch = math.exp(-((t - (0.62 if sx > 0 else 0.70)) * 30) ** 2)
        pb[f"ear.{side}"].rotation_euler = R(16 * twitch)


def walk(t, run=False):
    # short legs, heavy body: the body rolls over each step (waddle), head counters it, arms barely swing
    p = t * TAU
    amp = 30 if run else 22
    lean = 13 if run else 4
    bob = 0.032 if run else 0.016
    pb["hips"].location = (0, abs(math.sin(p)) * bob - (0.012 if run else 0.0), 0)
    pb["hips"].rotation_euler = R(lean * 0.5 + (3 if run else 1.5) * math.sin(2 * p), 6 * math.sin(p), (7 if run else 10) * math.sin(p))
    pb["spine"].rotation_euler = R(lean * 0.6, -3 * math.sin(p), -4 * math.sin(p + 0.3))
    pb["chest"].rotation_euler = R(1.5 * math.sin(2 * p + 0.4), -2 * math.sin(p), -3 * math.sin(p + 0.5))
    pb["head"].rotation_euler = R(-lean * 0.8 + 2.5 * math.sin(2 * p + 0.9), 2 * math.sin(p), -3 * math.sin(p + 0.8))
    for side, sx in (("L", 1), ("R", -1)):
        ph = p if sx > 0 else p + math.pi
        pb[f"thigh.{side}"].rotation_euler = R(-amp * math.sin(ph) - lean * 0.6, 0, sx * 4 * max(0, math.sin(ph + 1.2)))
        lift = max(0.0, math.sin(ph + 0.9))
        pb[f"foot.{side}"].rotation_euler = R(amp * 0.45 * math.sin(ph) - 22 * lift)
        pb[f"upperArm.{side}"].rotation_euler = R((20 if run else 9) * math.sin(ph + math.pi) - (12 if run else 0), 0, sx * -4)
        pb[f"foreArm.{side}"].rotation_euler = R((-14 if run else -5) + 4 * math.sin(ph + 2.4))
        pb[f"ear.{side}"].rotation_euler = R(5 * math.sin(2 * p + 1.0))
    pb["tail.1"].rotation_euler = R(-5 if run else -1, 0, 9 * math.sin(p + 1.2))
    pb["tail.2"].rotation_euler = R(3 * math.sin(2 * p + 0.5), 0, 8 * math.sin(p + 1.8))
    pb["tail.3"].rotation_euler = R(5 * math.sin(2 * p + 1.0), 0, 8 * math.sin(p + 2.4))


def bite(t):
    # 1 s: lean in and grab the trunk (0–0.4), open (0.28–0.45), CHOMP exactly at 0.5, chew and settle back
    lean = smooth(0.0, 0.42, t) * (1 - smooth(0.72, 1.0, t))
    opened = smooth(0.28, 0.44, t) * (1 - smooth(0.46, 0.52, t))
    chew = smooth(0.5, 0.56, t) * (1 - smooth(0.6, 0.7, t))
    pb["hips"].rotation_euler = R(7 * lean)
    pb["spine"].rotation_euler = R(14 * lean)
    pb["chest"].rotation_euler = R(10 * lean)
    # the body leans in, the head stays level so the teeth meet the trunk face-first
    pb["head"].rotation_euler = R(-12 * lean + 7 * opened - 4 * chew, 0, 3 * chew)
    pb["jaw"].rotation_euler = R(14 * opened + 5 * chew)   # small: the big front teeth stay in sight
    for side, sx in (("L", 1), ("R", -1)):
        pb[f"upperArm.{side}"].rotation_euler = R(-40 * lean, 0, sx * -8 * lean)
        pb[f"foreArm.{side}"].rotation_euler = R(-25 * lean)
        pb[f"hand.{side}"].rotation_euler = R(-15 * lean + 10 * chew)
        pb[f"ear.{side}"].rotation_euler = R(-12 * opened)
    pb["tail.1"].rotation_euler = R(-8 * lean)
    pb["tail.3"].rotation_euler = R(9 * lean + 6 * chew)


def jump(t):
    crouch = smooth(0.0, 0.12, t) * (1 - smooth(0.12, 0.25, t)) + smooth(0.82, 0.92, t) * (1 - smooth(0.92, 1.0, t))
    air = smooth(0.15, 0.3, t) * (1 - smooth(0.75, 0.9, t))
    pb["hips"].location = (0, -0.045 * crouch, 0)
    pb["spine"].rotation_euler = R(9 * crouch - 6 * air)
    pb["head"].rotation_euler = R(-8 * air + 6 * crouch)
    for side, sx in (("L", 1), ("R", -1)):
        pb[f"thigh.{side}"].rotation_euler = R(-22 * crouch - 16 * air)
        pb[f"foot.{side}"].rotation_euler = R(20 * crouch + 28 * air)
        pb[f"upperArm.{side}"].rotation_euler = R(-22 * air + 6 * crouch, 0, sx * -10 * air)
        pb[f"foreArm.{side}"].rotation_euler = R(-22 * air)
        pb[f"hand.{side}"].rotation_euler = R(-10 * air)
        pb[f"ear.{side}"].rotation_euler = R(22 * air)
    pb["tail.1"].rotation_euler = R(16 * air - 8 * crouch)
    pb["tail.2"].rotation_euler = R(10 * air)
    pb["tail.3"].rotation_euler = R(9 * air)


actions = [
    make_action("Idle", 90, idle),
    make_action("Walk", 30, lambda t: walk(t, False)),
    make_action("Run", 18, lambda t: walk(t, True)),
    make_action("Bite", 30, bite),
    make_action("Jump", 18, jump),
]
rig.animation_data.action = actions[0]
scene.frame_start, scene.frame_end = 0, 90

tris = sum(len(p.vertices) - 2 for p in body.data.polygons)
log("triangles body", tris, "lids", sum(len(p.vertices) - 2 for p in lids.data.polygons),
    "tuft", sum(len(p.vertices) - 2 for p in tuft.data.polygons))

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Beaver", "beaver_rigged.blend"))
select_only([rig, body, lids, tuft], rig)
bpy.ops.export_scene.fbx(
    filepath=OUT_FBX, use_selection=True, object_types={"ARMATURE", "MESH"},
    apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
    add_leaf_bones=False, use_armature_deform_only=False, primary_bone_axis="Y", secondary_bone_axis="X",
    mesh_smooth_type="FACE", use_mesh_modifiers=False, path_mode="STRIP", embed_textures=False,
    bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
)
log("exported", OUT_FBX)

# ───────────────────────── previews ─────────────────────────
if "--previews" in ARGS:
    os.makedirs(PREVIEWS, exist_ok=True)
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 900, 900
    scene.view_settings.view_transform = "Standard"
    w = bpy.data.worlds.new("W"); scene.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.32, 0.36, 0.42, 1)
    w.node_tree.nodes["Background"].inputs[1].default_value = 0.9
    for name, rot, en in (("key", (50, 0, -35), 3.2), ("fill", (60, 0, 150), 1.2)):
        l = bpy.data.lights.new(name, "SUN"); l.energy = en
        lo = bpy.data.objects.new(name, l); lo.rotation_euler = [math.radians(a) for a in rot]
        scene.collection.objects.link(lo)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); cam.data.lens = 60
    scene.collection.objects.link(cam); scene.camera = cam
    tuft.hide_render = True

    def shoot(name, yaw, frame=0, action="Idle", dist=2.4, height=0.45, target_z=0.42):
        rig.animation_data.action = bpy.data.actions[action]
        scene.frame_set(frame)
        a = math.radians(yaw)
        target = Vector((0, -0.02, target_z))
        cam.location = target + Vector((math.sin(a) * dist, -math.cos(a) * dist, height))
        cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEWS, name)
        bpy.ops.render.render(write_still=True)

    shoot("01_idle_front.png", 0)
    shoot("02_idle_threequarter.png", -35)
    for f in (0, 8, 15, 23):
        shoot(f"03_walk_{f:02d}.png", -60, f, "Walk")
    for f in (0, 5, 9, 14):
        shoot(f"04_run_{f:02d}.png", -60, f, "Run")
    for f in (0, 12, 15, 20):
        shoot(f"05_bite_{f:02d}.png", -80, f, "Bite")
    shoot("06_jump_air.png", -60, 9, "Jump")
    rig.animation_data.action = bpy.data.actions["Idle"]
    for s in "LR": pb[f"lid.{s}"].scale = (1, 1, 1)
    # a blink: lids closed (key them so frame_set keeps the pose)
    for s in "LR": pb[f"lid.{s}"].keyframe_insert("scale", frame=200)
    scene.frame_set(200)
    shoot("07_blink_closed.png", -20, 200, "Idle", dist=1.3, height=0.25, target_z=0.62)
    tuft.hide_render = False
    shoot("08_helper_tuft.png", -35, 0, "Idle")
    log("previews in", PREVIEWS)
