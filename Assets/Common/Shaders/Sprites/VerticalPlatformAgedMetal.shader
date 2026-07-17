Shader "Custom/2D/VerticalPlatformAgedMetal"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        _NoiseTex("Wear Noise", 2D) = "gray" {}
        _BaseColor("Base Color", Color) = (0.48, 0.50, 0.49, 1)
        _LightWearColor("Light Wear Color", Color) = (0.64, 0.66, 0.65, 1)
        _RustColor("Rust Color", Color) = (0.10, 0.11, 0.10, 1)
        _MetalVariation("Metal Variation", Range(0, 1)) = 0.18
        _RustStrength("Rust Strength", Range(0, 1)) = 0.72
        _EdgeDarkening("Edge Darkening", Range(0, 1)) = 0.18
        [PerRendererData] _StripHalfWidth("Strip Half Width", Float) = 0.5
        [PerRendererData] _WearSeed("Wear Seed", Float) = 0
        [PerRendererData] _WearTiling("Wear Tiling", Vector) = (2, 4, 0, 0)
        [HideInInspector] _Color("Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex MetalVertex
            #pragma fragment MetalFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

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
                float2 localPosition : TEXCOORD1;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _BaseColor;
                half4 _LightWearColor;
                half4 _RustColor;
                half _MetalVariation;
                half _RustStrength;
                half _EdgeDarkening;
                half _StripHalfWidth;
                half _WearSeed;
                half4 _WearTiling;
            CBUFFER_END

            Varyings MetalVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.localPosition = input.positionOS.xy;
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half3 QuantizeMetal(half3 color)
            {
                const half steps = 16.0h;
                return floor(saturate(color) * steps) / steps;
            }

            half4 MetalFragment(Varyings input) : SV_Target
            {
                const half4 mask = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                const float2 seedOffset = frac(float2(_WearSeed * 0.173h, _WearSeed * 0.347h));
                const float2 coarseUv = input.localPosition * _WearTiling.xy + seedOffset;
                const half coarseWear = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, coarseUv * 0.55h).r;
                const half grain = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, coarseUv * 3.0h + 0.31h).r;
                half3 metal = half3(0.50h, 0.50h, 0.50h);

                const half rustNoise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, coarseUv * 0.72h + 0.63h).r;
                const half rustBreakup = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, coarseUv * 2.1h + 0.19h).r;
                const half rustMask = smoothstep(0.72h, 0.88h, rustNoise) * smoothstep(0.18h, 0.58h, rustBreakup);
                metal = lerp(metal, half3(0.055h, 0.055h, 0.055h), rustMask * _RustStrength);

                const half centeredX = saturate(abs(input.localPosition.x) / max(_StripHalfWidth, half(0.001)));
                const half edgeMask = smoothstep(0.72h, 1.0h, centeredX);
                metal *= 1.0h - edgeMask * _EdgeDarkening;

                return half4(QuantizeMetal(metal), mask.a);
            }
            ENDHLSL
        }
    }
}
