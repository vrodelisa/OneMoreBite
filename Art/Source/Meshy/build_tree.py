# Game versions of Lisa's Meshy trees (originals in Art/Source/Meshy/<Tree>/ are never changed).
#   blender --background --factory-startup --python Art/Source/Meshy/build_tree.py -- <maple|spruce|sakura|oak|willow|baobab> [preview]
#
# Per tree (settings in TREES below):
#   1. import the original, stand it on z = 0, scale to the game height;
#   2. background version first: the whole tree with its roots, light (~10k triangles), colour baked;
#   3. find the trunk (centre and radius per height slice, from the cut up to the fork);
#   4. straighten and resize the trunk: at the cut height it becomes an exact circle of radius `radius` on the
#      vertical axis (the game's lower trunk with the bite notch joins it without a seam), blending back to
#      Lisa's natural shape (twist, lean, gnarls) towards the fork. A thicker trunk pushes the branch bases out
#      with it; far branches and the crown stay where they are;
#   5. everything below the cut is removed (the game builds that part: a straight trunk to walk around);
#   6. light crown (collapse decimation) that keeps the original UVs and wears Lisa's Meshy textures as they are;
#   7. bark strip for the game's lower trunk: colour + normal baked from the trunk just above the cut onto a
#      cylinder (u = around, v = up), so the lower trunk continues the same bark;
#   8. vertex colour alpha = how much the wind may move a vertex (0 on the trunk, 1 at the leaf tips).
# Output: Assets/_Project/Resources/Trees/<Tree>/ crown.fbx (original UVs + Lisa's own textures), far.fbx + far_albedo,
#         bark_albedo / bark_normal.
import bpy, bmesh, sys, os, math, time, shutil
import numpy as np
from mathutils import Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
WHICH = ARGS[0] if ARGS else "maple"
PREVIEW = "preview" in ARGS

# height = game height (m); radius = trunk radius at the cut (= TreeView trunk radius); cut = height where
# Lisa's model starts (top of the game's lower trunk); fork = fraction of the height where the trunk resize
# has faded out; tris = light crown; far = background tree; lowest = remove branch ends below this height
# (camera and beaver move under them); trim = (height, radius): hanging strands below the height inside the
# radius are removed (willow: the curtain must not hide the beaver).
TREES = {
    "maple":  dict(src="Maple",  height=11.5, radius=0.46, cut=1.45, fork=0.30, tris=180000, far=9000),
    "spruce": dict(src="Spruce", height=13.0, radius=0.62, cut=1.55, fork=0.55, tris=200000, far=10000, lowest=(1.85, 1.0, 1e9)),
    "sakura": dict(src="Sakura", height=13.5, radius=0.80, cut=1.65, fork=0.40, tris=200000, far=10000),
    "oak":    dict(src="Oak",    height=15.0, radius=1.00, cut=1.75, fork=0.30, tris=240000, far=10000, wood_colour=0.34),
    "willow": dict(src="Willow", height=16.0, radius=1.22, cut=1.85, fork=0.32, tris=220000, far=11000, lowest=(1.5, 1.5, 8.5)),
    "baobab": dict(src="Baobab", height=17.0, radius=1.60, cut=2.05, fork=0.50, tris=180000, far=9000),
}
CFG = TREES[WHICH]
NAME = WHICH.capitalize()
OUT = os.path.join(PROJECT, "Assets", "_Project", "Resources", "Trees", NAME)
os.makedirs(OUT, exist_ok=True)
TEX = 2048 if PREVIEW else 4096
H, R, CUT = CFG["height"], CFG["radius"], CFG["cut"]
FORK = CFG["fork"] * H
T0 = time.time()


def log(*a):
    print(f"[tree {WHICH} {time.time() - T0:6.1f}s]", *a, flush=True)


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def get_co(me):
    co = np.empty(len(me.vertices) * 3, dtype=np.float64)
    me.vertices.foreach_get("co", co)
    return co.reshape(-1, 3)


def set_co(me, co):
    me.vertices.foreach_set("co", co.astype(np.float32).ravel())
    me.update()


sc = None


def select_only(obj):
    for o in bpy.context.scene.objects: o.select_set(o == obj)
    bpy.context.view_layer.objects.active = obj


def split_nonmanifold(obj):
    """Meshy leaves meet in edges shared by 3+ faces; the decimator cannot collapse those and would eat the trunk
    instead. Splitting them makes every leaf collapsible."""
    bm = bmesh.new(); bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    nm = [e for e in bm.edges if not e.is_manifold and not e.is_boundary]
    bmesh.ops.split_edges(bm, edges=nm)
    bm.to_mesh(obj.data); bm.free()


def decimate_obj(obj, target):
    select_only(obj)
    cur = tris(obj)
    for tg in (target * 6, target * 2, target):
        if cur <= tg * 1.02: continue
        m = obj.modifiers.new("dec", "DECIMATE"); m.ratio = tg / cur; m.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=m.name)
        cur = tris(obj)
    for p in obj.data.polygons: p.use_smooth = True
    return cur


def decimate(obj, target, core_fn=None, core_share=0.14):
    """Light copy. core_fn(face centres) -> bool: the trunk and the branch bases, decimated on their own with a
    fixed share of the budget so the crown's many leaves can never consume them."""
    split_nonmanifold(obj)
    if core_fn is None:
        n = decimate_obj(obj, target)
        log("   decimated", obj.name, "->", n)
        return n
    me_ = obj.data
    cen = np.empty(len(me_.polygons) * 3); me_.polygons.foreach_get("center", cen); cen = cen.reshape(-1, 3)
    core = core_fn(cen)
    bm = bmesh.new(); bm.from_mesh(me_); bm.faces.ensure_lookup_table()
    bm2 = bm.copy()
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if core[f.index]], context="FACES")
    bm2.faces.ensure_lookup_table()
    bmesh.ops.delete(bm2, geom=[f for f in bm2.faces if not core[f.index]], context="FACES")
    bm.to_mesh(me_); bm.free()
    cm_ = bpy.data.meshes.new(obj.name + "_core"); bm2.to_mesh(cm_); bm2.free()
    core_obj = bpy.data.objects.new(obj.name + "_core", cm_); bpy.context.scene.collection.objects.link(core_obj)
    for mt in me_.materials: cm_.materials.append(mt)
    nc = decimate_obj(core_obj, int(target * core_share))
    nl = decimate_obj(obj, target - nc)
    select_only(obj); core_obj.select_set(True)
    bpy.ops.object.join()
    bm = bmesh.new(); bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=2e-4)      # stitch the seam between core and crown
    bm.to_mesh(obj.data); bm.free()
    log("   decimated", obj.name, "-> core", nc, "+ crown", nl, "=", tris(obj))
    return tris(obj)


def blob(src, name, radius, voxel, target):
    """Light background tree: the original's points turned into a soft clay volume (closed, decimates cleanly)."""
    ng = bpy.data.node_groups.new("blob", "GeometryNodeTree")
    ng.interface.new_socket("Geometry", in_out="INPUT", socket_type="NodeSocketGeometry")
    ng.interface.new_socket("Geometry", in_out="OUTPUT", socket_type="NodeSocketGeometry")
    nd = ng.nodes; gi = nd.new("NodeGroupInput"); go = nd.new("NodeGroupOutput")
    m2p = nd.new("GeometryNodeMeshToPoints"); m2p.inputs["Radius"].default_value = radius
    p2v = nd.new("GeometryNodePointsToVolume")
    p2v.inputs["Resolution Mode"].default_value = "Size"; p2v.inputs["Voxel Size"].default_value = voxel
    p2v.inputs["Radius"].default_value = radius
    v2m = nd.new("GeometryNodeVolumeToMesh")
    v2m.inputs["Resolution Mode"].default_value = "Size"; v2m.inputs["Voxel Size"].default_value = voxel
    lk = ng.links
    lk.new(gi.outputs[0], m2p.inputs[0]); lk.new(m2p.outputs[0], p2v.inputs[0])
    lk.new(p2v.outputs[0], v2m.inputs[0]); lk.new(v2m.outputs[0], go.inputs[0])
    o = src.copy(); o.data = src.data.copy(); o.name = name
    bpy.context.scene.collection.objects.link(o)
    md = o.modifiers.new("gn", "NODES"); md.node_group = ng
    select_only(o)
    bpy.ops.object.modifier_apply(modifier="gn")
    n = decimate_obj(o, target)
    log("   blob", name, "->", n)
    return o


def unwrap(obj, margin=0.002):
    while obj.data.uv_layers: obj.data.uv_layers.remove(obj.data.uv_layers[0])
    obj.data.uv_layers.new(name="UVMap")
    select_only(obj)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=margin, area_weight=0.0)
    bpy.ops.uv.pack_islands(margin=margin, rotate=True)
    bpy.ops.object.mode_set(mode="OBJECT")


def bake(src, dst, kind, name, w, h, extrusion, ray):
    mat = dst.data.materials[0] if len(dst.data.materials) and dst.data.materials[0] is not None and dst.data.materials[0].name.startswith("bake_") else None
    if mat is None:
        mat = bpy.data.materials.new("bake_" + dst.name); mat.use_nodes = True
        dst.data.materials.clear(); dst.data.materials.append(mat)
    img = bpy.data.images.new(name, w, h, alpha=False)
    img.colorspace_settings.name = "sRGB" if kind == "DIFFUSE" else "Non-Color"
    node = mat.node_tree.nodes.new("ShaderNodeTexImage"); node.image = img
    mat.node_tree.nodes.active = node
    for o in bpy.context.scene.objects: o.select_set(o in (src, dst))
    bpy.context.view_layer.objects.active = dst
    b = bpy.context.scene.render.bake
    b.cage_extrusion = extrusion
    b.max_ray_distance = ray
    if kind == "DIFFUSE":
        b.use_pass_direct = False; b.use_pass_indirect = False; b.use_pass_color = True
    bpy.ops.object.bake(type=kind)
    img.filepath_raw = os.path.join(OUT, name + ".png"); img.file_format = "PNG"
    img.save()
    log("baked", name, f"{w}x{h}")
    # the light model shows its baked colour (for the export and the preview renders)
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    if kind == "DIFFUSE":
        mat.node_tree.links.new(node.outputs["Color"], bsdf.inputs["Base Color"])
    else:
        nm = mat.node_tree.nodes.new("ShaderNodeNormalMap")
        mat.node_tree.links.new(node.outputs["Color"], nm.inputs["Color"])
        mat.node_tree.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
        for nd in mat.node_tree.nodes:           # the colour map stays the active (viewport) image
            if nd.type == "TEX_IMAGE" and nd.image and nd.image.name.endswith("albedo"): mat.node_tree.nodes.active = nd
    return img


def export(obj, path):
    select_only(obj)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", path_mode="STRIP",
                             embed_textures=False, bake_anim=False, colors_type="LINEAR")
    log("exported", os.path.relpath(path, PROJECT))


# ───────────── 1. import, ground, game scale ─────────────
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = "CYCLES"
sc.cycles.device = "CPU"
sc.cycles.samples = 1
sc.render.bake.use_selected_to_active = True
sc.render.bake.use_cage = False
sc.render.bake.margin = 6

src_dir = os.path.join(HERE, CFG["src"])
fbx = next(f for f in os.listdir(src_dir) if f.lower().endswith(".fbx"))
bpy.ops.import_scene.fbx(filepath=os.path.join(src_dir, fbx))
high = next(o for o in sc.objects if o.type == "MESH")
high.name = WHICH + "_high"
me = high.data
me.transform(high.matrix_world); high.matrix_world = Matrix.Identity(4)
co = get_co(me)
zmin, zmax = co[:, 2].min(), co[:, 2].max()
scale = H / (zmax - zmin)
co = (co - [0, 0, zmin]) * scale
set_co(me, co)
hmat = me.materials[0]
for n in hmat.node_tree.nodes:      # Meshy metallic maps are ~black; keep the colour bake clean
    if n.type == "BSDF_PRINCIPLED":
        for l in list(n.inputs["Metallic"].links): hmat.node_tree.links.remove(l)
        n.inputs["Metallic"].default_value = 0.0
log("original tris", len(me.polygons), "scale", round(scale, 3))

# ───────────── 2. trunk centre / radius per slice (before anything moves) ─────────────
step = 0.1
zs = np.arange(CUT - 0.6, FORK + 0.6, step)
centres, radii = [], []
c_prev = r_prev = None
for z in zs:
    sl = co[np.abs(co[:, 2] - z) < step * 0.6][:, :2]
    if c_prev is None:
        c = np.median(sl, 0)
        for _ in range(5):
            d = np.linalg.norm(sl - c, axis=1)
            near = sl[d < max(np.percentile(d, 35) * 1.8, 0.05)]
            c = (near.min(0) + near.max(0)) * 0.5
        r = np.percentile(np.linalg.norm(near - c, axis=1), 70)
    else:
        c, near = c_prev, sl
        for _ in range(3):
            d = np.linalg.norm(sl - c, axis=1)
            near = sl[d < r_prev * 1.4]
            if len(near) < 12: break
            c = (near.min(0) + near.max(0)) * 0.5
        r = np.percentile(np.linalg.norm(near - c, axis=1), 55) if len(near) >= 12 else r_prev
        r = min(r, r_prev * 1.04)        # a branch joining the slice must not inflate the trunk
    centres.append(c); radii.append(r)
    c_prev, r_prev = c, r
centres = np.array(centres); radii = np.array(radii)
k = np.array([1, 2, 3, 2, 1], dtype=float); k /= k.sum()
cs = np.stack([np.convolve(np.pad(centres[:, i], 2, mode="edge"), k, "valid") for i in range(2)], 1)
rs = np.convolve(np.pad(radii, 2, mode="edge"), k, "valid")
c_cut = np.array([np.interp(CUT, zs, cs[:, 0]), np.interp(CUT, zs, cs[:, 1])])
log("natural trunk at the cut: radius", round(float(np.interp(CUT, zs, rs)), 3), "-> game", R,
    "| fork", round(FORK, 2), "r", round(float(np.interp(FORK, zs, rs)), 3))

# ───────────── 3. background tree (whole tree, light) ─────────────
co[:, :2] -= c_cut; set_co(me, co)
cs = cs - c_cut; c_cut = np.zeros(2)
far = blob(high, "Far", 0.012 * H, 0.0065 * H, CFG["far"] // (2 if PREVIEW else 1))
unwrap(far, 0.004)
bake(high, far, "DIFFUSE", "far_albedo", 1024, 1024, 0.02 * H, 0.06 * H)
sys.path.insert(0, HERE)
from far_colours import far_colours
far_colours(far)
export(far, os.path.join(OUT, "far.fbx"))
sc.collection.objects.unlink(far)

# ───────────── 4. straighten + resize the trunk ─────────────
z = co[:, 2]
cx = np.interp(z, zs, cs[:, 0]); cy = np.interp(z, zs, cs[:, 1]); rn = np.interp(z, zs, rs)
ls = max(1.6, (FORK - CUT) * 0.6)
u = np.clip((z - CUT) / ls, 0, 1)
keep_lean = 3 * u ** 2 - 2 * u ** 3                     # 0 at the cut (vertical axis) → 1 (natural lean)
axis = np.stack([cx, cy], 1) * keep_lean[:, None]
xy = co[:, :2] - np.stack([cx, cy], 1)                  # offset from the natural trunk centre
r = np.linalg.norm(xy, axis=1) + 1e-9
dirs = xy / r[:, None]
t = np.clip((z - CUT) / (FORK - CUT), 0, 1)
delta = (R - rn) * (1 - (3 * t ** 2 - 2 * t ** 3))      # resize fades out towards the fork
L = 1.6 * np.abs(delta) + 0.35 * rn + 0.15
fall = np.clip(1 - (r - rn) / L, 0, 1); fall = fall * fall * (3 - 2 * fall)
r_new = np.where(r <= rn, r * (rn + delta) / np.maximum(rn, 1e-6), r + delta * fall)
# exact circle at the cut, blending into the resized natural shape (trunk vertices only)
b = np.clip((z - CUT) / 0.9, 0, 1); b = b * b * (3 - 2 * b)
is_trunk = r < rn * 1.6
r_out = np.where(is_trunk, R * (1 - b) + r_new * b, r_new)
co[:, :2] = axis + dirs * r_out[:, None]
set_co(me, co)
log("trunk straightened and resized")

if "lowest" in CFG:
    # the lowest branches (spruce) / hanging strands (willow) end at an uneven height around the tree, low on
    # some sides and higher on others, so they stay in the picture without walling the beaver in
    base, amp, tr = CFG["lowest"]

    def floor_at(x, y):
        a = math.atan2(y, x)
        n = 0.5 + 0.5 * (0.55 * math.sin(2 * a + 0.7) + 0.3 * math.sin(5 * a + 2.1) + 0.15 * math.sin(9 * a + 4.0))
        return base + amp * n

    bm = bmesh.new(); bm.from_mesh(me)
    kill = [v for v in bm.verts if R * 1.7 < math.hypot(v.co.x, v.co.y) < tr and v.co.z < floor_at(v.co.x, v.co.y)]
    bmesh.ops.delete(bm, geom=kill, context="VERTS")
    bm.to_mesh(me); bm.free()
    log("lowest branches end between", base, "and", base + amp, "m:", len(kill), "verts removed")

# ───────────── 5. bark strip for the game's lower trunk (from the conformed trunk above the cut) ─────────────
band = min(1.4, (FORK - CUT) * 0.7)
segs, rows = 128, 32
bm = bmesh.new()
uv_l = bm.loops.layers.uv.new("UVMap")
grid = [[bm.verts.new((math.cos(2 * math.pi * i / segs) * R, math.sin(2 * math.pi * i / segs) * R, CUT + band * j / rows))
         for i in range(segs + 1)] for j in range(rows + 1)]
for j in range(rows):
    for i in range(segs):
        f = bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
        for loop, (a, v) in zip(f.loops, ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))):
            loop[uv_l].uv = (a / segs, v / rows)
cm = bpy.data.meshes.new("BarkCyl"); bm.to_mesh(cm); bm.free()
for p in cm.polygons: p.use_smooth = True
cyl = bpy.data.objects.new("BarkCyl", cm); sc.collection.objects.link(cyl)
circ = 2 * math.pi * R
bw = 2048 if circ > 3.5 else 1024
bh = max(256, int(round(bw * band / circ / 64)) * 64)
# rays reach the gnarled trunk wherever it bulges or dips around the circle; what they still miss is filled
# from the nearest bark above or below in the same column
ext, ray = 0.3 * R + 0.05, 0.75 * R + 0.25
alb = bake(high, cyl, "DIFFUSE", "bark_albedo", bw, bh, ext, ray)
nrm = bake(high, cyl, "NORMAL", "bark_normal", bw, bh, ext, ray)


def fill_misses(img, ref):
    px = np.array(img.pixels[:], dtype=np.float32).reshape(bh, bw, 4)
    rp = np.array(ref.pixels[:], dtype=np.float32).reshape(bh, bw, 4)
    miss = rp[:, :, :3].sum(2) < 0.05
    for x in range(bw):
        col = miss[:, x]
        if not col.any() or col.all(): continue
        good = np.where(~col)[0]
        for y in np.where(col)[0]:
            px[y, x] = px[good[np.argmin(np.abs(good - y))], x]
    rows = miss.all(0)                    # whole columns missed: take the neighbouring column
    for x in np.where(rows)[0]:
        ok = np.where(~rows)[0]
        if len(ok): px[:, x] = px[:, ok[np.argmin(np.abs(ok - x))]]
    img.pixels[:] = px.ravel(); img.save()
    return int(miss.sum())


ref = alb.copy()
log("bark misses filled:", fill_misses(nrm, ref), fill_misses(alb, ref))
sc.collection.objects.unlink(cyl)
log("bark band", round(band, 2), "m")
if "bark" in ARGS:
    log("bark only: done"); sys.exit(0)

# ───────────── 6. cut at the top of the game's lower trunk ─────────────
bm = bmesh.new(); bm.from_mesh(me)
bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=1e-5,
                       plane_co=(0, 0, CUT), plane_no=(0, 0, 1), clear_inner=True)
bm.to_mesh(me); bm.free()


def snap_ring(obj, tol):
    c = get_co(obj.data)
    ring = np.where((np.abs(c[:, 2] - CUT) < tol) & (np.linalg.norm(c[:, :2], axis=1) < R * 1.4))[0]
    c[ring, :2] /= np.linalg.norm(c[ring, :2], axis=1)[:, None] / R
    c[ring, 2] = CUT
    set_co(obj.data, c)
    return len(ring)


log("cut at", CUT, "ring verts", snap_ring(high, 1e-3), "tris", tris(high))

# ───────────── 7. light crown ─────────────
def axis_at(zq):
    uq = np.clip((zq - CUT) / ls, 0, 1); kq = 3 * uq ** 2 - 2 * uq ** 3
    return np.stack([np.interp(zq, zs, cs[:, 0]), np.interp(zq, zs, cs[:, 1])], 1) * kq[:, None]


def trunk_r_at(zq):
    tq = np.clip((zq - CUT) / (FORK - CUT), 0, 1)
    rq = np.interp(zq, zs, rs)
    return rq + (R - rq) * (1 - (3 * tq ** 2 - 2 * tq ** 3))


def is_core(cen):
    d = np.linalg.norm(cen[:, :2] - axis_at(cen[:, 2]), axis=1)
    core = (d < trunk_r_at(cen[:, 2]) * 1.7) & (cen[:, 2] < FORK * 1.2)
    if "wood_colour" in CFG:
        # every branch is "wood" too (brown in Lisa's texture, the leaves are green): decimated apart from the
        # leaves with its own share of the budget, so branches keep their round shape instead of turning into fins
        me_ = low.data
        n = len(me_.polygons)
        ls = np.empty(n, dtype=np.int64); me_.polygons.foreach_get("loop_start", ls)
        uv = np.empty(len(me_.loops) * 2, dtype=np.float32); me_.uv_layers.active.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
        img = next(nd.image for nd in hmat.node_tree.nodes if nd.type == "TEX_IMAGE" and nd.image and nd.image.size[0] > 0
                   and not any(k in nd.image.name.lower() for k in ("normal", "metal", "rough")))
        W, Hh = img.size
        px = np.array(img.pixels[:], dtype=np.float32).reshape(Hh, W, 4)
        f_uv = uv[ls]
        c = px[np.clip((f_uv[:, 1] * Hh).astype(int), 0, Hh - 1), np.clip((f_uv[:, 0] * W).astype(int), 0, W - 1), :3]
        wood = ~((c[:, 1] > c[:, 0] * 1.02) & (c[:, 1] > c[:, 2] * 1.15))
        log("   wood faces by colour:", int(wood.sum()), "of", n)
        core = core | wood
    return core


low = high.copy(); low.data = high.data.copy(); low.name = "Crown"
sc.collection.objects.link(low)
decimate(low, CFG["tris"] // (3 if PREVIEW else 1), core_fn=is_core, core_share=CFG.get("wood_colour", 0.14))
snap_ring(low, 3e-3)
sys.path.insert(0, HERE)
from clean_crown import clean
clean(low, R, H, log=log)

# the light crown keeps the original UV layout, so it wears Lisa's own Meshy textures unchanged
# (a new unwrap of ~100k leaf triangles leaves each leaf a few pixels of texture)
for f in os.listdir(src_dir):
    fl = f.lower()
    if fl.endswith("texture.png"): shutil.copyfile(os.path.join(src_dir, f), os.path.join(OUT, "crown_albedo.png"))
    if fl.endswith("texture_normal.png"): shutil.copyfile(os.path.join(src_dir, f), os.path.join(OUT, "crown_normal.png"))
log("crown textures: Lisa's originals")

# ───────────── 8. wind weights (vertex colour alpha) ─────────────
m = low.data
c = get_co(m)
rr = np.linalg.norm(c[:, :2] - axis_at(c[:, 2]), axis=1)
w = np.clip((rr - trunk_r_at(c[:, 2]) * 1.2) / (0.3 * H), 0, 1) * np.clip((c[:, 2] - CUT) / (0.2 * H), 0, 1)
w = np.clip(w * 1.5, 0, 1)
attr = m.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
cols = np.ones((len(m.vertices), 4), dtype=np.float32); cols[:, 3] = w
attr.data.foreach_set("color", cols.ravel())
from clean_crown import fill_holes
fill_holes(low, log=log)
export(low, os.path.join(OUT, "crown.fbx"))

# working file with the light models (no 8M-triangle original inside)
bpy.data.objects.remove(high, do_unlink=True)
sc.collection.objects.link(far)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, CFG["src"], WHICH + "_light.blend"))
log("done")
