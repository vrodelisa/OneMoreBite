# Wooden plaques, twigs and leaves for the game UI (style of References/UI/menu-concept.png).
#   blender --background --factory-startup --python Art/Source/UI/build_plaques.py
# Renders top-down, transparent PNGs into Assets/_Project/Resources/UI/:
#   board_main.png   warm reddish board (menus, notices)        — drawn 9-sliced in the game
#   board_light.png  light board (buttons)
#   board_dark.png   darker board (rows, side panels)
#   twig.png         a short clay twig (leaves are separate so they can sway)
#   leaf.png         one leaf, stem at the bottom centre (rotation pivot)
import bpy, bmesh, math, os, random
from mathutils import Vector, noise

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(PROJECT, "Assets", "_Project", "Resources", "UI")
os.makedirs(OUT, exist_ok=True)


def srgb(c):
    return tuple(((v / 255) ** 2.2) for v in c) + (1,)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"
    sc.render.image_settings.color_mode = "RGBA"
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.75, 0.78, 0.82, 1)
    w.node_tree.nodes["Background"].inputs[1].default_value = 0.75
    key = bpy.data.lights.new("key", "SUN"); key.energy = 3.0; key.angle = math.radians(20)
    ko = bpy.data.objects.new("key", key); ko.rotation_euler = (math.radians(48), 0, math.radians(-135))
    sc.collection.objects.link(ko)
    return sc


def ortho_camera(sc, w, h, px_per_m=1000):
    cd = bpy.data.cameras.new("cam"); cd.type = "ORTHO"; cd.ortho_scale = max(w, h)
    cam = bpy.data.objects.new("cam", cd); cam.location = (0, 0, 5); sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.resolution_x = int(round(w * px_per_m)); sc.render.resolution_y = int(round(h * px_per_m))
    return cam


def wobbly_outline(w, h, r, seed, n=220, rough=0.012):
    """Rounded rectangle with hand-cut irregularities (chips and soft waves), centred at the origin."""
    rnd = random.Random(seed)
    pts = []
    # perimeter of a rounded rectangle sampled evenly
    hw, hh = w / 2 - r, h / 2 - r
    segs = [((hw, -hh), (hw, hh), 0), ((hw, hh), None, 1), ((hw, hh), (-hw, hh), 2), ((-hw, hh), None, 3),
            ((-hw, hh), (-hw, -hh), 4), ((-hw, -hh), None, 5), ((-hw, -hh), (hw, -hh), 6), ((hw, -hh), None, 7)]
    perim = 4 * (hw + hh) + 2 * math.pi * r
    chips = [(rnd.random(), rnd.uniform(0.01, 0.025), rnd.uniform(0.012, 0.03)) for _ in range(5)]
    for i in range(n):
        s = i / n * perim
        # walk the perimeter
        x = y = nx = ny = 0.0
        L = s
        for k in range(4):
            side = 2 * (hh if k % 2 == 0 else hw)
            if L <= side:
                if k == 0: x, y, nx, ny = hw + r, -hh + L, 1, 0
                if k == 1: x, y, nx, ny = hw - L, hh + r, 0, 1
                if k == 2: x, y, nx, ny = -hw - r, hh - L, -1, 0
                if k == 3: x, y, nx, ny = -hw + L, -hh - r, 0, -1
                break
            L -= side
            arc = math.pi / 2 * r
            if L <= arc:
                a = L / r
                cx, cy, a0 = [(hw, hh, 0), (-hw, hh, math.pi / 2), (-hw, -hh, math.pi), (hw, -hh, 1.5 * math.pi)][k]
                ang = a0 + a
                nx, ny = math.cos(ang), math.sin(ang)
                x, y = cx + nx * r, cy + ny * r
                break
            L -= arc
        t = i / n
        off = rough * noise.noise(Vector((t * 9.0, seed * 1.7, 0))) + rough * 0.5 * noise.noise(Vector((t * 31.0, seed, 3)))
        for c, depth, width in chips:
            d = min(abs(t - c), 1 - abs(t - c)) * perim
            if d < width: off -= depth * (1 - d / width) ** 2
        pts.append((x + nx * off, y + ny * off))
    return pts


def board_mesh(name, w, h, r, seed, thick=0.03):
    bm = bmesh.new()
    pts = wobbly_outline(w, h, r, seed)
    verts = [bm.verts.new((x, y, 0)) for x, y in pts]
    face = bm.faces.new(verts)
    ext = bmesh.ops.extrude_face_region(bm, geom=[face])
    top = [e for e in ext["geom"] if isinstance(e, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, vec=(0, 0, thick), verts=top)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    bev = ob.modifiers.new("bev", "BEVEL"); bev.width = thick * 0.55; bev.segments = 5; bev.limit_method = "ANGLE"
    return ob


def wood_material(name, base, light, dark, grain_scale=6.0, seed=0.0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; N = nt.nodes; L = nt.links
    bsdf = N["Principled BSDF"]; bsdf.inputs["Roughness"].default_value = 0.65
    tc = N.new("ShaderNodeTexCoord")
    mp = N.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (0.8, 3.2, 1.0)
    mp.inputs["Location"].default_value = (seed, seed * 0.37, 0)
    L.new(tc.outputs["Object"], mp.inputs["Vector"])
    nz = N.new("ShaderNodeTexNoise"); nz.inputs["Scale"].default_value = 3.0; nz.inputs["Detail"].default_value = 4
    wave = N.new("ShaderNodeTexWave"); wave.wave_type = "BANDS"; wave.bands_direction = "Y"
    wave.inputs["Scale"].default_value = grain_scale; wave.inputs["Distortion"].default_value = 11.0
    wave.inputs["Detail"].default_value = 3.0
    L.new(mp.outputs["Vector"], nz.inputs["Vector"])
    L.new(mp.outputs["Vector"], wave.inputs["Vector"])
    ramp = N.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.18; ramp.color_ramp.elements[0].color = srgb(dark)
    ramp.color_ramp.elements[1].position = 0.9; ramp.color_ramp.elements[1].color = srgb(light)
    e = ramp.color_ramp.elements.new(0.42); e.color = srgb(base)
    e2 = ramp.color_ramp.elements.new(0.62); e2.color = srgb(base)
    mix = N.new("ShaderNodeMix"); mix.data_type = "FLOAT"; mix.inputs["Factor"].default_value = 0.55
    L.new(wave.outputs["Fac"], mix.inputs["A"]); L.new(nz.outputs["Fac"], mix.inputs["B"])
    L.new(mix.outputs["Result"], ramp.inputs["Fac"])
    L.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])
    # a few carved lines / knots as bump
    bump = N.new("ShaderNodeBump"); bump.inputs["Strength"].default_value = 0.18
    L.new(wave.outputs["Fac"], bump.inputs["Height"]); L.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def rim_material(name, col):
    m = bpy.data.materials.new(name); m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = srgb(col)
    m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.7
    return m


def render(sc, path):
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("[plaques] wrote", path, flush=True)


# ── boards: one dark "under" slab (the thick outline seen in the concept) + the face board on top ──
BOARDS = {
    # name: size (m), corner radius, colours (base, light, dark), rim colour
    "board_main": ((1.00, 0.50), 0.07, ((165, 88, 45), (196, 118, 64), (112, 56, 26)), (78, 38, 18)),
    "board_light": ((1.00, 0.26), 0.11, ((226, 170, 112), (243, 198, 142), (184, 124, 74)), (120, 70, 34)),
    "board_dark": ((1.00, 0.26), 0.08, ((120, 66, 34), (146, 84, 44), (84, 44, 20)), (52, 26, 12)),
}
for i, (name, ((w, h), r, cols, rim)) in enumerate(BOARDS.items()):
    sc = reset()
    pad = 0.03
    ortho_camera(sc, w + pad * 2, h + pad * 2, px_per_m=1024)
    under = board_mesh(name + "_rim", w, h, r, seed=11 + i, thick=0.02)
    under.data.materials.append(rim_material(name + "_rimmat", rim))
    face = board_mesh(name, w - 0.03, h - 0.03, r * 0.85, seed=11 + i, thick=0.035)
    face.location.z = 0.012
    face.data.materials.append(wood_material(name + "_wood", *cols, grain_scale=2.2 + 0.4 * i, seed=i * 3.1))
    render(sc, os.path.join(OUT, name + ".png"))

# ── twig (branch without leaves) and a leaf ──
def tube(points, r0, r1, mat):
    curve = bpy.data.curves.new("twig", "CURVE"); curve.dimensions = "3D"
    sp = curve.splines.new("BEZIER"); sp.bezier_points.add(len(points) - 1)
    for bp, p in zip(sp.bezier_points, points):
        bp.co = p; bp.handle_left_type = bp.handle_right_type = "AUTO"
    for k, bp in enumerate(sp.bezier_points):
        bp.radius = r0 + (r1 - r0) * k / (len(points) - 1)
    curve.bevel_depth = 1.0; curve.bevel_resolution = 6; curve.resolution_u = 16
    ob = bpy.data.objects.new("twig", curve); bpy.context.scene.collection.objects.link(ob)
    ob.data.materials.append(mat)
    return ob

sc = reset()
ortho_camera(sc, 0.36, 0.20, px_per_m=1400)
bark = bpy.data.materials.new("bark"); bark.use_nodes = True
bn = bark.node_tree.nodes; bsdf_b = bn["Principled BSDF"]; bsdf_b.inputs["Roughness"].default_value = 0.7
nzb = bn.new("ShaderNodeTexNoise"); nzb.inputs["Scale"].default_value = 60
rb = bn.new("ShaderNodeValToRGB"); rb.color_ramp.elements[0].color = srgb((92, 52, 26)); rb.color_ramp.elements[1].color = srgb((128, 78, 42))
bark.node_tree.links.new(nzb.outputs["Fac"], rb.inputs["Fac"]); bark.node_tree.links.new(rb.outputs["Color"], bsdf_b.inputs["Base Color"])
t1 = tube([(-0.16, -0.06, 0), (-0.06, -0.03, 0), (0.04, 0.02, 0), (0.15, 0.07, 0)], 0.016, 0.007, bark)
t2 = tube([(-0.02, -0.01, 0), (0.02, 0.05, 0), (0.035, 0.085, 0)], 0.009, 0.005, bark)   # small side shoot
for t in (t1, t2): t.data.use_fill_caps = True
render(sc, os.path.join(OUT, "twig.png"))

sc = reset()
ortho_camera(sc, 0.12, 0.16, px_per_m=1400)
bm = bmesh.new()
# leaf: pointed teardrop (round base, sharp tip) in the XY plane, base at y = -0.06; cupped along the midrib
n = 48
rim_pts = []
for k in range(n + 1):
    u = k / n                                    # 0 = base, 1 = tip
    y = -0.06 + u * 0.125
    wdt = 0.044 * (math.sin(math.pi * min(1.0, u * 1.12)) ** 0.75) * (1.0 - 0.55 * u)
    rim_pts.append((wdt, y))
outline = rim_pts + [(-x, y) for x, y in reversed(rim_pts[1:-1])]
verts = [bm.verts.new((x, y, 0)) for x, y in outline]
f = bm.faces.new(verts)
bmesh.ops.triangulate(bm, faces=[f])
bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=2, use_grid_fill=True)
for v in bm.verts:
    v.co.z = 0.010 * (1 - min(1, abs(v.co.x) / 0.045)) ** 2
me = bpy.data.meshes.new("leaf"); bm.to_mesh(me); bm.free()
leaf = bpy.data.objects.new("leaf", me); sc.collection.objects.link(leaf)
for p in me.polygons: p.use_smooth = True
sol = leaf.modifiers.new("t", "SOLIDIFY"); sol.thickness = 0.004
lm = bpy.data.materials.new("leafmat"); lm.use_nodes = True
nt = lm.node_tree; bsdf = nt.nodes["Principled BSDF"]
tc = nt.nodes.new("ShaderNodeTexCoord"); sep = nt.nodes.new("ShaderNodeSeparateXYZ")
nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])
ab = nt.nodes.new("ShaderNodeMath"); ab.operation = "ABSOLUTE"; nt.links.new(sep.outputs["X"], ab.inputs[0])
ramp = nt.nodes.new("ShaderNodeValToRGB")
ramp.color_ramp.elements[0].position = 0.0; ramp.color_ramp.elements[0].color = srgb((200, 230, 120))   # light midrib
ramp.color_ramp.elements[1].position = 0.0035; ramp.color_ramp.elements[1].color = srgb((132, 192, 58))
e = ramp.color_ramp.elements.new(0.03); e.color = srgb((112, 174, 46))
nt.links.new(ab.outputs[0], ramp.inputs["Fac"]); nt.links.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])
bsdf.inputs["Roughness"].default_value = 0.45
leaf.data.materials.append(lm)
stem = tube([(0, -0.078, 0.004), (0, -0.064, 0.006), (0, -0.05, 0.008)], 0.0035, 0.0025, bark) if False else None
render(sc, os.path.join(OUT, "leaf.png"))
