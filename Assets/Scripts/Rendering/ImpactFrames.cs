using System;
using System.Collections;
using UnityEngine;

[Serializable]
public class ImpactFrames
{
    [Serializable]
    public struct Frame
    {
        public float duration;
        public bool invert;
        [Range(0f, 1f)] public float amount;
    }

    public Frame[] frames =
    {
        new Frame { duration = 0.08f, invert = false, amount = 1f },
        new Frame { duration = 0.06f, invert = true, amount = 1f },
        new Frame { duration = 0.08f, invert = false, amount = 1f },
        new Frame { duration = 0.05f, invert = true, amount = 1f },
    };

    [Header("Timing (realtime)")]
    [Min(0f)] public float holdTime = 0.45f;
    [Min(0f)] public float fadeTime = 1f;
    public bool endOnNormalFrame = true;

    [Header("Time scale")]
    public bool controlTime = true;
    [Range(0f, 1f)] public float holdTimeScale = 0.03f;

    [Header("Tone")]
    [Range(0f, 1f)] public float threshold = 0.3f;
    [Range(0f, 1f)] public float noise = 0.12f;
    public float noiseScale = 240f;
    public Color ink = Color.black;
    public Color paper = Color.white;
    public Color accent = new Color(1f, 0f, 0f, 0f);

    [Header("Speed lines")]
    public float lineCount = 120f;
    [Range(0f, 1f)] public float lineDensity = 0.45f;
    [Range(0f, 1f)] public float lineWidth = 0.4f;
    [Range(0f, 1f)] public float innerRadius = 0.12f;
    [Range(0f, 1f)] public float lineJitter = 0.3f;

    private static readonly int AmountId = Shader.PropertyToID("_ImpactAmount");
    private static readonly int InvertId = Shader.PropertyToID("_ImpactInvert");
    private static readonly int SeedId = Shader.PropertyToID("_ImpactSeed");
    private static readonly int CenterId = Shader.PropertyToID("_ImpactCenter");
    private static readonly int ThresholdId = Shader.PropertyToID("_ImpactThreshold");
    private static readonly int NoiseId = Shader.PropertyToID("_ImpactNoise");
    private static readonly int NoiseScaleId = Shader.PropertyToID("_ImpactNoiseScale");
    private static readonly int LineCountId = Shader.PropertyToID("_ImpactLineCount");
    private static readonly int LineDensityId = Shader.PropertyToID("_ImpactLineDensity");
    private static readonly int LineWidthId = Shader.PropertyToID("_ImpactLineWidth");
    private static readonly int InnerRadiusId = Shader.PropertyToID("_ImpactInnerRadius");
    private static readonly int LineJitterId = Shader.PropertyToID("_ImpactLineJitter");
    private static readonly int InkId = Shader.PropertyToID("_ImpactInk");
    private static readonly int PaperId = Shader.PropertyToID("_ImpactPaper");
    private static readonly int AccentId = Shader.PropertyToID("_ImpactAccent");

    private MonoBehaviour _runner;
    private Coroutine _routine;

    public bool IsPlaying => _routine != null;

    public void Play(MonoBehaviour runner, Vector2 worldPos)
    {
        var cam = ContextManager.Instance ? ContextManager.Instance.mainCamera : Camera.main;
        Vector2 center = cam ? (Vector2)cam.WorldToViewportPoint(worldPos) : new Vector2(0.5f, 0.5f);
        PlayAtViewport(runner, center);
    }

    public void PlayAtViewport(MonoBehaviour runner, Vector2 center)
    {
        if (!runner || frames == null || frames.Length == 0)
            return;
        Stop();
        _runner = runner;
        ApplyStatic(center);
        if (controlTime)
            TimeManager.LockedHitStop(holdTime, holdTimeScale, fadeTime);
        _routine = runner.StartCoroutine(Run());
    }

    public void Stop()
    {
        if (_routine != null && _runner)
            _runner.StopCoroutine(_routine);
        _routine = null;
        Shader.SetGlobalFloat(AmountId, 0f);
    }

    private IEnumerator Run()
    {
        float start = Time.unscaledTime;
        int index = 0;
        var last = frames[0];
        do
        {
            last = frames[index % frames.Length];
            SetFrame(last.amount, last.invert);
            yield return new WaitForSecondsRealtime(Mathf.Max(0.01f, last.duration));
            index++;
        }
        while (Time.unscaledTime - start < holdTime || (controlTime && InHold() && Time.unscaledTime - start < holdTime + fadeTime));

        bool invert = last.invert && !endOnNormalFrame;
        float from = endOnNormalFrame ? 1f : last.amount;
        SetFrame(from, invert);

        if (controlTime && holdTimeScale < 1f)
        {
            float limit = Time.unscaledTime + fadeTime + 0.5f;
            while (Time.timeScale < 0.999f && Time.unscaledTime < limit)
            {
                float k = Mathf.InverseLerp(1f, holdTimeScale, Time.timeScale);
                Shader.SetGlobalFloat(AmountId, from * k);
                yield return null;
            }
        }
        else
        {
            float t = 0f;
            while (t < 1f && fadeTime > 0f)
            {
                t += Time.unscaledDeltaTime / fadeTime;
                Shader.SetGlobalFloat(AmountId, Mathf.Lerp(from, 0f, t));
                yield return null;
            }
        }

        Shader.SetGlobalFloat(AmountId, 0f);
        _routine = null;
    }

    private bool InHold() => Time.timeScale <= holdTimeScale + 0.001f;

    private void SetFrame(float amount, bool invert)
    {
        Shader.SetGlobalFloat(AmountId, amount);
        Shader.SetGlobalFloat(InvertId, invert ? 1f : 0f);
        Shader.SetGlobalFloat(SeedId, UnityEngine.Random.Range(1f, 100f));
    }

    private void ApplyStatic(Vector2 center)
    {
        Shader.SetGlobalVector(CenterId, center);
        Shader.SetGlobalFloat(ThresholdId, threshold);
        Shader.SetGlobalFloat(NoiseId, noise);
        Shader.SetGlobalFloat(NoiseScaleId, noiseScale);
        Shader.SetGlobalFloat(LineCountId, lineCount);
        Shader.SetGlobalFloat(LineDensityId, lineDensity);
        Shader.SetGlobalFloat(LineWidthId, lineWidth);
        Shader.SetGlobalFloat(InnerRadiusId, innerRadius);
        Shader.SetGlobalFloat(LineJitterId, lineJitter);
        Shader.SetGlobalColor(InkId, ink);
        Shader.SetGlobalColor(PaperId, paper);
        Shader.SetGlobalColor(AccentId, accent);
    }
}
