// One More Bite — round soft particles (saw smoke, sawdust): a disc from the billboard UVs, soft or crisp edge,
// tinted by the particle colour and lit only by the ambient + a little sun so it sits in the scene.
// Lives in Resources so it is always included in builds.
Shader "OneMoreBite/SoftParticle"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1,1,1,1)
        _Softness ("Edge softness", Range(0.02,1)) = 0.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Softness;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; half fog : TEXCOORD1; };
            Varyings vert (Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag (Varyings i) : SV_Target
            {
                half r = length(i.uv * 2.0 - 1.0);
                half disc = 1.0 - smoothstep(1.0 - _Softness, 1.0, r);
                half4 c = _BaseColor * i.color;
                half3 light = SampleSH(half3(0, 1, 0)) + GetMainLight().color * 0.45;
                half3 col = MixFog(c.rgb * light, i.fog);
                return half4(col, c.a * disc);
            }
            ENDHLSL
        }
    }
}
