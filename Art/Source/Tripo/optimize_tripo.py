# Lightens Lisa's Tripo models for the game without replacing them.
#   blender --background --factory-startup --python Art/Source/Tripo/optimize_tripo.py -- <beaver|woodpecker|axe|chainsaw>
# Steps: import the original FBX -> face -Y (Blender front), stand on z=0, scale to game height ->
# collapse-decimate a copy to the target triangle count -> new UV unwrap -> bake base colour and a
# normal map (fine fur strokes / feather edges) from the 1.9M-triangle original onto the light mesh ->
# save <name>_light.blend + baked textures next to this script (rigging/animation is a separate step).
import bpy, bmesh, sys, os, math, mathutils

HERE = os.path.dirname(os.path.abspath(__file__))
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
WHICH = ARGS[0] if ARGS else "beaver"

sys.path.insert(0, HERE)
from tripo_common import CFG as ALL_CFG, place
CFG = ALL_CFG[WHICH]
OUT_DIR = os.path.join(HERE, WHICH.capitalize())


def log(*a):
    print("[optimize]", *a, flush=True)


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=os.path.join(HERE, CFG["src"]))
high = [o for o in bpy.context.scene.objects if o.type == "MESH"][0]
high.name = WHICH + "_high"

# --- orient, scale and place ------------------------------------------------------------------
me = high.data
s = place(high, CFG, log)
log("scale", round(s, 4), "high tris", sum(len(p.vertices) - 2 for p in me.polygons))

# --- light copy ------------------------------------------------------------------------------
low = high.copy(); low.data = high.data.copy(); low.name = WHICH
bpy.context.scene.collection.objects.link(low)
bpy.context.view_layer.objects.active = low
for o in bpy.context.scene.objects: o.select_set(o == low)
# merge tiny islands / duplicate verts first, then decimate in two passes (more stable)
bm = bmesh.new(); bm.from_mesh(low.data)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
bm.to_mesh(low.data); bm.free()
cur = sum(len(p.vertices) - 2 for p in low.data.polygons)
for target in (CFG["tris"] * 6, CFG["tris"]):
    m = low.modifiers.new("dec", "DECIMATE"); m.ratio = target / cur; m.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=m.name)
    cur = sum(len(p.vertices) - 2 for p in low.data.polygons)
log("low tris", cur)
for p in low.data.polygons: p.use_smooth = True

# new non-overlapping UVs for the light mesh (decimation tears the original atlas)
while low.data.uv_layers: low.data.uv_layers.remove(low.data.uv_layers[0])
low.data.uv_layers.new(name="UVMap")
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.004, area_weight=0.0)
bpy.ops.uv.pack_islands(margin=0.003, rotate=True)
bpy.ops.object.mode_set(mode="OBJECT")

# --- bake ------------------------------------------------------------------------------------
sc = bpy.context.scene
sc.render.engine = "CYCLES"
sc.cycles.device = "CPU"
sc.cycles.samples = 4
sc.render.bake.use_selected_to_active = True
sc.render.bake.use_cage = False
size = max(high.dimensions)
sc.render.bake.cage_extrusion = 0.012 * size
sc.render.bake.max_ray_distance = 0.03 * size
sc.render.bake.margin = 8

hmat = high.data.materials[0]
# the original normal map is used only if it loaded (the woodpecker's copy arrived truncated)
for n in hmat.node_tree.nodes:
    if n.type == "NORMAL_MAP":
        tex = n.inputs["Color"].links[0].from_node if n.inputs["Color"].links else None
        if tex is None or tex.image is None or tex.image.size[0] == 0:
            for l in list(n.outputs["Normal"].links): hmat.node_tree.links.remove(l)
            log("original normal map unusable -> geometry only")
lmat = bpy.data.materials.new(WHICH + "_mat"); lmat.use_nodes = True
low.data.materials.clear(); low.data.materials.append(lmat)
nt = lmat.node_tree
bsdf = nt.nodes["Principled BSDF"]


def bake(kind, name, colorspace):
    img = bpy.data.images.new(name, CFG["tex"], CFG["tex"], alpha=False)
    img.colorspace_settings.name = colorspace
    node = nt.nodes.new("ShaderNodeTexImage"); node.image = img
    nt.nodes.active = node
    for o in sc.objects: o.select_set(o in (high, low))
    bpy.context.view_layer.objects.active = low
    if kind == "DIFFUSE":
        sc.render.bake.use_pass_direct = False; sc.render.bake.use_pass_indirect = False
        sc.render.bake.use_pass_color = True
    bpy.ops.object.bake(type=kind)
    img.filepath_raw = os.path.join(OUT_DIR, name + ".png"); img.file_format = "PNG"
    img.save()
    log("baked", name)
    return node

# metal parts (axe blade, saw bar) have no diffuse colour in a metallic material: bake the colour with the
# metallic input switched off, and the metallic mask on its own (emission bake of the original metallic map)
bsdf_h = next(n for n in hmat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
met_link = bsdf_h.inputs["Metallic"].links[0] if bsdf_h.inputs["Metallic"].links else None
met_src = met_link.from_socket if met_link else None
if met_link: hmat.node_tree.links.remove(met_link)
bsdf_h.inputs["Metallic"].default_value = 0.0
col = bake("DIFFUSE", WHICH + "_basecolor", "sRGB")
if met_src is not None and CFG.get("metal"):
    out = next(n for n in hmat.node_tree.nodes if n.type == "OUTPUT_MATERIAL")
    old = out.inputs["Surface"].links[0].from_socket
    emi = hmat.node_tree.nodes.new("ShaderNodeEmission")
    hmat.node_tree.links.new(met_src, emi.inputs["Color"])
    hmat.node_tree.links.new(emi.outputs["Emission"], out.inputs["Surface"])
    met = bake("EMIT", WHICH + "_metallic", "Non-Color")
    nt.links.new(met.outputs["Color"], bsdf.inputs["Metallic"])
    hmat.node_tree.links.new(old, out.inputs["Surface"])
nt.links.new(col.outputs["Color"], bsdf.inputs["Base Color"])
nrm = bake("NORMAL", WHICH + "_normal", "Non-Color")
nmap = nt.nodes.new("ShaderNodeNormalMap")
nt.links.new(nrm.outputs["Color"], nmap.inputs["Color"])
nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
rough = bake("ROUGHNESS", WHICH + "_roughness", "Non-Color")  # glossy eyes, nose, teeth
nt.links.new(rough.outputs["Color"], bsdf.inputs["Roughness"])
nt.nodes.active = col  # viewport "texture" shading shows the colour map

# keep only the light model in the working file
bpy.data.objects.remove(high, do_unlink=True)
for img in list(bpy.data.images):
    if img.users == 0: bpy.data.images.remove(img)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, WHICH + "_light.blend"))
d = low.dimensions
log("done", WHICH, "dims", tuple(round(v, 3) for v in d), "tris", cur)
