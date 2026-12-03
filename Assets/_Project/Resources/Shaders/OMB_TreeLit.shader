// One More Bite — Lisa's Meshy trees (central crown and background trees, Art/Source/Meshy/build_tree.py).
// Baked colour + normal map, the same soft wrapped clay light as the characters, two-sided leaves with a little
// sunlight shining through, wind from the vertex colour alpha (0 = trunk, 1 = leaf tips), GPU instancing for
// the background forests.
// _FocusFade (central tree only): leaves and branches between the camera and the beaver dissolve (dithered),
// and so does anything right in front of the camera, so the beaver, the notch and the gift effects stay in view.
// Globals set by the game: _OMB_Focus (xyz = beaver head, w = radius), _OMB_Focus2 (xyz = bite spot).
Shader "OneMoreBite/TreeLit"
{
    Properties
    {
        _BaseMap ("Base", 2D) = "white" {}
        _NormalMap ("Normal", 2D) = "bump" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _NormalStrength ("Normal Strength", Range(0,2)) = 1
        _Wrap ("Light Wrap", Range(0,1)) = 0.45
        _Translucency ("Back light", Range(0,1)) = 0.3
        _Wind ("Wind", Range(0,1)) = 0.3
        _FocusFade ("Make way for the beaver", Float) = 0
        _HueShift ("Per-instance colour variation", Range(0,1)) = 0
        _BarkDetail ("Bark relief (ridges/m, stretch, depth, strength)", Vector) = (6, 4, 0.3, 0)
        _BarkMap ("Bark strip of the lower trunk", 2D) = "white" {}
        _BarkTop ("Join height", Float) = 1.5
        _BarkBand ("Strip height", Float) = 1.4
        _JoinBlend ("Blend into the lower trunk at the join", Float) = 0
        _JoinU ("Strip around: x = sign, y = offset", Vector) = (1, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _NormalStrength, _Wrap, _Translucency, _Wind, _FocusFade, _HueShift;
            float4 _BarkDetail;
            float _BarkTop, _BarkBand, _JoinBlend;
            float4 _JoinU;
        CBUFFER_END
        float4 _OMB_Focus, _OMB_Focus2;

        float3 WindOffset(float3 posWS, float3 pivotWS, float weight)
        {
            float t = _Time.y;
            float phase = dot(pivotWS.xz, float2(0.13, 0.17)) + dot(posWS.xz, float2(0.05, 0.04));
            float gust = 0.6 + 0.4 * sin(t * 0.37 + pivotWS.x * 0.05);
            float sway = sin(t * 1.1 + phase) * 0.6 + sin(t * 2.3 + phase * 2.3) * 0.25;
            float flutter = sin(t * 6.0 + dot(posWS, float3(3.1, 2.3, 2.7))) * 0.18;
            float a = _Wind * weight * gust;
            return float3(sway + flutter, flutter * 0.4, (sway * 0.6 - flutter)) * a * 0.22;
        }

        // 4x4 ordered dither, 0..1
        float Dither(float2 px)
        {
            const float m[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
            int2 p = int2(px) & 3;
            return (m[p.y * 4 + p.x] + 0.5) / 16.0;
        }

        // how much a point should give way: in front of the camera, or on the sight line to the beaver / the bite
        // foliage = wind weight (vertex alpha): the trunk and the thick branches never dissolve
        float FocusFade(float3 posWS, float foliage)
        {
            if (_FocusFade < 0.5 || foliage < 0.05) return 0;
            float3 cam = _WorldSpaceCameraPos;
            float near = 1 - saturate((distance(posWS, cam) - 0.8) / 1.2);
            float f = near;
            [unroll] for (int k = 0; k < 2; k++)
            {
                float3 target = k == 0 ? _OMB_Focus.xyz : _OMB_Focus2.xyz;
                float3 seg = target - cam;
                float len2 = max(dot(seg, seg), 1e-4);
                float t = saturate(dot(posWS - cam, seg) / len2);
                float3 closest = cam + seg * t;
                float r = _OMB_Focus.w * lerp(0.55, 1.0, t);
                float d = distance(posWS, closest);
                float inside = (1 - smoothstep(r * 0.7, r, d)) * step(t, 0.97);
                f = max(f, inside);
            }
            return f * smoothstep(0.05, 0.25, foliage);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "OMB_Bark.hlsl"

            TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            TEXTURE2D(_BarkMap);   SAMPLER(sampler_BarkMap);

            struct Attributes
            {
                float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0; half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2; float2 uv : TEXCOORD3; half fog : TEXCOORD4; half3 tint : TEXCOORD5;
                half foliage : TEXCOORD6; float3 pivotWS : TEXCOORD7; float3 posOS : TEXCOORD8;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float3 pivot = TransformObjectToWorld(float3(0, 0, 0));
                ws += WindOffset(ws, pivot, saturate(v.color.a));
                VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = n.normalWS;
                o.tangentWS = float4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fog = ComputeFogFactor(o.positionCS.z);
                // background trees: each one a slightly different shade (from its position)
                float h = frac(sin(dot(pivot.xz, float2(12.9898, 78.233))) * 43758.5453);
                o.tint = lerp(1.0.xxx, lerp(half3(0.86, 0.9, 0.82), half3(1.12, 1.06, 0.95), h), _HueShift);
                o.foliage = saturate(v.color.a);
                o.pivotWS = pivot;
                o.posOS = v.positionOS.xyz;
                return o;
            }

            half4 frag (Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float fade = FocusFade(i.positionWS, i.foliage);
                if (fade > 0.001) clip(Dither(i.positionCS.xy) - fade);

                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb * i.tint;
                half joinW = 0;
                if (_JoinBlend > 0.5)
                {
                    // the trunk's lowest 45 cm takes on the lower trunk's bark strip (in the model's own space, where
                    // the strip was baked: z up, angle around z), so bark pattern, scale and colour run on unbroken
                    float hz = -i.posOS.z;                        // the imported model is z-down in its own space
                    joinW = (1 - smoothstep(_BarkTop + 0.05, _BarkTop + 0.45, hz)) * (1 - smoothstep(0.02, 0.12, i.foliage));
                    if (joinW > 0.001)
                    {
                        float ang = atan2(i.posOS.y, i.posOS.x);
                        float u = frac(ang / (2.0 * PI) * _JoinU.x + _JoinU.y);
                        float u2 = frac(u + 0.5);
                        float2 du = float2(ddx(u), ddy(u)), du2 = float2(ddx(u2), ddy(u2));
                        if (dot(du2, du2) < dot(du, du)) du = du2;
                        float vv = 0.015 + 0.98 * saturate((hz - _BarkTop) / _BarkBand);
                        float2 dv = float2(ddx(vv), ddy(vv));
                        half3 strip = SAMPLE_TEXTURE2D_GRAD(_BarkMap, sampler_BarkMap, float2(u, vv), float2(du.x, dv.x), float2(du.y, dv.y)).rgb;
                        albedo = lerp(albedo, strip * _BaseColor.rgb, joinW);
                    }
                }
                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uv), _NormalStrength * (1 - joinW));
                float3 nW = normalize(i.normalWS) * (front ? 1 : -1);
                float3 bitangent = i.tangentWS.w * cross(nW, i.tangentWS.xyz);
                half3 n = normalize(TransformTangentToWorld(nTS, half3x3(i.tangentWS.xyz, bitangent, nW)));
                if (joinW > 0.001)
                {
                    // shade like the round lower trunk right at the join: no light/dark line along the seam
                    float3 nCyl = normalize(TransformObjectToWorldDir(float3(i.posOS.x, i.posOS.y, 0)));
                    n = normalize(lerp(n, nCyl, joinW));
                }
                // crisp bark relief on the trunk and the thick branches (cylindrical around the tree's axis)
                half bark = _BarkDetail.w * (1 - smoothstep(0.03, 0.2, i.foliage)) * (1 - smoothstep(10.0, 18.0, distance(i.positionWS, _WorldSpaceCameraPos)));
                if (bark > 0.01)
                {
                    float3 p = i.positionWS - i.pivotWS;
                    float ang = atan2(p.z, p.x), rad = max(length(p.xz), 0.2);
                    half shade; half3 nDet;
                    OMB_BarkDetail(float2(ang * rad, p.y), _BarkDetail, shade, nDet);
                    albedo *= lerp(1.0, shade, bark);
                    float3 tW = normalize(float3(-sin(ang), 0, cos(ang)));
                    float3 bW = float3(0, 1, 0);
                    n = normalize(n + (nDet.x * tW + nDet.y * bW) * bark);
                }

                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half atten = l.shadowAttenuation * l.distanceAttenuation;
                half ndl = saturate((dot(n, l.direction) + _Wrap) / (1 + _Wrap));
                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                half back = pow(saturate(dot(-viewDir, l.direction)), 3) * _Translucency;
                half3 ambient = SampleSH(n);
                half rim = pow(1 - saturate(dot(n, viewDir)), 3) * 0.08;
                half3 col = albedo * (l.color * (ndl + back) * atten + ambient) + rim * ambient;
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                ws += WindOffset(ws, TransformObjectToWorld(float3(0, 0, 0)), saturate(v.color.a));
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ld = normalize(_LightPosition - ws);
                #else
                    float3 ld = _LightDirection;
                #endif
                float4 pos = TransformWorldToHClip(ApplyShadowBias(ws, n, ld));
                #if UNITY_REVERSED_Z
                    pos.z = min(pos.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    pos.z = max(pos.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = pos;
                return o;
            }
            half4 frag (Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 ws : TEXCOORD0; half foliage : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert (Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                ws += WindOffset(ws, TransformObjectToWorld(float3(0, 0, 0)), saturate(v.color.a));
                o.ws = ws; o.positionCS = TransformWorldToHClip(ws); o.foliage = saturate(v.color.a);
                return o;
            }
            half frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float fade = FocusFade(i.ws, i.foliage);
                if (fade > 0.001) clip(Dither(i.positionCS.xy) - fade);
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 ws : TEXCOORD1; half foliage : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert (Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                ws += WindOffset(ws, TransformObjectToWorld(float3(0, 0, 0)), saturate(v.color.a));
                o.ws = ws; o.positionCS = TransformWorldToHClip(ws); o.normalWS = TransformObjectToWorldNormal(v.normalOS); o.foliage = saturate(v.color.a);
                return o;
            }
            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float fade = FocusFade(i.ws, i.foliage);
                if (fade > 0.001) clip(Dither(i.positionCS.xy) - fade);
                return half4(NormalizeNormalPerPixel(i.normalWS), 0);
            }
            ENDHLSL
        }
    }
}
