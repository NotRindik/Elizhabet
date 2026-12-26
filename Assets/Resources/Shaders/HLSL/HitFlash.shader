Shader "Eliza/Hit Flash"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define PIXEL 0.03125
            #define SHARDS 14

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float4 spot : TEXCOORD0;
                float4 state : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float4 spot : TEXCOORD0;
                nointerpolation float4 state : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(input.positionOS));
                o.color = input.color;
                o.spot = input.spot;
                o.state = input.state;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(0.1031, 0.1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x);
            }

            float2 Turn(float2 p, float angle)
            {
                float s, c;
                sincos(angle, s, c);
                return float2(c * p.x + s * p.y, c * p.y - s * p.x);
            }

            float Lens(float2 p, float length, float width)
            {
                float x = p.x / max(length, 0.001);
                return width * (1.0 - x * x) - abs(p.y);
            }

            float Needle(float2 p, float from, float to, float width)
            {
                float x = (p.x - from) / max(to - from, 0.001);
                float inside = x > 0.0 && x < 1.0 ? 1.0 : -1.0;
                return inside > 0.0 ? width * min(x * 4.0, 1.0) * (1.0 - x) - abs(p.y) : -1.0;
            }

            float Shards(float2 p, float t, float size, float seed, float spread, float count)
            {
                float result = -1.0;
                float fly = 1.0 - (1.0 - t) * (1.0 - t);
                [unroll]
                for (int i = 0; i < SHARDS; i++)
                {
                    float a = Hash(float2(i + 1.0, seed));
                    float b = Hash(float2(i + 31.0, seed + 3.0));
                    float angle = (((i + a) / SHARDS) * 2.0 - 1.0) * spread;
                    float reach = size * (0.55 + 0.6 * b) * lerp(1.0, 0.6, abs(angle) / 3.1416);
                    float head = reach * (0.35 + 0.65 * fly);
                    float tail = reach * (0.1 + 0.88 * fly * fly);
                    float width = size * (0.035 + 0.04 * a) * (1.0 - t * 0.7);
                    float shard = Needle(Turn(p, angle), tail, head, width);
                    result = i < count ? max(result, shard) : result;
                }
                return result;
            }

            float HurtLine(float2 p, float angle, float length, float width, float t)
            {
                p = Turn(p, angle);
                float x = abs(p.x) / max(length, 0.001);
                float fade = pow(saturate(1.0 - t), 1.6);
                return x < 1.0 && fade > 0.0 ? max(width * fade * (1.0 - x), PIXEL * 0.5) - abs(p.y) : -1.0;
            }

            float HurtLines(float2 p, float t, float seed, float size, float pattern)
            {
                float open = saturate(0.55 + t * 4.0);
                float tilt = (Hash(float2(seed, 5.0)) - 0.5) * 1.1;
                float side = Hash(float2(seed, 13.0)) < 0.5 ? -1.0 : 1.0;
                float lines = -1.0;

                [unroll]
                for (int i = 0; i < 5; i++)
                {
                    float a = Hash(float2(i + 1.0, seed));
                    float b = Hash(float2(i + 17.0, seed + 3.0));
                    float c = Hash(float2(i + 41.0, seed + 7.0));
                    float main = i == 0 ? 1.0 : 0.0;

                    float4 cross = float4(i * (0.75 + a * 0.45), lerp(0.75 - i * 0.12, 1.0, main), lerp(0.02, 0.034, main), 0.0);
                    float4 fan = float4((i - 1.5) * (0.16 + a * 0.12), 0.5 + b * 0.5, 0.014 + c * 0.018, (i - 1.5) * 0.04);
                    float4 slash = float4((a - 0.5) * 0.12, lerp(0.3 + b * 0.35, 1.0, main), lerp(0.012, 0.05, main), (1.0 - main) * (i % 2 == 0 ? 1.0 : -1.0) * (0.06 + c * 0.16));
                    float4 star = float4(i * 0.628 + (a - 0.5) * 0.35, 0.3 + b * 0.7, 0.014 + c * 0.02, 0.0);

                    float4 l = pattern < 0.5 ? cross : pattern < 1.5 ? fan : pattern < 2.5 ? slash : star;
                    float count = pattern < 0.5 ? 3.0 : pattern < 1.5 ? 4.0 : pattern < 2.5 ? 3.0 + floor(b * 2.0) : 5.0;

                    float2 q = Turn(p, tilt + l.x * side);
                    q += float2((c - 0.5) * 0.5 * l.y, l.w) * size;
                    float hurt = HurtLine(q, 0.0, size * l.y * open, size * l.z, t * lerp(1.0 + a * 0.6, 1.0, main));
                    lines = i < count ? max(lines, hurt) : lines;
                }
                return lines;
            }

            float Shape(float2 p, float4 state, float size, float pattern)
            {
                float t = state.x;
                float seed = state.z;
                float open = saturate(t * 3.0 + 0.72);
                float close = pow(1.0 - t, 1.4);
                float tilt = (Hash(float2(seed, 5.0)) - 0.5) * 0.9;

                float hit = Lens(Turn(p, tilt), size * open, size * 0.1 * close);
                hit = max(hit, Lens(Turn(p, tilt + 1.25), size * 0.55 * open, size * 0.075 * close * (t < 0.6 ? 1.0 : 0.0)));
                hit = max(hit, size * 0.15 * saturate(1.0 - t * 3.0) - length(p));
                hit = max(hit, Shards(p, t, size * 0.95, seed, 1.15, 7.0));

                float star = Lens(Turn(p, tilt), size * open, size * 0.16 * close);
                star = max(star, Lens(Turn(p, tilt + 1.5708), size * 0.72 * open, size * 0.14 * close));
                star = max(star, size * 0.27 * saturate(1.0 - t * 2.6) - length(p));
                float radius = size * (0.25 + 0.6 * sqrt(t));
                float front = saturate(p.x / max(length(p), 0.001) * 0.9 + 0.1);
                star = max(star, size * 0.09 * front * saturate(1.0 - t * 1.5) - abs(length(p) - radius) - 0.004);
                star = max(star, Shards(p, t, size * 1.05, seed, 3.1416, 14.0));

                float hurt = HurtLines(p, t, seed, size, pattern);

                float chip = max(Shards(p, t, size * 1.5, seed, 1.5, 9.0), size * 0.3 * saturate(1.0 - t * 3.0) - length(p));

                return state.y < 0.5 ? hit : state.y < 1.5 ? star : state.y < 2.5 ? hurt : chip;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = (floor(input.spot.xy / PIXEL) + 0.5) * PIXEL;
                float size = input.state.w;
                p = Turn(p, input.spot.z);
                float body = Shape(p, input.state, size, input.spot.w);
                clip(body - 0.0001);
                return input.color;
            }
            ENDHLSL
        }
    }
}
