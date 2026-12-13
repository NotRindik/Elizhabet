Shader "Eliza/FX Noise"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Mask (A)", 2D) = "white" {}

        [Main(Noise, _, on, off)] _NoiseGroup ("Noise", Float) = 0
        [KWEnum(Noise, World, _SPACE_WORLD, Object, _SPACE_OBJECT, UV, _SPACE_UV)] _NoiseSpace ("Space", Float) = 0
        [Sub(Noise)] _FogSize ("Scale", Float) = 4
        [Sub(Noise)] _FogSpeed ("Speed (XY)", Vector) = (-1, 0.2, 0, 0)
        [SubIntRange(Noise)] _Octaves ("Octaves", Range(1, 6)) = 3
        [Sub(Noise)] _PixelSnap ("Pixel Grid (cells per unit, 0 = off)", Float) = 25
        [MinMaxSlider(Noise, _RemapMin, _RemapMax)] _Remap ("Remap", Range(0, 1)) = 0
        [HideInInspector] _RemapMin ("Remap Min", Range(0, 1)) = 0
        [HideInInspector] _RemapMax ("Remap Max", Range(0, 1)) = 1
        [SubToggle(Noise, _SEED_ON)] _UseSeed ("Particle Seed (UV0.z)", Float) = 0

        [Main(Warp, _WARP_ON, off, off)] _WarpGroup ("Warp", Float) = 0
        [Sub(Warp)] _WarpScale ("Scale", Float) = 1.5
        [Sub(Warp)] _WarpStrength ("Strength", Float) = 0.4
        [Sub(Warp)] _WarpSpeed ("Speed (XY)", Vector) = (0.2, 0.1, 0, 0)

        [Main(Color, _, on, off)] _ColorGroup ("Color", Float) = 0
        [KWEnum(Color, Tint, _COLOR_TINT, Gradient, _COLOR_GRADIENT)] _ColorMode ("Mode", Float) = 0
        [Sub(Color)] _FogColor ("Color", Color) = (1, 1, 1, 0.3)
        [Sub(Color_COLOR_GRADIENT)] _ColorLow ("Thin", Color) = (0.4, 0.4, 0.5, 1)
        [Sub(Color_COLOR_GRADIENT)] _ColorHigh ("Dense", Color) = (1, 1, 1, 1)

        [Main(Posterize, _POSTERIZE_ON, off, off)] _PosterizeGroup ("Posterize", Float) = 0
        [SubIntRange(Posterize)] _Steps ("Steps", Range(2, 16)) = 4

        [Main(Mask, _, off, off)] _MaskGroup ("Mask", Float) = 0
        [SubToggle(Mask, _CIRCLE_ON)] _UseCircle ("Soft Circle", Float) = 0
        [Sub(Mask_CIRCLE_ON)] _CircleSoftness ("Circle Softness", Range(0.01, 1)) = 0.5
        [SubToggle(Mask, _EDGEFADE_ON)] _UseEdgeFade ("Edge Fade", Float) = 0
        [Sub(Mask_EDGEFADE_ON)] _EdgeFade ("Edge Fade Width (UV)", Range(0.001, 0.5)) = 0.15

        [Main(Dissolve, _DISSOLVE_ON, off, off)] _DissolveGroup ("Dissolve by Vertex Alpha", Float) = 0
        [Sub(Dissolve)] _DissolveSoftness ("Softness", Range(0.001, 1)) = 0.05

        [Main(Forces, _FORCES_ON, off, off)] _ForcesGroup ("Forces", Float) = 0
        [Sub(Forces)] _ForcePush ("Push", Float) = 1
        [Sub(Forces)] _ForceClear ("Clear", Range(0, 1)) = 0.6

        [Main(Render, _, off, off)] _RenderGroup ("Render", Float) = 0
        [SubToggle(Render, _UNLIT)] _Unlit ("Unlit", Float) = 0
        [SubEnum(Render, Alpha, 10, Additive, 1)] _DstBlend ("Blend", Float) = 10
        [Sub(Render)] _Cutoff ("Alpha Clip", Range(0, 1)) = 0

        [HideInInspector] _RendererColor ("RendererColor", Color) = (1, 1, 1, 1)
    }

    HLSLINCLUDE

    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Assets/Resources/Shaders/HLSL/FxNoise.hlsl"
    #include "Assets/Resources/Shaders/HLSL/FxForces.hlsl"

    #pragma shader_feature_local _SPACE_WORLD _SPACE_OBJECT _SPACE_UV
    #pragma shader_feature_local _COLOR_TINT _COLOR_GRADIENT
    #pragma shader_feature_local _SEED_ON
    #pragma shader_feature_local _WARP_ON
    #pragma shader_feature_local _POSTERIZE_ON
    #pragma shader_feature_local _CIRCLE_ON
    #pragma shader_feature_local _EDGEFADE_ON
    #pragma shader_feature_local _DISSOLVE_ON
    #pragma shader_feature_local _FORCES_ON
    #pragma shader_feature_local _UNLIT

    TEXTURE2D(_MainTex);
    SAMPLER(sampler_MainTex);

    CBUFFER_START(UnityPerMaterial)
        float _FogSize;
        float4 _FogSpeed;
        float _Octaves;
        float _PixelSnap;
        float _RemapMin;
        float _RemapMax;
        float _WarpScale;
        float _WarpStrength;
        float4 _WarpSpeed;
        half4 _FogColor;
        half4 _ColorLow;
        half4 _ColorHigh;
        float _Steps;
        float _CircleSoftness;
        float _EdgeFade;
        float _DissolveSoftness;
        float _ForcePush;
        float _ForceClear;
        float _Cutoff;
    CBUFFER_END

    struct FxInput
    {
        float4 uv;
        float2 positionOS;
        float2 positionWS;
        half4 color;
    };

    float2 FxNoiseDomain(FxInput i)
    {
#if defined(_SPACE_UV)
        return i.uv.xy;
#elif defined(_SPACE_OBJECT)
        return i.positionOS;
#else
        return i.positionWS;
#endif
    }

    half4 FxSurface(FxInput i)
    {
        float t = _TimeParameters.x;
        float2 q = FxPixelQuant(FxNoiseDomain(i), _PixelSnap);

#if defined(_SEED_ON)
        q += i.uv.z * float2(37.13, 17.71);
#endif

        float clear = 0;
#if defined(_FORCES_ON)
        float2 push;
        FxForceSample(-FxPixelQuant(i.positionWS, _PixelSnap), push, clear);
        q += push * _ForcePush;
#endif

#if defined(_WARP_ON)
        float2 wq = q * _WarpScale + t * _WarpSpeed.xy;
        q += (float2(FxValueNoise(wq), FxValueNoise(wq + 19.7)) - 0.5) * 2.0 * _WarpStrength;
#endif

        float n = FxSimpleNoise(q + t * _FogSpeed.xy, _FogSize, (int)_Octaves);
        n = saturate((n - _RemapMin) / max(_RemapMax - _RemapMin, 1e-4));

        half mask = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv.xy).a;
#if defined(_CIRCLE_ON)
        mask *= smoothstep(0.5, 0.5 * (1.0 - _CircleSoftness), length(i.uv.xy - 0.5));
#endif
#if defined(_EDGEFADE_ON)
        float2 e = smoothstep(0.0, _EdgeFade, i.uv.xy) * smoothstep(0.0, _EdgeFade, 1.0 - i.uv.xy);
        mask *= e.x * e.y;
#endif

        half density = n * mask * (1.0 - clear * _ForceClear);
        half4 vcolor = i.color;

#if defined(_DISSOLVE_ON)
        density *= saturate((n - (1.0 - vcolor.a)) / _DissolveSoftness);
        vcolor.a = 1;
#endif

#if defined(_POSTERIZE_ON)
        density = round(density * _Steps) / _Steps;
#endif

#if defined(_COLOR_GRADIENT)
        half4 color = half4(lerp(_ColorLow.rgb, _ColorHigh.rgb, n), lerp(_ColorLow.a, _ColorHigh.a, n) * density);
#else
        half4 color = _FogColor * density;
#endif

        return color * vcolor;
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
            Blend SrcAlpha [_DstBlend], One OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex LitVertex
            #pragma fragment LitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                float4 screenPosition : TEXCOORD1;
#if defined(DEBUG_DISPLAY)
                float3 positionWS : TEXCOORD2;
                half3 normalWS : TEXCOORD3;
#endif
                float2 objectPos : TEXCOORD6;
                float2 worldPos : TEXCOORD7;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            half4 _RendererColor;

            Varyings LitVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                SetUpSpriteInstanceProperties();
                o.objectPos = input.positionOS.xy;
                o.worldPos = TransformObjectToWorld(input.positionOS).xy;
                o.positionCS = TransformObjectToHClip(input.positionOS);
#if defined(DEBUG_DISPLAY)
                o.positionWS = TransformObjectToWorld(input.positionOS);
                o.normalWS = TransformObjectToWorldDir(float3(0, 0, -1));
#endif
                o.uv = input.uv;
                o.screenPosition = ComputeScreenPos(o.positionCS);
                o.color = input.color * _RendererColor * unity_SpriteColor;
                return o;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                FxInput fx;
                fx.uv = input.uv;
                fx.positionOS = input.objectPos;
                fx.positionWS = input.worldPos;
                fx.color = input.color;
                half4 color = FxSurface(fx);
                clip(color.a - _Cutoff);

#if defined(_UNLIT)
                return color;
#else
                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(color.rgb, color.a, half4(1, 1, 1, 1), half3(0, 0, 1), surfaceData);
                InitializeInputData(input.uv.xy, half2(input.screenPosition.xy / input.screenPosition.w), inputData);
#if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_DATA_2D(inputData, input.positionWS, input.positionCS);
                surfaceData.normalWS = input.normalWS;
#endif
                return CombinedShapeLightShared(surfaceData, inputData);
#endif
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            Blend SrcAlpha [_DstBlend], One OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex ForwardVertex
            #pragma fragment ForwardFragment

            #pragma multi_compile_instancing

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                float2 objectPos : TEXCOORD6;
                float2 worldPos : TEXCOORD7;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            half4 _RendererColor;

            Varyings ForwardVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                SetUpSpriteInstanceProperties();
                o.objectPos = input.positionOS.xy;
                o.worldPos = TransformObjectToWorld(input.positionOS).xy;
                o.positionCS = TransformObjectToHClip(input.positionOS);
                o.uv = input.uv;
                o.color = input.color * _RendererColor * unity_SpriteColor;
                return o;
            }

            half4 ForwardFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                FxInput fx;
                fx.uv = input.uv;
                fx.positionOS = input.objectPos;
                fx.positionWS = input.worldPos;
                fx.color = input.color;
                half4 color = FxSurface(fx);
                clip(color.a - _Cutoff);
                return color;
            }
            ENDHLSL
        }
    }

    CustomEditor "LWGUI.LWGUI"
}
