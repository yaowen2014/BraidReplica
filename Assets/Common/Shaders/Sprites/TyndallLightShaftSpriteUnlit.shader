Shader "Custom/2D/TyndallLightShaftSpriteUnlit"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}

        [Header(Light Shaft)]
        [PerRendererData] _ShaftColor("Shaft Color", Color) = (1, 0.82, 0.42, 0.35)
        [PerRendererData] _Intensity("Intensity", Range(0, 2)) = 1
        [PerRendererData] _TopWidth("Top Width", Range(0.01, 0.5)) = 0.16
        [PerRendererData] _BottomWidth("Bottom Width", Range(0.01, 0.5)) = 0.42
        [PerRendererData] _EdgeSoftness("Edge Softness", Range(0.005, 0.3)) = 0.12
        [PerRendererData] _CoreSharpness("Core Sharpness", Range(0.25, 6)) = 1.8

        [Header(Canopy Breakup)]
        [PerRendererData] _NoiseScale("Noise Scale", Range(0.1, 12)) = 3.2
        [PerRendererData] _NoiseStrength("Noise Strength", Range(0, 1)) = 0.52
        [PerRendererData] _NoiseScrollSpeed("Noise Scroll Speed", Range(0, 2)) = 0.08
        [PerRendererData] _NoisePhase("Noise Phase", Float) = 0
        [PerRendererData] _BreathAmount("Breath Amount", Range(0, 1)) = 0.08
        [PerRendererData] _BreathSpeed("Breath Speed", Range(0, 2)) = 0.19

        [MaterialToggle] _ZWrite("ZWrite", Float) = 0
        [HideInInspector] _Color("Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "CanUseSpriteAtlas" = "True" }

        Blend SrcAlpha One
        Cull Off
        ZWrite [_ZWrite]

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex SpriteVertex
            #pragma fragment SpriteFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _ShaftColor;
                float _Intensity;
                float _TopWidth;
                float _BottomWidth;
                float _EdgeSoftness;
                float _CoreSharpness;
                float _NoiseScale;
                float _NoiseStrength;
                float _NoiseScrollSpeed;
                float _NoisePhase;
                float _BreathAmount;
                float _BreathSpeed;
            CBUFFER_END

            float Hash21(float2 value)
            {
                value = frac(value * float2(123.34, 345.45));
                value += dot(value, value + 34.345);
                return frac(value.x * value.y);
            }

            float ValueNoise(float2 value)
            {
                float2 cell = floor(value);
                float2 local = frac(value);
                local = local * local * (3.0 - 2.0 * local);
                return lerp(
                    lerp(Hash21(cell), Hash21(cell + float2(1.0, 0.0)), local.x),
                    lerp(Hash21(cell + float2(0.0, 1.0)), Hash21(cell + float2(1.0, 1.0)), local.x),
                    local.y);
            }

            float CanopyNoise(float2 value)
            {
                return ValueNoise(value) * 0.6 + ValueNoise(value * 2.13 + 7.1) * 0.28 + ValueNoise(value * 4.07 - 3.4) * 0.12;
            }

            Varyings SpriteVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half4 SpriteFragment(Varyings input) : SV_Target
            {
                const float vertical = saturate(input.uv.y);
                const float centered = input.uv.x - 0.5;
                const float phase = _NoisePhase + _Time.y * _NoiseScrollSpeed;
                const float noise = CanopyNoise(float2(centered * 2.4 + phase, vertical * _NoiseScale - phase));
                const float edgeJitter = (noise - 0.5) * _NoiseStrength * 0.075;
                const float halfWidth = lerp(_BottomWidth, _TopWidth, vertical);
                const float normalizedDistance = abs(centered + edgeJitter) / max(halfWidth, 0.0001);
                const float edge = 1.0 - smoothstep(1.0 - _EdgeSoftness / max(halfWidth, 0.0001), 1.0, normalizedDistance);
                const float core = pow(saturate(1.0 - normalizedDistance), _CoreSharpness);
                const float verticalFade = smoothstep(0.02, 0.18, vertical) * (1.0 - smoothstep(0.80, 1.0, vertical));
                const float canopyBreakup = lerp(1.0, smoothstep(0.18, 0.9, noise), _NoiseStrength);
                const float breath = 1.0 + sin(_Time.y * _BreathSpeed + _NoisePhase * 1.73) * _BreathAmount;
                const float alpha = edge * verticalFade * canopyBreakup * (0.46 + core * 0.54) * _ShaftColor.a * _Intensity * breath * input.color.a;
                const half3 color = _ShaftColor.rgb * lerp(0.68, 1.0, core) * input.color.rgb;
                return half4(color, saturate(alpha));
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex SpriteVertex
            #pragma fragment SpriteFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _ShaftColor;
                float _Intensity;
                float _TopWidth;
                float _BottomWidth;
                float _EdgeSoftness;
                float _CoreSharpness;
                float _NoiseScale;
                float _NoiseStrength;
                float _NoiseScrollSpeed;
                float _NoisePhase;
                float _BreathAmount;
                float _BreathSpeed;
            CBUFFER_END

            float Hash21(float2 value)
            {
                value = frac(value * float2(123.34, 345.45));
                value += dot(value, value + 34.345);
                return frac(value.x * value.y);
            }

            float ValueNoise(float2 value)
            {
                float2 cell = floor(value);
                float2 local = frac(value);
                local = local * local * (3.0 - 2.0 * local);
                return lerp(
                    lerp(Hash21(cell), Hash21(cell + float2(1.0, 0.0)), local.x),
                    lerp(Hash21(cell + float2(0.0, 1.0)), Hash21(cell + float2(1.0, 1.0)), local.x),
                    local.y);
            }

            float CanopyNoise(float2 value)
            {
                return ValueNoise(value) * 0.6 + ValueNoise(value * 2.13 + 7.1) * 0.28 + ValueNoise(value * 4.07 - 3.4) * 0.12;
            }

            Varyings SpriteVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half4 SpriteFragment(Varyings input) : SV_Target
            {
                const float vertical = saturate(input.uv.y);
                const float centered = input.uv.x - 0.5;
                const float phase = _NoisePhase + _Time.y * _NoiseScrollSpeed;
                const float noise = CanopyNoise(float2(centered * 2.4 + phase, vertical * _NoiseScale - phase));
                const float edgeJitter = (noise - 0.5) * _NoiseStrength * 0.075;
                const float halfWidth = lerp(_BottomWidth, _TopWidth, vertical);
                const float normalizedDistance = abs(centered + edgeJitter) / max(halfWidth, 0.0001);
                const float edge = 1.0 - smoothstep(1.0 - _EdgeSoftness / max(halfWidth, 0.0001), 1.0, normalizedDistance);
                const float core = pow(saturate(1.0 - normalizedDistance), _CoreSharpness);
                const float verticalFade = smoothstep(0.02, 0.18, vertical) * (1.0 - smoothstep(0.80, 1.0, vertical));
                const float canopyBreakup = lerp(1.0, smoothstep(0.18, 0.9, noise), _NoiseStrength);
                const float breath = 1.0 + sin(_Time.y * _BreathSpeed + _NoisePhase * 1.73) * _BreathAmount;
                const float alpha = edge * verticalFade * canopyBreakup * (0.46 + core * 0.54) * _ShaftColor.a * _Intensity * breath * input.color.a;
                const half3 color = _ShaftColor.rgb * lerp(0.68, 1.0, core) * input.color.rgb;
                return half4(color, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
