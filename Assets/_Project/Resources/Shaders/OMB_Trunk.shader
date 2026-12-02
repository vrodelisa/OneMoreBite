// One More Bite — the main birch trunk. Bark is drawn per pixel in the trunk's own space (so it stays sharp
// close up and falls with the tree): chalk-white birch bark with thin horizontal lenticels, dark "eye" patches
// where branches were, faint peeling strips, and rough dark fissured bark at the foot. Where the beaver has
// chewed, the vertex colour takes over (A = bark left, RGB = fresh light wood).
Shader "OneMoreBite/Trunk"
{
    Properties
    {
        _White ("Bark", Color) = (0.93, 0.92, 0.87, 1)
        _Dark ("Marks", Color) = (0.12, 0.11, 0.10, 1)
        _Base ("Foot bark", Color) = (0.30, 0.27, 0.23, 1)
        _YOffset ("Pivot height", Float) = 0
        _Wrap ("Light Wrap", Range(0,1)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _White, _Dark, _Base;
            float _YOffset;
            half _Wrap;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half4 color : TEXCOORD2; float3 posOS : TEXCOORD3; half fog : TEXCOORD4; };

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }

            Varyings vert (Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS; o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color; o.posOS = v.positionOS.xyz; o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half3 Bark(float3 p, out half bump)
            {
                float y = p.y + _YOffset;
                float ang = atan2(p.z, p.x);                 // −π..π around the trunk
                float u = ang * 0.34 * 6.0;                  // ≈ metres around a 0.34 m trunk, ×6 for detail
                // thin horizontal lenticels: short dark dashes, a few longer ones
                float band = vnoise(float2(u * 0.7, y * 34.0));
                float dashLen = vnoise(float2(u * 2.6 + 13.0, y * 34.0));
                float fw = fwidth(band) * 1.5 + 0.004;                  // crisp edge at any distance
                float lent = smoothstep(0.80 - fw, 0.80 + fw, band) * smoothstep(0.4, 0.55, dashLen);
                // dark "eye" patches (old branch scars), wider than tall
                float en = vnoise(float2(u * 0.45 + 41.0, y * 2.6));
                float efw = fwidth(en) * 1.5 + 0.004;
                float eyes = smoothstep(0.83 - efw, 0.83 + efw, en) * 0.9;
                // soft grey peeling strips and cream variation
                float peel = vnoise(float2(u * 0.25 + 7.0, y * 6.0));
                half3 c = _White.rgb * (0.9 + 0.12 * peel);
                c = lerp(c, c * half3(0.95, 0.93, 0.9), smoothstep(0.55, 0.75, vnoise(float2(u * 0.12, y * 0.9))));
                c = lerp(c, _Dark.rgb, saturate(lent * 0.95 + eyes));
                // rough dark fissured bark at the foot, fading up to ~0.7 m with ragged edge
                float foot = 1 - smoothstep(0.15, 0.75, y + (vnoise(float2(u * 1.3, 3.0)) - 0.5) * 0.35);
                float fiss = smoothstep(0.35, 0.65, vnoise(float2(u * 3.0, y * 1.5)));
                c = lerp(c, lerp(_Base.rgb, _Base.rgb * 0.55, fiss), foot);
                bump = lent * 0.6 + eyes * 0.3 + foot * fiss * 0.8;
                return c;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half bump;
                half3 bark = Bark(i.posOS, bump);
                half3 albedo = lerp(i.color.rgb, bark, saturate(i.color.a));
                half3 n = normalize(i.normalWS);
                // tiny carved feel: darken grooves slightly with the bump value
                albedo *= 1 - 0.18 * bump * i.color.a;
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half ndl = saturate((dot(n, l.direction) + _Wrap) / (1 + _Wrap));
                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                half rim = pow(1 - saturate(dot(n, viewDir)), 3) * 0.12;
                half3 col = albedo * (l.color * ndl * l.shadowAttenuation + SampleSH(n)) + rim * SampleSH(n);
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            float4 vert (Attributes v) : SV_POSITION
            {
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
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
                return pos;
            }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; };
            float4 vert (Attributes v) : SV_POSITION { return TransformObjectToHClip(v.positionOS.xyz); }
            half frag () : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vert (Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(v.normalOS); return o; }
            half4 frag (Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
