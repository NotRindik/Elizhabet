Shader "Hidden/ImpactFrames"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        Pass
        {
            Name "ImpactFrames"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float _ImpactAmount;
            float _ImpactInvert;
            float _ImpactSeed;
            float4 _ImpactCenter;
            float _ImpactThreshold;
            float _ImpactNoise;
            float _ImpactNoiseScale;
            float _ImpactLineCount;
            float _ImpactLineDensity;
            float _ImpactLineWidth;
            float _ImpactInnerRadius;
            float _ImpactLineJitter;
            float4 _ImpactInk;
            float4 _ImpactPaper;
            float4 _ImpactAccent;

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                half4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                float lum = dot(col.rgb, float3(0.299, 0.587, 0.114));
                float grain = Hash(floor(uv * _ImpactNoiseScale) + _ImpactSeed) - 0.5;
                float ink = step(lum + grain * _ImpactNoise, _ImpactThreshold);

                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 p = uv - _ImpactCenter.xy;
                p.x *= aspect;
                float dist = length(p);
                float ang = atan2(p.y, p.x) / 6.2831853 + 0.5;

                float seg = ang * _ImpactLineCount;
                float id = floor(seg);
                float f = frac(seg);
                float r1 = Hash(float2(id, _ImpactSeed));
                float r2 = Hash(float2(id + 17.0, _ImpactSeed * 1.37));
                float halfWidth = _ImpactLineWidth * (0.25 + r1 * 0.75) * 0.5;
                float radial = step(abs(f - 0.5), halfWidth) * step(r2, _ImpactLineDensity);
                float startR = _ImpactInnerRadius + r1 * _ImpactLineJitter;
                radial *= step(startR, dist);

                ink = abs(ink - radial);
                ink = lerp(ink, 1.0 - ink, _ImpactInvert);

                float3 tone = lerp(_ImpactPaper.rgb, _ImpactInk.rgb, ink);
                tone = lerp(tone, _ImpactAccent.rgb, _ImpactAccent.a * (1.0 - ink));

                col.rgb = lerp(col.rgb, tone, saturate(_ImpactAmount));
                return col;
            }
            ENDHLSL
        }
    }
}
