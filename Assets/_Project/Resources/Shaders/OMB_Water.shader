// One More Bite — the willow's lake: gently moving water (procedural ripples, no textures), sky reflection by
// fresnel, sun glints, lighter shallow water and a soft foam line round the island (_IslandR) and the far shore
// (_ShoreR). Expanding rings (_Ring0..3: xy = centre, z = radius, w = strength) are drawn on top — the rings
// spreading from the fallen willow.
Shader "OneMoreBite/Water"
{
    Properties
    {
        _Deep ("Deep", Color) = (0.12, 0.30, 0.34, 1)
        _Shallow ("Shallow", Color) = (0.30, 0.52, 0.46, 1)
        _SkyCol ("Sky reflection", Color) = (0.70, 0.84, 0.92, 1)
        _IslandR ("Island radius", Float) = 7
        _ShoreR ("Far shore radius", Float) = 24
        _Alpha ("Opacity", Range(0,1)) = 0.9
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Deep, _Shallow, _SkyCol;
                float _IslandR, _ShoreR, _IslandMin;
                float4 _IslandA, _IslandP, _ShoreA, _ShoreP;
                half _Alpha;
            CBUFFER_END
            float4 _Ring0, _Ring1, _Ring2, _Ring3;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half fog : TEXCOORD1; };

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }
            float waves(float2 p, float t)
            {
                return vnoise(p * 0.9 + float2(t * 0.25, t * 0.13)) * 0.6 + vnoise(p * 2.3 - float2(t * 0.31, -t * 0.2)) * 0.3
                     + vnoise(p * 5.1 + float2(-t * 0.5, t * 0.4)) * 0.1;
            }
            float ring(float2 p, float4 r)
            {
                if (r.w <= 0) return 0;
                float d = distance(p, r.xy) - r.z;
                return r.w * exp(-d * d * 6.0) * sin(d * 9.0 + 1.5);
            }

            Varyings vert (Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionWS = ws; o.positionCS = TransformWorldToHClip(ws);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float2 p = i.positionWS.xz; float t = _Time.y;
                float e = 0.06;
                float rings = ring(p, _Ring0) + ring(p, _Ring1) + ring(p, _Ring2) + ring(p, _Ring3);
                float h0 = waves(p, t) + rings;
                float hx = waves(p + float2(e, 0), t) + ring(p + float2(e, 0), _Ring0) + ring(p + float2(e, 0), _Ring1) + ring(p + float2(e, 0), _Ring2) + ring(p + float2(e, 0), _Ring3);
                float hz = waves(p + float2(0, e), t) + ring(p + float2(0, e), _Ring0) + ring(p + float2(0, e), _Ring1) + ring(p + float2(0, e), _Ring2) + ring(p + float2(0, e), _Ring3);
                float3 n = normalize(float3(-(hx - h0) / e * 0.08, 1, -(hz - h0) / e * 0.08));
                float r = length(p);
                float ang = atan2(p.y, p.x);
                float islR = max(_IslandMin, _IslandR + dot(_IslandA, sin(float4(ang, 2 * ang, 3 * ang, 5 * ang) + _IslandP)));
                float shoR = _ShoreR + dot(_ShoreA, sin(float4(ang, 2 * ang, 3 * ang, 5 * ang) + _ShoreP));
                // shallow near the island and the far shore
                float shallow = saturate(1 - (r - islR) / 3.0) + saturate(1 - (shoR - r) / 4.0);
                half3 baseCol = lerp(_Deep.rgb, _Shallow.rgb, saturate(shallow));
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                float fres = pow(1 - saturate(dot(n, v)), 4) * 0.85 + 0.06;
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 h = normalize(l.direction + v);
                float spec = pow(saturate(dot(n, h)), 180) * 2.2 * l.shadowAttenuation;
                half3 col = lerp(baseCol * (0.55 + 0.45 * l.shadowAttenuation) * (l.color * 0.5 + SampleSH(float3(0, 1, 0))), _SkyCol.rgb, fres) + spec * l.color;
                // foam at the waterline
                float foam = smoothstep(0.55, 0.0, abs(r - islR - 0.15)) * 0.8 + smoothstep(0.7, 0.0, abs(r - shoR)) * 0.35;
                foam *= 0.55 + 0.45 * vnoise(p * 3 + t * 0.6);
                col = lerp(col, half3(0.92, 0.95, 0.95), saturate(foam) * 0.6 + saturate(abs(rings)) * 0.25);
                return half4(MixFog(col, i.fog), saturate(_Alpha + fres * 0.1));
            }
            ENDHLSL
        }
    }
}
