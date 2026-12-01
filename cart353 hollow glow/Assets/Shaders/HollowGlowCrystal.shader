// Glowing crystals: faceted and mostly self-lit. Each face glows from a deep colour at the base to a bright
// tip, the edges catch a pale rim where they turn away from you (fresnel), and every crystal now and then
// flashes a quick sparkle. Lights in the room add a little shading on top so the facets read.
// Each vertex carries its crystal's details in its UVs: uv0.x runs 0 at the base to 1 at the tip, uv1.x is
// the crystal's own phase, so they glimmer out of step.
Shader "Hollow Glow/Crystal"
{
    Properties
    {
        _DeepColor ("Deep", Color) = (0.18, 0.05, 0.4, 1)
        _GlowColor ("Glow", Color) = (0.7, 0.4, 1, 1)
        _RimColor ("Rim", Color) = (0.85, 0.75, 1, 1)
        _Intensity ("Intensity", Float) = 2.2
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
                float4 _DeepColor;
                float4 _GlowColor;
                float4 _RimColor;
                float _Intensity;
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

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float time = _Time.y;

                // Deep at the base, glowing toward the tip.
                float3 color = lerp(_DeepColor.rgb, _GlowColor.rgb, pow(saturate(input.along), 1.6)) * _Intensity;

                // Edges turned away from the eye catch a pale rim.
                float rim = pow(1.0 - saturate(dot(normal, view)), 3.0);
                color += _RimColor.rgb * rim * 1.5;

                // A slow breath, plus a rare quick flash, each crystal on its own timing.
                float breath = 0.8 + 0.2 * sin(time * 0.8 + input.phase * 6.2831);
                float flash = pow(saturate(sin(time * _SparkleSpeed * (0.7 + input.phase) + input.phase * 40.0)), 40.0);
                color *= breath;
                color += _RimColor.rgb * flash * 3.0 * input.along;

                // Room lights shade the facets a little, so each face reads as a flat cut.
                uint lightCount = GetAdditionalLightsCount();
                float3 lit = 0;
                #if USE_FORWARD_PLUS || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = input.positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light light = GetAdditionalLight(lightIndex, input.positionWS);
                        lit += light.color * light.distanceAttenuation * saturate(dot(normal, light.direction));
                    LIGHT_LOOP_END
                #else
                    for (uint lightIndex = 0u; lightIndex < lightCount; ++lightIndex)
                    {
                        Light light = GetAdditionalLight(lightIndex, input.positionWS);
                        lit += light.color * light.distanceAttenuation * saturate(dot(normal, light.direction));
                    }
                #endif
                color += _GlowColor.rgb * lit * 0.35;

                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        // Crystals block light like rock, using URP's own shadow and depth passes.
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
