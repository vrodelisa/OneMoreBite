# One More Bite — procedural build of the main beaver (model + rig + animations) in Blender.
# Recreated from the chosen reference «Clay Beaver» (References/Beaver/*.jpg) — no downloaded model is used.
#
# Run:  blender --background --python Art/Source/build_beaver.py -- [--previews]
# Out:  Assets/_Project/Resources/Beaver/Beaver.fbx   (mesh + armature + clips Idle/Walk/Run/Bite/Jump)
#       Art/Source/beaver.blend                         (editable source)
#       Docs/Screenshots/beaver/*.png                   (preview renders, with --previews)
#
# Units: metres, Z up, the beaver faces -Y (Blender "front" view). Height ≈ 0.86 m.

import bpy, bmesh, math, os, sys
from mathutils import Vector, Euler, Quaternion, Matrix, noise

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT_FBX = os.path.join(PROJECT, "Assets", "_Project", "Resources", "Beaver", "Beaver.fbx")
OUT_BLEND = os.path.join(HERE, "beaver.blend")
PREVIEWS = os.path.join(PROJECT, "Docs", "Screenshots", "beaver")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FPS = 30

# ───────────────────────── helpers ─────────────────────────

def srgb(c):
    def f(v):
        v /= 255.0
        return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4
    return (f(c[0]), f(c[1]), f(c[2]), 1.0)

def make_mat(name, rgb, rough=0.8):
    m = bpy.data.materials.new(name)
    try: m.use_nodes = True
    except Exception: pass
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb(rgb)
    bsdf.inputs["Roughness"].default_value = rough
    m.diffuse_color = srgb(rgb)
    return m

def link(obj):
    bpy.context.scene.collection.objects.link(obj)
    return obj

def ellipsoid(name, center, radii, rot=(0, 0, 0), seg=40, rings=24):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=1.0)
    m = Matrix.Translation(Vector(center)) @ Euler([math.radians(a) for a in rot]).to_matrix().to_4x4() @ Matrix.Diagonal((*radii, 1.0))
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    bm.to_mesh(me); bm.free()
    return link(bpy.data.objects.new(name, me))

def segment(name, a, b, r_a, r_b=None, seg=32, rings=20):
    """Ellipsoid-capsule stretched between points a and b (rounded limb)."""
    a, b = Vector(a), Vector(b)
    r_b = r_a if r_b is None else r_b
    mid = (a + b) / 2
    length = (b - a).length
    obj = ellipsoid(name, (0, 0, 0), ((r_a + r_b) / 2, (r_a + r_b) / 2, length / 2 + (r_a + r_b) / 2), seg=seg, rings=rings)
    rot = Vector((0, 0, 1)).rotation_difference((b - a).normalized())
    obj.data.transform(Matrix.Translation(mid) @ rot.to_matrix().to_4x4())
    return obj

def rounded_box(name, center, half, bevel, rot=(0, 0, 0)):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=2.0)
    bmesh.ops.scale(bm, vec=Vector(half), verts=bm.verts)
    bm.to_mesh(me); bm.free()
    obj = link(bpy.data.objects.new(name, me))
    mod = obj.modifiers.new("bevel", "BEVEL"); mod.width = bevel; mod.segments = 4
    apply_mods(obj)
    sub = obj.modifiers.new("sub", "SUBSURF"); sub.levels = 1; sub.render_levels = 1
    apply_mods(obj)
    obj.data.transform(Matrix.Translation(Vector(center)) @ Euler([math.radians(a) for a in rot]).to_matrix().to_4x4())
    return obj

def select_only(objs, active):
    for o in bpy.context.scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = active

def apply_mods(obj):
    select_only([obj], obj)
    with bpy.context.temp_override(object=obj, active_object=obj, selected_objects=[obj], selected_editable_objects=[obj]):
        for m in list(obj.modifiers):
            bpy.ops.object.modifier_apply(modifier=m.name)

def join(objs, name):
    select_only(objs, objs[0])
    with bpy.context.temp_override(active_object=objs[0], object=objs[0], selected_objects=objs, selected_editable_objects=objs):
        bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name; o.data.name = name
    return o

def set_material(obj, mat):
    obj.data.materials.clear()
    obj.data.materials.append(mat)

def clay(obj, voxel, smooth_repeat, strength, scale):
    """Merge overlapping shapes into one clay body and add soft sculpt-stroke relief."""
    r = obj.modifiers.new("remesh", "REMESH"); r.mode = "VOXEL"; r.voxel_size = voxel; r.use_smooth_shade = True
    s = obj.modifiers.new("smooth", "LAPLACIANSMOOTH"); s.iterations = smooth_repeat; s.lambda_factor = 0.8; s.use_volume_preserve = True
    apply_mods(obj)
    if strength > 0:
        # clay strokes: low-frequency lumps + short directional dents (like thumb strokes on clay)
        me = obj.data
        me.calc_loop_triangles()
        bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
        for v in bm.verts:
            p = v.co * scale
            n1 = noise.noise(p) * 0.6
            n2 = noise.noise(Vector((p.x * 2.3, p.y * 2.3, p.z * 0.9)) + Vector((7.1, 3.3, 1.7)))
            stroke = max(0.0, n2) ** 2 * -1.2
            v.co += v.normal * strength * (n1 + stroke)
        bm.to_mesh(me); bm.free()
    for p in obj.data.polygons: p.use_smooth = True

def tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)

def decimate(obj, target_tris):
    """Reduce to roughly target_tris triangles (game budget), keeping the clay silhouette."""
    cur = tri_count(obj)
    if cur > target_tris:
        d = obj.modifiers.new("dec", "DECIMATE"); d.ratio = target_tris / cur
        apply_mods(obj)
    for p in obj.data.polygons: p.use_smooth = True

def vgroup_all(obj, group, weight=1.0):
    vg = obj.vertex_groups.get(group) or obj.vertex_groups.new(name=group)
    vg.add([v.index for v in obj.data.vertices], weight, "REPLACE")

# ───────────────────────── scene ─────────────────────────

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = FPS
scene.unit_settings.system = "METRIC"

FUR = make_mat("Fur", (128, 56, 27), 0.85)          # reddish clay brown of the reference
DARK = make_mat("Dark", (62, 35, 23), 0.8)          # hands, feet, tail, nose
WHITE = make_mat("White", (244, 240, 230), 0.5)     # teeth, eye whites
BLACK = make_mat("Black", (20, 16, 14), 0.4)        # pupils
TUFT = make_mat("Tuft", (92, 46, 24), 0.9)         # helper tuft (hidden on the main beaver)

# ── body: pear-shaped, head flows into the body without a neck (reference)
parts = [
    ellipsoid("base", (0, 0.02, 0.25), (0.255, 0.235, 0.25)),
    ellipsoid("belly", (0, -0.03, 0.34), (0.235, 0.215, 0.20)),
    ellipsoid("chest", (0, -0.03, 0.49), (0.19, 0.175, 0.17)),
    ellipsoid("head", (0, -0.045, 0.665), (0.168, 0.155, 0.155)),
    ellipsoid("crown", (0, -0.02, 0.74), (0.13, 0.12, 0.09)),
    ellipsoid("cheekL", (0.072, -0.145, 0.618), (0.078, 0.07, 0.064)),
    ellipsoid("cheekR", (-0.072, -0.145, 0.618), (0.078, 0.07, 0.064)),
    ellipsoid("snout", (0, -0.165, 0.655), (0.06, 0.05, 0.05)),
    ellipsoid("earL", (0.128, -0.005, 0.785), (0.042, 0.022, 0.04), rot=(0, -25, 0)),
    ellipsoid("earR", (-0.128, -0.005, 0.785), (0.042, 0.022, 0.04), rot=(0, 25, 0)),
    # short arms bent in front of the chest
    segment("upperArmL", (0.15, -0.07, 0.52), (0.165, -0.15, 0.43), 0.042, 0.036),
    segment("upperArmR", (-0.15, -0.07, 0.52), (-0.165, -0.15, 0.43), 0.042, 0.036),
    segment("foreArmL", (0.165, -0.15, 0.43), (0.105, -0.215, 0.44), 0.034, 0.03),
    segment("foreArmR", (-0.165, -0.15, 0.43), (-0.105, -0.215, 0.44), 0.034, 0.03),
    # thighs
    ellipsoid("thighL", (0.125, -0.06, 0.13), (0.1, 0.11, 0.095)),
    ellipsoid("thighR", (-0.125, -0.06, 0.13), (0.1, 0.11, 0.095)),
]
fur = join(parts, "FurBody")
clay(fur, voxel=0.0065, smooth_repeat=6, strength=0.0042, scale=24.0)
decimate(fur, 13000)
set_material(fur, FUR)

# ── dark parts
handL = ellipsoid("handL", (0.095, -0.232, 0.443), (0.038, 0.03, 0.034), rot=(0, 0, -20))
handR = ellipsoid("handR", (-0.095, -0.232, 0.443), (0.038, 0.03, 0.034), rot=(0, 0, 20))
fingers = []
for sx in (1, -1):
    for k in range(3):
        fingers.append(ellipsoid(f"finger{sx}{k}", (sx * (0.075 + k * 0.016), -0.252, 0.425), (0.011, 0.012, 0.02)))
footL = ellipsoid("footL", (0.12, -0.12, 0.022), (0.065, 0.115, 0.03))
footR = ellipsoid("footR", (-0.12, -0.12, 0.022), (0.065, 0.115, 0.03))
toes = []
for sx in (1, -1):
    for k in range(4):
        toes.append(ellipsoid(f"toe{sx}{k}", (sx * (0.085 + k * 0.024), -0.225, 0.02), (0.014, 0.025, 0.018)))
dark = join([handL, handR, footL, footR] + fingers + toes, "DarkLimbs")
clay(dark, voxel=0.0045, smooth_repeat=4, strength=0.0015, scale=40.0)
decimate(dark, 3600)
set_material(dark, DARK)

# ── flat oval paddle tail, rooted under the rump (no gap), cross-hatch scales on top
tail = join([ellipsoid("tailRoot", (0, 0.2, 0.06), (0.075, 0.1, 0.045)),
             ellipsoid("tailPaddle", (0, 0.43, 0.032), (0.105, 0.25, 0.017))], "Tail")
clay(tail, voxel=0.004, smooth_repeat=5, strength=0, scale=1)
for v in tail.data.vertices:
    x, y, z = v.co
    t = (y - 0.22) / 0.46
    v.co.z = z + 0.045 * max(0.0, t) ** 2.4                       # gentle upward curl at the tip
    if z > 0.038 and y > 0.27:                                      # cross-hatch only on the top of the paddle
        v.co.z += 0.0032 * (abs(math.sin(x * 150 + y * 150)) + abs(math.sin(x * 150 - y * 150))) - 0.0032
decimate(tail, 2200)
set_material(tail, DARK)

# ── nose (upside-down heart), teeth, eyes, brows, whisker dots
nose = join([ellipsoid("noseL", (0.019, -0.205, 0.672), (0.026, 0.02, 0.02)),
             ellipsoid("noseR", (-0.019, -0.205, 0.672), (0.026, 0.02, 0.02)),
             ellipsoid("noseTip", (0, -0.212, 0.656), (0.017, 0.016, 0.017))], "Nose")
clay(nose, voxel=0.0025, smooth_repeat=3, strength=0, scale=1)
decimate(nose, 700)
set_material(nose, DARK)

teeth = join([rounded_box("toothL", (0.02, -0.2, 0.582), (0.0165, 0.007, 0.036), 0.006),
              rounded_box("toothR", (-0.02, -0.2, 0.582), (0.0165, 0.007, 0.036), 0.006)], "Teeth")
set_material(teeth, WHITE)

def eye(side):
    # big round eyes on the front-sides, white clearly visible around a large pupil (reference)
    c = Vector((side * 0.079, -0.13, 0.722))
    look = Vector((side * 0.38, -0.92, 0.06)).normalized()
    w = ellipsoid(f"eyeWhite{side}", c, (0.05, 0.043, 0.052), seg=28, rings=16)
    set_material(w, WHITE)
    p = ellipsoid(f"pupil{side}", c + look * 0.038, (0.026, 0.017, 0.028), seg=24, rings=12)
    set_material(p, BLACK)
    h = ellipsoid(f"glint{side}", c + look * 0.054 + Vector((side * 0.006, 0, 0.011)), (0.008, 0.004, 0.008), seg=12, rings=8)
    set_material(h, WHITE)
    e = join([w, p, h], f"Eye{'L' if side > 0 else 'R'}")
    return e
eyeL, eyeR = eye(1), eye(-1)

brows = join([segment("browL", (0.045, -0.165, 0.79), (0.108, -0.135, 0.792), 0.0065, seg=12, rings=8),
              segment("browR", (-0.045, -0.165, 0.79), (-0.108, -0.135, 0.792), 0.0065, seg=12, rings=8)], "Brows")
set_material(brows, DARK)

dots = []
for sx in (1, -1):
    for (dx, dz) in ((0.055, 0.638), (0.075, 0.626), (0.062, 0.612)):
        dots.append(ellipsoid(f"dot{sx}{dx}", (sx * dx, -0.198 + 0.02 * (dx - 0.05) * 6, dz), (0.0045, 0.0035, 0.0045), seg=10, rings=6))
whiskers = join(dots, "WhiskerDots")
set_material(whiskers, DARK)

# helper tuft (three soft spikes on top of the head) — kept as its own mesh so it can be hidden
tuft = join([ellipsoid("t1", (0, -0.035, 0.83), (0.032, 0.03, 0.07), rot=(-18, 0, 0)),
             ellipsoid("t2", (0.034, -0.02, 0.818), (0.026, 0.024, 0.055), rot=(-12, 28, 0)),
             ellipsoid("t3", (-0.034, -0.02, 0.818), (0.026, 0.024, 0.055), rot=(-12, -28, 0))], "Tuft")
clay(tuft, voxel=0.003, smooth_repeat=3, strength=0, scale=1)
decimate(tuft, 700)
set_material(tuft, TUFT)

# ───────────────────────── armature ─────────────────────────

arm_data = bpy.data.armatures.new("BeaverRig")
rig = link(bpy.data.objects.new("BeaverRig", arm_data))
select_only([rig], rig)
bpy.ops.object.mode_set(mode="EDIT")
eb = arm_data.edit_bones
def bone(name, head, tail, parent=None, deform=True, roll=0.0):
    b = eb.new(name); b.head = head; b.tail = tail; b.roll = roll
    if parent: b.parent = eb[parent]
    b.use_deform = deform
    return b
bone("root", (0, 0, 0), (0, 0, 0.1), deform=False)
bone("hips", (0, 0.0, 0.2), (0, 0.0, 0.36), "root")
bone("spine", (0, 0.0, 0.36), (0, -0.02, 0.5), "hips")
bone("chest", (0, -0.02, 0.5), (0, -0.03, 0.6), "spine")
bone("head", (0, -0.03, 0.6), (0, -0.05, 0.84), "chest")
bone("jaw", (0, -0.13, 0.63), (0, -0.2, 0.57), "head")
for s, x in (("L", 1), ("R", -1)):
    bone(f"ear.{s}", (x * 0.11, -0.005, 0.76), (x * 0.14, -0.005, 0.82), "head")
    bone(f"eye.{s}", (x * 0.079, -0.13, 0.722), (x * 0.095, -0.172, 0.725), "head")
    bone(f"upperArm.{s}", (x * 0.15, -0.07, 0.52), (x * 0.165, -0.15, 0.43), "chest")
    bone(f"foreArm.{s}", (x * 0.165, -0.15, 0.43), (x * 0.105, -0.215, 0.44), f"upperArm.{s}")
    bone(f"hand.{s}", (x * 0.105, -0.215, 0.44), (x * 0.09, -0.26, 0.43), f"foreArm.{s}")
    bone(f"thigh.{s}", (x * 0.12, -0.03, 0.2), (x * 0.12, -0.08, 0.06), "hips")
    bone(f"foot.{s}", (x * 0.12, -0.08, 0.04), (x * 0.12, -0.22, 0.02), f"thigh.{s}")
bone("tail.1", (0, 0.2, 0.05), (0, 0.33, 0.035), "hips")
bone("tail.2", (0, 0.33, 0.035), (0, 0.46, 0.035), "tail.1")
bone("tail.3", (0, 0.46, 0.035), (0, 0.6, 0.06), "tail.2")
bpy.ops.object.mode_set(mode="OBJECT")

# ── skinning: heat weights for the soft body, rigid groups for small parts
deform_body = join([fur, dark, tail], "BeaverBodySkin")
select_only([deform_body, rig], rig)
with bpy.context.temp_override(active_object=rig, object=rig, selected_objects=[deform_body, rig], selected_editable_objects=[deform_body, rig]):
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")

for obj, group in ((nose, "head"), (brows, "head"), (whiskers, "head"), (teeth, "jaw"), (eyeL, "eye.L"), (eyeR, "eye.R"), (tuft, "head")):
    vgroup_all(obj, group)

beaver = join([deform_body, nose, brows, whiskers, teeth, eyeL, eyeR], "Beaver")
mod = beaver.modifiers.get("Armature") or beaver.modifiers.new("Armature", "ARMATURE")
mod.object = rig
beaver.parent = rig
tuft.parent = rig
tm = tuft.modifiers.new("Armature", "ARMATURE"); tm.object = rig

tri = sum(len(p.vertices) - 2 for p in beaver.data.polygons)
print(f"[beaver] triangles: {tri}, vertices: {len(beaver.data.vertices)}")

# ───────────────────────── animations ─────────────────────────

pb = rig.pose.bones
for b in pb: b.rotation_mode = "XYZ"
if rig.animation_data is None: rig.animation_data_create()

def clear_pose():
    for b in pb:
        b.location = (0, 0, 0); b.rotation_euler = (0, 0, 0); b.scale = (1, 1, 1)

def key_all(frame):
    for b in pb:
        b.keyframe_insert("location", frame=frame)
        b.keyframe_insert("rotation_euler", frame=frame)
        b.keyframe_insert("scale", frame=frame)

def R(x=0, y=0, z=0): return (math.radians(x), math.radians(y), math.radians(z))
# torso pitch: measured in Blender (Art/Source axis check) — POSITIVE local X leans hips/spine/chest/head forward (−Y);
# thigh +X swings the foot backward; upperArm +X swings the arm backward.
def P(x=0, y=0, z=0): return R(x, y, z)

def make_action(name, frames, pose, cyclic):
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    rig.animation_data.action = act
    for f in range(frames + 1):
        clear_pose()
        pose(f / frames)
        key_all(f)
    for fc in getattr(act, "fcurves", []):
        for kp in fc.keyframe_points: kp.interpolation = "LINEAR"
    act.frame_range = (0, frames)
    return act

TAU = 2 * math.pi

# P(+x) = lean forward for hips / spine / chest / head.
def idle(t):
    s = math.sin(t * TAU)
    pb["chest"].scale = (1 + 0.035 * s, 1 + 0.02 * s, 1 + 0.035 * s)        # breathing
    pb["spine"].rotation_euler = P(1.5 * s)
    pb["head"].rotation_euler = P(-1.5 * s, 6 * math.sin(t * TAU * 0.5 + 0.6), 2 * math.sin(t * TAU + 1))
    pb["tail.1"].rotation_euler = R(0, 0, 3 * math.sin(t * TAU + 0.5))
    pb["tail.2"].rotation_euler = R(0, 0, 4 * math.sin(t * TAU + 1.2))
    for side, sx in (("L", 1), ("R", -1)):
        pb[f"foreArm.{side}"].rotation_euler = R(3 * s)
        twitch = math.exp(-((t - (0.55 if sx > 0 else 0.62)) * 30) ** 2)
        pb[f"ear.{side}"].rotation_euler = R(18 * twitch)

def walk(t, run=False):
    p = t * TAU
    amp = 36 if run else 26
    lean = 12 if run else 4
    bob = 0.035 if run else 0.018
    pb["hips"].location = (0, abs(math.sin(p)) * bob, 0)           # bone Y = world up for hips
    pb["hips"].rotation_euler = P(lean * 0.5, 7 * math.sin(p), (9 if run else 7) * math.sin(p))
    pb["spine"].rotation_euler = P(lean * 0.6, -4 * math.sin(p), -4 * math.sin(p))
    pb["chest"].rotation_euler = P(2 * math.sin(2 * p), -3 * math.sin(p), -3 * math.sin(p))
    pb["head"].rotation_euler = P(-lean * 0.8 + 2 * math.sin(2 * p + 0.6), 0, -2 * math.sin(p))
    for side, sx in (("L", 1), ("R", -1)):
        ph = p if sx > 0 else p + math.pi
        pb[f"thigh.{side}"].rotation_euler = R(-amp * math.sin(ph) - lean * 0.6)
        lift = max(0.0, math.sin(ph + 0.9))
        pb[f"foot.{side}"].rotation_euler = R(amp * 0.5 * math.sin(ph) - 20 * lift)
        pb[f"upperArm.{side}"].rotation_euler = R((22 if run else 14) * math.sin(ph + math.pi), 0, sx * -6)
        pb[f"foreArm.{side}"].rotation_euler = R(-10 if run else -4)
        pb[f"ear.{side}"].rotation_euler = R(6 * math.sin(2 * p + 1.0))
    pb["tail.1"].rotation_euler = R(-4 if run else 0, 0, 10 * math.sin(p + 1.2))
    pb["tail.2"].rotation_euler = R(0, 0, 9 * math.sin(p + 1.8))
    pb["tail.3"].rotation_euler = R(6 * math.sin(2 * p), 0, 8 * math.sin(p + 2.4))

def bite(t):
    # 1 s bite: lean in (0–0.4), open (0.3–0.45), CHOMP exactly at 0.5, chew back (0.5–1)
    def smooth(a, b, x):
        x = max(0.0, min(1.0, (x - a) / (b - a))); return x * x * (3 - 2 * x)
    lean = smooth(0.0, 0.42, t) * (1 - smooth(0.72, 1.0, t))
    opened = smooth(0.28, 0.44, t) * (1 - smooth(0.46, 0.52, t))
    pb["spine"].rotation_euler = P(18 * lean)
    pb["chest"].rotation_euler = P(12 * lean)
    pb["head"].rotation_euler = P(8 * lean + 7 * opened, 0, 0)
    pb["jaw"].rotation_euler = R(22 * opened)
    pb["hips"].rotation_euler = P(9 * lean)
    for side, sx in (("L", 1), ("R", -1)):
        pb[f"upperArm.{side}"].rotation_euler = R(-38 * lean, 0, sx * -10 * lean)
        pb[f"foreArm.{side}"].rotation_euler = R(-22 * lean)
        pb[f"hand.{side}"].rotation_euler = R(-15 * lean)
        pb[f"ear.{side}"].rotation_euler = R(-12 * opened)
    pb["tail.1"].rotation_euler = R(-8 * lean)
    pb["tail.3"].rotation_euler = R(10 * lean)

def jump(t):
    def smooth(a, b, x):
        x = max(0.0, min(1.0, (x - a) / (b - a))); return x * x * (3 - 2 * x)
    crouch = smooth(0.0, 0.12, t) * (1 - smooth(0.12, 0.25, t)) + smooth(0.82, 0.92, t) * (1 - smooth(0.92, 1.0, t))
    air = smooth(0.15, 0.3, t) * (1 - smooth(0.75, 0.9, t))
    pb["hips"].location = (0, -0.05 * crouch, 0)
    pb["spine"].rotation_euler = P(10 * crouch - 6 * air)
    pb["head"].rotation_euler = P(-8 * air + 6 * crouch)
    for side, sx in (("L", 1), ("R", -1)):
        pb[f"thigh.{side}"].rotation_euler = R(-35 * crouch - 25 * air)
        pb[f"foot.{side}"].rotation_euler = R(30 * crouch + 35 * air)
        pb[f"upperArm.{side}"].rotation_euler = R(-60 * air + 10 * crouch, 0, sx * -25 * air)
        pb[f"foreArm.{side}"].rotation_euler = R(-20 * air)
        pb[f"ear.{side}"].rotation_euler = R(25 * air)
    pb["tail.1"].rotation_euler = R(18 * air - 8 * crouch)
    pb["tail.2"].rotation_euler = R(12 * air)
    pb["tail.3"].rotation_euler = R(10 * air)

actions = [
    make_action("Idle", 90, idle, True),
    make_action("Walk", 30, lambda t: walk(t, False), True),
    make_action("Run", 18, lambda t: walk(t, True), True),
    make_action("Bite", 30, bite, False),
    make_action("Jump", 18, jump, False),
]
rig.animation_data.action = actions[0]
scene.frame_start, scene.frame_end = 0, 90

# ───────────────────────── save + export ─────────────────────────

os.makedirs(os.path.dirname(OUT_FBX), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)

select_only([rig, beaver, tuft], rig)
bpy.ops.export_scene.fbx(
    filepath=OUT_FBX, use_selection=True, object_types={"ARMATURE", "MESH"},
    apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
    add_leaf_bones=False, use_armature_deform_only=False, primary_bone_axis="Y", secondary_bone_axis="X",
    mesh_smooth_type="FACE", use_mesh_modifiers=False,
    bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
)
print("[beaver] exported", OUT_FBX)

# ───────────────────────── previews ─────────────────────────

if "--previews" in ARGS:
    os.makedirs(PREVIEWS, exist_ok=True)
    for eng in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
        try: scene.render.engine = eng; break
        except Exception: pass
    scene.render.resolution_x, scene.render.resolution_y = 900, 900
    scene.render.film_transparent = False
    world = bpy.data.worlds.new("W"); scene.world = world
    try:
        world.use_nodes = True
        world.node_tree.nodes["Background"].inputs[0].default_value = (0.03, 0.035, 0.045, 1)
        world.node_tree.nodes["Background"].inputs[1].default_value = 0.6
    except Exception: pass
    key = link(bpy.data.objects.new("Key", bpy.data.lights.new("Key", "AREA"))); key.data.energy = 220; key.data.size = 1.5
    key.location = (1.2, -1.6, 1.8); key.rotation_euler = Euler((math.radians(55), 0, math.radians(35)))
    fill = link(bpy.data.objects.new("Fill", bpy.data.lights.new("Fill", "AREA"))); fill.data.energy = 90; fill.data.size = 2
    fill.location = (-1.6, -1.0, 1.0); fill.rotation_euler = Euler((math.radians(65), 0, math.radians(-55)))
    rim = link(bpy.data.objects.new("Rim", bpy.data.lights.new("Rim", "AREA"))); rim.data.energy = 120; rim.data.size = 1
    rim.location = (0, 1.6, 1.4); rim.rotation_euler = Euler((math.radians(-50), 0, 0))
    cam = link(bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))); cam.data.lens = 70
    scene.camera = cam
    tuft.hide_render = True

    def shoot(name, yaw_deg, frame=0, action=None, dist=2.6, height=0.55):
        if action: rig.animation_data.action = bpy.data.actions[action]
        scene.frame_set(frame)
        a = math.radians(yaw_deg)
        target = Vector((0, 0.05, 0.42))
        cam.location = target + Vector((math.sin(a) * dist, -math.cos(a) * dist, height))
        cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEWS, name)
        bpy.ops.render.render(write_still=True)

    shoot("01_front.png", 0)
    shoot("02_three_quarter.png", -35)
    shoot("03_side.png", -90)
    shoot("04_back.png", 160)
    shoot("05_bite_chomp.png", -90, frame=15, action="Bite")
    shoot("05b_bite_start.png", -90, frame=0, action="Bite")
    shoot("06_walk.png", -70, frame=8, action="Walk")
    shoot("07_jump_air.png", -70, frame=9, action="Jump")
    tuft.hide_render = False
    shoot("08_helper_tuft.png", -35, frame=0, action="Idle")
    print("[beaver] previews in", PREVIEWS)
