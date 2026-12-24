using UnityEngine;

public enum PixelTweenPath { Arc, Straight }

[System.Serializable]
public class PixelTween
{
    public int start;
    public int end;
    public bool wholeCanvas;
    public bool collapsed;
    public AnimationCurve curve = AnimationCurve.EaseInOut(0, 0, 1, 1);
    public PixelTweenPath path;
    public bool overrideAngle;
    public float angle;
    public bool overridePivot;
    public Vector2 pivot;
    public bool hasHint;
    public float hintAngle;

    public int Between
    {
        get { return end - start - 1; }
    }

    public bool Contains(int frame)
    {
        return frame >= start && frame <= end;
    }

    public bool IsInner(int frame)
    {
        return frame > start && frame < end;
    }

    public float Evaluate(float t)
    {
        return curve != null && curve.length > 0 ? Mathf.Clamp(curve.Evaluate(t), -1f, 2f) : t;
    }

    public PixelTween Clone()
    {
        var copy = (PixelTween)MemberwiseClone();
        copy.curve = curve != null ? new AnimationCurve(curve.keys) : null;
        return copy;
    }
}
