Shader "Snowball/Packed Snow"
{
    Properties
    {
        [HideInInspector] _Cull("Cull", Float) = 2
        _ShellRadius("Shell Radius", Float) = 15.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Snow Surface"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma require derivatives
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _ShellRadius;
            CBUFFER_END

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
                half fogFactor : TEXCOORD3;
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    half3 localLighting : TEXCOORD4;
                #endif
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    float4 shadowCoord : TEXCOORD2;
                #endif
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionWS = position.positionWS;
                output.positionCS = position.positionCS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    output.localLighting = VertexLighting(output.positionWS, output.normalWS);
                #endif
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    output.shadowCoord = GetShadowCoord(position);
                #endif
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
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

            half3 SnowLight(Light light, float3 normal)
            {
                half facing = saturate(dot(normal, light.direction));
                return light.color * facing * light.distanceAttenuation * light.shadowAttenuation;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = input.positionWS;
                // Light the triangle as a single face. The vertex normal only sets its orientation.
                float3 face = cross(ddy(p), ddx(p));
                float3 n = dot(face, face) > 1e-20 ? normalize(face) : normalize(input.normalWS);
                n *= dot(n, input.normalWS) < 0.0 ? -1.0 : 1.0;
                float exterior = smoothstep(_ShellRadius - 2.4, _ShellRadius - 1.65, length(p))
                    * saturate(0.5 + dot(normalize(input.normalWS), normalize(p)));
                float4 shadowCoord = 0;
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    shadowCoord = input.shadowCoord;
                #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    shadowCoord = TransformWorldToShadowCoord(p);
                #endif
                Light key = GetMainLight(shadowCoord);
                float direct = saturate(dot(n, key.direction)) * key.shadowAttenuation;
                direct = floor(direct * 9.0 + 0.5) / 9.0;
                InputData inputData = (InputData)0;
                inputData.positionWS = p;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV);
                half3 localLighting = 0;
                #if defined(_ADDITIONAL_LIGHTS)
                    const half4 shadowMask = half4(1, 1, 1, 1);
                    #if USE_CLUSTER_LIGHT_LOOP
                        UNITY_LOOP for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                        {
                            localLighting += SnowLight(GetAdditionalLight(lightIndex, p, shadowMask), n);
                        }
                    #endif
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        localLighting += SnowLight(GetAdditionalLight(lightIndex, p, shadowMask), n);
                    LIGHT_LOOP_END
                #elif defined(_ADDITIONAL_LIGHTS_VERTEX)
                    localLighting = input.localLighting;
                #endif
                half3 ambient = max(SampleSH(n), half3(0.23, 0.29, 0.39));
                half3 lighting = ambient * ao.indirectAmbientOcclusion
                    + (key.color * direct * 0.46 + localLighting * 0.46) * ao.directAmbientOcclusion;

                float3 texel = floor(p * 14.0);
                float patches = Noise((texel + 0.5) * 0.16);
                float grain = Hash(texel) - 0.5;
                float snow = floor(saturate(0.28 + 0.62 * patches + 0.17 * grain) * 7.0) / 7.0;
                float3 albedo = lerp(float3(0.41, 0.50, 0.64), float3(0.82, 0.89, 0.95), snow);
                albedo = lerp(albedo, float3(0.77, 0.84, 0.90), exterior * 0.45);
                return half4(MixFog(albedo * lighting, input.fogFactor), 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
