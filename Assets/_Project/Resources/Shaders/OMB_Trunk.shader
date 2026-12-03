// One More Bite — the main birch trunk. Bark is drawn per pixel in the trunk's own space (so it stays sharp
// close up and falls with the tree): chalk-white birch bark with thin horizontal lenticels, dark "eye" patches
// where branches were, faint peeling strips, and rough dark fissured bark at the foot. Where the beaver has
// chewed, the vertex colour takes over (A = bark left, RGB = fresh light wood).
// _BARK_TEXTURE (Lisa's Meshy trees): the bark is a strip baked from the model's own trunk just above the
// lower trunk (u = around, v = up from _BarkTop), repeated mirrored downwards so it joins the model seamlessly.
Shader "OneMoreBite/Trunk"
{
    Properties
    {
        _White ("Bark", Color) = (0.93, 0.92, 0.87, 1)
        _Dark ("Marks", Color) = (0.12, 0.11, 0.10, 1)
        _Base ("Foot bark", Color) = (0.30, 0.27, 0.23, 1)
        _YOffset ("Pivot height", Float) = 0
        _Wrap ("Light Wrap", Range(0,1)) = 0.3
        _BarkMap ("Bark strip", 2D) = "white" {}
        _BarkNormal ("Bark normal", 2D) = "bump" {}
        _BarkTop ("Strip bottom height (top of the lower trunk)", Float) = 1.4
        _BarkBand ("Strip height", Float) = 1.4
        _BarkFlipU ("Flip around", Float) = 0
        _BarkDetail ("Bark relief (ridges/m, stretch, depth, strength)", Vector) = (6, 4, 0.3, 1)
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
            float _BarkTop, _BarkBand, _BarkFlipU;
            float4 _BarkDetail;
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
            #pragma multi_compile_local _ _BARK_TEXTURE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "OMB_Bark.hlsl"
            TEXTURE2D(_BarkMap); SAMPLER(sampler_BarkMap);
            TEXTURE2D(_BarkNormal); SAMPLER(sampler_BarkNormal);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half4 color : TEXCOORD2; float3 posOS : TEXCOORD3; half fog : TEXCOORD4; };

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }

            // the edge between bark and chewed wood: sharp, antialiased, and torn — it wanders on a
            // centimetre scale like bark bitten off, not a smooth line (m = metres around, up)
            half BarkLeft(half a, float2 m)
            {
                half rag = (vnoise(m * 28.0) - 0.5) * 0.34 + (vnoise(m * 75.0 + 3.7) - 0.5) * 0.16;
                half thr = 0.5 + rag;
                half fw = fwidth(a) * 0.75 + 1e-4;
                return smoothstep(thr - fw, thr + fw, a);
            }

            // freshly chewed wood: fibres along the trunk, the grooves the teeth leave across them, a darker
            // torn rim next to the bark; returns the wood colour and a bump for the light
            half3 ChewedWood(half3 baseWood, half a, float2 m, out half groove)
            {
                half fibre = vnoise(float2(m.x * 90.0, m.y * 9.0)) * 0.6 + vnoise(float2(m.x * 230.0, m.y * 20.0)) * 0.4;
                float wob = vnoise(float2(m.x * 6.0, m.y * 3.0)) * 5.0;
                groove = pow(abs(sin(m.y * 140.0 + wob)), 8.0) * (0.6 + 0.4 * vnoise(m * 17.0));
                half3 w = baseWood * (0.9 + 0.16 * fibre) * (1 - 0.22 * groove);
                half rim = 1 - smoothstep(0.12, 0.4, abs(a - 0.5));            // just inside the bark edge
                return w * lerp(1.0, 0.72, rim * step(a, 0.62));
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
                half3 n = normalize(i.normalWS);
                half bump = 0;
            #if defined(_BARK_TEXTURE)
                // strip coordinates: around the trunk, and mirrored down from the model's lowest ring
                float y = i.posOS.y + _YOffset;
                float ang = atan2(i.posOS.z, i.posOS.x);
                float u = ang / (2.0 * PI) + 0.5;
                if (_BarkFlipU > 0.5) u = 1.0 - u;
                float u2 = frac(u + 0.5);                                    // continuous across the atan2 seam
                float2 du = float2(ddx(u), ddy(u)), du2 = float2(ddx(u2), ddy(u2));
                if (dot(du2, du2) < dot(du, du)) du = du2;
                // Lisa's bark strip stretched once over the whole straight trunk: v = 0 at the model's lowest ring
                // (seamless join), 1 at the ground — no repeats, no mirror lines, no colour steps
                float v = 0.015 + 0.98 * saturate((_BarkTop - y) / max(_BarkTop, 0.1));   // skip the strip's baked edge row
                float2 dv = float2(ddx(v), ddy(v));
                float2 uv = float2(u, v);
                half3 barkTex = SAMPLE_TEXTURE2D_GRAD(_BarkMap, sampler_BarkMap, uv, float2(du.x, dv.x), float2(du.y, dv.y)).rgb;
                half3 nTS = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_BarkNormal, sampler_BarkNormal, uv, float2(du.x, dv.x), float2(du.y, dv.y)));
                half keepStrip = 0;
                // crisp relief of this species' bark
                float radius = length(i.posOS.xz);
                half shade; half3 nDet;
                OMB_BarkDetail(float2(ang * radius, y), _BarkDetail, shade, nDet);
                barkTex *= lerp(1.0, shade, _BarkDetail.w * lerp(1.0, 0.6, keepStrip));
                nTS = normalize(half3(nTS.x + nDet.x * _BarkDetail.w, nTS.y - nDet.y * _BarkDetail.w, nTS.z));   // detail +y is up, the frame's +y down
                // tangent frame of the cylinder: T = around (+u), B = up (the strip's +v points down)
                float3 tOS = float3(-sin(ang), 0, cos(ang)) * (_BarkFlipU > 0.5 ? -1.0 : 1.0);
                float3 tWS = normalize(TransformObjectToWorldDir(tOS));
                float3 bWS = normalize(TransformObjectToWorldDir(float3(0, -1, 0)));
                half3 nBark = normalize(nTS.x * tWS + nTS.y * bWS + nTS.z * n);
                float2 mWood = float2(ang * radius, y);
                half barkLeft = BarkLeft(i.color.a, mWood);
                half groove;
                half3 wood = ChewedWood(i.color.rgb, i.color.a, mWood, groove);
                half3 albedo = lerp(wood, barkTex, barkLeft);
                n = normalize(lerp(normalize(n + bWS * groove * 0.25), nBark, barkLeft));
            #else
                half3 bark = Bark(i.posOS, bump);
                float2 mWoodB = float2(atan2(i.posOS.z, i.posOS.x) * length(i.posOS.xz), i.posOS.y + _YOffset);
                half barkLeftB = BarkLeft(i.color.a, mWoodB);
                half grooveB;
                half3 albedo = lerp(ChewedWood(i.color.rgb, i.color.a, mWoodB, grooveB), bark, barkLeftB);
                // tiny carved feel: darken grooves slightly with the bump value
                albedo *= 1 - 0.18 * bump * barkLeftB;
            #endif
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
            #if defined(_BARK_TEXTURE)
                // exactly the light of OMB_TreeLit, so the lower trunk and Lisa's model above it read as one trunk
                half ndl = saturate((dot(n, l.direction) + 0.45) / 1.45);
                half back = pow(saturate(dot(-viewDir, l.direction)), 3) * 0.3;
                half rim = pow(1 - saturate(dot(n, viewDir)), 3) * 0.08;
                half3 col = albedo * (l.color * (ndl + back) * l.shadowAttenuation + SampleSH(n)) + rim * SampleSH(n);
            #else
                half ndl = saturate((dot(n, l.direction) + _Wrap) / (1 + _Wrap));
                half rim = pow(1 - saturate(dot(n, viewDir)), 3) * 0.12;
                half3 col = albedo * (l.color * ndl * l.shadowAttenuation + SampleSH(n)) + rim * SampleSH(n);
            #endif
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
