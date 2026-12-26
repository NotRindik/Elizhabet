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

            float Shape(float2 p, float4 state, float size)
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

                float angle = atan2(p.y, p.x);
                float spike = 0;
                float turn = (angle / 6.28318 + 0.5) * 11.0;
                float id = floor(turn);
                float tooth = 1.0 - abs(frac(turn) * 2.0 - 1.0);
                spike = lerp(0.3, 0.55 + 0.45 * Hash(float2(id, seed)), tooth * tooth);
                float hurt = size * spike * open * saturate(1.0 - t * 1.9) - length(p);
                hurt = max(hurt, Lens(Turn(p, tilt), size * 1.1 * open, size * 0.11 * close));
                hurt = max(hurt, Shards(p, t, size * 1.1, seed, 3.1416, 14.0));

                float chip = max(Shards(p, t, size * 1.5, seed, 1.5, 9.0), size * 0.3 * saturate(1.0 - t * 3.0) - length(p));

                return state.y < 0.5 ? hit : state.y < 1.5 ? star : state.y < 2.5 ? hurt : chip;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = (floor(input.spot.xy / PIXEL) + 0.5) * PIXEL;
                float size = input.state.w;
                p = Turn(p, input.spot.z);
                float body = Shape(p, input.state, size);
                float rim = max(max(Shape(p + float2(PIXEL, 0), input.state, size), Shape(p - float2(PIXEL, 0), input.state, size)),
                                max(Shape(p + float2(0, PIXEL), input.state, size), Shape(p - float2(0, PIXEL), input.state, size)));
                clip(max(body, rim) - 0.0001);

                half3 tint = input.color.rgb;
                if (body <= 0.0)
                    return half4(tint * 0.16, 0.75 * input.color.a);
                float hot = body / size * 26.0 + (1.0 - input.state.x) * 1.7;
                half3 color = hot > 1.55 ? lerp(tint, 1.0, 0.9) : hot > 1.0 ? tint : tint * 0.62;
                return half4(color, input.color.a);
            }
            ENDHLSL
        }
    }
}
