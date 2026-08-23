Shader "Custom/2D/GoldenHighlightSpriteLit"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        [Header(Golden Highlight)]
        [HDR] _HighlightColor("Highlight Color", Color) = (1.0, 0.67, 0.08, 1)
        [HDR] _ShadowColor("Shadow Color", Color) = (0.22, 0.075, 0.005, 1)
        _HighlightStrength("Highlight Strength", Range(0, 1)) = 1
        _Brightness("Brightness", Range(0, 4)) = 1.25
        _Contrast("Contrast", Range(0, 3)) = 1.2
        _ShadowStrength("Shadow Strength", Range(0, 1)) = 0.75
        _Saturation("Saturation", Range(0, 2)) = 1.15

        [Header(Emission)]
        [HDR] _EmissionColor("Emission Color", Color) = (1.0, 0.48, 0.03, 1)
        _EmissionStrength("Emission Strength", Range(0, 8)) = 0
        _AlphaMultiplier("Alpha Multiplier", Range(0, 1)) = 1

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
        ZWrite [_ZWrite]

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex LitVertex
            #pragma fragment LitFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            UNITY_TEXTURE_STREAMING_DEBUG_VARS_FOR_TEX(_MainTex);
            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);
            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _HighlightColor;
                half4 _ShadowColor;
                half4 _EmissionColor;
                half _HighlightStrength;
                half _Brightness;
                half _Contrast;
                half _ShadowStrength;
                half _Saturation;
                half _EmissionStrength;
                half _AlphaMultiplier;
            CBUFFER_END

            Varyings LitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS);
                #if defined(DEBUG_DISPLAY)
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.normalWS = TransformObjectToWorldDir(input.normal);
                #endif
                output.uv = input.uv;
                output.lightingUV = half2(ComputeScreenPos(output.positionCS / output.positionCS.w).xy);
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half GetLuminance(half3 color)
            {
                return dot(saturate(color), half3(0.2126h, 0.7152h, 0.0722h));
            }

            half3 ApplySaturation(half3 color, half saturation)
            {
                const half luminance = GetLuminance(color);
                return lerp(luminance.xxx, color, max(saturation, half(0.0)));
            }

            half3 GetGoldenColor(half3 sourceColor)
            {
                half tone = GetLuminance(sourceColor);
                tone = saturate((tone - half(0.5)) * max(_Contrast, half(0.0)) + half(0.5));
                tone = lerp(half(1.0), tone, saturate(_ShadowStrength));

                half3 golden = lerp(_ShadowColor.rgb, _HighlightColor.rgb, tone);
                golden = ApplySaturation(golden, _Saturation);
                return max(golden * max(_Brightness, half(0.0)), half3(0.0h, 0.0h, 0.0h));
            }

            half3 GetEmission(half alpha, half sourceLuminance)
            {
                const half highlightMask = saturate(_HighlightStrength) * alpha;
                const half detailMask = lerp(half(0.35), half(1.0), sourceLuminance);
                return _EmissionColor.rgb * max(_EmissionStrength, half(0.0)) * highlightMask * detailMask;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                const half4 sampled = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                const half4 main = input.color * sampled;
                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));
                const half alpha = main.a * saturate(_AlphaMultiplier);
                const half sourceLuminance = GetLuminance(main.rgb);
                const half3 highlighted = lerp(main.rgb, GetGoldenColor(main.rgb), saturate(_HighlightStrength));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(highlighted, alpha, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

                #if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);
                surfaceData.normalWS = input.normalWS;

                half4 debugColor = 0;
                if (CanDebugOverrideOutputColor(surfaceData, inputData, debugColor))
                {
                    return debugColor;
                }
                #endif

                half4 litColor = CombinedShapeLightShared(surfaceData, inputData);
                litColor.rgb += GetEmission(alpha, sourceLuminance);
                litColor.a = alpha;
                return litColor;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex NormalsRenderingVertex
            #pragma fragment NormalsRenderingFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                float4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END

            Varyings NormalsRenderingVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings output = CommonNormalsVertex(input);
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half4 NormalsRenderingFragment(Varyings input) : SV_Target
            {
                return CommonNormalsFragment(input, input.color);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex UnlitVertex
            #pragma fragment UnlitFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/SurfaceData2D.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/InputData2D.hlsl"
            #if defined(DEBUG_DISPLAY)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Debug/Debugging2D.hlsl"
            #endif

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            UNITY_TEXTURE_STREAMING_DEBUG_VARS_FOR_TEX(_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _HighlightColor;
                half4 _ShadowColor;
                half4 _EmissionColor;
                half _HighlightStrength;
                half _Brightness;
                half _Contrast;
                half _ShadowStrength;
                half _Saturation;
                half _EmissionStrength;
                half _AlphaMultiplier;
            CBUFFER_END

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS);
                #if defined(DEBUG_DISPLAY)
                output.positionWS = TransformObjectToWorld(input.positionOS);
                #endif
                output.uv = input.uv;
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half GetLuminance(half3 color)
            {
                return dot(saturate(color), half3(0.2126h, 0.7152h, 0.0722h));
            }

            half3 ApplySaturation(half3 color, half saturation)
            {
                const half luminance = GetLuminance(color);
                return lerp(luminance.xxx, color, max(saturation, half(0.0)));
            }

            half3 GetGoldenColor(half3 sourceColor)
            {
                half tone = GetLuminance(sourceColor);
                tone = saturate((tone - half(0.5)) * max(_Contrast, half(0.0)) + half(0.5));
                tone = lerp(half(1.0), tone, saturate(_ShadowStrength));

                half3 golden = lerp(_ShadowColor.rgb, _HighlightColor.rgb, tone);
                golden = ApplySaturation(golden, _Saturation);
                return max(golden * max(_Brightness, half(0.0)), half3(0.0h, 0.0h, 0.0h));
            }

            half3 GetEmission(half alpha, half sourceLuminance)
            {
                const half highlightMask = saturate(_HighlightStrength) * alpha;
                const half detailMask = lerp(half(0.35), half(1.0), sourceLuminance);
                return _EmissionColor.rgb * max(_EmissionStrength, half(0.0)) * highlightMask * detailMask;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                const half4 main = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                const half alpha = main.a * saturate(_AlphaMultiplier);
                const half sourceLuminance = GetLuminance(main.rgb);
                const half3 highlighted = lerp(main.rgb, GetGoldenColor(main.rgb), saturate(_HighlightStrength));

                half4 finalColor = half4(highlighted + GetEmission(alpha, sourceLuminance), alpha);

                #if defined(DEBUG_DISPLAY)
                SurfaceData2D surfaceData;
                InputData2D inputData;
                half4 debugColor = 0;
                InitializeSurfaceData(finalColor.rgb, finalColor.a, surfaceData);
                InitializeInputData(input.uv, inputData);
                SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);

                if (CanDebugOverrideOutputColor(surfaceData, inputData, debugColor))
                {
                    return debugColor;
                }
                #endif

                return finalColor;
            }
            ENDHLSL
        }
    }
}
