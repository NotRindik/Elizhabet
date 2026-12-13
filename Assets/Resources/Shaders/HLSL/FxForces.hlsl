#ifndef ELIZA_FX_FORCES_INCLUDED
#define ELIZA_FX_FORCES_INCLUDED

#define FX_FORCE_MAX 16

float4 _FxForcePos[FX_FORCE_MAX];
float4 _FxForceDir[FX_FORCE_MAX];
float _FxForceCount;

void FxForceSample(float2 p, out float2 push, out float clear)
{
    push = 0;
    clear = 0;
    int count = (int)_FxForceCount;
    [loop]
    for (int i = 0; i < FX_FORCE_MAX; i++)
    {
        if (i >= count)
            break;
        float4 f = _FxForcePos[i];
        float4 d = _FxForceDir[i];
        float2 delta = p - f.xy;
        float dist = length(delta);
        float k = saturate(1.0 - dist / max(f.z, 1e-4));
        k = k * k * (3.0 - 2.0 * k);
        float w = k * f.w;
        float2 n = dist > 1e-4 ? delta / dist : float2(0, 0);
        push += delta * min(w * d.z, 0.85) + w * (d.xy + float2(-n.y, n.x) * d.w);
        clear += w;
    }
    clear = saturate(clear);
}

#endif
