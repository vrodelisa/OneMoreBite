# Renders Lisa's original (left) next to the light game version (right) from several sides.
#   blender --background --factory-startup --python Art/Source/Tripo/preview_tripo.py -- <beaver|woodpecker> <out_dir>
import bpy, sys, os, math, mathutils

HERE = os.path.dirname(os.path.abspath(__file__))
ARGS = sys.argv[sys.argv.index("--") + 1:]
WHICH, OUT = ARGS[0], ARGS[1]
os.makedirs(OUT, exist_ok=True)
sys.path.insert(0, HERE)
from tripo_common import CFG as ALL_CFG, place
CFG = ALL_CFG[WHICH]

bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, WHICH.capitalize(), WHICH + "_light.blend"))
sc = bpy.context.scene
low = bpy.data.objects[WHICH]
TOOL = "height" not in CFG
bb = [mathutils.Vector(c) for c in low.bound_box]
BMIN = mathutils.Vector(map(min, *[(v.x, v.y, v.z) for v in bb])); BMAX = mathutils.Vector(map(max, *[(v.x, v.y, v.z) for v in bb]))
# characters stand on their feet at the origin; tools are framed around their bounding box centre
OFFSET = -(BMIN + BMAX) / 2 + mathutils.Vector((0, 0, (BMAX.z - BMIN.z) / 2)) if TOOL else mathutils.Vector()
H = max(low.dimensions) if TOOL else low.dimensions.z
tris_low = sum(len(p.vertices) - 2 for p in low.data.polygons)

# original, oriented and scaled the same way, placed to the left
bpy.ops.import_scene.fbx(filepath=os.path.join(HERE, CFG["src"]))
high = [o for o in sc.objects if o.type == "MESH" and o != low][0]
me = high.data
place(high, CFG)
tris_high = sum(len(p.vertices) - 2 for p in me.polygons)
for p in me.polygons: p.use_smooth = True
# a truncated original normal map (woodpecker) would show as blotches: render that original without it
for n in high.data.materials[0].node_tree.nodes:
    if n.type == "NORMAL_MAP" and n.inputs["Color"].links:
        img = n.inputs["Color"].links[0].from_node.image
        if img is None or img.size[0] == 0:
            for l in list(n.outputs["Normal"].links): high.data.materials[0].node_tree.links.remove(l)

# make sure the light material shows the colour + normal maps
for n in low.data.materials[0].node_tree.nodes:
    if n.type == "TEX_IMAGE" and n.image and "basecolor" in n.image.name:
        low.data.materials[0].node_tree.nodes.active = n

# lighting & render
sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items.keys() else "BLENDER_EEVEE_NEXT"
sc.render.resolution_x, sc.render.resolution_y = 1400, 760
sc.view_settings.view_transform = "Standard"
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.32, 0.36, 0.42, 1)
w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.9
for name, rot, en in (("key", (50, 0, -35), 3.2), ("fill", (60, 0, 150), 1.2)):
    l = bpy.data.lights.new(name, "SUN"); l.energy = en
    lo = bpy.data.objects.new(name, l); lo.rotation_euler = [math.radians(a) for a in rot]
    sc.collection.objects.link(lo)
cam_d = bpy.data.cameras.new("cam"); cam_d.lens = 70
cam = bpy.data.objects.new("cam", cam_d); sc.collection.objects.link(cam); sc.camera = cam

def shoot(tag, yaw, pitch=8, zoom=1.0, focus_z=0.5, gap=None, solo=None):
    gap = gap if gap is not None else max(low.dimensions.x, low.dimensions.y) * 1.25
    high.location = (0, 0, 0); low.location = (0, 0, 0)
    high.hide_render = solo == "light"; low.hide_render = solo == "original"
    if solo: gap = 0
    # place the pair side by side relative to the camera direction
    d = mathutils.Vector((math.sin(math.radians(yaw)), -math.cos(math.radians(yaw)), 0))
    side = mathutils.Vector((math.cos(math.radians(yaw)), math.sin(math.radians(yaw)), 0))
    high.location = -side * gap / 2 + OFFSET; low.location = side * gap / 2 + OFFSET
    target = mathutils.Vector((0, 0, H * focus_z)) if not TOOL else mathutils.Vector((0, 0, (BMAX.z - BMIN.z) * focus_z))
    dist = (max(gap * 1.15, H * 0.6) + H * 0.9) * 2.4 / zoom
    cam.location = target + d * dist * math.cos(math.radians(pitch)) + mathutils.Vector((0, 0, dist * math.sin(math.radians(pitch))))
    cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = os.path.join(OUT, f"{WHICH}_{tag}.png")
    bpy.ops.render.render(write_still=True)
    print("WROTE", sc.render.filepath, flush=True)

shoot("front", 0)
shoot("threequarter", 40)
shoot("side", 90)
shoot("back", 180)
shoot("threequarter_back", 220)
fz, fyaw, fzoom = {"beaver": (0.78, 25, 1.9), "woodpecker": (0.72, -35, 1.5),
                   "axe": (0.85, 60, 2.4), "chainsaw": (0.5, 120, 1.8)}[WHICH]
for who in ("original", "light"):
    shoot("face_" + who, fyaw, pitch=4, zoom=fzoom, focus_z=fz, solo=who)
print("TRIS", tris_high, tris_low, "HEIGHT", round(H, 3), flush=True)
