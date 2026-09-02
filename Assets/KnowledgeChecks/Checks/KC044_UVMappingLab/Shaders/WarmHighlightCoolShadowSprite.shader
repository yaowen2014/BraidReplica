Shader "KnowledgeChecks/KC044/WarmHighlightCoolShadowSprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [MainColor] _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Warm Highlight Cool Shadow)]
        [HDR] _HighlightColor ("Highlight Color", Color) = (1, 0.84, 0.35, 1)
        _HighlightStrength ("Highlight Strength", Range(0, 1)) = 0.75
        [HDR] _ShadowColor ("Shadow Color", Color) = (0.04, 0.66, 0.82, 1)
        _ShadowColorStrength ("Shadow Color Strength", Range(0, 1)) = 0.6
        _Contrast ("Contrast", Range(0, 3)) = 1.45
        _TonePivot ("Tone Pivot", Range(0, 1)) = 0.5
        _ToneFeather ("Tone Feather", Range(0.01, 0.5)) = 0.22
        _HighlightStart ("Highlight Start", Range(0, 1)) = 0.6
        _ShadowEnd ("Shadow End", Range(0, 1)) = 0.38
        _EffectStrength ("Effect Strength", Range(0, 1)) = 1
        _Brightness ("Brightness", Range(0, 4)) = 1.12
        _Saturation ("Saturation", Range(0, 2)) = 1.1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "WarmHighlightCoolShadowSprite"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 2.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _HighlightColor;
                half4 _ShadowColor;
                half _HighlightStrength;
                half _ShadowColorStrength;
                half _Contrast;
                half _TonePivot;
                half _ToneFeather;
                half _HighlightStart;
                half _ShadowEnd;
                half _EffectStrength;
                half _Brightness;
                half _Saturation;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half GetLuminance(half3 color)
            {
                return dot(saturate(color), half3(0.2126h, 0.7152h, 0.0722h));
            }

            half3 ApplySaturation(half3 color, half saturation)
            {
                half luminance = GetLuminance(color);
                return lerp(luminance.xxx, color, max(saturation, 0.0h));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // PerRendererData _MainTex is supplied by each SpriteRenderer. The UV is sampled once and is
                // never transformed, so the source sprite's alpha and silhouette remain unchanged.
                half4 sampled = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half3 sourceRgb = sampled.rgb * input.color.rgb * _Color.rgb;
                half alpha = sampled.a * input.color.a * _Color.a;

                half tone = GetLuminance(sourceRgb);
                tone = saturate((tone - _TonePivot) * max(_Contrast, 0.0h) + _TonePivot);

                half highlightHalfWidth = max(_ToneFeather * 0.5h, 0.005h);
                half shadowHalfWidth = highlightHalfWidth;
                half highlightMask = smoothstep(_HighlightStart - highlightHalfWidth, _HighlightStart + highlightHalfWidth, tone);
                half shadowMask = 1.0h - smoothstep(_ShadowEnd - shadowHalfWidth, _ShadowEnd + shadowHalfWidth, tone);

                half effectStrength = saturate(_EffectStrength);
                half3 resultRgb = lerp(sourceRgb, _HighlightColor.rgb,
                    highlightMask * saturate(_HighlightStrength) * effectStrength);
                resultRgb = lerp(resultRgb, _ShadowColor.rgb,
                    shadowMask * saturate(_ShadowColorStrength) * effectStrength);
                resultRgb = ApplySaturation(resultRgb, _Saturation);
                resultRgb *= max(_Brightness, 0.0h);

                return half4(resultRgb * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
