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
            #pragma require derivatives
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
                // Light the triangle as a single face. The vertex normal only sets its orientation.
                float3 face = cross(ddy(p), ddx(p));
                float3 n = dot(face, face) > 1e-20 ? normalize(face) : normalize(input.normalWS);
                n *= dot(n, input.normalWS) < 0.0 ? -1.0 : 1.0;
                float3 toEye = GetCameraPositionWS() - p;
                float distanceToEye = length(toEye);
                float overhead = 0.5 + 0.5 * dot(n, normalize(float3(-0.48, 0.78, 0.40)));
                float exterior = smoothstep(12.4, 13.15, length(p))
                    * saturate(0.5 + dot(normalize(input.normalWS), normalize(p)));
                float lamp = rcp(1.0 + 0.11 * distanceToEye * distanceToEye);
                float shade = lerp(0.18 + 0.47 * overhead + 0.29 * lamp, 0.32 + 0.68 * overhead, exterior);
                shade = floor(shade * 13.0 + 0.5) / 13.0;

                float3 texel = floor(p * 14.0);
                float patches = Noise((texel + 0.5) * 0.16);
                float grain = (Hash(texel) - 0.5) * saturate(1.25 - distanceToEye * 0.16);
                float snow = floor(saturate(0.28 + 0.62 * patches + 0.17 * grain) * 7.0) / 7.0;
                float3 albedo = lerp(float3(0.41, 0.50, 0.64), float3(0.82, 0.89, 0.95), snow);
                albedo = lerp(albedo, float3(0.77, 0.84, 0.90), exterior * 0.45);
                return half4(albedo * shade, 1.0);
            }
            ENDHLSL
        }
    }
}
