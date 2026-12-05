Shader "Snowball/Packed Snow"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Snow Surface"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise(float3 p)
            {
                float3 cell = floor(p);
                float3 t = frac(p);
                t = t * t * (3.0 - 2.0 * t);
                float4 row = lerp(
                    float4(Hash(cell), Hash(cell + float3(0, 1, 0)),
                           Hash(cell + float3(0, 0, 1)), Hash(cell + float3(0, 1, 1))),
                    float4(Hash(cell + float3(1, 0, 0)), Hash(cell + float3(1, 1, 0)),
                           Hash(cell + float3(1, 0, 1)), Hash(cell + float3(1, 1, 1))), t.x);
                return lerp(lerp(row.x, row.y, t.y), lerp(row.z, row.w, t.y), t.z);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = input.positionWS;
                float3 n = normalize(input.normalWS);
                float3 toEye = GetCameraPositionWS() - p;
                float distanceToEye = length(toEye);
                float facing = saturate(dot(n, normalize(toEye)));
                float overhead = saturate(dot(n, normalize(float3(-0.4, 0.85, 0.34))));
                float exterior = smoothstep(12.4, 13.15, length(p)) * saturate(0.5 + dot(n, normalize(p)));
                float drift = Noise(p * 1.4);
                float grain = Noise(p * 34.0);
                grain = lerp(grain, 0.5, smoothstep(3.0, 8.0, distanceToEye));
                float layers = 0.5 + 0.5 * sin(p.y * 6.5 + drift * 2.7 + p.x * 0.32);
                float crystal = smoothstep(0.77, 0.97, grain);
                float lamp = (0.25 + 0.75 * facing) / (1.0 + 0.13 * distanceToEye * distanceToEye);
                float shade = 0.13 + overhead * 0.15 + lamp * 0.73;
                shade = lerp(shade, 0.39 + 0.58 * overhead, exterior * 0.85);
                float3 ice = lerp(float3(0.21, 0.43, 0.68), float3(0.83, 0.94, 1.0),
                                  0.42 * layers + 0.27 * drift + 0.31 * grain);
                ice = lerp(ice, float3(0.82, 0.92, 0.99), exterior * 0.6);
                return half4(ice * shade + crystal * 0.24 * lamp, 1.0);
            }
            ENDHLSL
        }
    }
}
