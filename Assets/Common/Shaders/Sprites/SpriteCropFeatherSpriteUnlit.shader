Shader "Custom/2D/SpriteCropFeatherSpriteUnlit"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        [PerRendererData] _CropDirection("Crop Direction", Float) = 0
        [PerRendererData] _CropFeather("Crop And Feather", Vector) = (0, 0, 1, 0)
        [PerRendererData] _SpriteLocalBounds("Sprite Local Bounds", Vector) = (0, 0, 1, 1)
        [PerRendererData] _CropFlipFlags("Crop Flip Flags", Vector) = (0, 0, 0, 0)
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        [HideInInspector] _Color("Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1, 1, 1, 1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "CanUseSpriteAtlas" = "True" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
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
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA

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
                float2 cropUV : TEXCOORD1;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_AlphaTex);
            SAMPLER(sampler_AlphaTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _CropDirection;
                float4 _CropFeather;
                float4 _SpriteLocalBounds;
                float4 _CropFlipFlags;
            CBUFFER_END

            half4 SampleSpriteTexture(half2 uv)
            {
                half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                #if ETC1_EXTERNAL_ALPHA
                    color.a = SAMPLE_TEXTURE2D(_AlphaTex, sampler_AlphaTex, uv).r;
                #endif
                return color;
            }

            Varyings SpriteVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();

                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.cropUV = saturate((input.positionOS.xy - _SpriteLocalBounds.xy) / _SpriteLocalBounds.zw);
                if (_CropFlipFlags.x > 0.5)
                {
                    output.cropUV.x = 1.0 - output.cropUV.x;
                }
                if (_CropFlipFlags.y > 0.5)
                {
                    output.cropUV.y = 1.0 - output.cropUV.y;
                }

                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half GetCropAlpha(float2 cropUV)
            {
                float distanceFromEdge = _CropDirection < 0.5 ? 1.0 - cropUV.y :
                                         _CropDirection < 1.5 ? cropUV.y :
                                         _CropDirection < 2.5 ? cropUV.x : 1.0 - cropUV.x;
                float cropEnd = saturate(_CropFeather.x);
                float feather = saturate(_CropFeather.y);

                if (feather <= 0.00001)
                {
                    return distanceFromEdge >= cropEnd ? 1.0h : 0.0h;
                }

                float fade = saturate((distanceFromEdge - cropEnd) / feather);
                return _CropFeather.z > 0.5 ? fade * fade * (3.0 - 2.0 * fade) : fade;
            }

            half4 SpriteFragment(Varyings input) : SV_Target
            {
                half4 color = input.color * SampleSpriteTexture(input.uv);
                color.a *= GetCropAlpha(input.cropUV);
                return color;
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
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA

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
                float2 cropUV : TEXCOORD1;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_AlphaTex);
            SAMPLER(sampler_AlphaTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _CropDirection;
                float4 _CropFeather;
                float4 _SpriteLocalBounds;
                float4 _CropFlipFlags;
            CBUFFER_END

            half4 SampleSpriteTexture(half2 uv)
            {
                half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                #if ETC1_EXTERNAL_ALPHA
                    color.a = SAMPLE_TEXTURE2D(_AlphaTex, sampler_AlphaTex, uv).r;
                #endif
                return color;
            }

            Varyings SpriteVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();

                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.cropUV = saturate((input.positionOS.xy - _SpriteLocalBounds.xy) / _SpriteLocalBounds.zw);
                if (_CropFlipFlags.x > 0.5)
                {
                    output.cropUV.x = 1.0 - output.cropUV.x;
                }
                if (_CropFlipFlags.y > 0.5)
                {
                    output.cropUV.y = 1.0 - output.cropUV.y;
                }

                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half GetCropAlpha(float2 cropUV)
            {
                float distanceFromEdge = _CropDirection < 0.5 ? 1.0 - cropUV.y :
                                         _CropDirection < 1.5 ? cropUV.y :
                                         _CropDirection < 2.5 ? cropUV.x : 1.0 - cropUV.x;
                float cropEnd = saturate(_CropFeather.x);
                float feather = saturate(_CropFeather.y);

                if (feather <= 0.00001)
                {
                    return distanceFromEdge >= cropEnd ? 1.0h : 0.0h;
                }

                float fade = saturate((distanceFromEdge - cropEnd) / feather);
                return _CropFeather.z > 0.5 ? fade * fade * (3.0 - 2.0 * fade) : fade;
            }

            half4 SpriteFragment(Varyings input) : SV_Target
            {
                half4 color = input.color * SampleSpriteTexture(input.uv);
                color.a *= GetCropAlpha(input.cropUV);
                return color;
            }
            ENDHLSL
        }
    }
}
