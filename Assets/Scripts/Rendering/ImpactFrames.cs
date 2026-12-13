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
        new Frame { duration = 0.07f, invert = false, amount = 1f },
        new Frame { duration = 0.05f, invert = true, amount = 1f },
        new Frame { duration = 0.06f, invert = false, amount = 1f },
        new Frame { duration = 0.04f, invert = true, amount = 0.6f },
    };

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
        foreach (var frame in frames)
        {
            Shader.SetGlobalFloat(AmountId, frame.amount);
            Shader.SetGlobalFloat(InvertId, frame.invert ? 1f : 0f);
            Shader.SetGlobalFloat(SeedId, UnityEngine.Random.Range(1f, 100f));
            yield return new WaitForSecondsRealtime(frame.duration);
        }
        Shader.SetGlobalFloat(AmountId, 0f);
        _routine = null;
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
