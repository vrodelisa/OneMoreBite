# Rigs and animates Lisa's light Tripo woodpecker and exports it for the game.
#   blender --background --factory-startup --python Art/Source/Tripo/rig_woodpecker.py -- [--previews]
# Input : Art/Source/Tripo/Woodpecker/woodpecker_light.blend (made by optimize_tripo.py)
# Output: Assets/_Project/Resources/Woodpecker/Woodpecker.fbx + woodpecker_albedo.png (A = smoothness) + woodpecker_normal.png
# The folded wings are sculpted into the body, so they are lifted off as their own pieces (same geometry, same
# feather pattern) and hinged at the shoulder; the body underneath gets plain black plumage.
# Clips: Fly (flap loop), Land, Peck (1/3 s loop, beak strike at frame 0), TakeOff.
import bpy, bmesh, sys, os, math, shutil
import numpy as np
from mathutils import Vector, Matrix, Euler, Quaternion

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT_DIR = os.path.join(PROJECT, "Assets", "_Project", "Resources", "Woodpecker")
OUT_FBX = os.path.join(OUT_DIR, "Woodpecker.fbx")
PREVIEWS = os.path.join(PROJECT, "Docs", "Screenshots", "tripo_woodpecker")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []

bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, "Woodpecker", "woodpecker_light.blend"))
scene = bpy.context.scene
scene.render.fps = 30
body = bpy.data.objects["woodpecker"]
mat = body.data.materials[0]; mat.name = "woodpecker_mat"
os.makedirs(OUT_DIR, exist_ok=True)


def log(*a): print("[rig_woodpecker]", *a, flush=True)


def select_only(objs, active):
    for o in scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = active


# ───────────────────────── textures ─────────────────────────
def img_of(kind):
    return [n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image and kind in n.image.name][0]

base, rough, nrm = img_of("basecolor"), img_of("roughness"), img_of("normal")
W = base.size[0]
px = np.array(base.pixels[:], dtype=np.float32).reshape(-1, 4)
rg = np.array(rough.pixels[:], dtype=np.float32).reshape(-1, 4)
px[:, 3] = np.clip(1.0 - rg[:, 0], 0, 1)
alb = bpy.data.images.new("woodpecker_albedo", W, W, alpha=True); alb.pixels[:] = px.ravel()
alb.filepath_raw = os.path.join(OUT_DIR, "woodpecker_albedo.png"); alb.file_format = "PNG"; alb.save()
shutil.copyfile(bpy.path.abspath(nrm.filepath), os.path.join(OUT_DIR, "woodpecker_normal.png"))


def uv_near(target):
    me = body.data
    bi = min(range(len(me.vertices)), key=lambda i: (me.vertices[i].co - target).length)
    for poly in me.polygons:
        for li, vi in zip(poly.loop_indices, poly.vertices):
            if vi == bi: return me.uv_layers[0].data[li].uv.copy()

# ───────────────────────── lift the folded wings off the body ─────────────────────────
# wing outline in the side view (y, z), measured on an orthographic render with a 2 cm grid
WING_POLY = [(-0.108, 0.202), (-0.062, 0.204), (-0.032, 0.140), (-0.004, 0.090), (-0.010, 0.046),
             (-0.040, 0.050), (-0.075, 0.072), (-0.106, 0.105), (-0.119, 0.140), (-0.117, 0.170)]


def inside(y, z):
    c = False
    n = len(WING_POLY)
    for i in range(n):
        y1, z1 = WING_POLY[i]; y2, z2 = WING_POLY[(i + 1) % n]
        if (z1 > z) != (z2 > z) and y < (y2 - y1) * (z - z1) / (z2 - z1) + y1: c = not c
    return c


def wing_faces(bm, s):
    return [f for f in bm.faces
            if s * f.calc_center_median().x > 0.03 and s * f.normal.x > 0.15
            and inside(f.calc_center_median().y, f.calc_center_median().z)]


black_uv = uv_near(Vector((0.0, 0.0, 0.17)))       # plain black back plumage
wings = []
for side, s in (("L", 1), ("R", -1)):
    bm = bmesh.new(); bm.from_mesh(body.data); bm.faces.ensure_lookup_table()
    keep = set(wing_faces(bm, s))
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f not in keep], context="FACES")
    # keep the one connected wing piece (drops stray faces picked up at the outline)
    bm.faces.ensure_lookup_table()
    seen, islands = set(), []
    for f0 in bm.faces:
        if f0 in seen: continue
        stack, isl = [f0], []
        seen.add(f0)
        while stack:
            f = stack.pop(); isl.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g not in seen: seen.add(g); stack.append(g)
        islands.append(isl)
    islands.sort(key=len, reverse=True)
    bmesh.ops.delete(bm, geom=[f for isl in islands[1:] for f in isl], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    for v in bm.verts: v.co += v.normal * 0.0015
    me = bpy.data.meshes.new("Wing." + side); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new("Wing." + side, me); scene.collection.objects.link(ob)
    sol = ob.modifiers.new("thick", "SOLIDIFY"); sol.thickness = 0.005; sol.offset = -1; sol.use_rim = True
    select_only([ob], ob); bpy.ops.object.modifier_apply(modifier=sol.name)
    for p in me.polygons: p.use_smooth = True
    wings.append(ob)
    log("wing", side, "faces", len(keep))
# the body under the wings becomes plain black (seen only while the wings are open)
bm = bmesh.new(); bm.from_mesh(body.data); bm.faces.ensure_lookup_table()
uvl = bm.loops.layers.uv.active
for s in (1, -1):
    for f in wing_faces(bm, s):
        for l in f.loops: l[uvl].uv = black_uv
bm.to_mesh(body.data); bm.free()

# ───────────────────────── armature ─────────────────────────
arm = bpy.data.armatures.new("WoodpeckerRig")
rig = bpy.data.objects.new("WoodpeckerRig", arm); scene.collection.objects.link(rig)
select_only([rig], rig)
bpy.ops.object.mode_set(mode="EDIT")
eb = arm.edit_bones


def bone(name, head, tail, parent=None, deform=True, roll=0.0):
    b = eb.new(name); b.head = head; b.tail = tail; b.roll = roll
    if parent: b.parent = eb[parent]
    b.use_deform = deform
    return b

bone("root", (0, 0, 0), (0, 0, 0.04), deform=False)
bone("body", (0, -0.05, 0.07), (0, -0.075, 0.20), "root")
bone("neck", (0, -0.075, 0.20), (0, -0.08, 0.245), "body")
bone("head", (0, -0.08, 0.245), (0, -0.07, 0.32), "neck")
bone("beakTip", (0, -0.241, 0.2125), (0, -0.26, 0.21), "head", deform=False)
bone("crest", (0, -0.03, 0.30), (0, 0.03, 0.34), "head")
bone("tail.1", (0, -0.04, 0.085), (0, 0.01, 0.05), "body")
bone("tail.2", (0, 0.01, 0.05), (0, 0.065, 0.005), "tail.1")
for s, x in (("L", 1), ("R", -1)):
    bone(f"thigh.{s}", (x * 0.025, -0.06, 0.085), (x * 0.025, -0.075, 0.04), "body")
    bone(f"foot.{s}", (x * 0.025, -0.075, 0.04), (x * 0.025, -0.12, 0.01), f"thigh.{s}")
    bone(f"wing.{s}", (x * 0.050, -0.095, 0.185), (x * 0.060, -0.055, 0.125), "body", deform=False)
    bone(f"wingTip.{s}", (x * 0.060, -0.055, 0.125), (x * 0.055, -0.015, 0.060), f"wing.{s}", deform=False)
bpy.ops.object.mode_set(mode="OBJECT")

# ───────────────────────── skinning ─────────────────────────
proxy = body.copy(); proxy.data = body.data.copy(); proxy.name = "proxy"; scene.collection.objects.link(proxy)
rm = proxy.modifiers.new("vox", "REMESH"); rm.mode = "VOXEL"; rm.voxel_size = 0.0035
select_only([proxy], proxy); bpy.ops.object.modifier_apply(modifier=rm.name)
select_only([proxy, rig], rig)
bpy.ops.object.parent_set(type="ARMATURE_AUTO")
for g in proxy.vertex_groups: body.vertex_groups.new(name=g.name)
dt = body.modifiers.new("wt", "DATA_TRANSFER"); dt.object = proxy
dt.use_vert_data = True; dt.data_types_verts = {"VGROUP_WEIGHTS"}; dt.vert_mapping = "POLYINTERP_NEAREST"
dt.layers_vgroup_select_src = "ALL"; dt.layers_vgroup_select_dst = "NAME"
select_only([body], body); bpy.ops.object.modifier_apply(modifier=dt.name)
bpy.ops.object.mode_set(mode="WEIGHT_PAINT")
bpy.ops.object.vertex_group_smooth(group_select_mode="ALL", factor=0.5, repeat=2)
bpy.ops.object.vertex_group_normalize_all(lock_active=False)
bpy.ops.object.mode_set(mode="OBJECT")
bpy.data.objects.remove(proxy, do_unlink=True)
# the body under the folded wings moves only with the body bone (like the rigid wings on top of it),
# so leg / tail motion never pulls the plumage out from under the wing pattern
gbody = body.vertex_groups["body"]
for v in body.data.vertices:
    if abs(v.co.x) > 0.022 and inside(v.co.y, v.co.z):
        for g in list(v.groups):
            body.vertex_groups[g.group].remove([v.index])
        gbody.add([v.index], 1.0, "REPLACE")

for ob, s in zip(wings, ("L", "R")):
    a = Vector(arm.bones[f"wing.{s}"].head_local); b = Vector(arm.bones[f"wingTip.{s}"].tail_local)
    g1 = ob.vertex_groups.new(name=f"wing.{s}"); g2 = ob.vertex_groups.new(name=f"wingTip.{s}")
    for v in ob.data.vertices:
        t = (v.co - a).dot(b - a) / (b - a).length_squared
        k = max(0.0, min(1.0, (t - 0.42) / 0.2))
        g1.add([v.index], 1 - k, "REPLACE"); g2.add([v.index], k, "REPLACE")
for s in "LR":
    arm.bones[f"wing.{s}"].use_deform = True; arm.bones[f"wingTip.{s}"].use_deform = True
select_only([body] + wings, body)
bpy.ops.object.join()
bird = body; bird.name = "Woodpecker"; bird.data.name = "Woodpecker"
m = bird.modifiers.new("Armature", "ARMATURE"); m.object = rig
bird.parent = rig

# ───────────────────────── animation helpers ─────────────────────────
pb = rig.pose.bones
for b in pb: b.rotation_mode = "QUATERNION"
rig.animation_data_create()
REST = {b.name: b.matrix_local.copy() for b in arm.bones}


def R(x=0, y=0, z=0): return Euler((math.radians(x), math.radians(y), math.radians(z))).to_quaternion()
def smooth(a, b, x):
    x = max(0.0, min(1.0, (x - a) / (b - a))); return x * x * (3 - 2 * x)
def lerp(a, b, k): return a + (b - a) * k
TAU = 2 * math.pi


def wing_frame(s):
    """Rest-space frame of the folded wing: length dir, outward normal, chord."""
    d0 = (Vector(arm.bones[f"wingTip.{s}"].tail_local) - Vector(arm.bones[f"wing.{s}"].head_local)).normalized()
    n0 = Vector((1 if s == "L" else -1, 0, 0)); n0 = (n0 - d0 * n0.dot(d0)).normalized()
    return d0, n0, n0.cross(d0)

FRAMES = {s: wing_frame(s) for s in "LR"}


def wing_pose(s, open_k, flap, lag, sweep=0.25):
    """open_k 0 = folded (rest), 1 = spread sideways; flap > 0 = wing up (degrees); lag bends the outer half."""
    sg = 1 if s == "L" else -1
    d0, n0, c0 = FRAMES[s]
    f = math.radians(flap)
    d1 = Vector((sg * math.cos(f), sweep, math.sin(f))).normalized()
    n1 = Vector((-sg * math.sin(f), 0, math.cos(f)))
    n1 = (n1 - d1 * n1.dot(d1)).normalized()
    c1 = n1.cross(d1)
    # d1/n1 are world-like directions (x side, +y back, z up); undo the body's own tilt so a pitched-forward
    # flying body still beats its wings up and down, not forward and back
    P3 = (pb["body"].matrix @ REST["body"].inverted()).to_3x3().normalized()
    Rm = P3.inverted() @ Matrix((d1, n1, c1)).transposed() @ Matrix((d0, n0, c0))
    q = Quaternion().slerp(Rm.to_quaternion(), open_k)
    head = Vector(arm.bones[f"wing.{s}"].head_local)
    # the spread wing reads a bit longer than the tucked one (feathers fan out)
    k = 1.0 + 0.3 * open_k
    S = Matrix.Identity(3) + (k - 1.0) * Matrix(((d0.x * d0.x, d0.x * d0.y, d0.x * d0.z),
                                                  (d0.y * d0.x, d0.y * d0.y, d0.y * d0.z),
                                                  (d0.z * d0.x, d0.z * d0.y, d0.z * d0.z)))
    Mw = Matrix.Translation(head) @ (q.to_matrix() @ S).to_4x4() @ Matrix.Translation(-head) @ REST[f"wing.{s}"]
    P = pb["body"].matrix @ REST["body"].inverted()
    pb[f"wing.{s}"].matrix = P @ Mw
    bpy.context.view_layer.update()
    th = Vector(arm.bones[f"wingTip.{s}"].head_local)
    bend = Quaternion(c0, math.radians(lag) * sg)
    Mt = Matrix.Translation(th) @ bend.to_matrix().to_4x4() @ Matrix.Translation(-th) @ REST[f"wingTip.{s}"]
    pb[f"wingTip.{s}"].matrix = pb[f"wing.{s}"].matrix @ REST[f"wing.{s}"].inverted() @ Mt
    bpy.context.view_layer.update()


def clear_pose():
    for b in pb:
        b.location = (0, 0, 0); b.rotation_quaternion = (1, 0, 0, 0); b.scale = (1, 1, 1)


def key_all(frame):
    for b in pb:
        b.keyframe_insert("location", frame=frame)
        b.keyframe_insert("rotation_quaternion", frame=frame)
        b.keyframe_insert("scale", frame=frame)


def make_action(name, frames, pose):
    act = bpy.data.actions.new(name); act.use_fake_user = True
    rig.animation_data.action = act
    for f in range(frames + 1):
        clear_pose(); bpy.context.view_layer.update()
        pose(f / frames, f)
        key_all(f)
    act.frame_range = (0, frames)
    return act


def body_pose(pitch, head, legs_tuck, tail, crest=0.0, neck=0.0, legs_reach=0.0, foot_grip=0.0):
    # +X on body/neck/head = lean forward; thigh +X swings the foot back
    pb["body"].rotation_quaternion = R(pitch)
    pb["neck"].rotation_quaternion = R(neck)
    pb["head"].rotation_quaternion = R(head)
    pb["crest"].rotation_quaternion = R(crest)
    pb["tail.1"].rotation_quaternion = R(tail)
    pb["tail.2"].rotation_quaternion = R(tail * 0.4)
    for s in "LR":
        pb[f"thigh.{s}"].rotation_quaternion = R(55 * legs_tuck - 45 * legs_reach)
        pb[f"foot.{s}"].rotation_quaternion = R(60 * legs_tuck + 20 * legs_reach - 25 * foot_grip)
    bpy.context.view_layer.update()

# flight: body level, head up, legs tucked, tail streaming
FLY = dict(pitch=62, head=-72, legs_tuck=1.0, tail=-28)
# clinging like a real woodpecker: feet and tail on the bark, body leaning back so the head is a beak-length away
PERCH = dict(pitch=float(os.environ.get("WP_PERCH_PITCH", "-36")), head=float(os.environ.get("WP_PERCH_HEAD", "26")),
             legs_tuck=0.0, tail=-30, legs_reach=1.0, foot_grip=1.0)


def blend_pose(a, b, k, **extra):
    keys = set(a) | set(b)
    args = {key: lerp(a.get(key, 0.0), b.get(key, 0.0), k) for key in keys}
    args.update(extra)
    body_pose(**args)


def fly(t, f):
    p = t * TAU
    body_pose(**FLY, crest=-6 + 4 * math.sin(p))
    pb["body"].location = (0, 0, 0.006 * math.sin(p + 1.0))
    for s in "LR":
        wing_pose(s, 1.0, 45 * math.sin(p), -22 * math.cos(p))


def land(t, f):
    # last 0.6 s of the approach: flare (body tilts up, wings brake), legs reach, wings fold
    k = smooth(0.1, 0.85, t)
    blend_pose(FLY, PERCH, k, crest=10 * smooth(0.3, 0.7, t) * (1 - smooth(0.7, 1.0, t)))
    fold = smooth(0.62, 0.98, t)
    for s in "LR":
        flap = lerp(35 * math.sin(t * TAU * 2.2), 50, smooth(0.3, 0.6, t))
        wing_pose(s, 1.0 - fold, flap, -15 * math.cos(t * TAU * 2.2) * (1 - fold))


def peck(t, f):
    # 1/3 s loop. Strike at t = 0 (= 1): head + neck snap forward to the bark, then draw back and wind up.
    strike = math.exp(-(t / 0.11) ** 2) + math.exp(-((1 - t) / 0.06) ** 2)
    back = smooth(0.15, 0.55, t) * (1 - smooth(0.7, 0.95, t))
    body_pose(**PERCH, neck=20 * strike - 10 * back, crest=-12 * strike + 6 * back)
    pb["head"].rotation_quaternion = R(PERCH["head"] + 2 * strike - 6 * back)
    pb["body"].rotation_quaternion = R(PERCH["pitch"] + 4 * strike - 2 * back)
    bpy.context.view_layer.update()
    for s in "LR": wing_pose(s, 0.0, 0, 0)


def takeoff(t, f):
    k = smooth(0.0, 0.75, t)
    blend_pose(PERCH, FLY, k, crest=-8 * k)
    pb["body"].location = (0, 0.025 * smooth(0.0, 0.25, t) * (1 - smooth(0.25, 0.6, t)), 0)  # push off the trunk
    bpy.context.view_layer.update()
    spread = smooth(0.0, 0.25, t)
    for s in "LR":
        wing_pose(s, spread, lerp(60, 45 * math.sin(t * TAU * 1.5 + 1.2), smooth(0.15, 0.4, t)), -20 * math.cos(t * TAU * 1.5))


actions = [
    make_action("Fly", 12, fly),        # 0.4 s flap cycle
    make_action("Land", 18, land),      # 0.6 s
    make_action("Peck", 10, peck),      # 1/3 s = one strike
    make_action("TakeOff", 15, takeoff),  # 0.5 s
]
rig.animation_data.action = actions[2]

tris = sum(len(p.vertices) - 2 for p in bird.data.polygons)
log("triangles", tris)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Woodpecker", "woodpecker_rigged.blend"))
select_only([rig, bird], rig)
bpy.ops.export_scene.fbx(
    filepath=OUT_FBX, use_selection=True, object_types={"ARMATURE", "MESH"},
    apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
    add_leaf_bones=False, use_armature_deform_only=False, primary_bone_axis="Y", secondary_bone_axis="X",
    mesh_smooth_type="FACE", use_mesh_modifiers=False, path_mode="STRIP", embed_textures=False,
    bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
)
log("exported", OUT_FBX)

# ───────────────────────── previews (with a trunk stand-in for the perch) ─────────────────────────
if "--previews" in ARGS:
    os.makedirs(PREVIEWS, exist_ok=True)
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 800, 800
    scene.view_settings.view_transform = "Standard"
    w = bpy.data.worlds.new("W"); scene.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.32, 0.36, 0.42, 1)
    for name, rot, en in (("key", (50, 0, -35), 3.2), ("fill", (60, 0, 150), 1.2)):
        l = bpy.data.lights.new(name, "SUN"); l.energy = en
        lo = bpy.data.objects.new(name, l); lo.rotation_euler = [math.radians(a) for a in rot]
        scene.collection.objects.link(lo)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); cam.data.lens = 60
    scene.collection.objects.link(cam); scene.camera = cam
    # trunk stand-in: a 0.34 m radius cylinder touching the beak tip at the strike frame
    rig.animation_data.action = bpy.data.actions["Peck"]; scene.frame_set(0)
    tip = rig.matrix_world @ pb["beakTip"].head
    toe = rig.matrix_world @ pb["foot.L"].tail
    log("strike: beak tip y", round(tip.y, 3), "toe y", round(toe.y, 3), "beak ahead of toes by", round(toe.y - tip.y, 3))
    bpy.ops.mesh.primitive_cylinder_add(radius=0.34, depth=1.2, location=(0, toe.y - 0.34, 0.3))
    trunk = bpy.context.active_object
    tm = bpy.data.materials.new("bark"); tm.diffuse_color = (0.55, 0.5, 0.45, 1)
    tm.use_nodes = True; tm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.55, 0.5, 0.45, 1)
    trunk.data.materials.append(tm)
    log("beak tip at strike", tuple(round(v, 3) for v in tip))

    def shoot(name, action, frame, yaw, dist=1.3, h=0.15, tz=0.17, show_trunk=True):
        rig.animation_data.action = bpy.data.actions[action]
        scene.frame_set(frame)
        trunk.hide_render = not show_trunk
        a = math.radians(yaw)
        target = Vector((0, -0.05, tz))
        cam.location = target + Vector((math.sin(a) * dist, -math.cos(a) * dist, h))
        cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEWS, name)
        bpy.ops.render.render(write_still=True)

    shoot("00_fly_side.png", "Fly", 3, 90, show_trunk=False)
    shoot("01_fly_up.png", "Fly", 3, 120, show_trunk=False)
    shoot("02_fly_down.png", "Fly", 9, 120, show_trunk=False)
    shoot("03_fly_front.png", "Fly", 3, 180, show_trunk=False)
    shoot("04_land_mid.png", "Land", 9, 110)
    shoot("05_peck_strike.png", "Peck", 0, 90)
    shoot("06_peck_windup.png", "Peck", 5, 90)
    shoot("07_peck_threequarter.png", "Peck", 0, 140)
    shoot("08_takeoff.png", "TakeOff", 6, 110)
    log("previews in", PREVIEWS)
