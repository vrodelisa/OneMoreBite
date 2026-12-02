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
    bm = bmesh.new()
    top = Vector((0.0, -0.19, 0.79))
    for i, (ang, tilt, length) in enumerate(((-30, 16, 0.10), (0, 4, 0.12), (28, -12, 0.095))):
        m = Matrix.Translation(top + Vector((math.sin(math.radians(ang)) * 0.035, 0.012 * i, -0.02))) @ \
            Euler((math.radians(-25 + tilt), math.radians(ang * 0.9), 0)).to_matrix().to_4x4()
        r = bmesh.ops.create_cone(bm, cap_ends=True, segments=12, radius1=0.028, radius2=0.003, depth=length)
        bmesh.ops.translate(bm, verts=r["verts"], vec=Vector((0, 0, length / 2)))
        bmesh.ops.transform(bm, matrix=m, verts=r["verts"])
    me = bpy.data.meshes.new("Tuft"); bm.to_mesh(me); bm.free()
    me.uv_layers.new(name="UVMap")
    uv = uv_colour_point(Vector((0.150, -0.125, 0.728)))  # dark brown of the ears
    for l in me.uv_layers[0].data: l.uv = uv
    for p in me.polygons: p.use_smooth = True
    ob = bpy.data.objects.new("Tuft", me); scene.collection.objects.link(ob)
    return ob

tuft = make_tuft()
for o in (lids, tuft):
    o.data.materials.clear(); o.data.materials.append(mat)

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
    bone(f"upperArm.{s}", (x * 0.175, -0.20, 0.45), (x * 0.17, -0.27, 0.355), "chest")
    bone(f"foreArm.{s}", (x * 0.17, -0.27, 0.355), (x * 0.115, -0.30, 0.31), f"upperArm.{s}")
    bone(f"hand.{s}", (x * 0.115, -0.30, 0.31), (x * 0.08, -0.315, 0.275), f"foreArm.{s}")
    bone(f"thigh.{s}", (x * 0.15, -0.10, 0.20), (x * 0.155, -0.12, 0.055), "hips")
    bone(f"foot.{s}", (x * 0.155, -0.11, 0.035), (x * 0.155, -0.24, 0.012), f"thigh.{s}")
bone("tail.1", (0, 0.06, 0.07), (0, 0.20, 0.06), "hips")
bone("tail.2", (0, 0.20, 0.06), (0, 0.37, 0.055), "tail.1")
bone("tail.3", (0, 0.37, 0.055), (0, 0.55, 0.06), "tail.2")
bpy.ops.object.mode_set(mode="OBJECT")

# ───────────────────────── skinning ─────────────────────────
# heat weights need a clean closed surface → solve on a voxel proxy, then copy to the real mesh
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
        pb[f"thigh.{side}"].rotation_euler = R(-30 * crouch - 22 * air)
        pb[f"foot.{side}"].rotation_euler = R(25 * crouch + 30 * air)
        pb[f"upperArm.{side}"].rotation_euler = R(-50 * air + 10 * crouch, 0, sx * -22 * air)
        pb[f"foreArm.{side}"].rotation_euler = R(-18 * air)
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
