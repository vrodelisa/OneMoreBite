# Exports a light Tripo tool (axe / chainsaw) for the game.
#   blender --background --factory-startup --python Art/Source/Tripo/export_tool.py -- <axe|chainsaw>
# Input : Art/Source/Tripo/<Name>/<name>_light.blend (optimize_tripo.py)
# Output: Assets/_Project/Resources/Tools/<Name>.fbx (static mesh; Unity: +Z = blade / bar forward, +Y = up,
#         pivot = blade edge / bar tip) + <name>_albedo.png (A = smoothness) + _normal.png + _metallic.png
import bpy, sys, os, shutil
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
WHICH = sys.argv[sys.argv.index("--") + 1]
SRC_DIR = os.path.join(HERE, WHICH.capitalize())
OUT_DIR = os.path.join(PROJECT, "Assets", "_Project", "Resources", "Tools")
os.makedirs(OUT_DIR, exist_ok=True)

bpy.ops.wm.open_mainfile(filepath=os.path.join(SRC_DIR, WHICH + "_light.blend"))
obj = bpy.data.objects[WHICH]
mat = obj.data.materials[0]


def img(kind):
    return next(n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image and kind in n.image.name)

base, rough = img("basecolor"), img("roughness")
W = base.size[0]
px = np.array(base.pixels[:], dtype=np.float32).reshape(-1, 4)
rg = np.array(rough.pixels[:], dtype=np.float32).reshape(-1, 4)
px[:, 3] = np.clip(1.0 - rg[:, 0], 0, 1)
alb = bpy.data.images.new(WHICH + "_albedo", W, W, alpha=True); alb.pixels[:] = px.ravel()
alb.filepath_raw = os.path.join(OUT_DIR, WHICH + "_albedo.png"); alb.file_format = "PNG"; alb.save()
for kind in ("normal", "metallic"):
    src = os.path.join(SRC_DIR, f"{WHICH}_{kind}.png")
    if os.path.exists(src): shutil.copyfile(src, os.path.join(OUT_DIR, f"{WHICH}_{kind}.png"))

obj.name = WHICH.capitalize(); obj.data.name = WHICH.capitalize()
for o in bpy.context.scene.objects: o.select_set(o == obj)
bpy.context.view_layer.objects.active = obj
bpy.ops.export_scene.fbx(
    filepath=os.path.join(OUT_DIR, WHICH.capitalize() + ".fbx"), use_selection=True, object_types={"MESH"},
    apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE",
    path_mode="STRIP", embed_textures=False, bake_anim=False)
print("[export_tool] exported", WHICH, "tris", sum(len(p.vertices) - 2 for p in obj.data.polygons), flush=True)
