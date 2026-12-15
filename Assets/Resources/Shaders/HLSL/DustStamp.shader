Shader "Hidden/Eliza/DustStamp"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend One One

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4x4 _StampMatrix;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = mul(_StampMatrix, float4(input.positionOS.xy, 0, 1));
                o.color = input.color;
                return o;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                return input.color.aaaa;
            }
            ENDHLSL
        }
    }
}
