// One More Bite — simple transparent lit shader for TEMPORARY effects (ice shield, rain, sparkles).
Shader "OneMoreBite/SimpleTransparent"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.8,0.9,1,0.5)
        _UseVertexColor ("Use Vertex Color", Float) = 0
        _RimStrength ("Rim", Range(0,2)) = 0.8
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _UseVertexColor;
                half _RimStrength;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half4 color : TEXCOORD2; half fog : TEXCOORD3; };
            Varyings vert (Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS; o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = lerp(half4(1,1,1,1), v.color, _UseVertexColor);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }
            half4 frag (Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                Light l = GetMainLight();
                half ndl = saturate(dot(n, l.direction) * 0.5 + 0.5);
                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                half rim = pow(1.0 - saturate(dot(n, viewDir)), 2.0) * _RimStrength;
                half4 c = _BaseColor * i.color;
                half3 col = c.rgb * (l.color * ndl + SampleSH(n)) + rim * half3(1,1,1) * 0.6;
                col = MixFog(col, i.fog);
                return half4(col, saturate(c.a + rim * 0.35));
            }
            ENDHLSL
        }
    }
}
