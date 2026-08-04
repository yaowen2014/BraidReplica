Shader "Custom/Rendering/Rewind Fullscreen Distortion"
{
    Properties
    {
        _OverlayIntensity("Overlay Intensity", Range(0, 1)) = 0
        _EffectIntensity("Distortion Intensity", Range(0, 1)) = 0
        _RewindTime("Rewind Time", Float) = 0
        _HorizontalAmplitude("Horizontal Amplitude", Range(0, 0.1)) = 0.012
        _VerticalAmplitude("Vertical Amplitude", Range(0, 0.05)) = 0.002
        _WaveFrequency("Wave Frequency", Range(0.1, 20)) = 5
        _NoiseFrequency("Noise Frequency", Range(0.1, 40)) = 13
        _WaveSpeed("Wave Speed", Range(0, 10)) = 1
        _Desaturation("Desaturation", Range(0, 1)) = 0.7
        _ColdTint("Cold Tint", Color) = (0.72, 0.82, 0.9, 1)
        _ColdTintStrength("Cold Tint Strength", Range(0, 1)) = 0.3
        _VignetteStrength("Vignette Strength", Range(0, 1)) = 0.15
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "RewindFullscreenDistortion"
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _OverlayIntensity;
                float _EffectIntensity;
                float _RewindTime;
                float _HorizontalAmplitude;
                float _VerticalAmplitude;
                float _WaveFrequency;
                float _NoiseFrequency;
                float _WaveSpeed;
                float _Desaturation;
                float4 _ColdTint;
                float _ColdTintStrength;
                float _VignetteStrength;
            CBUFFER_END

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                const float twoPi = 6.28318530718;
                float2 uv = input.texcoord.xy;
                float waveTime = _RewindTime * _WaveSpeed;

                float primaryWave = sin((uv.y * _WaveFrequency + waveTime) * twoPi);
                float secondaryWave = sin((uv.y * (_WaveFrequency * 0.43) - waveTime * 0.61) * twoPi);
                float lowNoise = sin((uv.y * _NoiseFrequency + waveTime * 0.79) * twoPi)
                    * sin((uv.y * (_NoiseFrequency * 0.31) - waveTime * 0.37) * twoPi);
                float fineNoise = sin((uv.y * (_NoiseFrequency * 1.71) + waveTime * 1.19) * twoPi);

                float horizontalOffset = (primaryWave * 0.58 + secondaryWave * 0.28 + lowNoise * 0.19 + fineNoise * 0.08)
                    * _HorizontalAmplitude;
                float verticalOffset = (sin((uv.x * (_WaveFrequency * 0.73) - waveTime * 0.43) * twoPi) * 0.72
                    + lowNoise * 0.28) * _VerticalAmplitude;

                float2 sampleUv = saturate(uv + float2(horizontalOffset, verticalOffset) * _EffectIntensity);
                float4 source = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, sampleUv, _BlitMipLevel);

                float luminance = dot(source.rgb, float3(0.2126, 0.7152, 0.0722));
                float3 desaturated = lerp(source.rgb, luminance.xxx, _Desaturation);
                float3 coldToned = lerp(desaturated, desaturated * _ColdTint.rgb, _ColdTintStrength);

                float2 centeredUv = uv - 0.5;
                float edgeDistance = dot(centeredUv, centeredUv) * 2.0;
                float vignette = 1.0 - smoothstep(0.28, 0.5, edgeDistance) * _VignetteStrength;
                float3 processed = coldToned * vignette;

                return float4(lerp(source.rgb, processed, _OverlayIntensity), source.a);
            }
            ENDHLSL
        }
    }
}
