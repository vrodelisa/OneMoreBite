# Shared settings for Lisa's Tripo models: where each original lives and how it is turned, scaled and pivoted
# for the game. Used by optimize_tripo.py (light game mesh) and preview_tripo.py (original vs light renders).
import math
import mathutils

CFG = {
    # characters: yaw turns the face to -Y (Blender front), height in metres, feet on z = 0
    "beaver": dict(src="Beaver/tripo_convert_b9209d40-d3fa-4a1d-b164-cde1e3dc67b5.fbx",
                   yaw=-90, height=0.80, tris=22000, tex=2048),
    "woodpecker": dict(src="Woodpecker/tripo_convert_6005121b-1414-4def-9e42-ce942e8e84fe.fbx",
                       yaw=90, height=0.36, tris=9000, tex=2048),
    # tools: length along their long axis; pivot = the point that touches the trunk
    "axe": dict(src="Axe/tripo_convert_1d6d80c7-8887-4b76-b6b4-634b96004bc2.fbx",
                yaw=90, length=0.70, axis="z", pivot="blade_edge", tris=5000, tex=1024, metal=True),
    "chainsaw": dict(src="Chainsaw/tripo_convert_b2186128-3b59-4fee-8ae2-21137911fb99.fbx",
                     yaw=90, length=0.85, axis="y", pivot="bar_tip", tris=9000, tex=2048, metal=True),
    # menu: hanging title sign (4 ropes in the original, rebuilt to 2 by split_sign.py) and the button frame
    "sign": dict(src="Sign/tripo_convert_4188c3b3-5ca5-422f-b40c-e1db896aec06.fbx",
                 yaw=0, length=2.0, axis="x", pivot="center", tris=16000, tex=2048, metal=True),
    "button": dict(src="Button/tripo_convert_68afdf01-766b-459e-baa2-6a642546e8b8.fbx",
                   yaw=0, length=1.0, axis="x", pivot="center", tris=6000, tex=2048, metal=False),
}


def place(obj, cfg, log=print):
    """Bakes orientation, scale and pivot of an imported original into its mesh. Returns the scale."""
    me = obj.data
    rot = mathutils.Matrix.Rotation(math.radians(cfg["yaw"]), 4, "Z")
    me.transform(rot @ obj.matrix_world)
    obj.matrix_world = mathutils.Matrix.Identity(4)
    zs = [v.co.z for v in me.vertices]
    zmin, zmax = min(zs), max(zs)
    if "height" in cfg:
        s = cfg["height"] / (zmax - zmin)
        # centre horizontally on the feet (lowest 4%), so a tail does not shift the pivot
        low_pts = [v.co for v in me.vertices if v.co.z < zmin + 0.04 * (zmax - zmin)]
        cx = sum(p.x for p in low_pts) / len(low_pts)
        cy = sum(p.y for p in low_pts) / len(low_pts)
        me.transform(mathutils.Matrix.Scale(s, 4) @ mathutils.Matrix.Translation((-cx, -cy, -zmin)))
    else:
        ax = "xyz".index(cfg["axis"])
        vals = [v.co[ax] for v in me.vertices]
        s = cfg["length"] / (max(vals) - min(vals))
        me.transform(mathutils.Matrix.Scale(s, 4))
        co = [v.co for v in me.vertices]
        if cfg["pivot"] == "center":
            mn = mathutils.Vector((min(p.x for p in co), min(p.y for p in co), min(p.z for p in co)))
            mx = mathutils.Vector((max(p.x for p in co), max(p.y for p in co), max(p.z for p in co)))
            me.transform(mathutils.Matrix.Translation(-(mn + mx) / 2))
            me.update()
            log("pivot centre", tuple(round(v, 3) for v in (mn + mx) / 2))
            return s
        if cfg["pivot"] == "blade_edge":
            # axe: handle along +Z, blade edge facing -Y; pivot = middle of the cutting edge
            top = max(p.z for p in co); bot = min(p.z for p in co)
            head = [p for p in co if p.z > bot + 0.62 * (top - bot)]
            ymin = min(p.y for p in head)
            edge = [p for p in head if p.y < ymin + 0.012]
        else:
            # chainsaw: bar along -Y; pivot = the rounded tip of the bar
            ymin = min(p.y for p in co)
            edge = [p for p in co if p.y < ymin + 0.01]
        piv = mathutils.Vector((sum(p.x for p in edge), sum(p.y for p in edge), sum(p.z for p in edge))) / len(edge)
        piv.y = ymin
        me.transform(mathutils.Matrix.Translation(-piv))
        log("pivot", tuple(round(v, 3) for v in piv))
    me.update()
    return s
