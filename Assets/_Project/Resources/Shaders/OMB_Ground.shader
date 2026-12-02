// One More Bite — meadow ground: soft patches of several greens, sun-bleached spots and a little earth,
// all from world-space noise (no tiling seams), wrapped light, shadows, fog. Vertex colour alpha < 1 marks
// trodden earth (e.g. around the trunk the beaver walks round).
Shader "OneMoreBite/Ground"
{
    Properties
    {
        _GrassDark ("Grass dark", Color) = (0.20, 0.38, 0.11, 1)
        _GrassMid ("Grass", Color) = (0.33, 0.55, 0.17, 1)
        _GrassLight ("Grass light", Color) = (0.52, 0.70, 0.25, 1)
        _Earth ("Earth", Color) = (0.42, 0.32, 0.20, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _GrassDark, _GrassMid, _GrassLight, _Earth;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half4 color : TEXCOORD2; half fog : TEXCOORD3; };

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }
            float fbm(float2 p) { float s = 0, a = 0.5; for (int k = 0; k < 4; k++) { s += a * vnoise(p); p *= 2.07; a *= 0.5; } return s; }

            Varyings vert (Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS; o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color; o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float2 w = i.positionWS.xz;
                float big = fbm(w * 0.08), mid = fbm(w * 0.35 + 7.3), fine = vnoise(w * 3.1);
                half3 g = lerp(_GrassDark.rgb, _GrassMid.rgb, smoothstep(0.25, 0.6, big));
                g = lerp(g, _GrassLight.rgb, smoothstep(0.55, 0.85, mid) * 0.7);
                g *= 0.92 + 0.16 * fine;                                     // fine grass texture
                half earth = saturate((1 - i.color.a) + smoothstep(0.78, 0.92, fbm(w * 0.5 + 3.1)) * 0.5);
                half3 albedo = lerp(g, _Earth.rgb * (0.9 + 0.2 * fine), earth);
                half3 n = normalize(i.normalWS);
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half ndl = saturate((dot(n, l.direction) + 0.3) / 1.3);
                half3 col = albedo * (l.color * ndl * l.shadowAttenuation + SampleSH(n));
                return half4(MixFog(col, i.fog), 1);
            }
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
