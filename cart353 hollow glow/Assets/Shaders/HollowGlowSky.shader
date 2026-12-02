// sky through the roof: blue gradient, sun, drifting clouds
// clouds projected on a flat layer so they thin toward the horizon
// sun direction set from the sunlight at runtime
// _Night 1 = stars come out + the sun becomes a mottled moon (colours get swapped from code)
Shader "Hollow Glow/Sky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.16, 0.36, 0.82, 1)
        _HorizonColor ("Horizon", Color) = (1, 0.7, 0.48, 1)
        _SunColor ("Sun", Color) = (1, 0.72, 0.42, 1)
        _SunDirection ("Sun Direction", Vector) = (0.3, 0.85, 0.4, 0)
        _SunSize ("Sun Size", Range(0.0005, 0.02)) = 0.004
        _SunIntensity ("Sun Intensity", Float) = 8
        _SunGlow ("Sun Glow", Range(0, 2)) = 0.45
        _CloudColor ("Cloud", Color) = (1, 0.93, 0.84, 1)
        _CloudShade ("Cloud Underside", Color) = (0.62, 0.56, 0.74, 1)
        _CloudCover ("Cloud Cover", Range(0, 1)) = 0.45
        _CloudScale ("Cloud Scale", Float) = 2.4
        _CloudSpeed ("Cloud Speed", Float) = 0.012
        _CloudSoftness ("Cloud Softness", Range(0.01, 0.4)) = 0.06
        _Night ("Night", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ZenithColor;
                float4 _HorizonColor;
                float4 _SunColor;
                float4 _SunDirection;
                float _SunSize;
                float _SunIntensity;
                float _SunGlow;
                float4 _CloudColor;
                float4 _CloudShade;
                float _CloudCover;
                float _CloudScale;
                float _CloudSpeed;
                float _CloudSoftness;
                float _Night;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                // skybox centred on the camera so vertex = view direction
                output.direction = input.positionOS.xyz;
                return output;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            // value noise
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

            // octaves, big = cloud shape, small = fluff
            float Fbm(float3 p)
            {
                float value = 0.0;
                float amplitude = 0.55;
                for (int octave = 0; octave < 5; octave++)
                {
                    value += amplitude * Noise(p);
                    p = p * 2.07 + float3(13.1, 7.7, 3.3);
                    amplitude *= 0.48;
                }
                return value;
            }

            // cloud amount 0-1
            float CloudDensity(float2 uv, float time)
            {
                float3 p = float3(uv + float2(time, time * 0.35) * _CloudSpeed * 10.0, time * 0.015);
                // wobble the lookup so edges curl
                float2 warp = float2(Noise(p * 0.7), Noise(p * 0.7 + 31.7)) - 0.5;
                float shape = Fbm(p + float3(warp * 0.9, 0));
                // clear patches so clouds read as separate puffs
                float clusters = smoothstep(0.3, 0.7, Noise(p * 0.22 + 5.3));
                float threshold = lerp(0.78, 0.32, _CloudCover) + (1.0 - clusters) * 0.25;
                return smoothstep(threshold - _CloudSoftness, threshold + _CloudSoftness, shape);
            }

            float4 Fragment(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float3 sunDirection = normalize(_SunDirection.xyz);
                float up = direction.y;

                // pale at the horizon, deep blue up top
                float height = saturate(up);
                float3 sky = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(height, 0.55));
                if (up < 0) sky = _HorizonColor.rgb * 0.8;

                // night: tiny stars, each twinkling at its own speed, fading out near the horizon
                if (_Night > 0.0 && up > 0.0)
                {
                    float3 grid = direction * 260.0;
                    float pick = Hash(floor(grid));
                    float isStar = step(0.9965, pick);
                    float speck = saturate(1.0 - length(frac(grid) - 0.5) * 2.6);
                    float twinkle = 0.55 + 0.45 * sin(_Time.y * (1.5 + pick * 4.0) + pick * 50.0);
                    sky += isStar * speck * twinkle * _Night * 1.6 * saturate(up * 4.0);
                }

                // sun disk + halo + haze
                float sunDot = dot(direction, sunDirection);
                float disk = smoothstep(1.0 - _SunSize, 1.0 - _SunSize * 0.6, sunDot);
                // moon: blotchy grey patches on the disk
                disk *= lerp(1.0, 0.72 + 0.28 * Noise(direction * 900.0), _Night);
                float halo = pow(saturate(sunDot), 400.0) * 1.2 + pow(saturate(sunDot), 32.0) * 0.25
                    + pow(saturate(sunDot), 4.0) * 0.18;
                float3 sun = _SunColor.rgb * (disk * _SunIntensity + halo * _SunGlow);

                // project onto the cloud layer
                float3 color = sky + sun;
                if (up > 0.0)
                {
                    float2 uv = direction.xz / (up + 0.12) * _CloudScale;
                    float time = _Time.y;
                    float density = CloudDensity(uv, time);
                    // sample toward the sun, thicker = this side's shadowed
                    float towardSun = CloudDensity(uv + sunDirection.xz * 0.18, time);
                    float lit = saturate(1.0 - (towardSun - density) * 2.5);
                    float3 cloud = lerp(_CloudShade.rgb, _CloudColor.rgb, lit);
                    // edges glow near the sun
                    cloud += _SunColor.rgb * pow(saturate(sunDot), 16.0) * (1.0 - density) * 0.5;
                    // warm blush on the sun side
                    cloud = lerp(cloud, cloud * _SunColor.rgb * 1.25, pow(saturate(sunDot * 0.5 + 0.5), 3.0) * lit * 0.6);

                    density *= smoothstep(0.0, 0.18, up);
                    // thick cloud hides the sun but some glow gets through
                    color = lerp(color, cloud + halo * _SunGlow * 0.3 * _SunColor.rgb, density);
                }
                return float4(color, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
