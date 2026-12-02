# Background trees get vertex colours too (white, alpha = wind weight rising with height): without them the GPU
# reads undefined wind weights and the instanced trees explode across the screen.
#   blender --background Art/Source/Meshy/<Tree>/<tree>_light.blend --python Art/Source/Meshy/far_colours.py -- <tree>
import bpy, os, sys


def far_colours(obj):
    me = obj.data
    for a in list(me.color_attributes): me.color_attributes.remove(a)
    zs = [v.co.z for v in me.vertices]; lo, hi = min(zs), max(zs)
    ca = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    for v in me.vertices:
        h = (v.co.z - lo) / max(1e-4, hi - lo)
        ca.data[v.index].color = (1, 1, 1, max(0.0, (h - 0.3) / 0.7) ** 1.5)


if __name__ == "__main__" and "--" in sys.argv:
    which = sys.argv[sys.argv.index("--") + 1]
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.abspath(os.path.join(here, "..", "..", "..", "Assets", "_Project", "Resources", "Trees", which.capitalize(), "far.fbx"))
    far = bpy.data.objects["Far"]
    far_colours(far)
    for o in bpy.context.scene.objects: o.select_set(o == far)
    bpy.context.view_layer.objects.active = far
    bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", path_mode="STRIP",
                             embed_textures=False, bake_anim=False, colors_type="LINEAR")
    bpy.ops.wm.save_mainfile()
    print("[far] exported", out)
