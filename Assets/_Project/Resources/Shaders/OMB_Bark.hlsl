// One More Bite — crisp bark detail shared by the lower trunk (OMB_Trunk, _BARK_TEXTURE) and the trunk of Lisa's
// tree models (OMB_TreeLit). The baked Meshy textures are soft close up; this adds the bark's own relief per pixel:
// fissures running along the trunk with ridges between them, species-tuned (_BarkDetail: x = ridges per metre
// around, y = how much longer than wide they are, z = depth/contrast, w = strength 0..1).
#ifndef OMB_BARK_INCLUDED
#define OMB_BARK_INCLUDED

float OMB_Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
float OMB_Noise(float2 p)
{
    float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    return lerp(lerp(OMB_Hash(i), OMB_Hash(i + float2(1, 0)), f.x), lerp(OMB_Hash(i + float2(0, 1)), OMB_Hash(i + 1), f.x), f.y);
}

// height of the bark surface (0 = bottom of a furrow, 1 = top of a plate) at (metres around, metres up):
// furrows winding up the trunk, plates between them broken across at random heights, a fine grain on top
float OMB_BarkHeight(float2 m, float4 d)
{
    float2 p = float2(m.x * d.x, m.y * d.x / max(d.y, 0.1));
    // the furrows wander sideways every half metre or so of height, whatever the species' stretch
    float warp = (OMB_Noise(float2(p.x * 1.1, m.y * 1.6) + 3.1) - 0.5) * 0.75 + (OMB_Noise(float2(p.x * 2.3, m.y * 4.2) + 7.7) - 0.5) * 0.3
               + (OMB_Noise(float2(p.x * 0.18, m.y * 0.5) + 1.3) - 0.5) * 1.2;
    float col = p.x + warp;
    float cell = floor(col);
    float fx = abs(frac(col) - 0.5);                                    // 0.5 on a furrow
    float width = lerp(0.30, 0.44, OMB_Noise(float2(cell * 1.7, p.y * 0.4)));   // furrows widen and narrow
    float furrow = smoothstep(width, width + 0.07, fx);
    float py = p.y * 0.55 + OMB_Hash(float2(cell, 1.0)) * 7.0;
    float fy = abs(frac(py) - 0.5);
    // breaks across a plate are soft and short-lived, never straight hairlines that read as texture seams
    float crack = smoothstep(0.30, 0.5, fy) * step(0.55, OMB_Hash(float2(cell, floor(py)))) * 0.35;
    float round_ = 1 - pow(fx * 2, 3) * 0.35;                           // plates are rounded across
    float grain = OMB_Noise(m * d.x * 16.0 + 5.3) * 0.6 + OMB_Noise(m * d.x * 37.0 + 1.7) * 0.4;
    float h = (1 - furrow) * (1 - crack * 0.75) * round_;
    return saturate(h * 0.8 + (grain - 0.5) * 0.38 + 0.12);
}

// albedo multiplier and tangent-space normal (around, up, out) of the bark relief
void OMB_BarkDetail(float2 m, float4 d, out half shade, out half3 nTS)
{
    float e = 0.003;
    float h = OMB_BarkHeight(m, d);
    float hx = OMB_BarkHeight(m + float2(e, 0), d);
    float hy = OMB_BarkHeight(m + float2(0, e), d);
    float depth = d.z * 0.04;                                    // fissures a few centimetres deep
    nTS = normalize(half3(-(hx - h) / e * depth, -(hy - h) / e * depth, 1));
    shade = lerp(1 - saturate(d.z * 0.9), 1 + d.z * 0.2, h);
}
#endif
