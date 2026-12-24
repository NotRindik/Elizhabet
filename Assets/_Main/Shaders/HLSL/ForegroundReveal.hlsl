#ifndef ELIZA_FOREGROUND_REVEAL_INCLUDED
#define ELIZA_FOREGROUND_REVEAL_INCLUDED

float RevealBayer(float2 worldPos, float pixels)
{
    int2 p = (int2)floor(worldPos * max(pixels, 1.0)) & 3;
    const float bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    return (bayer[p.y * 4 + p.x] + 0.5) / 16.0;
}

float RevealAlpha(float2 worldPos, float4 center, float amount, float radius, float softness, float insideAlpha, float pixels)
{
    if (amount <= 0)
        return 1.0;
    float dist = distance(worldPos, center.xy);
    float inside = saturate((radius - dist) / max(softness, 0.0001)) * amount;
    return inside > RevealBayer(worldPos, pixels) ? insideAlpha : 1.0;
}

#endif
