Shader "Eliza/Swing Arc"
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

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float4 swing : TEXCOORD0;
                float2 extra : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float4 swing : TEXCOORD0;
                float2 extra : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(input.positionOS));
                o.color = input.color;
                o.swing = input.swing;
                o.extra = input.extra;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(0.1031, 0.1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float age = saturate(input.swing.x);
                float order = saturate(input.swing.z);
                float along = input.swing.w;
                float edge = input.extra.x > 0.5 ? 1.0 - abs(input.swing.y * 2.0 - 1.0) : input.swing.y;
                float seed = input.extra.y;

                float power = (1.0 - age) * lerp(0.35, 1.0, order);
                float strand = floor(edge * 11.0);
                float hair = Hash(float2(strand + 3.0, seed));
                float tear = hair * 0.65 + Hash(float2(floor(along * 4.0) + strand * 17.0, seed + 9.0)) * 0.35;
                clip(power + edge * 0.45 - tear * 0.95 - 0.08);

                float rim = input.extra.x > 0.5 ? 0.55 : 0.84;
                float heat = (edge > rim ? 0.95 : edge * 0.55 + hair * 0.4) - (1.0 - power) * 0.55;
                half3 main = input.color.rgb;
                half3 bright = lerp(main, 1.0, 0.85);
                half3 dim = main * half3(0.42, 0.5, 0.68);
                half3 color = heat > 0.55 ? bright : heat > 0.3 ? main * half3(0.82, 0.9, 1.0) : dim;
                half alpha = heat > 0.55 ? 1.0 : heat > 0.3 ? 0.85 : 0.5;
                return half4(color, alpha * input.color.a);
            }
            ENDHLSL
        }
    }
}
