# Removes the stretched triangles that collapse decimation leaves inside a crown (a leaf collapsed onto a far
# neighbour becomes a sheet metres long — a green wall in front of the game camera). The trunk and the branch
# bases are kept whatever their size.
#   blender --background Art/Source/Meshy/<Tree>/<tree>_light.blend --python Art/Source/Meshy/clean_crown.py -- <tree>
# (build_tree.py calls clean() itself; this script re-cleans an existing light file and re-exports crown.fbx)
import bpy, bmesh, os, sys, math

TREES_R_H = {"maple": (0.46, 11.5), "spruce": (0.62, 13.0), "sakura": (0.80, 13.5), "oak": (1.00, 15.0),
             "willow": (1.22, 16.0), "baobab": (1.60, 17.0)}


def clean(obj, R, H, max_edge=1.0, log=print):
    bm = bmesh.new(); bm.from_mesh(obj.data)
    kill = []
    for f in bm.faces:
        c = f.calc_center_median()
        if math.hypot(c.x, c.y) < 2.2 * R and c.z < 0.45 * H: continue        # trunk and branch bases
        if max(e.calc_length() for e in f.edges) > max_edge: kill.append(f)
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.to_mesh(obj.data); bm.free()
    log("removed stretched triangles:", len(kill))
    return len(kill)


def fill_holes(obj, log=print):
    """Closes the small holes decimation leaves in bark and branches (boundary loops of up to 16 edges)."""
    me = obj.data
    wind = None
    if "Col" in me.color_attributes:
        ca = me.color_attributes["Col"]
        wind = [ca.data[i].color[3] for i in range(len(me.vertices))] if ca.domain == "POINT" else None
    bm = bmesh.new(); bm.from_mesh(me)
    # only bark and thick branches (wind weight ~0): leaves are open sheets and must stay open
    edges = [e for e in bm.edges if e.is_boundary and (wind is None or max(wind[e.verts[0].index], wind[e.verts[1].index]) < 0.1)]
    res = bmesh.ops.holes_fill(bm, edges=edges, sides=16)
    bmesh.ops.triangulate(bm, faces=res["faces"])
    bm.to_mesh(obj.data); bm.free()
    log("holes filled:", len(res["faces"]))


if __name__ == "__main__" and "--" in sys.argv:
    which = sys.argv[sys.argv.index("--") + 1]
    R, H = TREES_R_H[which]
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.abspath(os.path.join(here, "..", "..", "..", "Assets", "_Project", "Resources", "Trees", which.capitalize(), "crown.fbx"))
    crown = bpy.data.objects["Crown"]
    clean(crown, R, H)
    fill_holes(crown)
    for o in bpy.context.scene.objects: o.select_set(o == crown)
    bpy.context.view_layer.objects.active = crown
    bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", path_mode="STRIP",
                             embed_textures=False, bake_anim=False, colors_type="LINEAR")
    bpy.ops.wm.save_mainfile()
    print("[clean] exported", out)
