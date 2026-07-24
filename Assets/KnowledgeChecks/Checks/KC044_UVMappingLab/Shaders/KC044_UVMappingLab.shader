Shader "KnowledgeChecks/KC044/UV Mapping Lab"
{
    Properties
    {
        [MainTexture] _MainTex ("Test Texture", 2D) = "white" {}
        _Center ("Center", Vector) = (0.5, 0.5, 0, 0)
        _Strength ("Strength", Float) = 0
        _Scale ("Scale", Vector) = (1, 1, 0, 0)
        _Offset ("Offset", Vector) = (0, 0, 0, 0)
        _Rotation ("Rotation Degrees", Float) = 0
        _Radius ("Radius", Float) = 0.75
        _TimeScale ("Time Scale", Float) = 0
        _TransformMode ("Transform Mode", Float) = 0
        _DisplayMode ("Display Mode", Float) = 0
        _WrapMode ("Wrap Mode", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "UVMappingLab"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionHCS : SV_POSITION; float2 uv : TEXCOORD0; };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Center;
                float _Strength;
                float4 _Scale;
                float4 _Offset;
                float _Rotation;
                float _Radius;
                float _TimeScale;
                float _TransformMode;
                float _DisplayMode;
                float _WrapMode;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            float2 Rotate(float2 inputPoint, float angleRadians)
            {
                float s = sin(angleRadians);
                float c = cos(angleRadians);
                return float2(c * inputPoint.x - s * inputPoint.y, s * inputPoint.x + c * inputPoint.y);
            }

            float Hash21(float2 inputPoint)
            {
                inputPoint = frac(inputPoint * float2(123.34, 456.21));
                inputPoint += dot(inputPoint, inputPoint + 45.32);
                return frac(inputPoint.x * inputPoint.y);
            }

            float ValueNoise(float2 inputPoint)
            {
                float2 cell = floor(inputPoint);
                float2 local = frac(inputPoint);
                local = local * local * (3.0 - 2.0 * local);
                float a = Hash21(cell);
                float b = Hash21(cell + float2(1, 0));
                float c = Hash21(cell + float2(0, 1));
                float d = Hash21(cell + float2(1, 1));
                return lerp(lerp(a, b, local.x), lerp(c, d, local.x), local.y);
            }

            float2 TransformUV(float2 uv)
            {
                float2 p = uv - _Center.xy;
                float radius = length(p);
                float safeRadius = max(_Radius, 0.001);
                float mode = _TransformMode;

                if (mode < 0.5) return uv;
                if (mode < 1.5) return uv + _Offset.xy + float2(_Strength * _Time.y * _TimeScale, 0);
                if (mode < 2.5) return p * _Scale.xy + _Center.xy;
                if (mode < 3.5) return float2(1.0 - uv.x, uv.y);
                if (mode < 4.5) return _Center.xy + Rotate(p, _Rotation * PI / 180.0);
                if (mode < 5.5) return float2(uv.x + _Strength * (uv.y - _Center.y), uv.y);
                if (mode < 6.5)
                {
                    float angle = atan2(p.y, p.x) / (2.0 * PI) + 0.5;
                    return float2(angle, radius * 2.0);
                }
                if (mode < 7.5)
                {
                    float influence = saturate(1.0 - radius / safeRadius);
                    return _Center.xy + Rotate(p, _Strength * influence * influence * PI);
                }
                if (mode < 8.5)
                {
                    float radialScale = 1.0 + _Strength * radius * radius * 2.0;
                    return _Center.xy + p * radialScale;
                }
                if (mode < 9.5)
                {
                    return _Center.xy + p + float2(-p.y, p.x) * _Strength * radius * 2.5;
                }

                float time = _Time.y * _TimeScale;
                float n1 = ValueNoise(uv * 7.0 + float2(time, 0));
                float n2 = ValueNoise(uv * 7.0 + float2(17.3, time * 0.73));
                return uv + (float2(n1, n2) - 0.5) * _Strength * 0.35;
            }

            float2 ApplyWrap(float2 uv)
            {
                if (_WrapMode < 0.5) return saturate(uv);
                if (_WrapMode < 1.5) return frac(uv);
                return 1.0 - abs(frac(uv * 0.5) * 2.0 - 1.0);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 transformed = TransformUV(input.uv);
                float2 sampledUV = ApplyWrap(transformed);
                if (_DisplayMode < 0.5)
                {
                    return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sampledUV);
                }
                if (_DisplayMode < 1.5)
                {
                    return half4(sampledUV.x, sampledUV.y, 0.0, 1.0);
                }
                float2 delta = transformed - input.uv;
                return half4(saturate(delta * 0.5 + 0.5), 0.0, 1.0);
            }
            ENDHLSL
        }
    }
}
