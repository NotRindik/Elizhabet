Shader "PixelDrawer/SpriteEmissive"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [PerRendererData] _EmissionTex ("Emission (R)", 2D) = "black" {}
        [PerRendererData] _EmissionIntensity ("Emission Intensity", Float) = 1
        [PerRendererData] _CorrectionLut ("Correction LUT", 3D) = "" {}
        [PerRendererData] _CorrectionOn ("Correction On", Float) = 0
        [PerRendererData] _CorrectionLutSize ("Correction LUT Size", Float) = 32
        [PerRendererData] _BackdropTex ("Backdrop", 2D) = "black" {}
        [PerRendererData] _BackdropST ("Backdrop ST", Vector) = (1,1,0,0)
        [PerRendererData] _LiveBlendOn ("Live Blend On", Float) = 0
        [PerRendererData] _LiveBlendMode ("Live Blend Mode", Float) = 0
        [PerRendererData] _BackdropPremul ("Backdrop Premultiplied", Float) = 0
        [PerRendererData] _RevealCenter ("Reveal Center", Vector) = (0,0,0,0)
        [PerRendererData] _RevealAmount ("Reveal Amount", Float) = 0
        [PerRendererData] _RevealRadius ("Reveal Radius", Float) = 2.5
        [PerRendererData] _RevealSoftness ("Reveal Softness", Float) = 0.75
        [PerRendererData] _RevealInsideAlpha ("Reveal Inside Alpha", Float) = 0.15
        [PerRendererData] _RevealPixels ("Reveal Pixels", Float) = 32

        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _NeutralWhite ("Neutral White", Float) = 0
        [HideInInspector] _SrcBlend ("Src Blend", Float) = 1
        [HideInInspector] _DstBlend ("Dst Blend", Float) = 10
        [HideInInspector] _BlendOp ("Blend Op", Float) = 0
        [MaterialToggle] PixelSnap ("Pixel snap", Float) = 0

        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)

        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off
        Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha
        BlendOp [_BlendOp], Add

        Pass
        {
            Tags
            {
                "LightMode" = "Universal2D"
            }

            HLSLPROGRAM

            #pragma vertex CombinedShapeLightVertex
            #pragma fragment CombinedShapeLightFragment
            #pragma target 2.0

            #pragma multi_compile_instancing
            #pragma multi_compile_local _ PIXELSNAP_ON
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA

            #pragma multi_compile USE_SHAPE_LIGHT_TYPE_0 __
            #pragma multi_compile USE_SHAPE_LIGHT_TYPE_1 __
            #pragma multi_compile USE_SHAPE_LIGHT_TYPE_2 __
            #pragma multi_compile USE_SHAPE_LIGHT_TYPE_3 __

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/SurfaceData2D.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/InputData2D.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            TEXTURE2D(_EmissionTex);
            SAMPLER(sampler_EmissionTex);

            TEXTURE2D(_AlphaTex);
            SAMPLER(sampler_AlphaTex);

            TEXTURE3D(_CorrectionLut);
            SAMPLER(sampler_CorrectionLut);
            float _CorrectionOn;
            float _CorrectionLutSize;

            half3 ApplyCorrection(half3 rgb)
            {
                if(_CorrectionOn < 0.5)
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
                return rgb;
            }

            #include "PixelBlend.hlsl"

            TEXTURE2D(_BackdropTex);
            SAMPLER(sampler_BackdropTex);
            float4 _BackdropST;
            float _LiveBlendOn;
            float _LiveBlendMode;
            float _BackdropPremul;

            half3 ApplyLiveBlend(half3 rgb, float2 uv)
            {
                if(_LiveBlendOn < 0.5)
                    return rgb;
                float4 back = SAMPLE_TEXTURE2D(_BackdropTex, sampler_BackdropTex, uv * _BackdropST.xy + _BackdropST.zw);
                if(back.a <= 0.0)
                    return rgb;
                if(_BackdropPremul > 0.5)
                    back.rgb /= back.a;
                float3 mixed = PixelBlendLinear((int)round(_LiveBlendMode), back.rgb, rgb);
                return lerp(rgb, (half3)mixed, (half)saturate(back.a));
            }

            #include "Assets/_Main/Shaders/HLSL/ForegroundReveal.hlsl"

            float4 _RevealCenter;
            float _RevealAmount;
            float _RevealRadius;
            float _RevealSoftness;
            float _RevealInsideAlpha;
            float _RevealPixels;

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _NeutralWhite;
                float _EmissionIntensity;
                float _EnableExternalAlpha;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;

                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 lightingUV : TEXCOORD1;
                float3 positionWS : TEXCOORD2;

                UNITY_VERTEX_OUTPUT_STEREO
            };

            float4 SnapToPixel(float4 positionCS)
            {
                float2 halfScreen = _ScreenParams.xy * 0.5;
                positionCS.xy = round(positionCS.xy / positionCS.w * halfScreen) / halfScreen * positionCS.w;
                return positionCS;
            }

            Varyings CombinedShapeLightVertex(Attributes input)
            {
                Varyings output = (Varyings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);

                #ifdef PIXELSNAP_ON
                    output.positionCS = SnapToPixel(output.positionCS);
                #endif

                output.uv = input.uv;
                output.color = input.color * _Color;
                output.lightingUV = ComputeScreenPos(output.positionCS).xy;

                return output;
            }

            half4 SampleSprite(float2 uv)
            {
                half4 color = SAMPLE_TEXTURE2D(
                    _MainTex, sampler_MainTex, uv);

                #if ETC1_EXTERNAL_ALPHA
                    half alpha = SAMPLE_TEXTURE2D(
                        _AlphaTex, sampler_AlphaTex, uv).r;

                    color.a = lerp(
                        color.a, alpha, _EnableExternalAlpha);
                #endif

                return color;
            }

            half4 CombinedShapeLightFragment(Varyings input) : SV_Target
            {
                half4 sprite = SampleSprite(input.uv);
                sprite.rgb = ApplyCorrection(sprite.rgb);
                sprite.rgb = ApplyLiveBlend(sprite.rgb, input.uv);
                sprite *= input.color;
                sprite.a *= RevealAlpha(input.positionWS.xy, _RevealCenter, _RevealAmount, _RevealRadius, _RevealSoftness, _RevealInsideAlpha, _RevealPixels);

                // Base color and alpha for URP 2D lighting.
                SurfaceData2D surfaceData;
                InputData2D inputData;

                InitializeSurfaceData(
                    sprite.rgb,
                    sprite.a,
                    surfaceData);

                InitializeInputData(
                    input.uv,
                    inputData);

                inputData.lightingUV = input.lightingUV;

                // Apply actual URP 2D lights.
                half4 litColor = CombinedShapeLightShared(
                    surfaceData,
                    inputData);

                half emission = SAMPLE_TEXTURE2D(
                    _EmissionTex,
                    sampler_EmissionTex,
                    input.uv).r;

                half alpha = litColor.a;
                litColor.rgb = litColor.rgb * alpha
                    + sprite.rgb * emission * _EmissionIntensity * alpha;
                litColor.rgb += (1.0 - alpha) * _NeutralWhite;

                return litColor;
            }

            ENDHLSL
        }
    }
}
