// One More Bite — daytime sky: soft vertical gradient, warm glow around the sun, slowly drifting fluffy
// clouds (procedural, no textures), horizon haze that matches the fog colour.
Shader "OneMoreBite/Sky"
{
    Properties
    {
        _Top ("Top", Color) = (0.30, 0.55, 0.88, 1)
        _Horizon ("Horizon", Color) = (0.78, 0.88, 0.96, 1)
        _Ground ("Below horizon", Color) = (0.55, 0.65, 0.55, 1)
        _SunGlow ("Sun glow", Color) = (1.0, 0.92, 0.75, 1)
        _CloudCol ("Clouds", Color) = (1, 1, 1, 1)
        _CloudShade ("Cloud shade", Color) = (0.72, 0.78, 0.88, 1)
        _CloudCover ("Cloud cover", Range(0,1)) = 0.45
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Top, _Horizon, _Ground, _SunGlow, _CloudCol, _CloudShade;
                half _CloudCover;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings vert (Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.dir = v.positionOS.xyz; return o; }

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }
            float fbm(float2 p) { float s = 0, a = 0.5; for (int k = 0; k < 5; k++) { s += a * vnoise(p); p *= 2.03; a *= 0.5; } return s; }

            half4 frag (Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half h = d.y;
                half3 sky = lerp(_Horizon.rgb, _Top.rgb, pow(saturate(h), 0.55));
                if (h < 0) sky = lerp(_Horizon.rgb, _Ground.rgb, saturate(-h * 4));
                float3 sunDir = GetMainLight().direction;
                half sd = saturate(dot(d, sunDir));
                sky += _SunGlow.rgb * (pow(sd, 8) * 0.35 + pow(sd, 200) * 1.5);
                // clouds on a dome: project onto a plane above, fade towards the horizon
                if (h > 0.02)
                {
                    float2 uv = d.xz / (h + 0.12) * 1.6 + float2(_Time.y * 0.004, _Time.y * 0.0015);
                    float c = fbm(uv);
                    float cover = smoothstep(1 - _CloudCover, 1 - _CloudCover + 0.22, c);
                    float shade = fbm(uv + sunDir.xz * 0.08);
                    half3 cc = lerp(_CloudShade.rgb, _CloudCol.rgb, saturate(0.5 + (c - shade) * 3));
                    cc += _SunGlow.rgb * pow(sd, 6) * 0.25;
                    sky = lerp(sky, cc, cover * smoothstep(0.02, 0.25, h) * 0.95);
                }
                return half4(sky, 1);
            }
            ENDHLSL
        }
    }
}
