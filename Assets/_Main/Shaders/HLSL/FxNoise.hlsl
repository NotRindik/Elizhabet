#ifndef ELIZA_FX_NOISE_INCLUDED
#define ELIZA_FX_NOISE_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Hashes.hlsl"

float FxValueNoise(float2 uv)
{
    float2 i = floor(uv);
    float2 f = frac(uv);
    f = f * f * (3.0 - 2.0 * f);
    float r0; Hash_Tchou_2_1_float(i, r0);
    float r1; Hash_Tchou_2_1_float(i + float2(1.0, 0.0), r1);
    float r2; Hash_Tchou_2_1_float(i + float2(0.0, 1.0), r2);
    float r3; Hash_Tchou_2_1_float(i + float2(1.0, 1.0), r3);
    return lerp(lerp(r0, r1, f.x), lerp(r2, r3, f.x), f.y);
}

float FxSimpleNoise(float2 uv, float scale, int octaves)
{
    float o = 0.0;
    [loop]
    for (int i = 0; i < 6; i++)
    {
        if (i >= octaves)
            break;
        float freq = pow(2.0, (float)i);
        float amp = pow(0.5, (float)(octaves - i));
        o += FxValueNoise(uv * (scale / freq)) * amp;
    }
    return o;
}

float2 FxPixelQuant(float2 p, float cells)
{
    return cells > 0.0 ? round(0.5 - p * cells) / cells : -p;
}

#endif
