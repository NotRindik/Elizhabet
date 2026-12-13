Shader "Hidden/Eliza/FxComposite"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        ENDHLSL

        Pass
        {
            Name "Density"
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_OccluderTex);
            float _UseOcclusion;
            float _Threshold;
            float _Softness;
            float _Steps;
            half4 _Tint;

            half4 Frag(Varyings input) : SV_Target
            {
                float4 s = SAMPLE_TEXTURE2D(_BlitTexture, sampler_PointClamp, input.texcoord);
                if (s.a <= 1e-4)
                    discard;
                half3 rgb = s.rgb / s.a;
                half a = smoothstep(_Threshold, _Threshold + max(_Softness, 1e-4), s.a);
                if (_Steps > 1)
                    a = ceil(a * _Steps - 0.001) / _Steps;
                if (_UseOcclusion > 0.5)
                    a *= 1.0 - SAMPLE_TEXTURE2D(_OccluderTex, sampler_PointClamp, input.texcoord).a;
                return half4(rgb * _Tint.rgb, a * _Tint.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Distortion"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_DistortTex);
            float4 _WorldToUV;
            float4 _PixelUV;

            half4 Frag(Varyings input) : SV_Target
            {
                float2 offset = SAMPLE_TEXTURE2D(_DistortTex, sampler_LinearClamp, input.texcoord).rg * _WorldToUV.xy;
                if (_PixelUV.z > 0.5)
                    offset = round(offset / _PixelUV.xy) * _PixelUV.xy;
                return SAMPLE_TEXTURE2D(_BlitTexture, sampler_PointClamp, input.texcoord + offset);
            }
            ENDHLSL
        }
    }
}
