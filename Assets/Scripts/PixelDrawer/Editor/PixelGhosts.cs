#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public class PixelGhosts
{
    const int Limit = 48;

    class Ghost
    {
        public Vector2 origin;
        public Texture2D texture;
        public Sprite sprite;
        public SpriteRenderer moving;
        public SpriteRenderer trace;
    }

    readonly List<Ghost> ghosts = new List<Ghost>();
    readonly float ppu;
    readonly Material material;

    public PixelGhosts(PixelLayer layer, PixelClip clip)
    {
        ppu = layer.Root.pixelsPerUnit;
        material = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")) { hideFlags = HideFlags.HideAndDontSave };
        var step = Mathf.Max(1, Mathf.CeilToInt(clip.pieces.Count / (float)Limit));
        var shown = Mathf.CeilToInt(clip.pieces.Count / (float)step);
        var alpha = Mathf.Clamp(0.6f / Mathf.Pow(Mathf.Max(1, shown), 0.3f), 0.2f, 0.5f) * layer.opacity;
        for(var i = 0; i < clip.pieces.Count; i += step)
        {
            var piece = clip.pieces[i];
            var ghost = new Ghost { origin = piece.origin };
            ghost.texture = new Texture2D(piece.width, piece.height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            ghost.texture.SetPixels32(piece.pixels);
            ghost.texture.Apply(false);
            ghost.sprite = Sprite.Create(ghost.texture, new Rect(0, 0, piece.width, piece.height), Vector2.zero, ppu, 0, SpriteMeshType.FullRect);
            ghost.sprite.hideFlags = HideFlags.HideAndDontSave;
            ghost.trace = Create(layer, ghost.sprite, 29998, new Color(0.55f, 0.65f, 1f, alpha * 0.45f));
            ghost.trace.transform.localPosition = ghost.origin / ppu;
            ghost.moving = Create(layer, ghost.sprite, 29999, new Color(1, 1, 1, alpha));
            ghosts.Add(ghost);
        }
    }

    SpriteRenderer Create(PixelLayer layer, Sprite sprite, int order, Color color)
    {
        var renderer = PixelTempView.CreateRenderer(layer.transform, "PixelGhost", "float", order);
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.sharedMaterial = material;
        return renderer;
    }

    public void Place(PixelMove move, bool showTrace)
    {
        for(var i = 0; i < ghosts.Count; i++)
        {
            var ghost = ghosts[i];
            if(ghost.moving == null || ghost.trace == null) continue;
            ghost.trace.enabled = showTrace && !move.IsIdentity;
            var t = ghost.moving.transform;
            t.localPosition = move.Apply(ghost.origin) / ppu;
            t.localRotation = Quaternion.Euler(0, 0, move.angle);
            t.localScale = new Vector3(move.scale.x, move.scale.y, 1);
        }
    }

    public void Clear()
    {
        for(var i = 0; i < ghosts.Count; i++)
        {
            if(ghosts[i].moving != null) Object.DestroyImmediate(ghosts[i].moving.gameObject);
            if(ghosts[i].trace != null) Object.DestroyImmediate(ghosts[i].trace.gameObject);
            Object.DestroyImmediate(ghosts[i].sprite);
            Object.DestroyImmediate(ghosts[i].texture);
        }
        ghosts.Clear();
        Object.DestroyImmediate(material);
    }

    public static void DrawPath(PixelLayer layer, PixelClip clip, PixelMove move, int current)
    {
        var points = new List<Vector3>();
        var marked = -1;
        var spread = 0f;
        var ppu = layer.Root.pixelsPerUnit;
        for(var f = 0; f < clip.count; f++)
        {
            int piece;
            if(!clip.cels.TryGetValue(f, out piece)) continue;
            if(f == current) marked = points.Count;
            spread = Mathf.Max(spread, (clip.centers[piece] - clip.centers[0]).magnitude);
            points.Add(layer.transform.TransformPoint(move.Apply(clip.centers[piece]) / ppu));
        }
        if(points.Count < 2 || spread < 1) return;
        Handles.color = new Color(0.3f, 0.8f, 1f, 0.8f);
        Handles.DrawAAPolyLine(2, points.ToArray());
        for(var i = 0; i < points.Count; i++)
        {
            Handles.color = i == marked ? new Color(1f, 0.78f, 0.35f) : new Color(0.3f, 0.8f, 1f);
            Handles.DrawSolidDisc(points[i], layer.transform.forward, HandleUtility.GetHandleSize(points[i]) * (i == marked ? 0.06f : 0.03f));
        }
        Handles.color = Color.white;
    }
}
#endif
