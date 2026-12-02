# Renders the glade kit side by side (vertex colours) for review: Docs/Screenshots/glade_kit/
import bpy, os, math
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
SRC = os.path.join(PROJECT, "Assets", "_Project", "Resources", "Glade")
OUT = os.path.join(PROJECT, "Docs", "Screenshots", "glade_kit"); os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
mat = bpy.data.materials.new("vc"); mat.use_nodes = True
nt = mat.node_tree; ca = nt.nodes.new("ShaderNodeVertexColor"); ca.layer_name = "Col"
bs = nt.nodes["Principled BSDF"]; bs.inputs["Roughness"].default_value = 0.8
nt.links.new(ca.outputs["Color"], bs.inputs["Base Color"])


def place(name, x, y=0.0, s=1.0):
    before = set(sc.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(SRC, name + ".fbx"))
    for o in set(sc.objects) - before:
        if o.type == "MESH":
            o.data.materials.clear(); o.data.materials.append(mat)
        if o.parent is None:
            o.location = (x, y, 0); o.scale = (s, s, s)

place("birch_bg_a", -9); place("birch_bg_b", -5.5); place("leafy_bg_a", -1); place("spruce_bg_a", 4)
place("bush_a", 8, -2); place("bush_b", 9.6, -1.2); place("stone_a", 7.4, -3.4); place("stone_b", 9.4, -3.2)
for i in range(14):
    place("grass_a" if i % 2 else "grass_b", 6.0 + (i % 7) * 0.35, -4.6 - (i // 7) * 0.4)
place("flower_daisy", 7.2, -5.6); place("flower_yellow", 7.6, -5.5); place("flower_bell", 8.0, -5.7)
bpy.ops.mesh.primitive_plane_add(size=60); g = bpy.context.active_object
gm = bpy.data.materials.new("g"); gm.use_nodes = True
gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.16, 0.30, 0.08, 1); g.data.materials.append(gm)
sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x, sc.render.resolution_y = 1800, 900
sc.view_settings.view_transform = "AgX"
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.70, 0.90, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 1.0
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sun.data.energy = 4; sun.rotation_euler = (math.radians(50), 0, math.radians(-30))
sc.collection.objects.link(sun)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); cam.data.lens = 35; sc.collection.objects.link(cam); sc.camera = cam
cam.location = (0, -26, 7); cam.rotation_euler = (Vector((0, 0, 4.5)) - cam.location).to_track_quat("-Z", "Y").to_euler()
sc.render.filepath = os.path.join(OUT, "01_kit_overview.png"); bpy.ops.render.render(write_still=True)
cam.data.lens = 50; cam.location = (8, -9.5, 1.6); cam.rotation_euler = (Vector((8, -3.5, 0.3)) - cam.location).to_track_quat("-Z", "Y").to_euler()
sc.render.filepath = os.path.join(OUT, "02_kit_closeup.png"); bpy.ops.render.render(write_still=True)
print("[preview] done", flush=True)
