Shader "Custom/2D/FigmaStyleImageAdjustmentSpriteUnlit"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}

        [Header(Figma Style Image Adjustment)]
        _Exposure("Exposure (EV)", Range(-3, 3)) = 0
        _Contrast("Contrast", Range(-1, 1)) = 0
        _Saturation("Saturation", Range(-1, 1)) = 0
        _Temperature("Temperature (Cool - Warm)", Range(-1, 1)) = 0
        _Tint("Tint (Green - Magenta)", Range(-1, 1)) = 0
        _Highlights("Highlights", Range(-1, 1)) = 0
        _Shadows("Shadows", Range(-1, 1)) = 0

        [Header(Advanced Calibration)]
        _TemperatureStrength("Temperature Strength", Range(0, 0.5)) = 0.16

        [HideInInspector] _Color("Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1, 1, 1, 1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex SpriteVertex
            #pragma fragment SpriteFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA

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

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_AlphaTex);
            SAMPLER(sampler_AlphaTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Exposure;
                half _Contrast;
                half _Saturation;
                half _Temperature;
                half _Tint;
                half _Highlights;
                half _Shadows;
                half _TemperatureStrength;
                half _EnableExternalAlpha;
            CBUFFER_END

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

            half4 SampleSpriteTexture(float2 uv)
            {
                half4 sampled = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                #if ETC1_EXTERNAL_ALPHA
                    const half externalAlpha = SAMPLE_TEXTURE2D(_AlphaTex, sampler_AlphaTex, uv).r;
                    sampled.a = lerp(sampled.a, externalAlpha, _EnableExternalAlpha);
                #endif
                return sampled;
            }

            // Figma is primarily evaluated in a display-referred colour space. In a
            // Linear Unity project we therefore grade in sRGB, then return to Linear
            // before the normal URP output conversion. In Gamma projects these are no-ops.
            half3 LinearToDisplay(half3 color)
            {
                #if defined(UNITY_COLORSPACE_GAMMA)
                    return max(color, half3(0.0h, 0.0h, 0.0h));
                #else
                    color = max(color, half3(0.0h, 0.0h, 0.0h));
                    const half3 low = color * half(12.92h);
                    const half3 high = half(1.055h) * pow(color, half(1.0h / 2.4h)) - half(0.055h);
                    return lerp(low, high, step(half3(0.0031308h, 0.0031308h, 0.0031308h), color));
                #endif
            }

            half3 DisplayToLinear(half3 color)
            {
                #if defined(UNITY_COLORSPACE_GAMMA)
                    return max(color, half3(0.0h, 0.0h, 0.0h));
                #else
                    color = max(color, half3(0.0h, 0.0h, 0.0h));
                    const half3 low = color / half(12.92h);
                    const half3 high = pow((color + half(0.055h)) / half(1.055h), half(2.4h));
                    return lerp(low, high, step(half3(0.04045h, 0.04045h, 0.04045h), color));
                #endif
            }

            half GetLuminance(half3 color)
            {
                return dot(max(color, half3(0.0h, 0.0h, 0.0h)), half3(0.2126h, 0.7152h, 0.0722h));
            }

            half3 ApplyWhiteBalance(half3 color)
            {
                // Positive temperature is warmer. Positive tint is magenta, matching
                // the conventional green-to-magenta artist control direction.
                const half temperature = _Temperature * _TemperatureStrength;
                const half tint = _Tint * half(0.12h);
                const half3 temperatureScale = half3(half(1.0h) + temperature, half(1.0h), half(1.0h) - temperature);
                const half3 tintScale = half3(half(1.0h) + tint, half(1.0h) - tint, half(1.0h) + tint);
                return color * max(temperatureScale * tintScale, half3(0.01h, 0.01h, 0.01h));
            }

            half3 ApplyToneRange(half3 color, half control, half mask)
            {
                const half lift = saturate(control) * mask;
                const half deepen = saturate(-control) * mask;
                color = lerp(color, half3(1.0h, 1.0h, 1.0h), lift);
                return color * (half(1.0h) - deepen);
            }

            half3 ApplyAdjustments(half3 sourceColor)
            {
                half3 color = LinearToDisplay(sourceColor);

                color *= exp2(_Exposure);
                color = ApplyWhiteBalance(color);
                color = (color - half3(0.5h, 0.5h, 0.5h)) * (half(1.0h) + _Contrast) + half3(0.5h, 0.5h, 0.5h);
                color = max(color, half3(0.0h, 0.0h, 0.0h));

                const half shadowMask = half(1.0h) - smoothstep(half(0.0h), half(0.55h), GetLuminance(color));
                color = ApplyToneRange(color, _Shadows, shadowMask);
                const half highlightMask = smoothstep(half(0.45h), half(1.0h), GetLuminance(color));
                color = ApplyToneRange(color, _Highlights, highlightMask);

                const half luminance = GetLuminance(color);
                color = lerp(luminance.xxx, color, half(1.0h) + _Saturation);
                return DisplayToLinear(max(color, half3(0.0h, 0.0h, 0.0h)));
            }

            half4 SpriteFragment(Varyings input) : SV_Target
            {
                const half4 sampled = SampleSpriteTexture(input.uv);
                const half4 sprite = sampled * input.color;
                return half4(ApplyAdjustments(sprite.rgb), sprite.a);
            }
            ENDHLSL
        }
    }
}
