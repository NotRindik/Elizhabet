Shader "Eliza/Sprite Lit"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Спрайт", 2D) = "white" {}

        [Main(Lut, _LUT_ON, off, off)] _UseLut ("LUT#Перекраска по UV-карте кадра: R/G пикселя — координата в LUT", Float) = 0
        [Sub(Lut)][NoScaleOffset] _LUT ("Base", 2D) = "black" {}
        [Sub(Lut)][NoScaleOffset] _LUT1 ("Слой 1 (резерв)", 2D) = "black" {}
        [Sub(Lut)][NoScaleOffset] _LUT2 ("Броня#Подставляет ArmorSystem", 2D) = "black" {}
        [Sub(Lut)][NoScaleOffset] _LUT3 ("Слой 3 (резерв)", 2D) = "black" {}

        [Main(Outline, _OUTLINE_ON, off, off)] _UseOutline ("Обводка#Пиксельная обводка по альфе спрайта", Float) = 0
        [SubToggle(Outline, CORNERS_ON)] _SampleCorners ("Углы#Учитывать диагональных соседей", Float) = 0
        [Sub(Outline)] _OutlineThickness ("Толщина (тексели)", Float) = 1
        [Sub(Outline)] _OutlineColor ("Цвет", Color) = (0, 0, 0, 1)

        [Main(Correction, _CORRECTION_ON, off, off)] _UseCorrection ("Коррекция цвета#3D LUT как в PixelDrawer", Float) = 0
        [Sub(Correction)][NoScaleOffset] _CorrectionLut ("Correction LUT", 3D) = "" {}
        [Sub(Correction)] _CorrectionLutSize ("Размер LUT", Float) = 32
        [HideInInspector] _CorrectionOn ("Correction On", Float) = 1

        [Main(Emission, _EMISSION_ON, off, off)] _UseEmission ("Свечение#Светится поверх освещения по R-каналу маски", Float) = 0
        [Sub(Emission)][NoScaleOffset] _EmissionTex ("Маска (R)", 2D) = "black" {}
        [Sub(Emission)] _EmissionIntensity ("Сила", Float) = 1
        [Sub(Emission)] _EmissionColor ("Цвет#Альфа = насколько заменить цвет спрайта этим цветом", Color) = (1, 1, 1, 0)

        [Main(Dust, _DUST_ON, off, off)][PassSwitch(FxSolid)] _UseDust ("Пыль#Пыль на верхних гранях: пиксель становится пылью, если над ним пусто. Объект с пылью сам закрывает пыль под собой. Нужен FxBuffersFeature (галочка Dust)", Float) = 0
        [Sub(Dust)] _DustColor ("Цвет#Альфа = сила", Color) = (0.62, 0.58, 0.52, 0.9)
        [Sub(Dust)] _DustThickness ("Толщина (px)#Максимальная толщина слоя в пикселях игры", Range(1, 4)) = 2
        [Sub(Dust)] _DustNoiseScale ("Ширина волн (px)#Как плавно меняется толщина вдоль поверхности", Float) = 5
        [Sub(Dust)] _DustBreakup ("Рваность#Проплешины и рваный нижний край", Range(0, 1)) = 0.4
        [Sub(Dust)] _DustPixels ("Пикселей на юнит", Float) = 32
        [HideInInspector] _DustAmount ("Dust Amount", Float) = 1
        [SubToggle(Dust, _)] _DustLocal ("По пикселям спрайта#Для качающихся и вращающихся объектов: пыль лежит на верхе самого спрайта и поворачивается вместе с ним. Чужие объекты сверху её не закрывают", Float) = 0
        [SubToggle(Dust, _)] _DustTracks ("Следы#Пыль стирается шагами и приземлениями (DustField на сцене). Для подвижных предметов выключать: маска привязана к миру", Float) = 1

        [Main(Hit, _, off, off)] _HitGroup ("Удар и смерть#Задаются в рантайме через MPB", Float) = 0
        [Sub(Hit)] _FlashAmount ("Вспышка", Range(0, 1)) = 0
        [Sub(Hit)] _Dissolve ("Растворение", Range(0, 1)) = 0
        [Sub(Hit)] _DissolveEdge ("Край растворения", Range(0, 0.5)) = 0.15
        [Sub(Hit)][HDR] _DissolveColor ("Цвет края", Color) = (0.6, 0.9, 1, 1)
        [Sub(Hit)] _DissolvePixel ("Клетка шума (тексели)", Float) = 1
        [Sub(Hit)] _SplitPlane ("Разрез (нормаль xy, сдвиг, сторона)", Vector) = (0, 0, 0, 0)

        [HideInInspector] _RevealRadius ("Radius", Float) = 2.5
        [HideInInspector] _RevealSoftness ("Softness", Float) = 0.75
        [HideInInspector] _RevealInsideAlpha ("Inside Alpha", Range(0, 1)) = 0.15
        [HideInInspector] _RevealPixels ("Pixels Per Unit", Float) = 32
        [HideInInspector] _RevealCenter ("Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RevealAmount ("Amount", Range(0, 1)) = 0

        [Main(Mesh, _MESH_ON, off, off)] _UseMesh ("3D меш#Для MeshRenderer: не используется флип и цвет спрайта/вершин, цвет берётся отсюда. Освещение 2D, вспышка, сокрытие переднего плана и остальное работают как у спрайтов", Float) = 0
        [Sub(Mesh)] _MeshColor ("Цвет", Color) = (1, 1, 1, 1)

        [Main(Render, _, off, off)] _RenderGroup ("Render", Float) = 0
        [Sub(Render)] _Cutoff ("Alpha Clip", Range(0, 1)) = 0
        [SubEnum(Render, UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4

        [HideInInspector] _RendererColor ("RendererColor", Color) = (1, 1, 1, 1)
    }

    HLSLINCLUDE

    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    #pragma shader_feature_local _LUT_ON
    #pragma shader_feature_local _OUTLINE_ON
    #pragma shader_feature_local CORNERS_ON
    #pragma shader_feature_local _CORRECTION_ON
    #pragma shader_feature_local _EMISSION_ON
    #pragma shader_feature_local _DUST_ON
    #pragma shader_feature_local _MESH_ON

    TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
    TEXTURE2D(_LUT);   SAMPLER(sampler_LUT);
    TEXTURE2D(_LUT1);  SAMPLER(sampler_LUT1);
    TEXTURE2D(_LUT2);  SAMPLER(sampler_LUT2);
    TEXTURE2D(_LUT3);  SAMPLER(sampler_LUT3);
    TEXTURE3D(_CorrectionLut); SAMPLER(sampler_CorrectionLut);
    TEXTURE2D(_EmissionTex); SAMPLER(sampler_EmissionTex);
    TEXTURE2D(_FxSolidTex);
    float4 _FxSolidParams;
    TEXTURE2D(_DustDisturbTex);
    float4 _DustFieldRect;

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
        float4 _DustColor;
        float _DustThickness;
        float _DustNoiseScale;
        float _DustBreakup;
        float _DustPixels;
        float _DustTracks;
        float _DustAmount;
        float _DustLocal;
        float4 _MeshColor;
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

    float DustHash(float2 p)
    {
        return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
    }

    float DustSolid(float3 world)
    {
        float4 screen = ComputeScreenPos(TransformWorldToHClip(world));
        return SAMPLE_TEXTURE2D_LOD(_FxSolidTex, sampler_PointClamp, screen.xy / screen.w, 0).r;
    }

    float DustDisturbed(float2 world)
    {
        if (_DustFieldRect.z <= 0)
            return 0;
        float2 uv = (world - _DustFieldRect.xy) * _DustFieldRect.zw;
        if (any(uv < 0) || any(uv > 1))
            return 0;
        return SAMPLE_TEXTURE2D_LOD(_DustDisturbTex, sampler_PointClamp, uv, 0).r;
    }

    float DustAbove(float3 center, float2 uv, float2 texel, float ppu, float k)
    {
        if (_DustLocal > 0.5)
            return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_PointClamp, uv + float2(0, k * texel.y), 0).a;
        return DustSolid(center + float3(0, k / ppu, 0));
    }

    float4 ApplyDust(float4 color, float3 world, float2 uv)
    {
#if defined(_DUST_ON)
        if (color.a < 0.5)
            return color;
        bool local = _DustLocal > 0.5;
        if (!local && _FxSolidParams.x < 0.5)
            return color;

        float ppu = max(_DustPixels, 1.0);
        float width;
        float height;
        _MainTex.GetDimensions(width, height);
        float2 texel = 1.0 / float2(width, height);
        float2 cell = local ? floor(uv / texel) : floor(world.xy * ppu);
        float3 center = float3((cell + 0.5) / ppu, world.z);
        if (local)
            uv = (cell + 0.5) * texel;
        else if (DustSolid(center) < 0.5)
            return color;

        float scale = max(_DustNoiseScale, 1.0);
        float column = cell.x / scale;
        float i = floor(column);
        float f = frac(column);
        float wave = lerp(DustHash(float2(i, 7.0)), DustHash(float2(i + 1.0, 7.0)), f * f * (3.0 - 2.0 * f));
        float thickness = max(1.0, ceil(wave * _DustThickness));
        if (DustHash(float2(cell.x, 3.0)) < _DustBreakup * 0.35)
            thickness -= 1.0;
        if (_DustTracks > 0.5 && !local)
            thickness = min(thickness, floor((1.0 - DustDisturbed(center.xy)) * (_DustThickness + 0.999)));
        thickness = min(thickness, floor(saturate(_DustAmount) * (_DustThickness + 0.999)));
        if (thickness < 1.0)
            return color;

        float depth = 0;
        [unroll]
        for (int k = 1; k <= 4; k++)
        {
            if (depth == 0 && k <= thickness && DustAbove(center, uv, texel, ppu, k) < 0.5)
                depth = k;
        }
        if (depth == 0)
            return color;
        if (depth == thickness && thickness > 1.0 && DustHash(cell) < _DustBreakup)
            return color;

        float strength = _DustColor.a * (depth == 1 ? 1.0 : 0.7);
        color.rgb = lerp(color.rgb, _DustColor.rgb, strength);
#endif
        return color;
    }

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
                float3 worldPos : TEXCOORD7;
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
#if !defined(_MESH_ON)
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
#endif
                o.worldPos = TransformObjectToWorld(input.positionOS);

                o.positionCS = TransformObjectToHClip(input.positionOS);
#if defined(DEBUG_DISPLAY)
                o.positionWS = TransformObjectToWorld(input.positionOS);
                o.normalWS = TransformObjectToWorldDir(input.normal);
#endif
                o.uv = input.uv;
                o.screenPosition = ComputeScreenPos(o.positionCS);
#if defined(_MESH_ON)
                o.color = _MeshColor;
#else
                o.color = input.color * _RendererColor * unity_SpriteColor;
#endif
                return o;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 normalTS;
                half3 glow;
                half4 color = (half4)ApplyReveal(ApplyDust(ApplyDeath(SpriteSurface(input.uv, normalTS), input.uv, input.spritePos, glow), input.worldPos, input.uv), input.worldPos.xy);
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
#if !defined(_MESH_ON)
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
#endif
                o.worldPos = TransformObjectToWorld(input.positionOS).xy;

                o.positionCS = TransformObjectToHClip(input.positionOS);
                o.uv = input.uv;
                o.normalWS = TransformObjectToWorldDir(input.normal);
                o.tangentWS = TransformObjectToWorldDir(input.tangent.xyz);
                o.bitangentWS = cross(o.normalWS, o.tangentWS) * input.tangent.w;
#if defined(_MESH_ON)
                o.color = _MeshColor;
#else
                o.color = input.color * unity_SpriteColor;
#endif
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
                float3 worldPos : TEXCOORD7;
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
#if !defined(_MESH_ON)
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
#endif
                o.worldPos = TransformObjectToWorld(input.positionOS);

                o.positionCS = TransformObjectToHClip(input.positionOS);
#if defined(DEBUG_DISPLAY)
                o.positionWS = TransformObjectToWorld(input.positionOS);
#endif
                o.uv = input.uv;
#if defined(_MESH_ON)
                o.color = _MeshColor;
#else
                o.color = input.color * _RendererColor * unity_SpriteColor;
#endif
                return o;
            }

            half4 ForwardFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 normalTS;
                half3 glow;
                half4 color = (half4)ApplyReveal(ApplyDust(ApplyDeath(SpriteSurface(input.uv, normalTS), input.uv, input.spritePos, glow), input.worldPos, input.uv), input.worldPos.xy);
                color *= input.color;
                color.rgb += glow * input.color.a;
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "FxSolid" }

            Cull Off
            ZWrite Off
            ZTest Always
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex SolidVertex
            #pragma fragment SolidFragment

            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            half4 _RendererColor;

            Varyings SolidVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
#if defined(_DUST_ON)
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
#if !defined(_MESH_ON)
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
#endif
                o.positionCS = TransformObjectToHClip(input.positionOS);
#else
                o.positionCS = float4(0, 0, -2, 1);
#endif
                o.uv = input.uv;
#if defined(_MESH_ON)
                o.color = _MeshColor;
#else
                o.color = input.color * _RendererColor * unity_SpriteColor;
#endif
                return o;
            }

            half4 SolidFragment(Varyings input) : SV_Target
            {
                half a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a * input.color.a;
                clip(a - 0.5);
                return half4(1, 1, 1, 1);
            }
            ENDHLSL
        }
    }

    CustomEditor "LWGUI.LWGUI"
}
