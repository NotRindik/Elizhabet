#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[System.Serializable]
public class PixelTimelineState
{
    [System.Serializable]
    public class ArtState
    {
        public PixelArtAsset art;
        public List<PixelArtAsset.Frame> frames = new List<PixelArtAsset.Frame>();
        public List<PixelTween> tweens = new List<PixelTween>();
        public List<int> dataIds = new List<int>();
        [System.NonSerialized] public List<PixelArtAsset.FrameData> data = new List<PixelArtAsset.FrameData>();
    }

    public PixelCanvas canvas;
    public bool hasTimeline;
    public int frame;
    public PixelArtAsset.LoopMode loop;
    public List<float> durations = new List<float>();
    public List<ArtState> arts = new List<ArtState>();

    public void Pack(List<PixelArtAsset.FrameData> pool)
    {
        for(var i = 0; i < arts.Count; i++)
        {
            arts[i].dataIds.Clear();
            for(var k = 0; k < arts[i].data.Count; k++)
            {
                var id = pool.IndexOf(arts[i].data[k]);
                if(id < 0)
                {
                    id = pool.Count;
                    pool.Add(arts[i].data[k]);
                }
                arts[i].dataIds.Add(id);
            }
        }
    }

    public void Unpack(List<PixelArtAsset.FrameData> pool)
    {
        for(var i = 0; i < arts.Count; i++)
        {
            arts[i].data = new List<PixelArtAsset.FrameData>();
            for(var k = 0; k < arts[i].dataIds.Count; k++) arts[i].data.Add(pool[arts[i].dataIds[k]]);
        }
    }
}

public static class PixelTimeline
{
    public static PixelTimelineState Capture(PixelCanvas canvas)
    {
        var state = Capture(canvas, PixelArtOps.Arts(canvas));
        if(state == null) return null;
        state.hasTimeline = true;
        state.frame = canvas.frame;
        state.loop = canvas.loop;
        state.durations = new List<float>(canvas.frameDurations);
        return state;
    }

    public static PixelTimelineState Capture(PixelCanvas canvas, List<PixelArtAsset> arts)
    {
        var state = new PixelTimelineState { canvas = canvas };
        for(var i = 0; i < arts.Count; i++)
        {
            var art = arts[i];
            var stored = new PixelTimelineState.ArtState { art = art };
            for(var f = 0; f < art.frames.Count; f++)
            {
                if(art.frames[f].IsLegacy) return null;
                stored.frames.Add(AssetPixelStore.Link(art.frames[f]));
            }
            for(var t = 0; t < art.tweens.Count; t++) stored.tweens.Add(art.tweens[t].Clone());
            stored.data.AddRange(art.pixelData);
            state.arts.Add(stored);
        }
        return state;
    }

    public static void Restore(PixelTimelineState state)
    {
        for(var i = 0; i < state.arts.Count; i++) Restore(state.arts[i]);

        var canvas = state.canvas;
        if(state.hasTimeline && canvas != null)
        {
            canvas.frameDurations = new List<float>(state.durations);
            canvas.loop = state.loop;
            canvas.frame = Mathf.Clamp(state.frame, 0, canvas.FrameCount - 1);
            TrimOthers(state, canvas);
            EditorUtility.SetDirty(canvas);
        }

        for(var i = 0; i < state.arts.Count; i++)
            if(state.arts[i].art != null) PixelTweens.Present(state.arts[i].art);
        if(canvas != null) PixelArtOps.SetCanvasFrame(canvas, canvas.frame, false);
    }

    static void Restore(PixelTimelineState.ArtState stored)
    {
        var art = stored.art;
        if(art == null) return;
        for(var i = 0; i < art.pixelData.Count; i++)
            if(!stored.data.Contains(art.pixelData[i])) art.ReleaseCache(art.pixelData[i]);
        art.pixelData = new List<PixelArtAsset.FrameData>(stored.data);
        art.frames = new List<PixelArtAsset.Frame>();
        for(var i = 0; i < stored.frames.Count; i++) art.frames.Add(AssetPixelStore.Link(stored.frames[i]));
        art.tweens = new List<PixelTween>();
        for(var i = 0; i < stored.tweens.Count; i++) art.tweens.Add(stored.tweens[i].Clone());
        PixelArtOps.Save(art);
    }

    static void TrimOthers(PixelTimelineState state, PixelCanvas canvas)
    {
        var arts = PixelArtOps.Arts(canvas);
        for(var i = 0; i < arts.Count; i++)
        {
            var art = arts[i];
            if(state.arts.Exists(a => a.art == art)) continue;
            var pixels = false;
            for(var f = 0; f < art.frames.Count; f++) pixels |= art.HasPixels(art.frames[f]);
            if(pixels) continue;
            art.tweens.Clear();
            while(art.frames.Count > canvas.FrameCount) art.frames.RemoveAt(art.frames.Count - 1);
            PixelArtOps.Save(art);
        }
    }
}
#endif
