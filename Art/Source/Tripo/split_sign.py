# Title sign for the start screen (Lisa's Tripo model): 4 ropes -> 2 (one per side), parts split for animation.
#   blender --background --factory-startup --python Art/Source/Tripo/split_sign.py
# Input : Sign/sign_light.blend (optimize_tripo.py sign), Button/button_light.blend
# Output: Assets/_Project/Resources/Menu/Sign.fbx (objects Board, Leaves, RopeL, RopeR) + sign_* textures,
#         Assets/_Project/Resources/Menu/Button.fbx + button_* textures.
import bpy, bmesh, os, shutil
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(PROJECT, "Assets", "_Project", "Resources", "Menu")
os.makedirs(OUT, exist_ok=True)


def log(*a): print("[sign]", *a, flush=True)


def textures(obj, prefix, src_dir):
    mat = obj.data.materials[0]
    img = lambda k: next(n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image and k in n.image.name)
    base, rough = img("basecolor"), img("roughness")
    W = base.size[0]
    px = np.array(base.pixels[:], dtype=np.float32).reshape(-1, 4)
    rg = np.array(rough.pixels[:], dtype=np.float32).reshape(-1, 4)
    px[:, 3] = np.clip(1.0 - rg[:, 0], 0, 1)
    alb = bpy.data.images.new(prefix + "_albedo", W, W, alpha=True); alb.pixels[:] = px.ravel()
    alb.filepath_raw = os.path.join(OUT, prefix + "_albedo.png"); alb.file_format = "PNG"; alb.save()
    for k in ("normal", "metallic"):
        f = os.path.join(src_dir, f"{prefix}_{k}.png")
        if os.path.exists(f): shutil.copyfile(f, os.path.join(OUT, f"{prefix}_{k}.png"))
    return base, W


def export(objs, path):
    for o in bpy.context.scene.objects: o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", path_mode="STRIP", embed_textures=False,
                             bake_anim=False)


# ───────────── sign ─────────────
src = os.path.join(HERE, "Sign")
bpy.ops.wm.open_mainfile(filepath=os.path.join(src, "sign_light.blend"))
sign = bpy.data.objects["sign"]
base, W = textures(sign, "sign", src)
bp = np.array(base.pixels[:], dtype=np.float32).reshape(W, W, 4)
me = sign.data
uvl = me.uv_layers[0].data


def face_colour(poly):
    cs = []
    for li in poly.loop_indices:
        u, v = uvl[li].uv
        cs.append(bp[min(W - 1, int(v * W)), min(W - 1, int(u * W))][:3])
    return np.mean(cs, axis=0)

zs = [v.co.z for v in me.vertices]
bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
uv_layer = bm.loops.layers.uv.active
# board top: highest z of the (non-green) board body away from the ropes' columns
groups = {"Board": [], "Leaves": [], "RopeL": [], "RopeR": [], "drop": []}
TOP = -0.10                                   # above this only ropes rise (measured: board top ≈ -0.14)
for f in bm.faces:
    c = f.calc_center_median()
    col = face_colour(me.polygons[f.index])
    green = col[1] > col[0] * 1.05 and col[1] > col[2] * 1.3
    if green: groups["Leaves"].append(f.index)
    elif c.z > TOP:
        if c.y > 0.0: groups["drop"].append(f.index)           # the two back ropes
        else: groups["RopeL" if c.x < 0 else "RopeR"].append(f.index)
    else: groups["Board"].append(f.index)
log({k: len(v) for k, v in groups.items()})
bm.free()

parts = {}
for name in ("Board", "Leaves", "RopeL", "RopeR"):
    keep = set(groups[name])
    bmp = bmesh.new(); bmp.from_mesh(me); bmp.faces.ensure_lookup_table()
    bmesh.ops.delete(bmp, geom=[f for f in bmp.faces if f.index not in keep], context="FACES")
    bmesh.ops.delete(bmp, geom=[v for v in bmp.verts if not v.link_faces], context="VERTS")
    if name.startswith("Rope"):
        # lengthen upwards: repeat the clean middle piece of the rope (one twist period ~0.24 m) up to 3.2 m
        zmin = min(v.co.z for v in bmp.verts); zmax = max(v.co.z for v in bmp.verts)
        seg_lo, seg_hi = zmax - 0.55, zmax - 0.07
        # cut the frayed top off first, then take the clean piece below it
        bmesh.ops.delete(bmp, geom=[f for f in bmp.faces if f.calc_center_median().z > seg_hi], context="FACES")
        bmesh.ops.delete(bmp, geom=[v for v in bmp.verts if not v.link_faces], context="VERTS")
        piece = [f for f in bmp.faces if seg_lo <= f.calc_center_median().z <= seg_hi]
        step = seg_hi - seg_lo
        z = seg_hi
        while z < 3.2:
            dup = bmesh.ops.duplicate(bmp, geom=piece)
            vs = [e for e in dup["geom"] if isinstance(e, bmesh.types.BMVert)]
            bmesh.ops.translate(bmp, vec=Vector((0, 0, z - seg_lo)), verts=vs)
            z += step
        bmesh.ops.remove_doubles(bmp, verts=bmp.verts, dist=0.002)
    m2 = bpy.data.meshes.new(name); bmp.to_mesh(m2); bmp.free()
    o = bpy.data.objects.new(name, m2); bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(sign.data.materials[0])
    for p in m2.polygons: p.use_smooth = True
    parts[name] = o
    log(name, "tris", sum(len(p.vertices) - 2 for p in m2.polygons),
        "z", round(min(v.co.z for v in m2.vertices), 3), round(max(v.co.z for v in m2.vertices), 3),
        "x", round(min(v.co.x for v in m2.vertices), 3), round(max(v.co.x for v in m2.vertices), 3))
export(list(parts.values()), os.path.join(OUT, "Sign.fbx"))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(src, "sign_split.blend"))

# ───────────── button ─────────────
bsrc = os.path.join(HERE, "Button")
bpy.ops.wm.open_mainfile(filepath=os.path.join(bsrc, "button_light.blend"))
btn = bpy.data.objects["button"]
textures(btn, "button", bsrc)
btn.name = "Button"
export([btn], os.path.join(OUT, "Button.fbx"))
log("done")
