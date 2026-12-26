Shader "Eliza/Light Beam"
{
    Properties
    {
        _BeamPixels ("Пикселей на юнит", Float) = 32
        _BeamSteps ("Тонов яркости", Range(2, 16)) = 6
        _BeamStreaks ("Полосы внутри луча", Range(0, 1)) = 0.45
        _BeamDrift ("Скорость полос", Range(0, 1)) = 0.06
        _DustAmount ("Пылинки", Range(0, 1)) = 0.35
        _DustCell ("Клетка на пылинку (px)", Range(6, 48)) = 18
        _DustSpeed ("Скорость пылинок (px в секунду)", Range(0, 20)) = 4
        _DustLight ("Яркость пылинок", Range(0, 6)) = 0.7
        _DustBig ("Доля крупных пылинок", Range(0, 1)) = 0.3
        _DustSway ("Покачивание (px)", Range(0, 6)) = 3
        _DustPush ("Сила от Элизы и ударов", Range(0, 2)) = 1
        _SkyLight ("Свет поверх открытого неба", Range(0, 1)) = 0.25
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Смешивание: One — луч в воздухе, DstColor — освещение поверхностей", Float) = 1
        [HideInInspector][NoScaleOffset] _WallA ("Wall A", 2D) = "black" {}
        [HideInInspector][NoScaleOffset] _WallB ("Wall B", 2D) = "black" {}
        [HideInInspector][NoScaleOffset] _WallC ("Wall C", 2D) = "black" {}
        [HideInInspector] _WallRectA ("Wall Rect A", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WallRectB ("Wall Rect B", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WallRectC ("Wall Rect C", Vector) = (0, 0, 0, 0)
        [HideInInspector] _BeamOrigin ("Origin HalfWidth Spread", Vector) = (0, 0, 1, 0)
        [HideInInspector] _BeamAxes ("Edge Forward", Vector) = (1, 0, 0, -1)
        [HideInInspector] _BeamShape ("Distance Strength Softness Opening", Vector) = (10, 0.2, 0.3, 1.5)
        [HideInInspector] _BeamColor ("Color", Color) = (1, 0.6, 0.3, 1)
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
            Blend [_SrcBlend] One, Zero One
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/_Main/Shaders/HLSL/ForegroundReveal.hlsl"
            #include "Assets/_Main/Shaders/HLSL/FxForces.hlsl"

            #define WALL_STEPS 10

            TEXTURE2D(_WallA);
            TEXTURE2D(_WallB);
            TEXTURE2D(_WallC);

            CBUFFER_START(UnityPerMaterial)
                float4 _WallRectA;
                float4 _WallRectB;
                float4 _WallRectC;
                float _SrcBlend;
                float _SkyLight;
                float4 _BeamOrigin;
                float4 _BeamAxes;
                float4 _BeamShape;
                float4 _BeamColor;
                float _BeamPixels;
                float _BeamSteps;
                float _BeamStreaks;
                float _BeamDrift;
                float _DustAmount;
                float _DustCell;
                float _DustSpeed;
                float _DustLight;
                float _DustBig;
                float _DustSway;
                float _DustPush;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 world : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(world);
                o.world = world.xy;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(0.1031, 0.1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x);
            }

            float Wave(float x, float seed)
            {
                float i = floor(x);
                float f = frac(x);
                return lerp(Hash(float2(i + 200.0, seed)), Hash(float2(i + 201.0, seed)), f * f * (3.0 - 2.0 * f));
            }

            float Cross(float2 a, float2 b)
            {
                return a.x * b.y - a.y * b.x;
            }

            float WallAt(TEXTURE2D(map), float4 rect, float2 world)
            {
                float2 uv = (world - rect.xy) * rect.zw;
                float inside = rect.z > 0 && all(uv >= 0) && all(uv <= 1) ? 1.0 : 0.0;
                return SAMPLE_TEXTURE2D_LOD(map, sampler_LinearClamp, uv, 0).r * inside;
            }

            float Open(float2 world)
            {
                float wall = max(WallAt(_WallA, _WallRectA, world), max(WallAt(_WallB, _WallRectB, world), WallAt(_WallC, _WallRectC, world)));
                return 1.0 - wall;
            }

            float Sky(float across, float along)
            {
                float size = max(_BeamShape.w, 0.01);
                float sum = 0;
                [unroll]
                for (int i = 0; i < WALL_STEPS; i++)
                {
                    float t = (i + 0.5) / WALL_STEPS * size;
                    float2 q = _BeamOrigin.xy + _BeamAxes.xy * across * (_BeamOrigin.z + t * _BeamOrigin.w) + _BeamAxes.zw * t;
                    sum += Open(q) * saturate((along - t) / size * WALL_STEPS + 0.5);
                }
                return saturate(sum / WALL_STEPS * 1.5);
            }

            float Beam(float2 world, out float across)
            {
                float2 p = world - _BeamOrigin.xy;
                float area = Cross(_BeamAxes.xy, _BeamAxes.zw);
                float along = Cross(_BeamAxes.xy, p) / area;
                across = Cross(p, _BeamAxes.zw) / area / max(_BeamOrigin.z + along * _BeamOrigin.w, 0.001);
                float edge = saturate((1.0 - abs(across)) / _BeamShape.z);
                float fade = saturate(1.0 - along / _BeamShape.x) * Sky(across, along);
                return edge * edge * (3.0 - 2.0 * edge) * fade;
            }

            float Mote(float2 pixel, float2 push)
            {
                float size = max(_DustCell, 14.0);
                float result = 0;
                [unroll]
                for (int i = 0; i < 3; i++)
                {
                    float2 travel = float2(0.55 - i * 0.45, -0.35 - i * 0.3) * _Time.y * _DustSpeed;
                    float2 p = pixel - floor(travel) - floor(push * (1.0 - i * 0.25)) + i * 517.0;
                    float2 cell = floor(p / size);
                    float seed = Hash(cell + 5.0);
                    float2 sway = float2(sin(_Time.y * (0.3 + seed * 0.5) + seed * 40.0), sin(_Time.y * (0.2 + seed * 0.4) + seed * 90.0)) * _DustSway;
                    float2 room = size - 4.0 - _DustSway * 2.0;
                    float2 spot = floor(1.0 + _DustSway + float2(Hash(cell + 11.0), Hash(cell + 37.0)) * max(room, 1.0) + sway);
                    float2 inside = p - cell * size - spot;
                    float grain = step(Hash(cell + 53.0), _DustBig) + 1.0;
                    float on = all(inside > -0.5) && all(inside < grain - 0.5) ? 1.0 : 0.0;
                    float blink = saturate(sin(_Time.y * (0.4 + seed) + Hash(cell + 71.0) * 6.283) * 0.7 + 0.6);
                    result = max(result, on * blink * (0.55 + 0.45 * seed) * step(Hash(cell + 91.0), _DustAmount));
                }
                return result;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 pixel = floor(input.world * _BeamPixels + 0.001);
                float2 center = (pixel + 0.5) / _BeamPixels;
                float across;
                float light = Beam(center, across) * lerp(1.0, _SkyLight, Open(center));

                float time = _Time.y * _BeamDrift;
                float streak = Wave(across * 3.0 + time, 3.0) * 0.6 + Wave(across * 8.0 - time * 1.7, 9.0) * 0.4;
                float level = light * lerp(1.0, saturate(streak * 1.5), _BeamStreaks) * _BeamSteps;
                float tone = floor(level) + step(RevealBayer(center, _BeamPixels), frac(level));
                float glow = saturate(tone / _BeamSteps) * _BeamShape.y;
                [branch]
                if (_DustAmount > 0 && light > 0.001)
                {
                    float2 push;
                    float cleared;
                    FxForceSample(center, push, cleared);
                    glow += Mote(pixel, push * _BeamPixels * _DustPush) * sqrt(light) * _DustLight * _BeamShape.y;
                }
                return half4(_BeamColor.rgb * glow, 0);
            }
            ENDHLSL
        }
    }
}
