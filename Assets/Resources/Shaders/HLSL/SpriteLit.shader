Shader "Eliza/Sprite Lit"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Main", 2D) = "white" {}

        [Header(LUT)]
        [Toggle(_LUT_ON)] _UseLut ("Enable", Float) = 0
        [NoScaleOffset] _LUT ("LUT", 2D) = "black" {}
        [NoScaleOffset] _LUT1 ("LUT1", 2D) = "black" {}
        [NoScaleOffset] _LUT2 ("LUT2", 2D) = "black" {}
        [NoScaleOffset] _LUT3 ("LUT3", 2D) = "black" {}

        [Header(Outline)]
        [Toggle(_OUTLINE_ON)] _UseOutline ("Enable", Float) = 0
        [Toggle(CORNERS_ON)] _SampleCorners ("Sample Corners", Float) = 0
        _OutlineThickness ("Thickness", Float) = 1
        _OutlineColor ("Color", Color) = (0, 0, 0, 1)

        [Header(Correction)]
        [Toggle(_CORRECTION_ON)] _UseCorrection ("Enable", Float) = 0
        [NoScaleOffset] _CorrectionLut ("Correction LUT", 3D) = "" {}
        _CorrectionLutSize ("Correction LUT Size", Float) = 32
        [HideInInspector] _CorrectionOn ("Correction On", Float) = 1

        [Header(Emission)]
        [Toggle(_EMISSION_ON)] _UseEmission ("Enable", Float) = 0
        [NoScaleOffset] _EmissionTex ("Emission (R)", 2D) = "black" {}
        _EmissionIntensity ("Emission Intensity", Float) = 1
        _EmissionColor ("Emission Color (A = replace sprite color)", Color) = (1, 1, 1, 0)

        [Header(Damage Flash)]
        _FlashAmount ("Flash Amount", Range(0, 1)) = 0

        [Header(Dissolve)]
        _Dissolve ("Dissolve", Range(0, 1)) = 0
        _DissolveEdge ("Edge Width", Range(0, 0.5)) = 0.15
        [HDR] _DissolveColor ("Edge Color", Color) = (0.6, 0.9, 1, 1)
        _DissolvePixel ("Noise Cell (texels)", Float) = 1
        _SplitPlane ("Split Plane (normal xy, offset, side)", Vector) = (0, 0, 0, 0)

        [HideInInspector] _RevealRadius ("Radius", Float) = 2.5
        [HideInInspector] _RevealSoftness ("Softness", Float) = 0.75
        [HideInInspector] _RevealInsideAlpha ("Inside Alpha", Range(0, 1)) = 0.15
        [HideInInspector] _RevealPixels ("Pixels Per Unit", Float) = 32
        [HideInInspector] _RevealCenter ("Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RevealAmount ("Amount", Range(0, 1)) = 0

        [Header(Render)]
        _Cutoff ("Alpha Clip", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
    }

    HLSLINCLUDE

    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    #pragma shader_feature_local _LUT_ON
    #pragma shader_feature_local _OUTLINE_ON
    #pragma shader_feature_local CORNERS_ON
    #pragma shader_feature_local _CORRECTION_ON
    #pragma shader_feature_local _EMISSION_ON

    TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
    TEXTURE2D(_LUT);   SAMPLER(sampler_LUT);
    TEXTURE2D(_LUT1);  SAMPLER(sampler_LUT1);
    TEXTURE2D(_LUT2);  SAMPLER(sampler_LUT2);
    TEXTURE2D(_LUT3);  SAMPLER(sampler_LUT3);
    TEXTURE3D(_CorrectionLut); SAMPLER(sampler_CorrectionLut);
    TEXTURE2D(_EmissionTex); SAMPLER(sampler_EmissionTex);

    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        float4 _OutlineColor;
        float _OutlineThickness;
        float _FlashAmount;
        float _Cutoff;
        float _CorrectionLutSize;
        float _CorrectionOn;
        float _EmissionIntensity;
        float4 _EmissionColor;
        float _Dissolve;
        float _DissolveEdge;
        float4 _DissolveColor;
        float _DissolvePixel;
        float4 _SplitPlane;
        float _RevealRadius;
        float _RevealSoftness;
        float _RevealInsideAlpha;
        float _RevealPixels;
        float4 _RevealCenter;
        float _RevealAmount;
    CBUFFER_END

    half3 ApplyCorrection(half3 rgb)
    {
#if defined(_CORRECTION_ON)
        if (_CorrectionOn < 0.5)
            return rgb;
    #if !defined(UNITY_COLORSPACE_GAMMA)
        rgb = LinearToSRGB(rgb);
    #endif
        float size = max(_CorrectionLutSize, 2.0);
        float3 uvw = saturate(rgb) * ((size - 1.0) / size) + 0.5 / size;
        rgb = SAMPLE_TEXTURE3D(_CorrectionLut, sampler_CorrectionLut, uvw).rgb;
    #if !defined(UNITY_COLORSPACE_GAMMA)
        rgb = SRGBToLinear(rgb);
    #endif
#endif
        return rgb;
    }

    half3 EmissionColor(float2 uv, half3 color)
    {
#if defined(_EMISSION_ON)
        half emission = SAMPLE_TEXTURE2D(_EmissionTex, sampler_EmissionTex, uv).r;
#if defined(_OUTLINE_ON)
        emission *= step(0.5, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).a);
#endif
        half3 tint = lerp(color, _EmissionColor.rgb, _EmissionColor.a);
        return tint * emission * _EmissionIntensity;
#else
        return half3(0, 0, 0);
#endif
    }

    float4 LutLayer(float4 main, TEXTURE2D_PARAM(lut, lutSampler))
    {
        float width;
        float height;
        lut.GetDimensions(width, height);
        float2 uv = (main.rg * 255.0 + 0.5) / float2(width, height);
        float4 look = SAMPLE_TEXTURE2D(lut, lutSampler, uv);
        return float4(look.rgb, main.a * look.a);
    }

    float4 PremultiplyByAlpha(float4 color, float opacity)
    {
        float alpha = color.a * opacity;
        return float4(color.rgb * alpha, alpha);
    }

    float4 PremultipliedBlend(float4 base, float4 blend)
    {
        return base * (1.0 - blend.a) + blend;
    }

    float4 LutLayerPremultiplied(float4 main, TEXTURE2D_PARAM(lut, lutSampler))
    {
        float4 layer = LutLayer(main, TEXTURE2D_ARGS(lut, lutSampler));
        return PremultiplyByAlpha(layer, layer.a);
    }

    float4 LutSurface(float4 main)
    {
        float4 result = PremultipliedBlend(
            LutLayerPremultiplied(main, TEXTURE2D_ARGS(_LUT, sampler_LUT)),
            LutLayerPremultiplied(main, TEXTURE2D_ARGS(_LUT1, sampler_LUT1)));
        result = PremultiplyByAlpha(result, result.a);
        result = PremultipliedBlend(result, LutLayerPremultiplied(main, TEXTURE2D_ARGS(_LUT2, sampler_LUT2)));
        result = PremultipliedBlend(result, LutLayerPremultiplied(main, TEXTURE2D_ARGS(_LUT3, sampler_LUT3)));
        return result;
    }

    float OutlineSampleAlpha(float2 uv, float2 texel, float2 direction)
    {
        return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + texel * _OutlineThickness * direction).a;
    }

    float OutlineAlpha(float2 uv)
    {
        float width;
        float height;
        _MainTex.GetDimensions(width, height);
        float2 texel = 1.0 / float2(width, height);

        float sum = OutlineSampleAlpha(uv, texel, float2(1, 0)) + OutlineSampleAlpha(uv, texel, float2(-1, 0))
                  + OutlineSampleAlpha(uv, texel, float2(0, 1)) + OutlineSampleAlpha(uv, texel, float2(0, -1));
#if defined(CORNERS_ON)
        sum += OutlineSampleAlpha(uv, texel, float2(1, 1)) + OutlineSampleAlpha(uv, texel, float2(-1, -1))
             + OutlineSampleAlpha(uv, texel, float2(1, -1)) + OutlineSampleAlpha(uv, texel, float2(-1, 1));
#endif
        return saturate(sum);
    }

    float4 SpriteSurface(float2 uv, out half3 normalTS)
    {
        float4 main = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);

#if defined(_LUT_ON)
        float4 color = LutSurface(main);
        normalTS = half3(0, 0, 1);
#else
        float4 color = main;
        normalTS = half3(0, 0, 0);
#endif

        color.rgb = ApplyCorrection((half3)color.rgb);

#if defined(_OUTLINE_ON)
        if (main.a < 0.5)
            color = float4(_OutlineColor.rgb, OutlineAlpha(uv));
#endif

        color.rgb = lerp(color.rgb, 1.0 - color.rgb, _FlashAmount);
        return color;
    }

    float DissolveNoise(float2 uv)
    {
        float width;
        float height;
        _MainTex.GetDimensions(width, height);
        float2 cell = floor(uv * float2(width, height) / max(_DissolvePixel, 1.0));
        return frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);
    }

    float4 ApplyDeath(float4 color, float2 uv, float2 spritePos, out half3 glow)
    {
        glow = half3(0, 0, 0);

        if (_SplitPlane.w != 0)
        {
            float side = dot(spritePos, _SplitPlane.xy) - _SplitPlane.z;
            if (side * _SplitPlane.w < 0)
                color.a = 0;
        }

        if (_Dissolve > 0)
        {
            float noise = DissolveNoise(uv);
            float front = _Dissolve * (1.0 + _DissolveEdge);
            if (noise < front - _DissolveEdge)
            {
                color.a = 0;
            }
            else if (noise < front)
            {
                color.rgb = _DissolveColor.rgb;
                glow = (half3)(_DissolveColor.rgb * color.a);
            }
        }

        return color;
    }

    #include "Assets/Resources/Shaders/HLSL/ForegroundReveal.hlsl"

    float4 ApplyReveal(float4 color, float2 worldPos)
    {
        color.a *= RevealAlpha(worldPos, _RevealCenter, _RevealAmount, _RevealRadius, _RevealSoftness, _RevealInsideAlpha, _RevealPixels);
        return color;
    }

    ENDHLSL

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZTest [_ZTest]
            ZWrite Off

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex LitVertex
            #pragma fragment LitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                float4 screenPosition : TEXCOORD1;
                float2 spritePos : TEXCOORD6;
                float2 worldPos : TEXCOORD7;
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            half4 _RendererColor;

            Varyings LitVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                o.spritePos = input.positionOS.xy;
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                o.worldPos = TransformObjectToWorld(input.positionOS).xy;

                o.positionCS = TransformObjectToHClip(input.positionOS);
#if defined(DEBUG_DISPLAY)
                o.positionWS = TransformObjectToWorld(input.positionOS);
                o.normalWS = TransformObjectToWorldDir(input.normal);
#endif
                o.uv = input.uv;
                o.screenPosition = ComputeScreenPos(o.positionCS);
                o.color = input.color * _RendererColor * unity_SpriteColor;
                return o;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 normalTS;
                half3 glow;
                half4 color = (half4)ApplyReveal(ApplyDeath(SpriteSurface(input.uv, normalTS), input.uv, input.spritePos, glow), input.worldPos);
                clip(color.a - _Cutoff);
                color *= input.color;

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(color.rgb, color.a, half4(1, 1, 1, 1), normalTS, surfaceData);
                InitializeInputData(input.uv, half2(input.screenPosition.xy / input.screenPosition.w), inputData);
#if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_DATA_2D(inputData, input.positionWS, input.positionCS);
                surfaceData.normalWS = input.normalWS;
#endif
                half4 lit = CombinedShapeLightShared(surfaceData, inputData);
                lit.rgb += EmissionColor(input.uv, color.rgb);
                lit.rgb += glow * input.color.a;
                return lit;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering" }

            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex NormalsVertex
            #pragma fragment NormalsFragment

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
                float2 spritePos : TEXCOORD6;
                float2 worldPos : TEXCOORD7;
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/NormalsRenderingShared.hlsl"

            Varyings NormalsVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                o.spritePos = input.positionOS.xy;
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                o.worldPos = TransformObjectToWorld(input.positionOS).xy;

                o.positionCS = TransformObjectToHClip(input.positionOS);
                o.uv = input.uv;
                o.normalWS = TransformObjectToWorldDir(input.normal);
                o.tangentWS = TransformObjectToWorldDir(input.tangent.xyz);
                o.bitangentWS = cross(o.normalWS, o.tangentWS) * input.tangent.w;
                o.color = input.color * unity_SpriteColor;
                return o;
            }

            half4 NormalsFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 normalTS;
                half3 glow;
                half4 color = half4(1, 1, 1, ApplyReveal(ApplyDeath(SpriteSurface(input.uv, normalTS), input.uv, input.spritePos, glow), input.worldPos).a);
                clip(color.a - _Cutoff);

                return NormalsRenderingShared(color, normalTS, input.tangentWS.xyz, input.bitangentWS.xyz, input.normalWS.xyz);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex ForwardVertex
            #pragma fragment ForwardFragment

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
                float2 spritePos : TEXCOORD6;
                float2 worldPos : TEXCOORD7;
                half4 color : COLOR;
            };

            half4 _RendererColor;

            Varyings ForwardVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                o.spritePos = input.positionOS.xy;
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                o.worldPos = TransformObjectToWorld(input.positionOS).xy;

                o.positionCS = TransformObjectToHClip(input.positionOS);
#if defined(DEBUG_DISPLAY)
                o.positionWS = TransformObjectToWorld(input.positionOS);
#endif
                o.uv = input.uv;
                o.color = input.color * _RendererColor * unity_SpriteColor;
                return o;
            }

            half4 ForwardFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 normalTS;
                half3 glow;
                half4 color = (half4)ApplyReveal(ApplyDeath(SpriteSurface(input.uv, normalTS), input.uv, input.spritePos, glow), input.worldPos);
                color *= input.color;
                color.rgb += glow * input.color.a;
                return color;
            }
            ENDHLSL
        }
    }
}
