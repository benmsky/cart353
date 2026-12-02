// crystals: mostly self lit gems. deep core, brighter toward the tip and the edges,
// every flat facet a slightly different brightness, sharp white glints, fresnel rim, random sparkle
// uv0.x = base to tip, uv1.x = phase
Shader "Hollow Glow/Crystal"
{
    Properties
    {
        // renamed from the old ones so the existing material picks up these defaults without a rebuild
        _Core ("Core", Color) = (0.09, 0.02, 0.26, 1)
        _Tip ("Tip", Color) = (0.62, 0.3, 1, 1)
        _Edge ("Edge", Color) = (0.9, 0.78, 1, 1)
        _Brightness ("Brightness", Float) = 1.5
        _SparkleSpeed ("Sparkle Speed", Float) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Core;
                float4 _Tip;
                float4 _Edge;
                float _Brightness;
                float _SparkleSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 along : TEXCOORD0;
                float2 crystal : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float along : TEXCOORD2;
                float phase : TEXCOORD3;
                float fogFactor : TEXCOORD4;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.along = input.along.x;
                output.phase = input.crystal.x;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            // stable random 0-1 per facet (flat shaded, so every pixel on a face has the same normal)
            float FacetRandom(float3 normal)
            {
                return frac(sin(dot(round(normal * 50.0), float3(12.9898, 78.233, 37.719))) * 43758.5453);
            }

            // tight shiny highlight
            float Glint(float3 normal, float3 lightDir, float3 view, float power)
            {
                return pow(saturate(dot(normal, normalize(lightDir + view))), power);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float ndv = saturate(dot(normal, view));
                float along = saturate(input.along);
                float time = _Time.y;

                // deep core at the base, glowing toward the tip
                float3 body = lerp(_Core.rgb, _Tip.rgb, pow(along, 1.4));
                // looking straight into a face = seeing into the dark inside, grazing faces light up
                body *= lerp(0.5, 1.2, pow(1.0 - ndv, 1.3));
                // each facet its own brightness, reads as cut gem instead of plastic
                body *= lerp(0.65, 1.25, FacetRandom(normal));
                float3 color = body * _Brightness;

                // bright edges facing away
                color += _Edge.rgb * pow(1.0 - ndv, 4.0) * 1.1;

                // glints from a pretend light up above, more toward the tip
                color += _Edge.rgb * Glint(normal, normalize(float3(0.3, 1.0, 0.2)), view, 70.0) * (0.4 + along) * 1.2;

                // slow breathing + rare flash
                float breath = 0.85 + 0.15 * sin(time * 0.8 + input.phase * 6.2831);
                float flash = pow(saturate(sin(time * _SparkleSpeed * (0.7 + input.phase) + input.phase * 40.0)), 40.0);
                color *= breath;
                color += _Edge.rgb * flash * 2.5 * along;

                // room lights: a little shading + sharp glints on the facets
                uint lightCount = GetAdditionalLightsCount();
                float3 lit = 0;
                float3 shine = 0;
                #if USE_FORWARD_PLUS || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = input.positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light light = GetAdditionalLight(lightIndex, input.positionWS);
                        float3 reach = light.color * light.distanceAttenuation;
                        lit += reach * saturate(dot(normal, light.direction));
                        shine += reach * Glint(normal, light.direction, view, 90.0);
                    LIGHT_LOOP_END
                #else
                    for (uint lightIndex = 0u; lightIndex < lightCount; ++lightIndex)
                    {
                        Light light = GetAdditionalLight(lightIndex, input.positionWS);
                        float3 reach = light.color * light.distanceAttenuation;
                        lit += reach * saturate(dot(normal, light.direction));
                        shine += reach * Glint(normal, light.direction, view, 90.0);
                    }
                #endif
                color += _Tip.rgb * lit * 0.2 + shine * 0.5;

                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        // shadows/depth from URP's passes
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
