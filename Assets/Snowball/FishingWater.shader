Shader "Snowball/Fishing Water"
{
    Properties
    {
        _DeepColor("Deep Water", Color) = (0.03, 0.13, 0.19, 1)
        _RippleColor("Ripple", Color) = (0.19, 0.43, 0.49, 1)
        _RippleSpeed("Ripple Speed", Range(0, 3)) = 0.8
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Water Surface"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _RippleColor;
                float _RippleSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.positionWS.xz;
                float t = _Time.y * _RippleSpeed;
                float wave = sin(dot(p, float2(23.0, 29.0)) - t
                    + sin(dot(p, float2(-17.0, 9.0)) + t * 0.60) * 0.78);
                float reflected = 1.0 - saturate(GetWorldSpaceNormalizeViewDir(input.positionWS).y);
                half sheen = smoothstep(0.52, 0.98, wave) * (0.18 + reflected * 0.42);
                return half4(lerp(_DeepColor.rgb, _RippleColor.rgb, sheen), 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
