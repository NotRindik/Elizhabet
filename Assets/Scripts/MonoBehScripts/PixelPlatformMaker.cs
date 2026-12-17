using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

public class PixelPlatformMaker : MonoBehaviour
{
    [Required] public PixelLayer layer;

    [BoxGroup("Settings")] public string blockName = "PlatformBlock";
    [BoxGroup("Settings"), Range(0f, 1f)] public float alphaThreshold = 0.5f;
    [BoxGroup("Settings"), Min(1)] public int minPixels = 4;
    [BoxGroup("Settings")] public bool diagonalNeighbours;
    [BoxGroup("Settings")] public Vector2 sizeOffset = Vector2.zero;
    [BoxGroup("Settings")] public Vector2 posOffset = Vector2.zero;
    [BoxGroup("Settings")] public bool oneWay = true;
    [BoxGroup("Settings")] public string physicsLayer = "Platform";
    [BoxGroup("Settings")] public LayerMask collideLayer;
    [BoxGroup("Settings")] public ObjectAudioMaterial audioMaterial;

    private const string ContainerName = "Platforms";

    private void Reset()
    {
        layer = GetComponent<PixelLayer>();
    }

    [Button("Generate Platforms")]
    public void Generate()
    {
        if (layer == null)
            layer = GetComponent<PixelLayer>();
        if (layer == null || layer.art == null || layer.CurrentFrame == null)
        {
            Debug.LogWarning("PixelPlatformMaker: нет слоя или пикселей", this);
            return;
        }

        if (!ReadAlpha(out var alpha, out int width, out int height))
        {
            Debug.LogWarning("PixelPlatformMaker: не удалось прочитать пиксели слоя", this);
            return;
        }

        var container = Container(true);
        var old = new List<PixelPlatformBlock>(container.GetComponentsInChildren<PixelPlatformBlock>(true));
        var locked = old.FindAll(b => b.locked);
        old.RemoveAll(b => b.locked);

        var rects = FindIslands(alpha, width, height);
        var created = 0;
        foreach (var rect in rects)
        {
            if (Overlaps(rect, locked))
                continue;
            var match = BestMatch(rect, old);
            Vector2 sizeDelta = Vector2.zero, offsetDelta = Vector2.zero;
            if (match != null)
            {
                sizeDelta = match.SizeDelta;
                offsetDelta = match.OffsetDelta;
                old.Remove(match);
                DestroyImmediate(match.gameObject);
            }
            CreateBlock(container, rect, sizeDelta, offsetDelta);
            created++;
        }

        foreach (var b in old)
            DestroyImmediate(b.gameObject);

        Debug.Log($"PixelPlatformMaker: {created} блоков, закреплённых {locked.Count}", this);
    }

    [Button("Clear Platforms")]
    public void Clear()
    {
        var container = Container(false);
        if (container == null)
            return;
        foreach (var b in container.GetComponentsInChildren<PixelPlatformBlock>(true))
            if (!b.locked)
                DestroyImmediate(b.gameObject);
    }

    private Transform Container(bool create)
    {
        var t = transform.Find(ContainerName);
        if (t != null || !create)
            return t;
        var go = new GameObject(ContainerName);
        go.transform.SetParent(transform, false);
        return go.transform;
    }

    private bool ReadAlpha(out byte[] alpha, out int width, out int height)
    {
        alpha = null;
        width = height = 0;
        var art = layer.art;
        var frame = layer.CurrentFrame;
        var data = art.DataOf(frame);
        Texture2D tex;
        bool temp = false;
        if (data != null && data.png != null && data.png.Length > 0)
        {
            tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(data.png, false);
            temp = true;
        }
        else
        {
            tex = art.ColorOf(frame);
            if (tex == null || !tex.isReadable)
                return false;
        }

        width = tex.width;
        height = tex.height;
        var pixels = tex.GetPixels32();
        if (temp)
            DestroyImmediate(tex);

        alpha = new byte[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
            alpha[i] = pixels[i].a;
        return true;
    }

    private List<RectInt> FindIslands(byte[] alpha, int width, int height)
    {
        var result = new List<RectInt>();
        byte cut = (byte)Mathf.Clamp(Mathf.RoundToInt(alphaThreshold * 255f), 1, 255);
        var seen = new bool[alpha.Length];
        var stack = new Stack<int>();

        for (int start = 0; start < alpha.Length; start++)
        {
            if (seen[start] || alpha[start] < cut)
                continue;

            int xMin = int.MaxValue, yMin = int.MaxValue, xMax = int.MinValue, yMax = int.MinValue, count = 0;
            seen[start] = true;
            stack.Push(start);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                int x = i % width, y = i / width;
                count++;
                xMin = Mathf.Min(xMin, x);
                yMin = Mathf.Min(yMin, y);
                xMax = Mathf.Max(xMax, x);
                yMax = Mathf.Max(yMax, y);
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;
                    if (!diagonalNeighbours && dx != 0 && dy != 0)
                        continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                        continue;
                    int n = ny * width + nx;
                    if (seen[n] || alpha[n] < cut)
                        continue;
                    seen[n] = true;
                    stack.Push(n);
                }
            }

            if (count >= minPixels)
                result.Add(new RectInt(xMin, yMin, xMax - xMin + 1, yMax - yMin + 1));
        }
        return result;
    }

    private static int Intersection(RectInt a, RectInt b)
    {
        int w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
        int h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
        return w > 0 && h > 0 ? w * h : 0;
    }

    private static bool Overlaps(RectInt rect, List<PixelPlatformBlock> blocks)
    {
        foreach (var b in blocks)
            if (Intersection(rect, b.source) > 0)
                return true;
        return false;
    }

    private static PixelPlatformBlock BestMatch(RectInt rect, List<PixelPlatformBlock> blocks)
    {
        PixelPlatformBlock best = null;
        float bestScore = 0.5f;
        foreach (var b in blocks)
        {
            int inter = Intersection(rect, b.source);
            if (inter == 0)
                continue;
            int union = rect.width * rect.height + b.source.width * b.source.height - inter;
            float score = inter / (float)union;
            if (score > bestScore)
            {
                bestScore = score;
                best = b;
            }
        }
        return best;
    }

    private Vector3 PixelToWorld(Vector2 pixel)
    {
        var surface = layer.Surface(false);
        if (surface != null)
            return surface.transform.TransformPoint(pixel / layer.art.pixelsPerUnit);
        float ppu = layer.Root != null ? layer.Root.pixelsPerUnit : layer.art.pixelsPerUnit;
        return layer.transform.TransformPoint((pixel + layer.origin) / ppu);
    }

    private void CreateBlock(Transform container, RectInt rect, Vector2 sizeDelta, Vector2 offsetDelta)
    {
        Vector2 min = container.InverseTransformPoint(PixelToWorld(rect.min));
        Vector2 max = container.InverseTransformPoint(PixelToWorld(rect.max));

        var go = new GameObject(blockName);
        go.transform.SetParent(container, false);
        go.transform.localPosition = min;
        int physics = LayerMask.NameToLayer(physicsLayer);
        if (physics >= 0)
            go.layer = physics;

        var col = go.AddComponent<BoxCollider2D>();
        var size = new Vector2(Mathf.Abs(max.x - min.x), Mathf.Abs(max.y - min.y)) + sizeOffset;
        var offset = size * 0.5f + posOffset;
        col.size = size + sizeDelta;
        col.offset = offset + offsetDelta;

        if (oneWay)
        {
            col.usedByEffector = true;
            var effector = go.AddComponent<PlatformEffector2D>();
            effector.surfaceArc = 179f;
            effector.colliderMask = collideLayer;
        }

        if (audioMaterial != null)
            go.AddComponent<AudioMaterialSetter>().AudioMaterial = audioMaterial;

        var block = go.AddComponent<PixelPlatformBlock>();
        block.source = rect;
        block.generatedSize = size;
        block.generatedOffset = offset;
    }
}
