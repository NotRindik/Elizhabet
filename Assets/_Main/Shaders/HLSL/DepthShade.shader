Shader "Eliza/Depth Shade"
{
    Properties
    {
        [HideInInspector][NoScaleOffset] _MainTex ("Distance", 2D) = "black" {}
        _ShadePixels ("Пикселей на юнит", Float) = 32
        _ShadeDither ("Ширина дизеринга между тонами", Range(0, 1)) = 0.45
        [HideInInspector] _ShadeRect ("Rect", Vector) = (0, 0, 1, 1)
        [HideInInspector] _ShadeColor ("Color", Color) = (0, 0, 0, 1)
        [HideInInspector] _ShadeShape ("Start Fade Steps Roughness", Vector) = (2, 7, 4, 1.5)
        [HideInInspector] _ShadeGrain ("Roughness Size", Float) = 18
        [HideInInspector] _ShadeInvert ("Invert", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/_Main/Shaders/HLSL/ForegroundReveal.hlsl"

            TEXTURE2D(_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _ShadeRect;
                float4 _ShadeColor;
                float4 _ShadeShape;
                float _ShadeGrain;
                float _ShadePixels;
                float _ShadeDither;
                float _ShadeInvert;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS);
                o.uv = input.uv;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(0.1031, 0.1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 local = input.uv * _ShadeRect.zw + _ShadeRect.xy;
                float2 pixel = floor(local * _ShadePixels + 0.001);
                float2 center = (pixel + 0.5) / _ShadePixels;
                float2 uv = (center - _ShadeRect.xy) / _ShadeRect.zw;

                float depth = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_LinearClamp, uv, 0).r;
                clip(depth - (_ShadeInvert > 0.5 ? 0.01 : 0.75));

                float2 p = pixel / max(_ShadeGrain, 2.0) + 500.0;
                float noise = Noise(p) * 0.65 + Noise(p * 2.7) * 0.35;
                depth += (noise * 2.0 - 1.0) * _ShadeShape.w;

                float t = saturate((depth - _ShadeShape.x) / max(_ShadeShape.y, 0.001));
                t = _ShadeInvert > 0.5 ? 1.0 - t : t;
                float level = t * _ShadeShape.z;
                float edge = saturate((frac(level) - 0.5) / max(_ShadeDither, 0.01) + 0.5);
                float tone = floor(level) + step(RevealBayer(center, _ShadePixels), edge);
                return half4(_ShadeColor.rgb, saturate(tone / _ShadeShape.z) * _ShadeColor.a);
            }
            ENDHLSL
        }
    }
}
