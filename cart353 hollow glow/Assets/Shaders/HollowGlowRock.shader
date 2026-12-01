// Cave rock: two rock textures (Rock Wall 02 and Marble Rock 03), each with colour, normal and
// roughness maps, projected onto the walls from all three axes and blended by which way the surface
// faces, so nothing stretches across the curved tube. The second rock comes through in big irregular
// patches; where they meet, each texture's own light and dark detail decides which shows, so the second
// rock seems to fill the first one's cracks instead of fading over it. It's tinted to the first rock's
// average colour so the two read as one stone. A slow tint from 3D noise breaks up the tiling.
// The mesh's vertex colour carries the rest: red is how open the rock is (low deep in cracks and pockets,
// which get darkened) and green marks ground for the sand-and-rocks texture with patches of moss, where it
// faces up. Lighting is URP's own, so the sun, spot lights, shadows and fog all work as on any lit material.
Shader "Hollow Glow/Rock"
{
    Properties
    {
        _BaseMap ("Rock Colour", 2D) = "white" {}
        _NormalMap ("Rock Normal", 2D) = "bump" {}
        _RoughnessMap ("Rock Roughness", 2D) = "grey" {}
        _SecondMap ("Second Rock Colour", 2D) = "white" {}
        _SecondNormal ("Second Rock Normal", 2D) = "bump" {}
        _SecondRoughness ("Second Rock Roughness", 2D) = "grey" {}
        _SecondTint ("Second Rock Tint", Color) = (0.88, 0.92, 0.86, 1)
        _SecondCover ("Second Rock Cover", Range(0, 1)) = 0.45
        _BlendScale ("Patch Scale", Float) = 0.07
        _GroundMap ("Ground Colour", 2D) = "white" {}
        _GroundNormal ("Ground Normal", 2D) = "bump" {}
        _GroundRoughness ("Ground Roughness", 2D) = "grey" {}
        _GroundScale ("Ground Scale", Float) = 0.35
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _TextureScale ("Texture Scale", Float) = 0.3
        _NormalStrength ("Normal Strength", Range(0, 2)) = 1.2
        _CrevicePower ("Crevice Darkness", Range(0, 1)) = 0.85
        _MossColor ("Moss", Color) = (0.24, 0.38, 0.11, 1)
        _MossAmount ("Moss Amount", Range(0, 1)) = 0.45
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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _FORWARD_PLUS _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);         SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap);       SAMPLER(sampler_NormalMap);
            TEXTURE2D(_RoughnessMap);    SAMPLER(sampler_RoughnessMap);
            TEXTURE2D(_SecondMap);       SAMPLER(sampler_SecondMap);
            TEXTURE2D(_SecondNormal);    SAMPLER(sampler_SecondNormal);
            TEXTURE2D(_SecondRoughness); SAMPLER(sampler_SecondRoughness);
            TEXTURE2D(_GroundMap);       SAMPLER(sampler_GroundMap);
            TEXTURE2D(_GroundNormal);    SAMPLER(sampler_GroundNormal);
            TEXTURE2D(_GroundRoughness); SAMPLER(sampler_GroundRoughness);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _SecondTint;
                float _SecondCover;
                float _BlendScale;
                float _GroundScale;
                float4 _Tint;
                float _TextureScale;
                float _NormalStrength;
                float _CrevicePower;
                float4 _MossColor;
                float _MossAmount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 color : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            // The three projections of one point and how much each counts.
            struct Triplanar
            {
                float2 uvX;
                float2 uvY;
                float2 uvZ;
                float3 blend;
                float3 normal;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.color = input.color;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Noise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x),
                         lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                    lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
                         lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            float Fbm(float3 p)
            {
                float value = 0.0;
                float amplitude = 0.55;
                for (int octave = 0; octave < 4; octave++)
                {
                    value += amplitude * Noise(p);
                    p = p * 2.03 + float3(5.2, 1.3, 7.7);
                    amplitude *= 0.5;
                }
                return value;
            }

            Triplanar MakeTriplanar(float3 positionWS, float3 normal, float scale)
            {
                Triplanar t;
                float3 p = positionWS * scale;
                t.uvX = p.zy;
                t.uvY = p.xz;
                t.uvZ = p.xy;
                // How much each axis's projection counts, by how squarely the surface faces it.
                t.blend = pow(abs(normal), 4.0);
                t.blend /= dot(t.blend, 1.0);
                t.normal = normal;
                return t;
            }

            half4 SampleTriplanar(TEXTURE2D_PARAM(map, samplerMap), Triplanar t)
            {
                return SAMPLE_TEXTURE2D(map, samplerMap, t.uvX) * t.blend.x
                     + SAMPLE_TEXTURE2D(map, samplerMap, t.uvY) * t.blend.y
                     + SAMPLE_TEXTURE2D(map, samplerMap, t.uvZ) * t.blend.z;
            }

            // Each projection's normal map, turned to lie on the surface it covers, then blended
            // ("whiteout" triplanar normals).
            float3 SampleTriplanarNormal(TEXTURE2D_PARAM(map, samplerMap), Triplanar t)
            {
                half3 axisSign = sign(t.normal);
                half3 normalX = UnpackNormalScale(SAMPLE_TEXTURE2D(map, samplerMap, t.uvX), _NormalStrength);
                half3 normalY = UnpackNormalScale(SAMPLE_TEXTURE2D(map, samplerMap, t.uvY), _NormalStrength);
                half3 normalZ = UnpackNormalScale(SAMPLE_TEXTURE2D(map, samplerMap, t.uvZ), _NormalStrength);
                normalX.x *= axisSign.x;
                normalY.x *= axisSign.y;
                normalZ.x *= -axisSign.z;
                float3 n = t.normal;
                normalX = half3(normalX.xy + n.zy, abs(normalX.z) * n.x);
                normalY = half3(normalY.xy + n.xz, abs(normalY.z) * n.y);
                normalZ = half3(normalZ.xy + n.xy, abs(normalZ.z) * n.z);
                return normalize(normalX.zyx * t.blend.x + normalY.xzy * t.blend.y + normalZ.xyz * t.blend.z);
            }

            float Luminance3(half3 c) { return dot(c, half3(0.3, 0.59, 0.11)); }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                Triplanar rock = MakeTriplanar(input.positionWS, normal, _TextureScale);

                half3 albedoA = SampleTriplanar(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), rock).rgb;
                half3 albedoB = SampleTriplanar(TEXTURE2D_ARGS(_SecondMap, sampler_SecondMap), rock).rgb * _SecondTint.rgb;

                // Where the second rock shows: broad noise patches, then a height blend so the edge follows
                // the brighter, raised detail of whichever texture stands proud at that spot.
                float patch = Fbm(input.positionWS * _BlendScale + 31.0);
                float cover = smoothstep(1.0 - _SecondCover - 0.12, 1.0 - _SecondCover + 0.12, patch);
                float heightA = Luminance3(albedoA) + (1.0 - cover);
                float heightB = Luminance3(albedoB) + cover;
                float top = max(heightA, heightB) - 0.18;
                float weightA = max(heightA - top, 0.0);
                float weightB = max(heightB - top, 0.0);
                float second = weightB / (weightA + weightB);

                half3 albedo = lerp(albedoA, albedoB, second);
                float3 rockNormal = normalize(lerp(
                    SampleTriplanarNormal(TEXTURE2D_ARGS(_NormalMap, sampler_NormalMap), rock),
                    SampleTriplanarNormal(TEXTURE2D_ARGS(_SecondNormal, sampler_SecondNormal), rock), second));
                half roughness = lerp(
                    SampleTriplanar(TEXTURE2D_ARGS(_RoughnessMap, sampler_RoughnessMap), rock).r,
                    SampleTriplanar(TEXTURE2D_ARGS(_SecondRoughness, sampler_SecondRoughness), rock).r, second);

                // A slow tint over metres, so the repeating textures don't line up into a pattern.
                albedo *= _Tint.rgb * lerp(0.8, 1.12, Fbm(input.positionWS * 0.18));

                // Ground: sand and pebbles seen from above, with patches of moss, only where it faces up.
                float ground = saturate(input.color.g) * smoothstep(0.35, 0.75, normal.y);
                if (ground > 0.001)
                {
                    float2 uv = input.positionWS.xz * _GroundScale;
                    half3 groundAlbedo = SAMPLE_TEXTURE2D(_GroundMap, sampler_GroundMap, uv).rgb;
                    float moss = smoothstep(0.45, 0.7, Fbm(input.positionWS * 0.6 + 7.0)) * _MossAmount;
                    groundAlbedo = lerp(groundAlbedo, _MossColor.rgb * (0.7 + 0.6 * Luminance3(groundAlbedo)), moss);
                    half3 tangentNormal = UnpackNormalScale(SAMPLE_TEXTURE2D(_GroundNormal, sampler_GroundNormal, uv), _NormalStrength);
                    float3 groundNormal = normalize(float3(tangentNormal.x + normal.x, abs(tangentNormal.z) * normal.y, tangentNormal.y + normal.z));
                    half groundRoughness = lerp(SAMPLE_TEXTURE2D(_GroundRoughness, sampler_GroundRoughness, uv).r, 0.95, moss);

                    albedo = lerp(albedo, groundAlbedo, ground);
                    rockNormal = normalize(lerp(rockNormal, groundNormal, ground));
                    roughness = lerp(roughness, groundRoughness, ground);
                }

                // Deep in a crack or pocket the rock is darker and gets less bounced light.
                float cavity = 1.0 - saturate(input.color.r);
                albedo *= lerp(1.0, 1.0 - _CrevicePower, cavity);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = rockNormal;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fogFactor;
                inputData.bakedGI = SampleSH(rockNormal);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = 1.0 - roughness;
                surface.occlusion = lerp(1.0, 0.25, cavity);
                surface.alpha = 1.0;

                half4 color = UniversalFragmentPBR(inputData, surface);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return color;
            }
            ENDHLSL
        }

        // Shadows and depth come straight from URP's Lit shader; only the colour pass is custom.
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
