#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public enum PixelScopeMode { Frame, Selected, All }

public static class PixelFrameScope
{
    const string Key = "pd.frames.scope";

    static PixelCanvas pickedCanvas;
    static readonly List<int> picked = new List<int>();

    public static event System.Action Changed;

    public static PixelScopeMode Mode
    {
        get { return (PixelScopeMode)SessionState.GetInt(Key, 0); }
        set
        {
            if(Mode == value) return;
            SessionState.SetInt(Key, (int)value);
            Raise();
        }
    }

    public static void SetPicked(PixelCanvas canvas, List<int> frames)
    {
        var same = pickedCanvas == canvas && picked.Count == frames.Count;
        for(var i = 0; same && i < frames.Count; i++) same = picked[i] == frames[i];
        if(same) return;
        pickedCanvas = canvas;
        picked.Clear();
        picked.AddRange(frames);
        if(Mode == PixelScopeMode.Selected) Raise();
    }

    public static bool IsMulti(PixelLayer layer)
    {
        return Mode != PixelScopeMode.Frame && Frames(layer).Count > 1;
    }

    public static List<int> Frames(PixelLayer layer)
    {
        var result = new List<int>();
        if(layer == null || layer.Root == null) return result;
        var canvas = layer.Root;
        if(layer.art != null && Mode == PixelScopeMode.All)
        {
            for(var f = 0; f < canvas.FrameCount; f++) result.Add(f);
            return result;
        }
        if(layer.art != null && Mode == PixelScopeMode.Selected && pickedCanvas == canvas && picked.Count > 1)
        {
            for(var i = 0; i < picked.Count; i++)
                if(picked[i] < canvas.FrameCount) result.Add(picked[i]);
            return Expand(layer.art, result);
        }
        result.Add(canvas.frame);
        return result;
    }

    static List<int> Expand(PixelArtAsset art, List<int> frames)
    {
        var arts = new List<PixelArtAsset> { art };
        while(true)
        {
            var count = frames.Count;
            frames = PixelFrameOps.WithSpans(arts, frames);
            var links = new HashSet<int>();
            for(var i = 0; i < frames.Count; i++)
                if(frames[i] < art.frames.Count && art.frames[frames[i]].link != 0) links.Add(art.frames[frames[i]].link);
            for(var f = 0; f < art.frames.Count; f++)
                if(links.Contains(art.frames[f].link) && !frames.Contains(f)) frames.Add(f);
            frames.Sort();
            if(frames.Count == count) return frames;
        }
    }

    static void Raise()
    {
        if(Changed != null) Changed();
        SceneView.RepaintAll();
    }
}
#endif
