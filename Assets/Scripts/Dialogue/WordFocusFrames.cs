using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class WordFocusFrames
{
    private class Frame
    {
        public RectTransform Root;
        public Image[] Edges;
        public RectTransform Fill;
        public Image FillImage;
    }

    private readonly TMP_Text _label;
    private readonly MonoBehaviour _host;
    private readonly float _thickness;
    private readonly float _padding;
    private readonly Color _idle;
    private readonly Color _selected;
    private readonly Color _fill;
    private readonly Dictionary<string, Frame> _frames = new();
    private readonly List<Frame> _pool = new();
    private readonly List<Frame> _popping = new();
    private string _selectedId;

    public bool Visible => _frames.Count > 0;

    public WordFocusFrames(TMP_Text label, MonoBehaviour host, float thickness, float padding, Color idle, Color selected, Color fill)
    {
        _label = label;
        _host = host;
        _thickness = thickness;
        _padding = padding;
        _idle = idle;
        _selected = selected;
        _fill = fill;
    }

    public void Show(List<LanguageWord> words)
    {
        var keep = new HashSet<string>();
        foreach (var word in words) keep.Add(word.LinkId);

        var remove = new List<string>();
        foreach (var pair in _frames)
            if (!keep.Contains(pair.Key)) remove.Add(pair.Key);
        foreach (var id in remove) Release(id);

        foreach (var word in words)
            if (!_frames.ContainsKey(word.LinkId)) _frames[word.LinkId] = Take();

        Layout();
        Select(_selectedId);
    }

    public void Hide()
    {
        foreach (var id in new List<string>(_frames.Keys)) Release(id);
        foreach (var frame in _popping) Reset(frame);
        _popping.Clear();
        _selectedId = null;
    }

    public void Select(string id)
    {
        _selectedId = id;
        foreach (var pair in _frames)
        {
            var color = pair.Key == id ? _selected : _idle;
            foreach (var edge in pair.Value.Edges) edge.color = color;
        }
    }

    public void SetProgress(string id, float progress)
    {
        foreach (var pair in _frames)
        {
            float value = pair.Key == id ? Mathf.Clamp01(progress) : 0f;
            pair.Value.Fill.anchorMax = new Vector2(value, 1f);
            pair.Value.FillImage.enabled = value > 0f;
        }
    }

    public void PlayLearned(string id, float duration, float scale)
    {
        if (!_frames.TryGetValue(id, out var frame)) return;
        _frames.Remove(id);
        _popping.Add(frame);
        _host.StartCoroutine(Pop(frame, duration, scale));
    }

    public void Layout()
    {
        if (_frames.Count == 0) return;

        _label.ForceMeshUpdate();
        var info = _label.textInfo;
        for (int l = 0; l < info.linkCount; l++)
        {
            var link = info.linkInfo[l];
            if (!_frames.TryGetValue(link.GetLinkID(), out var frame)) continue;

            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int k = 0; k < link.linkTextLength; k++)
            {
                var c = info.characterInfo[link.linkTextfirstCharacterIndex + k];
                if (!c.isVisible) continue;
                minX = Mathf.Min(minX, c.bottomLeft.x);
                maxX = Mathf.Max(maxX, c.topRight.x);
                minY = Mathf.Min(minY, c.descender);
                maxY = Mathf.Max(maxY, c.ascender);
            }
            if (minX > maxX) continue;

            frame.Root.anchoredPosition = new Vector2(minX - _padding, minY - _padding) + LabelOffset();
            frame.Root.sizeDelta = new Vector2(maxX - minX + _padding * 2f, maxY - minY + _padding * 2f);
        }
    }

    private Vector2 LabelOffset()
    {
        var rect = _label.rectTransform.rect;
        var pivot = _label.rectTransform.pivot;
        return new Vector2(rect.width * pivot.x, rect.height * pivot.y);
    }

    private Frame Take()
    {
        Frame frame;
        if (_pool.Count > 0)
        {
            frame = _pool[^1];
            _pool.RemoveAt(_pool.Count - 1);
        }
        else
        {
            frame = Create();
        }

        frame.Root.localScale = Vector3.one;
        frame.Root.gameObject.SetActive(true);
        frame.FillImage.color = _fill;
        foreach (var edge in frame.Edges) edge.color = _idle;
        return frame;
    }

    private void Release(string id)
    {
        if (!_frames.TryGetValue(id, out var frame)) return;
        _frames.Remove(id);
        Park(frame);
    }

    private void Park(Frame frame)
    {
        frame.Root.gameObject.SetActive(false);
        _pool.Add(frame);
    }

    private Frame Create()
    {
        var root = new GameObject("WordFrame", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(_label.rectTransform, false);
        root.anchorMin = root.anchorMax = Vector2.zero;
        root.pivot = Vector2.zero;

        var fill = NewImage(root, "Fill");
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = new Vector2(0f, 1f);
        fill.rectTransform.offsetMin = new Vector2(_thickness, _thickness);
        fill.rectTransform.offsetMax = new Vector2(-_thickness, -_thickness);
        fill.enabled = false;

        var edges = new Image[4];
        edges[0] = Edge(root, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, _thickness));
        edges[1] = Edge(root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, _thickness));
        edges[2] = Edge(root, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(_thickness, 0f));
        edges[3] = Edge(root, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(_thickness, 0f));

        foreach (var child in root.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = _label.gameObject.layer;
        return new Frame { Root = root, Edges = edges, Fill = fill.rectTransform, FillImage = fill };
    }

    private Image Edge(RectTransform parent, Vector2 min, Vector2 max, Vector2 size)
    {
        var image = NewImage(parent, "Edge");
        var rect = image.rectTransform;
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.pivot = new Vector2(min.x, min.y);
        rect.sizeDelta = size;
        rect.anchoredPosition = Vector2.zero;
        return image;
    }

    private static Image NewImage(RectTransform parent, string name)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.raycastTarget = false;
        return image;
    }

    private IEnumerator Pop(Frame frame, float duration, float scale)
    {
        frame.FillImage.enabled = true;
        frame.Fill.anchorMax = Vector2.one;
        frame.Root.pivot = new Vector2(0.5f, 0.5f);
        frame.Root.anchoredPosition += frame.Root.sizeDelta * 0.5f;
        var edgeColor = _selected;

        for (float time = 0f; time < duration; time += Time.deltaTime)
        {
            float t = time / duration;
            frame.Root.localScale = Vector3.one * Mathf.Lerp(1f, scale, t);
            foreach (var edge in frame.Edges) edge.color = Faded(edgeColor, 1f - t);
            frame.FillImage.color = Faded(_selected, (1f - t) * 0.6f);
            yield return null;
            if (!_popping.Contains(frame)) yield break;
        }

        _popping.Remove(frame);
        Reset(frame);
    }

    private void Reset(Frame frame)
    {
        if (frame.Root.pivot != Vector2.zero)
        {
            frame.Root.anchoredPosition -= frame.Root.sizeDelta * 0.5f;
            frame.Root.pivot = Vector2.zero;
        }
        frame.FillImage.enabled = false;
        frame.Fill.anchorMax = new Vector2(0f, 1f);
        Park(frame);
    }

    private static Color Faded(Color color, float alpha)
    {
        color.a *= alpha;
        return color;
    }
}
