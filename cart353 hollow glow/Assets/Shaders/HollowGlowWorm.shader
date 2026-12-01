// glow worm strands, unlit + brighter than white for bloom
// uv0.x = glow, uv1.x = phase, uv1.y = how far down. sway + twinkle
Shader "Hollow Glow/Glow Worm"
{
    Properties
    {
        _Color ("Glow", Color) = (0.35, 1, 0.85, 1)
        _Intensity ("Intensity", Float) = 5
        _SwayAmount ("Sway", Float) = 0.06
        _SwaySpeed ("Sway Speed", Float) = 0.7
        _TwinkleSpeed ("Twinkle Speed", Float) = 0.6
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _SwayAmount;
                float _SwaySpeed;
                float _TwinkleSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 glow : TEXCOORD0;
                float2 worm : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float glow : TEXCOORD0;
                float fogFactor : TEXCOORD1;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                float time = _Time.y;
                float phase = input.worm.x * 6.2831;
                float drop = input.worm.y;

                // swings more the further down
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float swing = _SwayAmount * drop * drop;
                positionWS.x += sin(time * _SwaySpeed + phase) * swing;
                positionWS.z += cos(time * _SwaySpeed * 0.77 + phase * 1.3) * swing;

                // slow twinkle, each worm on its own timing
                float twinkle = 0.55 + 0.45 * sin(time * _TwinkleSpeed * (0.6 + input.worm.x) + phase * 7.0);

                output.positionCS = TransformWorldToHClip(positionWS);
                output.glow = input.glow.x * twinkle;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half3 color = _Color.rgb * _Intensity * input.glow;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
