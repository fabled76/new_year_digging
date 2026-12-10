Shader "Hidden/Snowball/PSX Screen"
{
    Properties
    {
        [HideInInspector] _PsxScreenParameters("Pixel Size, Color Reduction, Levels, Dither", Vector) = (1, 0.45, 32, 0.55)
        [HideInInspector] _DitherPixelSize("Dither Pixel Size", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "PSX Screen"
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _PsxScreenParameters;
                float _DitherPixelSize;
            CBUFFER_END

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float pixelSize = max(_PsxScreenParameters.x, 1.0);
                if (pixelSize > 1)
                    uv = (floor(uv * _BlitTexture_TexelSize.zw / pixelSize) + 0.5)
                        * pixelSize * _BlitTexture_TexelSize.xy;
                half4 source = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                // Use the PSX Shader Kit's ordered 4x4 pattern for the whole frame.
                const half offsets[16] = { -4, 0, -3, 1, 2, -2, 3, -1, -3, 1, -4, 0, 3, -1, 2, -2 };
                uint2 dotPosition = (uint2)(input.positionCS.xy / max(_DitherPixelSize, 1.0));
                half offset = offsets[(dotPosition.x & 3u) + (dotPosition.y & 3u) * 4u] * _PsxScreenParameters.w / 8.0h;
                half steps = max(_PsxScreenParameters.z - 1, 1.0h);
                half3 sdr = LinearToSRGB(saturate(source.rgb));
                half3 quantized = floor(sdr * steps + 0.5h + offset) / steps;
                half3 color = SRGBToLinear(saturate(quantized)) + max(source.rgb - 1, 0);
                return half4(lerp(source.rgb, color, _PsxScreenParameters.y), source.a);
            }
            ENDHLSL
        }
    }
}
