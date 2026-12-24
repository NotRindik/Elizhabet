using Cinemachine;
using UnityEngine;

public class CameraZoomPunch : CinemachineExtension
{
    [SerializeField] private float ppu = 32f;
    [SerializeField, Range(1, 32)] private int renderPixelStep = 2;
    [SerializeField, Range(0f, 0.5f)] private float maxAmount = 0.25f;

    private float _amount;
    private float _start;
    private float _inTime;
    private float _holdTime;
    private float _outTime;

    public float Current { get; private set; }

    public void Punch(float amount, float inTime, float holdTime, float outTime)
    {
        amount = Mathf.Clamp(amount, 0f, maxAmount);
        if (amount <= 0f || amount < Current)
            return;
        _amount = amount;
        _start = Time.unscaledTime;
        _inTime = Mathf.Max(0f, inTime);
        _holdTime = Mathf.Max(0f, holdTime);
        _outTime = Mathf.Max(0.0001f, outTime);
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || !Application.isPlaying)
            return;

        Current = Evaluate(Time.unscaledTime - _start);
        if (Current <= 0f)
            return;

        var lens = state.Lens;
        float size = lens.OrthographicSize * (1f - Current);
        int height = Mathf.Max(renderPixelStep, Mathf.RoundToInt(size * 2f * ppu / renderPixelStep) * renderPixelStep);
        lens.OrthographicSize = height / (ppu * 2f);
        state.Lens = lens;
    }

    private float Evaluate(float t)
    {
        if (_amount <= 0f)
            return 0f;
        if (t < _inTime)
            return _amount * Ease(t / _inTime);
        t -= _inTime;
        if (t < _holdTime)
            return _amount;
        t -= _holdTime;
        if (t < _outTime)
            return _amount * (1f - Ease(t / _outTime));
        _amount = 0f;
        return 0f;
    }

    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return 1f - (1f - t) * (1f - t);
    }
}
