// Cave rock: two rock textures (Rock Wall 02 and Marble Rock 03), each with colour, normal and
// roughness maps, projected onto the walls from all three axes and blended by which way the surface
// faces, so nothing stretches across the curved tube. The second rock comes through in big irregular
// patches; where they meet, each texture's own light and dark detail decides which shows, so the second
// rock seems to fill the first one's cracks instead of fading over it. It's tinted to the first rock's
// average colour so the two read as one stone. Rock is fully matte: no highlights, no reflections. A slow tint from 3D noise breaks up the tiling.
// The mesh's vertex colour carries the rest: red is how open the rock is (low deep in cracks and pockets,
// which get darkened), green marks ground, where it faces up: sand and rocks under big patches of Moss 001;
// and blue is Moss 002 growing on the walls. Moss is kept fully matte. Lighting is URP's own, so the sun,
// spot lights, shadows and fog all work as on any lit material.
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
        _NormalStrength ("Normal Strength", Range(0, 3)) = 1.8
        _CrevicePower ("Crevice Darkness", Range(0, 1)) = 0.85
        _GroundMossMap ("Ground Moss Colour", 2D) = "white" {}
        _GroundMossNormal ("Ground Moss Normal", 2D) = "bump" {}
        _GroundMossRoughness ("Ground Moss Roughness", 2D) = "white" {}
        _GroundMossTint ("Ground Moss Tint", Color) = (0.62, 0.8, 0.45, 1)
        _GroundMossScale ("Ground Moss Scale", Float) = 0.45
        _MossAmount ("Ground Moss Cover", Range(0, 1)) = 0.65
        _WallMossMap ("Wall Moss Colour", 2D) = "white" {}
        _WallMossNormal ("Wall Moss Normal", 2D) = "bump" {}
        _WallMossRoughness ("Wall Moss Roughness", 2D) = "white" {}
        _WallMossScale ("Wall Moss Scale", Float) = 0.55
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
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            // Fully matte stone: URP's lighting skips highlights and sky reflections when these are set.
            #define _SPECULARHIGHLIGHTS_OFF
            #define _ENVIRONMENTREFLECTIONS_OFF
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            // One shared sampler for every map: DirectX allows only 16 per shader and URP's lighting uses some.
            SAMPLER(sampler_linear_repeat);
            TEXTURE2D(_BaseMap);
            TEXTURE2D(_NormalMap);
            TEXTURE2D(_RoughnessMap);
            TEXTURE2D(_SecondMap);
            TEXTURE2D(_SecondNormal);
            TEXTURE2D(_SecondRoughness);
            TEXTURE2D(_GroundMap);
            TEXTURE2D(_GroundNormal);
            TEXTURE2D(_GroundRoughness);
            TEXTURE2D(_GroundMossMap);
            TEXTURE2D(_GroundMossNormal);
            TEXTURE2D(_GroundMossRoughness);
            TEXTURE2D(_WallMossMap);
            TEXTURE2D(_WallMossNormal);
            TEXTURE2D(_WallMossRoughness);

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
                float4 _GroundMossTint;
                float _GroundMossScale;
                float _MossAmount;
                float _WallMossScale;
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

                half3 albedoA = SampleTriplanar(TEXTURE2D_ARGS(_BaseMap, sampler_linear_repeat), rock).rgb;
                half3 albedoB = SampleTriplanar(TEXTURE2D_ARGS(_SecondMap, sampler_linear_repeat), rock).rgb * _SecondTint.rgb;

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
                    SampleTriplanarNormal(TEXTURE2D_ARGS(_NormalMap, sampler_linear_repeat), rock),
                    SampleTriplanarNormal(TEXTURE2D_ARGS(_SecondNormal, sampler_linear_repeat), rock), second));
                half roughness = lerp(
                    SampleTriplanar(TEXTURE2D_ARGS(_RoughnessMap, sampler_linear_repeat), rock).r,
                    SampleTriplanar(TEXTURE2D_ARGS(_SecondRoughness, sampler_linear_repeat), rock).r, second);

                // A slow tint over metres, so the repeating textures don't line up into a pattern.
                albedo *= _Tint.rgb * lerp(0.8, 1.12, Fbm(input.positionWS * 0.18));

                // Ground: sand and pebbles seen from above, mostly carpeted with moss, only where it faces up.
                float ground = saturate(input.color.g) * smoothstep(0.35, 0.75, normal.y);
                if (ground > 0.001)
                {
                    float2 uv = input.positionWS.xz * _GroundScale;
                    half3 sandAlbedo = SAMPLE_TEXTURE2D(_GroundMap, sampler_linear_repeat, uv).rgb;
                    half3 sandNormal = UnpackNormalScale(SAMPLE_TEXTURE2D(_GroundNormal, sampler_linear_repeat, uv), _NormalStrength);
                    half sandRoughness = SAMPLE_TEXTURE2D(_GroundRoughness, sampler_linear_repeat, uv).r;

                    float2 mossUV = input.positionWS.xz * _GroundMossScale;
                    half3 mossAlbedo = SAMPLE_TEXTURE2D(_GroundMossMap, sampler_linear_repeat, mossUV).rgb * _GroundMossTint.rgb;
                    half3 mossNormal = UnpackNormalScale(SAMPLE_TEXTURE2D(_GroundMossNormal, sampler_linear_repeat, mossUV), _NormalStrength);
                    half mossRoughness = SAMPLE_TEXTURE2D(_GroundMossRoughness, sampler_linear_repeat, mossUV).r;

                    // Big patches of moss, their edges decided by which texture stands proud, so tufts spill over stones.
                    float patches = smoothstep(0.62 - _MossAmount * 0.5, 0.72 - _MossAmount * 0.5, Fbm(input.positionWS * 0.35 + 7.0));
                    float mossHeight = Luminance3(mossAlbedo) * 1.5 + patches;
                    float sandHeight = Luminance3(sandAlbedo) + (1.0 - patches);
                    float moss = saturate((mossHeight - sandHeight) * 4.0 + 0.5);

                    half3 groundAlbedo = lerp(sandAlbedo, mossAlbedo, moss);
                    half3 tangentNormal = normalize(lerp(sandNormal, mossNormal, moss));
                    float3 groundNormal = normalize(float3(tangentNormal.x + normal.x, abs(tangentNormal.z) * normal.y, tangentNormal.y + normal.z));
                    // Moss is soft and never shiny, whatever its roughness map says.
                    half groundRoughness = lerp(sandRoughness, max(mossRoughness, 0.92), moss);

                    albedo = lerp(albedo, groundAlbedo, ground);
                    rockNormal = normalize(lerp(rockNormal, groundNormal, ground));
                    roughness = lerp(roughness, groundRoughness, ground);
                }

                // Wall moss: Moss 002 wherever the mesh says moss grows. Its outline follows the texture's own tufts
                // instead of a smooth stain. Soft and matte, like the ground moss.
                float mossAmount = saturate(input.color.b);
                if (mossAmount > 0.01)
                {
                    Triplanar mossProjection = MakeTriplanar(input.positionWS, normal, _WallMossScale);
                    half3 wallMoss = SampleTriplanar(TEXTURE2D_ARGS(_WallMossMap, sampler_linear_repeat), mossProjection).rgb;
                    float tufts = Luminance3(wallMoss);
                    float moss = smoothstep(0.3, 0.55, mossAmount + (tufts - 0.25) * 0.9);
                    albedo = lerp(albedo, wallMoss, moss);
                    rockNormal = normalize(lerp(rockNormal,
                        SampleTriplanarNormal(TEXTURE2D_ARGS(_WallMossNormal, sampler_linear_repeat), mossProjection), moss));
                    roughness = lerp(roughness, max(SampleTriplanar(TEXTURE2D_ARGS(_WallMossRoughness, sampler_linear_repeat), mossProjection).r, 0.92), moss);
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
