// The sky seen through openings in the cave roof: a blue gradient, a sun with a soft glow, and a
// layer of puffy clouds drifting overhead. The clouds are noise projected onto a flat layer high
// above, so they shrink and thin toward the horizon the way real ones do. The sun's direction is
// set from the cave's sunlight at runtime, so the light and the sun in the sky always agree.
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
                // The skybox mesh is centred on the camera, so each vertex is a view direction.
                output.direction = input.positionOS.xyz;
                return output;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            // Smooth value noise between hashed lattice points.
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

            // Several octaves of noise; the big ones make the shape of each cloud, the small ones its fluff.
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

            // How much cloud there is at a point on the cloud layer, from 0 (clear) to 1 (solid).
            float CloudDensity(float2 uv, float time)
            {
                float3 p = float3(uv + float2(time, time * 0.35) * _CloudSpeed * 10.0, time * 0.015);
                // A slow wobble in where the noise is read makes the edges puff and curl.
                float2 warp = float2(Noise(p * 0.7), Noise(p * 0.7 + 31.7)) - 0.5;
                float shape = Fbm(p + float3(warp * 0.9, 0));
                // Broad patches of clear sky between groups of clouds, so they read as separate puffs.
                float clusters = smoothstep(0.3, 0.7, Noise(p * 0.22 + 5.3));
                float threshold = lerp(0.78, 0.32, _CloudCover) + (1.0 - clusters) * 0.25;
                return smoothstep(threshold - _CloudSoftness, threshold + _CloudSoftness, shape);
            }

            float4 Fragment(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float3 sunDirection = normalize(_SunDirection.xyz);
                float up = direction.y;

                // Pale near the horizon, deepening to rich blue overhead.
                float height = saturate(up);
                float3 sky = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(height, 0.55));
                if (up < 0) sky = _HorizonColor.rgb * 0.8;

                // A sharp disk, a tight halo and a wide warm haze.
                float sunDot = dot(direction, sunDirection);
                float disk = smoothstep(1.0 - _SunSize, 1.0 - _SunSize * 0.6, sunDot);
                float halo = pow(saturate(sunDot), 400.0) * 1.2 + pow(saturate(sunDot), 32.0) * 0.25
                    + pow(saturate(sunDot), 4.0) * 0.18;
                float3 sun = _SunColor.rgb * (disk * _SunIntensity + halo * _SunGlow);

                // Project the view ray onto a flat cloud layer, so clouds bunch up toward the horizon.
                float3 color = sky + sun;
                if (up > 0.0)
                {
                    float2 uv = direction.xz / (up + 0.12) * _CloudScale;
                    float time = _Time.y;
                    float density = CloudDensity(uv, time);
                    // A second look a little toward the sun: thicker cloud there means this side is in shadow.
                    float towardSun = CloudDensity(uv + sunDirection.xz * 0.18, time);
                    float lit = saturate(1.0 - (towardSun - density) * 2.5);
                    float3 cloud = lerp(_CloudShade.rgb, _CloudColor.rgb, lit);
                    // Edges near the sun glow where light shines through the thin fluff.
                    cloud += _SunColor.rgb * pow(saturate(sunDot), 16.0) * (1.0 - density) * 0.5;
                    // The whole sun-facing side of the sky's clouds picks up a warm blush.
                    cloud = lerp(cloud, cloud * _SunColor.rgb * 1.25, pow(saturate(sunDot * 0.5 + 0.5), 3.0) * lit * 0.6);

                    density *= smoothstep(0.0, 0.18, up);
                    // Thick cloud hides the sun disk, but a little of its glow still shows through.
                    color = lerp(color, cloud + halo * _SunGlow * 0.3 * _SunColor.rgb, density);
                }
                return float4(color, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
