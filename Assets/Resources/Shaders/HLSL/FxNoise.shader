Shader "Eliza/FX Noise"
{
    Properties
    {
        [Preset(_, FX_NoisePresets)] _Preset ("Пресет#Выставляет весь набор параметров под тип эффекта", Float) = 0
        [NoScaleOffset] _MainTex ("Маска (A)#Альфа текстуры спрайта или частицы ограничивает эффект", 2D) = "white" {}

        [Main(Noise, _, on, off)] _NoiseGroup ("Шум", Float) = 0
        [KWEnum(Noise, World, _SPACE_WORLD, Object, _SPACE_OBJECT, UV, _SPACE_UV)] _NoiseSpace ("Пространство#World: узор привязан к миру и стыкуется между объектами. Object: едет вместе с объектом. UV: привязан к квадрату частицы", Float) = 0
        [Sub(Noise)] _FogSize ("Масштаб#Чем больше, тем мельче клубы", Float) = 4
        [Sub(Noise)] _FogSpeed ("Скорость (XY)#Куда плывёт узор, единиц шума в секунду", Vector) = (-1, 0.2, 0, 0)
        [SubIntRange(Noise)] _Octaves ("Октавы#Слои деталей. 3 = как в старом Rolling Fog", Range(1, 6)) = 3
        [Sub(Noise)] _PixelSnap ("Пиксельная сетка#Клеток на юнит (на UV для режима UV). 0 = гладко", Float) = 25
        [MinMaxSlider(Noise, _RemapMin, _RemapMax)] _Remap ("Контраст#Сужение диапазона шума: обрезает слабые и насыщает плотные места", Range(0, 1)) = 0
        [HideInInspector] _RemapMin ("Remap Min", Range(0, 1)) = 0
        [HideInInspector] _RemapMax ("Remap Max", Range(0, 1)) = 1
        [Sub(Noise_SPACE_WORLD)] _Parallax ("Параллакс#0 = узор стоит в мире. 0.5 = как дальний слой. 1 = прилип к камере", Range(-1, 1)) = 0
        [SubToggle(Noise, _SEED_ON)] _UseSeed ("Сид частицы#Свой узор у каждой частицы. В Renderer частиц нужен Custom Vertex Stream: UV + StableRandom.x", Float) = 0

        [Main(Warp, _WARP_ON, off, off)] _WarpGroup ("Варп#Клубящийся дым вместо ровного сдвига", Float) = 0
        [Sub(Warp)] _WarpScale ("Масштаб", Float) = 1.5
        [Sub(Warp)] _WarpStrength ("Сила", Float) = 0.4
        [Sub(Warp)] _WarpSpeed ("Скорость (XY)", Vector) = (0.2, 0.1, 0, 0)

        [Main(Color, _, on, off)] _ColorGroup ("Цвет", Float) = 0
        [KWEnum(Color, Tint, _COLOR_TINT, Gradient, _COLOR_GRADIENT, Ramp, _COLOR_RAMP)] _ColorMode ("Режим#Tint: один цвет. Gradient: два цвета по плотности. Ramp: градиент-текстура по плотности (огонь)", Float) = 0
        [Sub(Color)] _FogColor ("Цвет#В режимах Gradient и Ramp работает как общий тинт и прозрачность", Color) = (1, 1, 1, 0.3)
        [Sub(Color_COLOR_GRADIENT)] _ColorLow ("Тонкое", Color) = (0.4, 0.4, 0.5, 1)
        [Sub(Color_COLOR_GRADIENT)] _ColorHigh ("Плотное", Color) = (1, 1, 1, 1)
        [Ramp(Color_COLOR_RAMP, FxRamp, Assets.Resources.Shaders.Ramps, 256)] _RampTex ("Рампа#Слева тонкое, справа плотное", 2D) = "white" {}

        [Main(Posterize, _POSTERIZE_ON, off, off)] _PosterizeGroup ("Постеризация#Ступени прозрачности вместо плавного градиента", Float) = 0
        [SubIntRange(Posterize)] _Steps ("Ступени", Range(2, 16)) = 4

        [Main(Mask, _, off, off)] _MaskGroup ("Маски", Float) = 0
        [SubToggle(Mask, _CIRCLE_ON)] _UseCircle ("Мягкий круг#Для частиц без своей текстуры", Float) = 0
        [Sub(Mask_CIRCLE_ON)] _CircleSoftness ("Мягкость круга", Range(0.01, 1)) = 0.5
        [SubToggle(Mask, _EDGEFADE_ON)] _UseEdgeFade ("Затухание к краям#Убирает жёсткие края прямоугольного спрайта", Float) = 0
        [Sub(Mask_EDGEFADE_ON)] _EdgeFade ("Ширина (UV)", Range(0.001, 0.5)) = 0.15
        [Sub(Mask_EDGEFADE_ON)] _EdgeFadeUnits ("Ширина (юниты)#Если больше 0 — ширина в юнитах мира вместо UV. Для больших растянутых спрайтов тумана", Float) = 0

        [Main(Height, _HEIGHT_ON, off, off)] _HeightGroup ("Высота#Плотность меняется по высоте спрайта: 0 = низ, 1 = верх", Float) = 0
        [Sub(Height)] _HeightStart ("Начало спада", Range(0, 1)) = 0
        [Sub(Height)] _HeightEnd ("Полностью исчез#Если меньше начала, спад идёт вниз", Range(0, 1)) = 1

        [Main(Dissolve, _DISSOLVE_ON, off, off)] _DissolveGroup ("Растворение по альфе вершины#Альфа частицы (Color over Lifetime) не делает её прозрачной, а съедает облачко по шуму", Float) = 0
        [Sub(Dissolve)] _DissolveSoftness ("Мягкость", Range(0.001, 1)) = 0.05

        [Main(Forces, _FORCES_ON, off, off)] _ForcesGroup ("Силы#Реакция на Элизу, взмахи и попадания (FxForceManager)", Float) = 0
        [Sub(Forces)] _ForcePush ("Сдвиг#Насколько узор сдвигается от толчка", Float) = 1
        [Sub(Forces)] _ForceClear ("Выдувание#Насколько толчок разрежает эффект", Range(0, 1)) = 0.6

        [Main(Distortion, _DISTORTION_ON, off, off)][PassSwitch(FxDistortion)] _DistortionGroup ("Горячий воздух#Искажает картинку за объектом. Нужен FxBuffersFeature в Renderer2D. Для чистого марева выключи Рисовать цвет в Render", Float) = 0
        [Sub(Distortion)] _DistortStrength ("Сила (юниты)#1/32 = один пиксель игры", Float) = 0.05
        [Sub(Distortion)] _DistortScale ("Масштаб", Float) = 3
        [Sub(Distortion)] _DistortSpeed ("Скорость (XY)", Vector) = (0, 1.5, 0, 0)

        [Main(Merge, _DENSITY_ON, off, off)][PassSwitch(FxDensity)] _MergeGroup ("Слияние#Объект пишет плотность в общий буфер, и облака сливаются как капли. Цвет тогда рисует FxBuffersFeature (порог, ступени, тинт в его настройках), обычный проход отключается", Float) = 0

        [Main(Union, _UNION_ON, off, off)][PassSwitch(FxUnion)] _UnionGroup ("Объединение#Перекрывающиеся объекты с этой галочкой не накладываются слоями (нет плотных полос и среза на стыках), а сливаются в один туман. Освещение и сортировка остаются. Нужен FxBuffersFeature в Renderer2D, резкость объединения — в его настройках", Float) = 0

        [Main(Render, _, off, off)] _RenderGroup ("Render", Float) = 0
        [SubToggle(Render, _)][PassSwitch(Universal2D, UniversalForward)] _DrawColor ("Рисовать цвет#Выключи для марева без видимого тумана", Float) = 1
        [SubToggle(Render, _UNLIT)] _Unlit ("Без освещения", Float) = 0
        [SubToggle(Render, _SCATTER_ON)] _UseScatter ("Свечение от ламп#Туман светлеет возле 2D-источников света", Float) = 0
        [Sub(Render_SCATTER_ON)] _Scatter ("Сила свечения", Range(0, 4)) = 1
        [SubEnum(Render, Alpha, 10, Additive, 1)] _DstBlend ("Смешивание", Float) = 10
        [Sub(Render)] _Cutoff ("Alpha Clip", Range(0, 1)) = 0

        [HideInInspector] _RendererColor ("RendererColor", Color) = (1, 1, 1, 1)
        [HideInInspector] _RevealRadius ("Radius", Float) = 2.5
        [HideInInspector] _RevealSoftness ("Softness", Float) = 0.75
        [HideInInspector] _RevealInsideAlpha ("Inside Alpha", Range(0, 1)) = 0.15
        [HideInInspector] _RevealPixels ("Pixels", Float) = 32
        [HideInInspector] _RevealCenter ("Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RevealAmount ("Amount", Range(0, 1)) = 0
    }

    HLSLINCLUDE

    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Assets/Resources/Shaders/HLSL/FxNoise.hlsl"
    #include "Assets/Resources/Shaders/HLSL/FxForces.hlsl"
    #include "Assets/Resources/Shaders/HLSL/ForegroundReveal.hlsl"

    #pragma shader_feature_local _SPACE_WORLD _SPACE_OBJECT _SPACE_UV
    #pragma shader_feature_local _COLOR_TINT _COLOR_GRADIENT _COLOR_RAMP
    #pragma shader_feature_local _SEED_ON
    #pragma shader_feature_local _WARP_ON
    #pragma shader_feature_local _POSTERIZE_ON
    #pragma shader_feature_local _CIRCLE_ON
    #pragma shader_feature_local _EDGEFADE_ON
    #pragma shader_feature_local _HEIGHT_ON
    #pragma shader_feature_local _DISSOLVE_ON
    #pragma shader_feature_local _FORCES_ON
    #pragma shader_feature_local _DISTORTION_ON
    #pragma shader_feature_local _DENSITY_ON
    #pragma shader_feature_local _UNION_ON
    #pragma shader_feature_local _UNLIT
    #pragma shader_feature_local _SCATTER_ON

    TEXTURE2D(_MainTex);
    SAMPLER(sampler_MainTex);
    TEXTURE2D(_RampTex);
    SAMPLER(sampler_RampTex);

    CBUFFER_START(UnityPerMaterial)
        float _FogSize;
        float4 _FogSpeed;
        float _Octaves;
        float _PixelSnap;
        float _RemapMin;
        float _RemapMax;
        float _Parallax;
        float _WarpScale;
        float _WarpStrength;
        float4 _WarpSpeed;
        half4 _FogColor;
        half4 _ColorLow;
        half4 _ColorHigh;
        float _Steps;
        float _CircleSoftness;
        float _EdgeFade;
        float _EdgeFadeUnits;
        float _HeightStart;
        float _HeightEnd;
        float _DissolveSoftness;
        float _ForcePush;
        float _ForceClear;
        float _DistortStrength;
        float _DistortScale;
        float4 _DistortSpeed;
        float _DrawColor;
        float _Scatter;
        float _Cutoff;
        float _RevealRadius;
        float _RevealSoftness;
        float _RevealInsideAlpha;
        float _RevealPixels;
        float4 _RevealCenter;
        float _RevealAmount;
    CBUFFER_END

    TEXTURE2D(_FxUnionTex);
    float4 _FxUnionParams;

    struct FxInput
    {
        float4 uv;
        float2 positionOS;
        float2 positionWS;
        float originY;
        half4 color;
    };

    struct FxOutput
    {
        half3 rgb;
        half alpha;
        half density;
    };

    float2 FxNoiseDomain(FxInput i)
    {
#if defined(_SPACE_UV)
        return i.uv.xy;
#elif defined(_SPACE_OBJECT)
        return i.positionOS;
#else
        return i.positionWS - _WorldSpaceCameraPos.xy * _Parallax;
#endif
    }

    float2 FxDomain(FxInput i, out float clear)
    {
        float t = _TimeParameters.x;
        float2 q = FxPixelQuant(FxNoiseDomain(i), _PixelSnap);

#if defined(_SEED_ON)
        q += i.uv.z * float2(37.13, 17.71);
#endif

        clear = 0;
#if defined(_FORCES_ON)
        float2 push;
        FxForceSample(-FxPixelQuant(i.positionWS, _PixelSnap), push, clear);
        q += push * _ForcePush;
#endif

#if defined(_WARP_ON)
        float2 wq = q * _WarpScale + t * _WarpSpeed.xy;
        q += (float2(FxValueNoise(wq), FxValueNoise(wq + 19.7)) - 0.5) * 2.0 * _WarpStrength;
#endif
        return q;
    }

    half FxMask(FxInput i)
    {
        half mask = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv.xy).a;
#if defined(_CIRCLE_ON)
        mask *= smoothstep(0.5, 0.5 * (1.0 - _CircleSoftness), length(i.uv.xy - 0.5));
#endif
#if defined(_EDGEFADE_ON)
        float2 fade = _EdgeFade;
        if (_EdgeFadeUnits > 0)
            fade = _EdgeFadeUnits * fwidth(i.uv.xy) / max(fwidth(i.positionWS), 1e-6);
        float2 e = smoothstep(0.0, fade, i.uv.xy) * smoothstep(0.0, fade, 1.0 - i.uv.xy);
        mask *= e.x * e.y;
#endif
#if defined(_HEIGHT_ON)
        mask *= 1.0 - smoothstep(_HeightStart, _HeightEnd, i.uv.y);
#endif
        return mask;
    }

    FxOutput FxEvaluate(FxInput i)
    {
        float t = _TimeParameters.x;
        float clear;
        float2 q = FxDomain(i, clear);

        float n = FxSimpleNoise(q + t * _FogSpeed.xy, _FogSize, (int)_Octaves);
        n = saturate((n - _RemapMin) / max(_RemapMax - _RemapMin, 1e-4));

        half density = n * FxMask(i) * (1.0 - clear * _ForceClear);
        half4 vcolor = i.color;

#if defined(_DISSOLVE_ON)
        density *= saturate((n - (1.0 - vcolor.a)) / _DissolveSoftness);
        vcolor.a = 1;
#endif

#if defined(_POSTERIZE_ON)
        density = round(density * _Steps) / _Steps;
#endif

        FxOutput o;
#if defined(_COLOR_GRADIENT)
        o.rgb = lerp(_ColorLow.rgb, _ColorHigh.rgb, n) * _FogColor.rgb;
        o.alpha = lerp(_ColorLow.a, _ColorHigh.a, n) * _FogColor.a * density;
#elif defined(_COLOR_RAMP)
        half4 ramp = SAMPLE_TEXTURE2D(_RampTex, sampler_RampTex, float2(saturate(density), 0.5));
        o.rgb = ramp.rgb * _FogColor.rgb;
        o.alpha = ramp.a * _FogColor.a;
#else
        o.rgb = _FogColor.rgb;
        o.alpha = _FogColor.a * density;
#endif
        o.rgb *= vcolor.rgb;
        o.alpha *= vcolor.a;
        o.density = density;
        return o;
    }

    half4 FxSurface(FxInput i)
    {
        FxOutput o = FxEvaluate(i);
        o.alpha *= RevealAlpha(i.positionWS, _RevealCenter, _RevealAmount, _RevealRadius, _RevealSoftness, _RevealInsideAlpha, _RevealPixels);
#if defined(_COLOR_TINT) || !(defined(_COLOR_GRADIENT) || defined(_COLOR_RAMP))
        return half4(o.rgb * o.density, o.alpha);
#else
        return half4(o.rgb, o.alpha);
#endif
    }

    half FxUnionShare(half a, float2 screenUV)
    {
#if defined(_UNION_ON)
        if (_FxUnionParams.x > 0.5 && a > 1e-4)
        {
            float p = _FxUnionParams.y;
            float2 s = SAMPLE_TEXTURE2D(_FxUnionTex, sampler_PointClamp, screenUV).rg;
            float sum = max(s.x, a);
            float total = min(pow(max(max(s.y, pow(a, p)), 1e-6), 1.0 / p), 0.999);
            return 1.0 - pow(max(1.0 - total, 1e-4), a / sum);
        }
#endif
        return a;
    }

    struct FxAttributes
    {
        float3 positionOS : POSITION;
        float4 uv : TEXCOORD0;
        half4 color : COLOR;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };

    struct FxVaryings
    {
        float4 positionCS : SV_POSITION;
        float4 uv : TEXCOORD0;
        float4 screenPos : TEXCOORD1;
        float2 objectPos : TEXCOORD6;
        float3 worldPos : TEXCOORD7;
        half4 color : COLOR;
        UNITY_VERTEX_OUTPUT_STEREO
    };

    half4 _RendererColor;

    FxInput FxMakeInput(float4 uv, float2 objectPos, float3 worldPos, half4 color)
    {
        FxInput fx;
        fx.uv = uv;
        fx.positionOS = objectPos;
        fx.positionWS = worldPos.xy;
        fx.originY = worldPos.z;
        fx.color = color;
        return fx;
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
                float3 worldPos : TEXCOORD7;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            Varyings LitVertex(FxAttributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                SetUpSpriteInstanceProperties();
                o.objectPos = input.positionOS.xy;
                o.worldPos = float3(TransformObjectToWorld(input.positionOS).xy, UNITY_MATRIX_M._m13);
                o.positionCS = TransformObjectToHClip(input.positionOS);
#if defined(_DENSITY_ON)
                o.positionCS = 0;
#endif
                o.positionCS *= step(0.5, _DrawColor);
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

                half4 color = FxSurface(FxMakeInput(input.uv, input.objectPos, input.worldPos, input.color));
                float2 screenUV = input.screenPosition.xy / input.screenPosition.w;
                color.a = FxUnionShare(color.a, screenUV);
                clip(color.a - _Cutoff);

#if defined(_UNLIT)
                return color;
#else
                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(color.rgb, color.a, half4(1, 1, 1, 1), half3(0, 0, 1), surfaceData);
                InitializeInputData(input.uv.xy, screenUV, inputData);
#if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_DATA_2D(inputData, input.positionWS, input.positionCS);
                surfaceData.normalWS = input.normalWS;
#endif
                half4 lit = CombinedShapeLightShared(surfaceData, inputData);
#if defined(_SCATTER_ON)
                SurfaceData2D lightProbe;
                InitializeSurfaceData(half3(1, 1, 1), 1, half4(1, 1, 1, 1), half3(0, 0, 1), lightProbe);
                half3 light = CombinedShapeLightShared(lightProbe, inputData).rgb;
                lit.rgb += light * _Scatter * color.a * 0.5;
#endif
                return lit;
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

            FxVaryings ForwardVertex(FxAttributes input)
            {
                FxVaryings o = (FxVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                SetUpSpriteInstanceProperties();
                o.objectPos = input.positionOS.xy;
                o.worldPos = float3(TransformObjectToWorld(input.positionOS).xy, UNITY_MATRIX_M._m13);
                o.positionCS = TransformObjectToHClip(input.positionOS);
#if defined(_DENSITY_ON)
                o.positionCS = 0;
#endif
                o.positionCS *= step(0.5, _DrawColor);
                o.uv = input.uv;
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.color = input.color * _RendererColor * unity_SpriteColor;
                return o;
            }

            half4 ForwardFragment(FxVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 color = FxSurface(FxMakeInput(input.uv, input.objectPos, input.worldPos, input.color));
                color.a = FxUnionShare(color.a, input.screenPos.xy / input.screenPos.w);
                clip(color.a - _Cutoff);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "FxDensity" }

            Cull Off
            Blend One One
            ZWrite Off

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex DensityVertex
            #pragma fragment DensityFragment

            #pragma multi_compile_instancing

            FxVaryings DensityVertex(FxAttributes input)
            {
                FxVaryings o = (FxVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                SetUpSpriteInstanceProperties();
                o.objectPos = input.positionOS.xy;
                o.worldPos = float3(TransformObjectToWorld(input.positionOS).xy, UNITY_MATRIX_M._m13);
#if defined(_DENSITY_ON)
                o.positionCS = TransformObjectToHClip(input.positionOS);
#endif
                o.uv = input.uv;
                o.color = input.color * _RendererColor * unity_SpriteColor;
                return o;
            }

            float4 DensityFragment(FxVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                FxOutput o = FxEvaluate(FxMakeInput(input.uv, input.objectPos, input.worldPos, input.color));
                return float4(o.rgb * o.alpha, o.alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "FxUnion" }

            Cull Off
            Blend One One
            ZWrite Off

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex UnionVertex
            #pragma fragment UnionFragment

            #pragma multi_compile_instancing

            FxVaryings UnionVertex(FxAttributes input)
            {
                FxVaryings o = (FxVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                SetUpSpriteInstanceProperties();
                o.objectPos = input.positionOS.xy;
                o.worldPos = float3(TransformObjectToWorld(input.positionOS).xy, UNITY_MATRIX_M._m13);
#if defined(_UNION_ON) && !defined(_DENSITY_ON)
                o.positionCS = TransformObjectToHClip(input.positionOS) * step(0.5, _DrawColor);
#endif
                o.uv = input.uv;
                o.color = input.color * _RendererColor * unity_SpriteColor;
                return o;
            }

            float4 UnionFragment(FxVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half a = FxSurface(FxMakeInput(input.uv, input.objectPos, input.worldPos, input.color)).a;
                return float4(a, pow(max(a, 0), _FxUnionParams.y), 0, 0);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "FxDistortion" }

            Cull Off
            Blend One One
            ZWrite Off

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex DistortVertex
            #pragma fragment DistortFragment

            #pragma multi_compile_instancing

            FxVaryings DistortVertex(FxAttributes input)
            {
                FxVaryings o = (FxVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                SetUpSpriteInstanceProperties();
                o.objectPos = input.positionOS.xy;
                o.worldPos = float3(TransformObjectToWorld(input.positionOS).xy, UNITY_MATRIX_M._m13);
#if defined(_DISTORTION_ON)
                o.positionCS = TransformObjectToHClip(input.positionOS);
#endif
                o.uv = input.uv;
                o.color = input.color * _RendererColor * unity_SpriteColor;
                return o;
            }

            float4 DistortFragment(FxVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                FxInput fx = FxMakeInput(input.uv, input.objectPos, input.worldPos, input.color);
                float clear;
                float2 q = FxDomain(fx, clear) + _TimeParameters.x * _DistortSpeed.xy;
                float2 v = float2(FxSimpleNoise(q, _DistortScale, 2), FxSimpleNoise(q + 17.31, _DistortScale, 2));
                v = (v - 0.375) * 2.6667;
                float m = FxMask(fx) * fx.color.a;
                return float4(v * _DistortStrength * m, 0, 0);
            }
            ENDHLSL
        }
    }

    CustomEditor "LWGUI.LWGUI"
}
