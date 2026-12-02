# Evens out the bark strip with Lisa's crown texture right at the join (top of the game's lower trunk): mean
# colour of the crown texture on the trunk just above the cut vs the bottom of the strip → per-channel gain.
#   blender --background Art/Source/Meshy/<Tree>/<tree>_light.blend --python Art/Source/Meshy/match_bark.py -- <tree>
import bpy, os, sys, math
import numpy as np

CUTS = {"maple": (0.46, 1.45), "spruce": (0.62, 1.55), "sakura": (0.80, 1.65), "oak": (1.00, 1.75),
        "willow": (1.22, 1.85), "baobab": (1.60, 2.05)}


def match(which, crown, res_dir, log=print):
    R, cut = CUTS[which]
    me = crown.data
    uv = me.uv_layers.active.data
    albedo = bpy.data.images.load(os.path.join(res_dir, "crown_albedo.png"))
    W, H = albedo.size
    px = np.array(albedo.pixels[:], dtype=np.float32).reshape(H, W, 4)
    cols = []
    for p in me.polygons:
        c = p.center
        if cut < c.z < cut + 0.35 and math.hypot(c.x, c.y) < R * 1.3:
            for li in p.loop_indices:
                u, v = uv[li].uv
                cols.append(px[min(H - 1, int(v * H)), min(W - 1, int(u * W))][:3])
    model = np.mean(cols, 0)
    bark = bpy.data.images.load(os.path.join(res_dir, "bark_albedo.png"))
    bw, bh = bark.size
    bp = np.array(bark.pixels[:], dtype=np.float32).reshape(bh, bw, 4)
    strip = bp[: max(2, bh // 6), :, :3].reshape(-1, 3).mean(0)       # bottom rows = the join
    gain = np.clip(model / np.maximum(strip, 1e-4), 0.6, 1.6)
    bp[:, :, :3] = np.clip(bp[:, :, :3] * gain, 0, 1)
    bark.pixels[:] = bp.ravel(); bark.save()
    log("bark matched to the model:", which, "model", model.round(3), "strip", strip.round(3), "gain", gain.round(3))


if __name__ == "__main__" and "--" in sys.argv:
    w = sys.argv[sys.argv.index("--") + 1]
    here = os.path.dirname(os.path.abspath(__file__))
    match(w, bpy.data.objects["Crown"], os.path.abspath(os.path.join(here, "..", "..", "..", "Assets", "_Project", "Resources", "Trees", w.capitalize())))
