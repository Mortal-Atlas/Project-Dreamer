Shader "DreamMachine/Toon"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1, 0.86, 0.74, 1)
        _Color ("Color", Color) = (1, 0.86, 0.74, 1)
        _IdColor ("Id", Color) = (0, 0, 0, 1)
        _Shade ("Shade", Range(0, 1)) = 0.55
        _Band ("Band", Range(0, 1)) = 0.45
    }
    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 pushed = input.positionOS.xyz + normalize(input.normalOS) * 0.03;
                output.positionCS = TransformObjectToHClip(pushed);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return half4(0.16, 0.12, 0.14, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Shade;
                float _Band;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float key = saturate(dot(normal, normalize(float3(0.35, 0.86, 0.32))));
                float cool = saturate(dot(normal, normalize(float3(-0.2, 0.4, -0.6))));
                float band = key > _Band ? 1.0 : (key > _Band * 0.45 ? 0.72 : _Shade);
                float3 warm = _BaseColor.rgb * band;
                float3 shadowTint = float3(0.55, 0.62, 0.78);
                float3 color = lerp(warm * shadowTint, warm, band);
                color += cool * 0.06;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
