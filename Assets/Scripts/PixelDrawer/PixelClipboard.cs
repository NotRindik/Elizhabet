#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;

public static class PixelClipboard
{
    const string Header = "PIXELDRAWER2";
    const string OldHeader = "PIXELDRAWER1";

    static Color32[] pixels;
    static int width;
    static int height;
    static Vector2Int? place;
    static PixelClip clip;
    static string clipText;

    public static bool Capture(PixelLayer layer, bool merged, out Color32[] result, out int w, out int h, out Vector2Int origin)
    {
        result = null;
        origin = Vector2Int.zero;
        w = 0;
        h = 0;
        var canvas = layer.Root;
        var mask = PixelSelection.For(canvas);
        List<PixelCompositor.Item> items = null;
        RectInt rect;
        if(merged)
        {
            items = PixelCompositor.ForCanvas(canvas, true);
            rect = PixelCompositor.UnionBounds(items);
        }
        else
        {
            rect = PixelCanvasEditing.Bounds(layer);
        }
        if(mask != null && !mask.outside)
        {
            var m = mask.Bounds;
            var x0 = Mathf.Max(rect.xMin, m.xMin);
            var y0 = Mathf.Max(rect.yMin, m.yMin);
            var x1 = Mathf.Min(rect.xMax, m.xMax);
            var y1 = Mathf.Min(rect.yMax, m.yMax);
            rect = new RectInt(x0, y0, x1 - x0, y1 - y0);
        }
        if(rect.width <= 0 || rect.height <= 0) return false;

        if(merged)
        {
            result = PixelCompositor.Composite(items, rect);
        }
        else
        {
            Vector2Int o;
            int pw, ph;
            var src = PixelCanvasEditing.ReadPixels(layer, out o, out pw, out ph);
            if(src == null) return false;
            result = new Color32[rect.width * rect.height];
            for(var y = 0; y < rect.height; y++)
                System.Array.Copy(src, (rect.yMin + y - o.y) * pw + (rect.xMin - o.x), result, y * rect.width, rect.width);
        }
        if(mask != null)
        {
            for(var y = 0; y < rect.height; y++)
                for(var x = 0; x < rect.width; x++)
                    if(!mask.Contains(rect.xMin + x, rect.yMin + y)) result[y * rect.width + x] = new Color32(0, 0, 0, 0);
        }
        w = rect.width;
        h = rect.height;
        origin = rect.min;
        return true;
    }

    public static void Copy(PixelLayer layer, bool cut, bool merged)
    {
        PixelFloating.CommitIfActive();
        if(!merged && PixelFrameScope.IsMulti(layer))
        {
            CopyFrames(layer, cut);
            return;
        }
        clip = null;
        Color32[] data;
        int w, h;
        Vector2Int origin;
        if(!Capture(layer, merged, out data, out w, out h, out origin)) return;
        pixels = data;
        width = w;
        height = h;
        place = origin;
        GUIUtility.systemCopyBuffer = ToText(data, w, h, origin);
        if(cut && !merged && !layer.locked)
        {
            PixelHistory.BeginStroke(layer);
            PixelOps.ClearSelection(layer);
            PixelCanvasEditing.Apply();
            PixelHistory.EndStroke();
            SceneView.RepaintAll();
        }
    }

    static void CopyFrames(PixelLayer layer, bool cut)
    {
        PixelCanvasEditing.SaveAll();
        var frames = PixelFrameScope.Frames(layer);
        var copied = PixelClip.Capture(layer, frames, PixelSelection.For(layer.Root));
        if(copied == null) return;
        clip = copied;
        var piece = clip.pieces[0];
        pixels = piece.pixels;
        width = piece.width;
        height = piece.height;
        place = piece.origin;
        clipText = ToText(piece.pixels, piece.width, piece.height, piece.origin);
        GUIUtility.systemCopyBuffer = clipText;
        if(cut && !layer.locked) PixelClip.Erase(layer, frames);
    }

    public static bool Paste(PixelLayer layer, bool asNewLayer)
    {
        PixelFloating.CommitIfActive();
        if(clip != null && GUIUtility.systemCopyBuffer == clipText)
        {
            PixelFloating.BeginClip(layer, clip, asNewLayer || clip.canvas != layer.Root ? layer.Root.frame : clip.first);
            return true;
        }
        Color32[] data;
        int w, h;
        Vector2Int? origin;
        if(!TryFromText(GUIUtility.systemCopyBuffer, out data, out w, out h, out origin))
        {
            if(PixelOsClipboard.TryGetImage(out data, out w, out h))
            {
                var created = PixelLayerOps.CreateLayer(layer.Root, layer, true);
                created.gameObject.name = GameObjectUtility.GetUniqueNameForSibling(layer.Root.transform, "Pasted Image");
                PixelFloating.BeginPaste(created, data, w, h);
                return true;
            }
            if(pixels == null) return false;
            data = pixels;
            w = width;
            h = height;
            origin = place;
        }
        var target = layer;
        if(asNewLayer) target = PixelLayerOps.CreateLayer(layer.Root, layer, true);
        else if(layer.locked) return false;
        if(origin.HasValue) PixelFloating.BeginPaste(target, data, w, h, origin.Value + new Vector2(w * 0.5f, h * 0.5f));
        else PixelFloating.BeginPaste(target, data, w, h);
        return true;
    }

    public static string ToText(Color32[] data, int w, int h, Vector2Int origin)
    {
        var bytes = new byte[data.Length * 4];
        for(var i = 0; i < data.Length; i++)
        {
            bytes[i * 4] = data[i].r;
            bytes[i * 4 + 1] = data[i].g;
            bytes[i * 4 + 2] = data[i].b;
            bytes[i * 4 + 3] = data[i].a;
        }
        using(var ms = new MemoryStream())
        {
            using(var gz = new GZipStream(ms, CompressionMode.Compress))
                gz.Write(bytes, 0, bytes.Length);
            return Header + ";" + w + ";" + h + ";" + origin.x + ";" + origin.y + ";" + System.Convert.ToBase64String(ms.ToArray());
        }
    }

    public static bool TryFromText(string text, out Color32[] data, out int w, out int h, out Vector2Int? origin)
    {
        data = null;
        origin = null;
        w = 0;
        h = 0;
        if(string.IsNullOrEmpty(text)) return false;
        var placed = text.StartsWith(Header + ";");
        if(!placed && !text.StartsWith(OldHeader + ";")) return false;
        var count = placed ? 6 : 4;
        var parts = text.Split(new[] { ';' }, count);
        if(parts.Length != count || !int.TryParse(parts[1], out w) || !int.TryParse(parts[2], out h) || w <= 0 || h <= 0) return false;
        if(placed)
        {
            int x, y;
            if(!int.TryParse(parts[3], out x) || !int.TryParse(parts[4], out y)) return false;
            origin = new Vector2Int(x, y);
        }
        try
        {
            var compressed = System.Convert.FromBase64String(parts[count - 1]);
            var bytes = new byte[w * h * 4];
            using(var ms = new MemoryStream(compressed))
            using(var gz = new GZipStream(ms, CompressionMode.Decompress))
            {
                var read = 0;
                while(read < bytes.Length)
                {
                    var n = gz.Read(bytes, read, bytes.Length - read);
                    if(n <= 0) break;
                    read += n;
                }
                if(read != bytes.Length) return false;
            }
            data = new Color32[w * h];
            for(var i = 0; i < data.Length; i++)
                data[i] = new Color32(bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2], bytes[i * 4 + 3]);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
#endif
