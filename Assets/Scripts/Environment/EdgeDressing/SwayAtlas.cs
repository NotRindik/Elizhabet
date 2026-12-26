using System.Collections.Generic;
using UnityEngine;

public class SwayAtlas
{
    private const int Pad = 4;
    private const int Width = 256;

    private readonly Dictionary<Sprite, Sprite> _sprites = new();
    private Texture2D _colors;

    public Texture2D Map { get; private set; }

    public SwayAtlas(EdgeSet set)
    {
        var amounts = new Dictionary<Sprite, float>();
        foreach (var layer in set.layers)
        foreach (var sprite in layer.sprites)
        {
            if (!sprite) continue;
            bool vertical = (layer.sides & (EdgeSide.Left | EdgeSide.Right)) == 0;
            amounts.TryGetValue(sprite, out float amount);
            amounts[sprite] = vertical ? Mathf.Max(amount, layer.sway) : amount;
        }

        int height = Pack(amounts.Keys, out var places);
        _colors = Create(height, false);
        Map = Create(height, true);
        var colors = new Color32[Width * height];
        var map = new Color32[Width * height];
        var sheets = new Dictionary<Texture2D, Color32[]>();
        foreach (var (sprite, place) in places)
        {
            if (!sheets.TryGetValue(sprite.texture, out var sheet)) sheets[sprite.texture] = sheet = Read(sprite.texture);
            Copy(sprite, place, amounts[sprite], sheet, colors, map);
        }
        _colors.SetPixels32(colors);
        _colors.Apply(false);
        Map.SetPixels32(map);
        Map.Apply(false);

        foreach (var (sprite, place) in places)
        {
            var rect = new Rect(place.x, place.y, place.width, place.height);
            var pivot = Pivot(sprite) + new Vector2(Pad, 0f);
            var copy = Sprite.Create(_colors, rect, new Vector2(pivot.x / place.width, pivot.y / place.height), sprite.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            copy.hideFlags = HideFlags.HideAndDontSave;
            _sprites[sprite] = copy;
        }
    }

    public Sprite Resolve(Sprite sprite) => _sprites.TryGetValue(sprite, out var copy) ? copy : sprite;

    public void Release()
    {
        foreach (var sprite in _sprites.Values) Destroy(sprite);
        _sprites.Clear();
        Destroy(_colors);
        Destroy(Map);
    }

    private static int Pack(IEnumerable<Sprite> sprites, out List<(Sprite, RectInt)> places)
    {
        places = new List<(Sprite, RectInt)>();
        int x = 0, y = 0, row = 0;
        foreach (var sprite in sprites)
        {
            int w = Mathf.RoundToInt(sprite.textureRect.width) + Pad * 2;
            int h = Mathf.RoundToInt(sprite.textureRect.height);
            if (x + w > Width)
            {
                x = 0;
                y += row + 1;
                row = 0;
            }
            places.Add((sprite, new RectInt(x, y, w, h)));
            x += w;
            row = Mathf.Max(row, h);
        }
        return Mathf.NextPowerOfTwo(Mathf.Max(y + row, 1));
    }

    private static void Copy(Sprite sprite, RectInt place, float sway, Color32[] sheet, Color32[] colors, Color32[] map)
    {
        var from = Vector2Int.RoundToInt(sprite.textureRect.position);
        int stride = sprite.texture.width;
        int inner = place.width - Pad * 2;
        var pivot = Vector2Int.RoundToInt(Pivot(sprite));
        bool up = pivot.y * 2 < place.height;
        byte size = (byte)(Mathf.Clamp(place.height, 1, 127) + (up ? 128 : 0));
        byte amount = (byte)Mathf.RoundToInt(Mathf.Min(sway, Pad) * 32f);

        for (int y = 0; y < place.height; y++)
        for (int x = 0; x < place.width; x++)
        {
            int to = (place.y + y) * Width + place.x + x;
            int dx = x - Pad;
            if (dx >= 0 && dx < inner) colors[to] = sheet[(from.y + y) * stride + from.x + dx];
            int root = up ? y - pivot.y : pivot.y - 1 - y;
            map[to] = new Color32((byte)Mathf.Clamp(root, 0, 255), (byte)Mathf.Clamp(dx - pivot.x + 128, 0, 255), amount, size);
        }
    }

    private static Vector2 Pivot(Sprite sprite) => sprite.pivot - sprite.textureRectOffset;

    private static Texture2D Create(int height, bool linear)
    {
        return new Texture2D(Width, height, TextureFormat.RGBA32, false, linear)
        {
            name = "SwayAtlas",
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
    }

    private static Color32[] Read(Texture2D source)
    {
        if (source.isReadable) return source.GetPixels32();
        var target = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var previous = RenderTexture.active;
        Graphics.Blit(source, target);
        RenderTexture.active = target;
        var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);
        var pixels = copy.GetPixels32();
        Destroy(copy);
        return pixels;
    }

    private static void Destroy(Object target)
    {
        if (!target) return;
        if (Application.isPlaying) Object.Destroy(target);
        else Object.DestroyImmediate(target);
    }
}
