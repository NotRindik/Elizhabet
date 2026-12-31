using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class ConceptMapView : MonoBehaviour
{
    private class NodeView
    {
        public RectTransform Root;
        public Image Frame;
        public TextMeshProUGUI Runes;
        public TextMeshProUGUI Word;
    }

    private class Node
    {
        public string Id;
        public LanguageConcept Concept;
        public NodeView[] Views;
        public Vector2 Position;
        public Vector2 Velocity;
        public float Seed;
        public float Appear;
        public bool Known;
        public float Exposure;
        public bool Linked;
        public bool Hovered;
        public Vector2 Half;
        public Vector2 Shown;
    }

    private class Link
    {
        public Node A;
        public Node B;
        public RectTransform[] Lines;
        public Image[] Images;
    }

    [SerializeField] private BookController book;
    [SerializeField] private RectTransform leftPanel;
    [SerializeField] private RectTransform rightPanel;
    [SerializeField] private RectTransform leftArea;
    [SerializeField] private RectTransform rightArea;
    [SerializeField] private List<Selectable> lockedWhileOpen = new();
    [SerializeField] private List<RectTransform> extraParts = new();
    [SerializeField] private TMP_FontAsset runesFont;
    [SerializeField] private TMP_FontAsset textFont;

    [Header("Content")]
    [SerializeField, Min(0)] private int maxLearning = 4;
    [SerializeField] private float runesSize = 30f;
    [SerializeField] private float wordSize = 20f;
    [SerializeField] private float headerSize = 26f;

    [Header("Node")]
    [SerializeField] private Sprite frameSprite;
    [SerializeField] private float framePixelsPerUnitMultiplier = 1f;
    [SerializeField] private Vector2 framePadding = new(4f, 2f);
    [SerializeField] private float knownFrameAlpha = 1f;
    [SerializeField] private float learningFrameAlpha = 0.4f;

    [Header("Motion")]
    [SerializeField] private float minDistance = 110f;
    [SerializeField] private float repulsion = 6f;
    [SerializeField] private float linkLength = 120f;
    [SerializeField] private float nodeGap = 50f;
    [SerializeField] private float centerPull = 0.03f;
    [SerializeField] private float relaxInterval = 0.2f;
    [SerializeField] private int relaxTries = 24;
    [SerializeField] private float glide = 6f;
    [SerializeField] private float spring = 2.5f;
    [SerializeField] private float wander = 18f;
    [SerializeField] private float damping = 2.5f;
    [SerializeField] private float maxSpeed = 90f;
    [SerializeField] private float margin = 40f;
    [SerializeField] private float headerHeight = 50f;
    [SerializeField] private float spineClear = 20f;
    [SerializeField] private float spinePush = 15f;
    [SerializeField] private float fadeDuration = 0.2f;

    [Header("Zoom")]
    [SerializeField] private float maxZoom = 2.5f;
    [SerializeField] private float wheelStep = 0.15f;
    [SerializeField] private float gamepadZoomSpeed = 1.5f;
    [SerializeField] private float gamepadPanSpeed = 180f;
    [SerializeField, Min(1f)] private float maxFieldScale = 3f;
    [SerializeField, Min(1f)] private float roomPerNode = 2.5f;
    [SerializeField] private float fieldGrowSpeed = 0.3f;

    [Header("Vignette")]
    [SerializeField] private float vignetteBand = 80f;
    [SerializeField] private float labelInset = 8f;

    private static readonly Color RuneInk = new Color32(244, 241, 232, 255);
    private static readonly Color WordInk = new Color32(255, 214, 110, 255);
    private static readonly Color LinkInk = new Color32(214, 220, 240, 255);
    private static readonly Color LabelInk = new Color32(214, 220, 240, 255);
    private static readonly Color VignetteInk = new Color32(10, 14, 30, 255);

    private readonly Dictionary<string, Node> _nodes = new();
    private readonly List<Link> _links = new();
    private readonly List<RectTransform> _linePool = new();
    private readonly List<CanvasGroup> _groups = new();
    private RectTransform[] _panels;
    private readonly RectTransform[] _nodeLayers = new RectTransform[2];
    private readonly RectTransform[] _linkLayers = new RectTransform[2];
    private TextMeshProUGUI _levelLabel, _countLabel;
    private LanguageService _language;
    private IDisposable _escape;
    private bool _open;
    private bool _bookWasOpen;
    private bool _built;
    private float _alpha;
    private Material _runesMaterial;
    private readonly List<InputActionState> _blocked = new();
    private readonly List<Selectable> _locked = new();
    private float _zoom = 1f;
    private float _fieldScale = 1f;
    private readonly Dictionary<Node, Vector2> _trial = new();
    private readonly List<Node> _group = new();
    private float _relaxTimer;
    private readonly Image[] _vignettes = new Image[2];
    private Texture2D _vignetteTexture;
    private Sprite _vignetteSprite;
    private Vector2 _view;
    private Node _padFocus;
    private Node _padTarget;
    private bool _panning;
    private Vector2 _panScreen;

    public bool IsOpen => _open;

    private void Awake() => Build();

    private void OnDestroy()
    {
        if (_language) _language.VocabularyChanged -= OnVocabularyChanged;
        ReleaseEscape();
        Block(false);
        if (_runesMaterial) Destroy(_runesMaterial);
        if (_vignetteSprite) Destroy(_vignetteSprite);
        if (_vignetteTexture) Destroy(_vignetteTexture);
    }

    public void Toggle()
    {
        if (_open) Close();
        else Open();
    }

    public void Open()
    {
        if (_open || !Language) return;
        _open = true;
        _bookWasOpen = book && book.IsOpen;
        _zoom = 1f;
        _panning = false;
        _padFocus = _padTarget = null;
        Block(true);
        Refresh();
        SetFieldScale(TargetFieldScale());
        _view = Space * 0.5f;
        if (InputManager.Instance) _escape = InputManager.Instance.Escape.Push(Close);
    }

    public void Close()
    {
        _open = false;
        _panning = false;
        ReleaseEscape();
        Block(false);
    }

    private void Block(bool block)
    {
        if (!block)
        {
            foreach (var action in _blocked) action.Enabled = true;
            _blocked.Clear();
            foreach (var selectable in _locked)
                if (selectable) selectable.interactable = true;
            _locked.Clear();
            return;
        }

        foreach (var selectable in lockedWhileOpen)
        {
            if (!selectable || !selectable.interactable) continue;
            selectable.interactable = false;
            _locked.Add(selectable);
        }

        var state = book && book.InputProvider != null ? book.InputProvider.GetState() : null;
        if (state == null) return;
        foreach (var action in state.Slots.Concat(new[] { state.WeaponWheel, state.Next, state.Previous }))
        {
            if (!action.Enabled) continue;
            action.Enabled = false;
            _blocked.Add(action);
        }
    }

    private LanguageService Language
    {
        get
        {
            if (!_language && App.Instance)
            {
                var service = App.Instance.GetService<DialogueService>();
                _language = service ? service.Language : null;
                if (_language) _language.VocabularyChanged += OnVocabularyChanged;
            }
            return _language;
        }
    }

    private void ReleaseEscape()
    {
        _escape?.Dispose();
        _escape = null;
    }

    private void OnVocabularyChanged()
    {
        if (_alpha > 0f) Refresh();
    }

    private void Build()
    {
        if (_built || !leftPanel || !rightPanel) return;
        _built = true;

        if (runesFont && runesFont.material && runesFont.material.HasProperty(ShaderUtilities.ID_FaceColor))
        {
            _runesMaterial = new Material(runesFont.material);
            _runesMaterial.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
        }

        foreach (var panel in new[] { leftPanel, rightPanel }.Concat(extraParts.Where(p => p)))
        {
            var group = panel.GetComponent<CanvasGroup>();
            if (!group) group = panel.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
            _groups.Add(group);
        }

        _panels = new[] { leftArea ? leftArea : leftPanel, rightArea ? rightArea : rightPanel };
        for (int i = 0; i < 2; i++)
        {
            if (!_panels[i].GetComponent<RectMask2D>()) _panels[i].gameObject.AddComponent<RectMask2D>();
            _linkLayers[i] = Container(_panels[i], "Links");
            _nodeLayers[i] = Container(_panels[i], "Nodes");
        }
        BuildVignette();
        _levelLabel = Label(_panels[0], "Level", TextAlignmentOptions.TopLeft);
        _countLabel = Label(_panels[1], "Count", TextAlignmentOptions.TopRight);
    }

    private const int VignettePixels = 32;

    private void BuildVignette()
    {
        const int size = VignettePixels * 2 + 2;
        _vignetteTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float edgeX = Mathf.Min(x + 0.5f, size - x - 0.5f) / VignettePixels;
            float edgeY = Mathf.Min(y + 0.5f, size - y - 0.5f) / VignettePixels;
            float clear = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edgeX)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edgeY));
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt((1f - clear) * 255f));
        }
        _vignetteTexture.SetPixels32(pixels);
        _vignetteTexture.Apply();
        _vignetteSprite = Sprite.Create(_vignetteTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(VignettePixels, VignettePixels, VignettePixels, VignettePixels));

        for (int i = 0; i < 2; i++)
        {
            var image = new GameObject("Vignette", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.gameObject.layer = _panels[i].gameObject.layer;
            var rect = image.rectTransform;
            rect.SetParent(_panels[i], false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = Vector2.zero;
            image.sprite = _vignetteSprite;
            image.type = Image.Type.Sliced;
            image.raycastTarget = false;
            image.color = VignetteInk;
            _vignettes[i] = image;
        }
    }

    private void UpdateVignette()
    {
        var space = Space;
        for (int i = 0; i < 2; i++)
        {
            var image = _vignettes[i];
            if (!image) continue;
            var min = LocalIn(i, Vector2.zero);
            var max = LocalIn(i, space);
            var rect = image.rectTransform;
            rect.SetAsLastSibling();
            var label = i == 0 ? _levelLabel : _countLabel;
            if (label) label.rectTransform.SetAsLastSibling();
            rect.localPosition = min;
            rect.sizeDelta = max - min;
            float band = Mathf.Max(0.01f, vignetteBand * _zoom);
            image.pixelsPerUnitMultiplier = VignettePixels / (band * Mathf.Max(0.0001f, image.pixelsPerUnit));
        }
    }

    private RectTransform Container(RectTransform parent, string name)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.gameObject.layer = parent.gameObject.layer;
        return rect;
    }

    private TextMeshProUGUI Label(RectTransform parent, string name, TextAlignmentOptions alignment)
    {
        var text = Text(parent, name, textFont, headerSize);
        text.color = WordInk;
        text.alignment = alignment;
        var rect = text.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.one * labelInset;
        rect.offsetMax = -Vector2.one * labelInset;
        return text;
    }

    private TextMeshProUGUI Text(RectTransform parent, string name, TMP_FontAsset font, float size)
    {
        var text = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(parent, false);
        text.gameObject.layer = parent.gameObject.layer;
        if (font) text.font = font;
        text.fontSize = size;
        text.color = LabelInk;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        return text;
    }

    private void Update()
    {
        Build();
        if (!_built) return;

        bool bookOpen = book && book.IsOpen;
        if (_open && _bookWasOpen && !bookOpen)
        {
            ReleaseEscape();
            Block(false);
            _panning = false;
        }
        if (_open && !_bookWasOpen && bookOpen)
        {
            _open = false;
            _alpha = 0f;
        }
        _bookWasOpen = bookOpen;

        if (_open && bookOpen && _escape == null && InputManager.Instance)
            _escape = InputManager.Instance.Escape.Push(Close);

        float target = _open ? 1f : 0f;
        if (!bookOpen && _open) target = _alpha;
        _alpha = Mathf.MoveTowards(_alpha, target, fadeDuration > 0f ? Time.unscaledDeltaTime / fadeDuration : 1f);
        foreach (var group in _groups)
        {
            group.alpha = _alpha;
            group.blocksRaycasts = _open && bookOpen;
            group.interactable = _open && bookOpen;
        }
        if (_alpha <= 0f) return;

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        if (_open && bookOpen) HandleZoom(dt);
        SetFieldScale(Mathf.MoveTowards(_fieldScale, TargetFieldScale(), fieldGrowSpeed * dt));
        Simulate(dt);
        Layout(dt);
        UpdateVignette();
    }

    private bool HasAreas => leftArea && rightArea;
    private float SpineX => _panels[0].rect.width;
    private Vector2 View => new(_panels[0].rect.width + _panels[1].rect.width, Mathf.Min(_panels[0].rect.height, _panels[1].rect.height));
    private Vector2 Space => View * _fieldScale;

    private float TargetFieldScale()
    {
        var view = View;
        if (view.x <= 0f || view.y <= 0f) return 1f;
        float area = 0f;
        foreach (var node in _nodes.Values)
        {
            var size = node.Half * 2f + Vector2.one * nodeGap;
            area += size.x * size.y * roomPerNode;
        }
        return Mathf.Clamp(Mathf.Sqrt(area / (view.x * view.y)) + vignetteBand * 2f / view.y, 1f, maxFieldScale);
    }

    private float MinZoom
    {
        get
        {
            var space = Space;
            var view = View;
            if (space.x <= 0f || space.y <= 0f) return 1f;
            return Mathf.Min(1f, view.x / space.x, view.y / space.y);
        }
    }

    private void SetFieldScale(float scale)
    {
        if (Mathf.Approximately(scale, _fieldScale)) return;
        var before = Space;
        _fieldScale = scale;
        var shift = (Space - before) * 0.5f;
        foreach (var node in _nodes.Values)
        {
            node.Position += shift;
            node.Shown += shift;
        }
        _view += shift;
    }

    private void Refresh()
    {
        var language = Language;
        if (!language) return;

        var visible = new List<(LanguageConcept concept, ConceptProgress progress)>();
        var learning = new List<(LanguageConcept concept, ConceptProgress progress)>();
        foreach (var concept in language.Concepts)
        {
            if (concept.category == ConceptCategory.BySkill || string.IsNullOrEmpty(concept.id)) continue;
            var progress = language.Progress(concept.id);
            if (progress == null) continue;
            if (progress.known) visible.Add((concept, progress));
            else if (progress.exposure > 0f) learning.Add((concept, progress));
        }
        visible.AddRange(learning.OrderByDescending(p => p.progress.exposure).Take(maxLearning));

        var keep = new HashSet<string>(visible.Select(v => v.concept.id));
        foreach (var id in _nodes.Keys.Where(id => !keep.Contains(id)).ToList())
        {
            foreach (var view in _nodes[id].Views) Destroy(view.Root.gameObject);
            _nodes.Remove(id);
        }

        string locale = LocalizationSettings.HasSettings && LocalizationSettings.SelectedLocale != null
            ? LocalizationSettings.SelectedLocale.Identifier.Code
            : DialogueLocalization.SourceLocale;

        foreach (var (concept, progress) in visible)
        {
            if (!_nodes.TryGetValue(concept.id, out var node))
                _nodes[concept.id] = node = CreateNode(concept);
            node.Known = progress.known;
            node.Exposure = progress.exposure;
            string runes = (concept.runes ?? concept.id).ToUpperInvariant();
            string word = progress.known ? language.KnownWord(concept.id, locale) ?? string.Empty : string.Empty;
            foreach (var view in node.Views)
            {
                view.Runes.text = runes;
                view.Word.text = word;
                view.Word.gameObject.SetActive(word.Length > 0);
                view.Runes.rectTransform.anchoredPosition = new Vector2(0f, word.Length > 0 ? wordSize * 0.5f : 0f);
                view.Word.rectTransform.anchoredPosition = new Vector2(0f, -runesSize * 0.5f);
                view.Root.sizeDelta = NodeSize(view, word.Length > 0);
            }
            node.Half = node.Views[0].Root.sizeDelta * 0.5f;
        }

        RebuildLinks();
        _levelLabel.text = $"Уровень языка {language.Level}";
        _countLabel.text = $"Концептов {_nodes.Values.Count(n => n.Known)}";
    }

    private Vector2 FrameBorder(NodeView view)
    {
        if (!view.Frame || !view.Frame.sprite) return Vector2.zero;
        var border = view.Frame.sprite.border;
        float scale = view.Frame.pixelsPerUnit * view.Frame.pixelsPerUnitMultiplier;
        return new Vector2(Mathf.Max(border.x, border.z), Mathf.Max(border.y, border.w)) / Mathf.Max(0.0001f, scale);
    }

    private Vector2 NodeSize(NodeView view, bool hasWord)
    {
        var border = FrameBorder(view);
        float width = Mathf.Max(view.Runes.preferredWidth, hasWord ? view.Word.preferredWidth : 0f);
        float height = runesSize + (hasWord ? wordSize : 0f);
        var size = new Vector2(width, height) + (border + framePadding) * 2f;
        return new Vector2(Mathf.Max(size.x, size.y), size.y);
    }

    private Node CreateNode(LanguageConcept concept)
    {
        var node = new Node { Id = concept.id, Concept = concept, Views = new[] { CreateView(concept, 0), CreateView(concept, 1) }, Seed = UnityEngine.Random.value * 100f };
        node.Position = node.Shown = SpawnPosition(concept);
        return node;
    }

    private NodeView CreateView(LanguageConcept concept, int panel)
    {
        var root = new GameObject(concept.id, typeof(RectTransform)).GetComponent<RectTransform>();
        root.gameObject.layer = _panels[panel].gameObject.layer;
        root.SetParent(_nodeLayers[panel], false);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);

        Image frame = null;
        if (frameSprite)
        {
            frame = new GameObject("Frame", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            frame.gameObject.layer = root.gameObject.layer;
            frame.rectTransform.SetParent(root, false);
            frame.rectTransform.anchorMin = Vector2.zero;
            frame.rectTransform.anchorMax = Vector2.one;
            frame.rectTransform.offsetMin = frame.rectTransform.offsetMax = Vector2.zero;
            frame.sprite = frameSprite;
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = framePixelsPerUnitMultiplier;
            frame.raycastTarget = false;
        }

        var runes = Text(root, "Runes", runesFont, runesSize);
        if (_runesMaterial) runes.fontSharedMaterial = _runesMaterial;
        runes.rectTransform.sizeDelta = new Vector2(0f, runesSize);
        runes.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        runes.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        runes.rectTransform.pivot = new Vector2(0.5f, 0.5f);

        var word = Text(root, "Word", textFont, wordSize);
        word.rectTransform.sizeDelta = new Vector2(0f, wordSize);
        word.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        word.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        word.rectTransform.pivot = new Vector2(0.5f, 0.5f);

        root.localScale = Vector3.zero;
        return new NodeView { Root = root, Frame = frame, Runes = runes, Word = word };
    }

    private Vector2 SpawnPosition(LanguageConcept concept)
    {
        var space = Space;
        foreach (var other in _nodes.Values)
            if (Related(concept, other.Concept))
                return Clamp(other.Position + UnityEngine.Random.insideUnitCircle.normalized * linkLength * 0.6f);

        var view = View;
        var start = (space - view) * 0.5f;
        return Clamp(start + new Vector2(UnityEngine.Random.Range(0f, view.x), UnityEngine.Random.Range(0f, view.y)));
    }

    private static bool Related(LanguageConcept a, LanguageConcept b) =>
        a != b && (a.related.Contains(b.id) || b.related.Contains(a.id));

    private void RebuildLinks()
    {
        foreach (var link in _links)
        foreach (var line in link.Lines)
            Park(line);
        _links.Clear();
        foreach (var node in _nodes.Values) node.Linked = false;

        var nodes = _nodes.Values.ToList();
        for (int i = 0; i < nodes.Count; i++)
        for (int j = i + 1; j < nodes.Count; j++)
        {
            if (!Related(nodes[i].Concept, nodes[j].Concept)) continue;
            var lines = new[] { TakeLine(0), TakeLine(1) };
            _links.Add(new Link { A = nodes[i], B = nodes[j], Lines = lines, Images = lines.Select(l => l.GetComponent<Image>()).ToArray() });
            nodes[i].Linked = nodes[j].Linked = true;
        }
    }

    private RectTransform TakeLine(int panel)
    {
        RectTransform line;
        int pooled = _linePool.FindLastIndex(l => l.parent == _linkLayers[panel]);
        if (pooled >= 0)
        {
            line = _linePool[pooled];
            _linePool.RemoveAt(pooled);
        }
        else
        {
            var image = new GameObject("Link", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.raycastTarget = false;
            image.gameObject.layer = _panels[panel].gameObject.layer;
            line = image.rectTransform;
            line.SetParent(_linkLayers[panel], false);
            line.anchorMin = line.anchorMax = new Vector2(0.5f, 0.5f);
            line.pivot = new Vector2(0f, 0.5f);
        }
        line.gameObject.SetActive(true);
        return line;
    }

    private void Park(RectTransform line)
    {
        line.gameObject.SetActive(false);
        _linePool.Add(line);
    }

    private void Simulate(float dt)
    {
        var nodes = _nodes.Values.ToList();
        var forces = new Vector2[nodes.Count];
        float time = Time.unscaledTime;

        for (int i = 0; i < nodes.Count; i++)
        for (int j = i + 1; j < nodes.Count; j++)
        {
            var delta = nodes[i].Position - nodes[j].Position;
            float distance = delta.magnitude;
            var direction = distance > 0.01f ? delta / distance : UnityEngine.Random.insideUnitCircle.normalized;
            float keep = Mathf.Max(minDistance, Separation(nodes[i], nodes[j], direction));
            if (distance >= keep) continue;
            var push = direction * (keep - distance) * repulsion;
            forces[i] += push;
            forces[j] -= push;
        }

        foreach (var link in _links)
        {
            int a = nodes.IndexOf(link.A), b = nodes.IndexOf(link.B);
            var delta = link.B.Position - link.A.Position;
            float distance = delta.magnitude;
            if (distance < 0.01f) continue;
            float rest = Mathf.Max(linkLength, Separation(link.A, link.B, delta / distance) + linkLength * 0.5f);
            var pull = delta / distance * (distance - rest) * spring;
            forces[a] += pull;
            forces[b] -= pull;
        }

        Untangle(nodes, forces);
        _relaxTimer -= dt;
        if (_relaxTimer <= 0f)
        {
            _relaxTimer = relaxInterval;
            Relax(nodes);
        }

        for (int i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            float angle = Mathf.PerlinNoise(node.Seed, time * 0.15f) * Mathf.PI * 4f;
            forces[i] += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * wander * (node.Linked ? 0.4f : 1f);
            forces[i] += (ClampNode(node, node.Position) - node.Position) * 20f;
            forces[i] += (Space * 0.5f - node.Position) * centerPull;
            float fromSpine = node.Position.x - SpineInSpace;
            float clear = spineClear / _zoom;
            if (Mathf.Abs(fromSpine) < clear) forces[i].x += Mathf.Sign(fromSpine == 0f ? node.Seed - 50f : fromSpine) * (clear - Mathf.Abs(fromSpine)) * spinePush;

            node.Velocity += forces[i] * dt;
            node.Velocity /= 1f + damping * dt;
            node.Velocity = Vector2.ClampMagnitude(node.Velocity, maxSpeed);
            node.Position = ClampNode(node, node.Position + node.Velocity * dt);
        }

        for (int i = 0; i < nodes.Count; i++)
        for (int j = i + 1; j < nodes.Count; j++)
        {
            var delta = nodes[i].Position - nodes[j].Position;
            float distance = delta.magnitude;
            var direction = distance > 0.01f ? delta / distance : Vector2.right;
            float overlap = Separation(nodes[i], nodes[j], direction) - distance;
            if (overlap <= 0f) continue;
            nodes[i].Position = ClampNode(nodes[i], nodes[i].Position + direction * overlap * 0.5f);
            nodes[j].Position = ClampNode(nodes[j], nodes[j].Position - direction * overlap * 0.5f);
        }
    }

    private void Untangle(List<Node> nodes, Vector2[] forces)
    {
        for (int n = 0; n < nodes.Count; n++)
        {
            var node = nodes[n];
            foreach (var link in _links)
            {
                if (link.A == node || link.B == node) continue;
                var a = link.A.Position;
                var segment = link.B.Position - a;
                float length = segment.sqrMagnitude;
                if (length < 0.01f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(node.Position - a, segment) / length);
                var offset = node.Position - (a + segment * t);
                float distance = offset.magnitude;
                var direction = distance > 0.01f ? offset / distance : new Vector2(-segment.y, segment.x).normalized;
                float keep = Extent(node.Half, direction) + nodeGap * 0.5f;
                if (distance >= keep) continue;
                forces[n] += direction * (keep - distance) * repulsion * 0.2f;
            }
        }
    }

    private Vector2 At(Node node) => _trial.TryGetValue(node, out var position) ? position : node.Position;

    private int Crossings()
    {
        int count = 0;
        for (int i = 0; i < _links.Count; i++)
        for (int j = i + 1; j < _links.Count; j++)
        {
            var first = _links[i];
            var second = _links[j];
            if (first.A == second.A || first.A == second.B || first.B == second.A || first.B == second.B) continue;
            if (Crosses(At(first.A), At(first.B), At(second.A), At(second.B))) count++;
        }
        return count;
    }

    private (Link first, Link second) FirstCrossing()
    {
        int offset = _links.Count > 0 ? UnityEngine.Random.Range(0, _links.Count) : 0;
        for (int k = 0; k < _links.Count; k++)
        {
            var first = _links[(k + offset) % _links.Count];
            foreach (var second in _links)
            {
                if (first == second || first.A == second.A || first.A == second.B || first.B == second.A || first.B == second.B) continue;
                if (Crosses(first.A.Position, first.B.Position, second.A.Position, second.B.Position)) return (first, second);
            }
        }
        return (null, null);
    }

    private (Link link, Node node) FirstPass(List<Node> nodes)
    {
        foreach (var link in _links)
        {
            var a = link.A.Position;
            var segment = link.B.Position - a;
            float length = segment.sqrMagnitude;
            if (length < 0.01f) continue;
            foreach (var node in nodes)
            {
                if (node == link.A || node == link.B) continue;
                float t = Mathf.Clamp01(Vector2.Dot(node.Position - a, segment) / length);
                if ((node.Position - (a + segment * t)).magnitude < Mathf.Min(node.Half.x, node.Half.y)) return (link, node);
            }
        }
        return (null, null);
    }

    private void Relax(List<Node> nodes)
    {
        var (first, second) = FirstCrossing();
        Node[] ends;
        if (first != null) ends = new[] { first.A, first.B, second.A, second.B };
        else
        {
            var (link, blocker) = FirstPass(nodes);
            if (link == null) return;
            ends = new[] { blocker, link.A, link.B };
        }

        _trial.Clear();
        Dictionary<Node, Vector2> best = null;
        float bestGain = 0f;

        for (int attempt = 0; attempt < relaxTries; attempt++)
        {
            _trial.Clear();
            var node = ends[attempt % ends.Length];
            if (attempt % 5 == 4)
            {
                Component(node);
                var shift = UnityEngine.Random.insideUnitCircle * linkLength * 3f;
                foreach (var member in _group) _trial[member] = ClampNode(member, member.Position + shift);
            }
            else
            {
                var center = Vector2.zero;
                int count = 0;
                foreach (var link in _links)
                {
                    if (link.A == node) { center += link.B.Position; count++; }
                    else if (link.B == node) { center += link.A.Position; count++; }
                }
                center = count > 0 ? center / count : node.Position;
                float reach = Separation(node, node, Vector2.right) + linkLength * UnityEngine.Random.Range(0.5f, 1.5f);
                _trial[node] = ClampNode(node, center + UnityEngine.Random.insideUnitCircle.normalized * reach);
            }

            float after = Cost(nodes);
            var moved = new Dictionary<Node, Vector2>(_trial);
            _trial.Clear();
            float before = Cost(nodes, moved.Keys);
            float gain = before - after;
            if (gain <= bestGain) continue;
            bestGain = gain;
            best = moved;
        }

        _trial.Clear();
        if (best == null) return;
        foreach (var pair in best)
        {
            pair.Key.Position = pair.Value;
            pair.Key.Velocity = Vector2.zero;
        }
    }

    private void Component(Node start)
    {
        _group.Clear();
        _group.Add(start);
        for (int i = 0; i < _group.Count; i++)
            foreach (var link in _links)
            {
                var other = link.A == _group[i] ? link.B : link.B == _group[i] ? link.A : null;
                if (other != null && !_group.Contains(other)) _group.Add(other);
            }
    }

    private float Cost(List<Node> nodes, IEnumerable<Node> moved = null)
    {
        float cost = Crossings() * 1000f;

        foreach (var link in _links)
        {
            var a = At(link.A);
            var segment = At(link.B) - a;
            float length = segment.sqrMagnitude;
            if (length < 0.01f) continue;
            foreach (var node in nodes)
            {
                if (node == link.A || node == link.B) continue;
                float t = Mathf.Clamp01(Vector2.Dot(At(node) - a, segment) / length);
                if ((At(node) - (a + segment * t)).magnitude < Mathf.Min(node.Half.x, node.Half.y)) cost += 300f;
            }
        }

        foreach (var node in moved ?? _trial.Keys)
        foreach (var other in nodes)
        {
            if (other == node) continue;
            var delta = At(node) - At(other);
            float distance = delta.magnitude;
            var direction = distance > 0.01f ? delta / distance : Vector2.right;
            cost += Mathf.Max(0f, Separation(node, other, direction) - distance);
        }
        return cost;
    }

    private static bool Crosses(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        static float Side(Vector2 p, Vector2 q, Vector2 r) => (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x);
        float d1 = Side(c, d, a), d2 = Side(c, d, b), d3 = Side(a, b, c), d4 = Side(a, b, d);
        return d1 * d2 < 0f && d3 * d4 < 0f;
    }

    private float Separation(Node a, Node b, Vector2 direction) =>
        Extent(a.Half, direction) + Extent(b.Half, direction) + nodeGap;

    private static float Extent(Vector2 half, Vector2 direction)
    {
        if (half.x <= 0f || half.y <= 0f) return 0f;
        float tx = Mathf.Abs(direction.x) > 0.0001f ? half.x / Mathf.Abs(direction.x) : float.MaxValue;
        float ty = Mathf.Abs(direction.y) > 0.0001f ? half.y / Mathf.Abs(direction.y) : float.MaxValue;
        return Mathf.Min(tx, ty);
    }

    private Vector2 Clamp(Vector2 position) => Clamp(position, margin);

    private Vector2 ClampNode(Node node, Vector2 position)
    {
        var space = Space;
        var inset = node.Half + Vector2.one * (vignetteBand + nodeGap * 0.25f);
        return new Vector2(
            Mathf.Clamp(position.x, inset.x, Mathf.Max(inset.x, space.x - inset.x)),
            Mathf.Clamp(position.y, inset.y, Mathf.Max(inset.y, space.y - inset.y)));
    }

    private Vector2 Clamp(Vector2 position, float inset)
    {
        var space = Space;
        return new Vector2(
            Mathf.Clamp(position.x, inset, Mathf.Max(inset, space.x - inset)),
            Mathf.Clamp(position.y, inset, Mathf.Max(inset, space.y - (HasAreas ? 0f : headerHeight) - inset)));
    }

    private void Layout(float dt)
    {
        var camera = CanvasCamera;
        var mouse = Mouse.current != null && !InputDevices.UsingGamepad ? Mouse.current.position.ReadValue() : new Vector2(-9999f, -9999f);

        foreach (var node in _nodes.Values)
        {
            node.Shown = Vector2.Lerp(node.Shown, node.Position, 1f - Mathf.Exp(-glide * dt));
            node.Appear = Mathf.MoveTowards(node.Appear, 1f, dt * 3f);
            float alpha = node.Known ? 1f : Mathf.Lerp(0.25f, 0.7f, node.Exposure);
            bool hovered = false;

            for (int i = 0; i < 2; i++)
            {
                var view = node.Views[i];
                var local = LocalIn(i, node.Shown);
                float half = view.Root.sizeDelta.x * 0.6f * _zoom;
                var rect = _panels[i].rect;
                bool visible = local.x + half > rect.xMin && local.x - half < rect.xMax;
                if (view.Root.gameObject.activeSelf != visible) view.Root.gameObject.SetActive(visible);
                if (!visible) continue;

                view.Root.localPosition = local;
                hovered |= RectTransformUtility.RectangleContainsScreenPoint(_panels[i], mouse, camera)
                           && RectTransformUtility.RectangleContainsScreenPoint(view.Root, mouse, camera);
                view.Runes.color = WithAlpha(RuneInk, alpha);
                view.Word.color = WordInk;
                if (view.Frame) view.Frame.color = WithAlpha(RuneInk, node.Known ? knownFrameAlpha : learningFrameAlpha * alpha);
            }

            node.Hovered = InputDevices.UsingGamepad ? node == _padFocus : hovered;
            float scale = Mathf.SmoothStep(0f, 1f, node.Appear) * (node.Hovered ? 1.15f : 1f) * _zoom;
            foreach (var view in node.Views) view.Root.localScale = Vector3.one * scale;
        }

        foreach (var link in _links)
        {
            bool lit = link.A.Hovered || link.B.Hovered;
            float appear = Mathf.Min(link.A.Appear, link.B.Appear);
            for (int i = 0; i < 2; i++)
            {
                var a = LocalIn(i, link.A.Shown);
                var b = LocalIn(i, link.B.Shown);
                if (frameSprite)
                {
                    var dir = b - a;
                    if (dir.sqrMagnitude < 1f) continue;
                    var ta = Edge(link.A, dir);
                    var tb = Edge(link.B, -dir);
                    if (ta + tb >= 1f)
                    {
                        if (link.Lines[i].gameObject.activeSelf) link.Lines[i].gameObject.SetActive(false);
                        continue;
                    }
                    var start = a + dir * ta;
                    b -= dir * tb;
                    a = start;
                }
                var rect = _panels[i].rect;
                bool visible = Mathf.Max(a.x, b.x) > rect.xMin && Mathf.Min(a.x, b.x) < rect.xMax;
                var line = link.Lines[i];
                if (line.gameObject.activeSelf != visible) line.gameObject.SetActive(visible);
                if (!visible) continue;

                var delta = b - a;
                line.localPosition = a;
                line.sizeDelta = new Vector2(delta.magnitude, 2f);
                line.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                link.Images[i].color = WithAlpha(LinkInk, (lit ? 0.7f : 0.3f) * appear);
            }
        }
    }

    private Vector2 ToDisplay(Vector2 position) => (position - _view) * _zoom + View * 0.5f;
    private Vector2 FromDisplay(Vector2 display) => (display - View * 0.5f) / _zoom + _view;

    private bool ScreenToDisplay(Vector2 screen, Camera camera, out Vector2 display)
    {
        display = default;
        float height = View.y;
        foreach (var panel in _panels)
        {
            if (!RectTransformUtility.RectangleContainsScreenPoint(panel, screen, camera)) continue;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, screen, camera, out var local)) continue;
            var rect = panel.rect;
            float x = local.x - rect.xMin + (panel == _panels[1] ? SpineX : 0f);
            display = new Vector2(x, (local.y - rect.yMin) * height / rect.height);
            return true;
        }
        return false;
    }

    private Camera CanvasCamera
    {
        get
        {
            var canvas = leftPanel.GetComponentInParent<Canvas>();
            return canvas && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
        }
    }

    private void HandleZoom(float dt)
    {
        var camera = CanvasCamera;
        var mouse = Mouse.current;
        if (mouse != null && !InputDevices.UsingGamepad)
        {
            var screen = mouse.position.ReadValue();
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f && ScreenToDisplay(screen, camera, out var anchor))
                ZoomAt(anchor, _zoom * (1f + Mathf.Sign(wheel) * wheelStep));

            if (mouse.leftButton.wasPressedThisFrame && ScreenToDisplay(screen, camera, out _))
            {
                _panning = true;
                _panScreen = screen;
            }
            if (!mouse.leftButton.isPressed) _panning = false;
            if (_panning && ScreenToDisplay(_panScreen, camera, out var from) && ScreenToDisplay(screen, camera, out var to))
            {
                _view -= (to - from) / _zoom;
                _panScreen = screen;
            }
        }

        var pad = Gamepad.current;
        if (pad != null && InputDevices.UsingGamepad)
        {
            float zoom = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
            if (Mathf.Abs(zoom) > 0.05f) ZoomAt(View * 0.5f, _zoom * Mathf.Exp(zoom * gamepadZoomSpeed * dt));
            var stick = pad.leftStick.ReadValue();
            if (stick.sqrMagnitude > 0.04f)
            {
                _view += stick * gamepadPanSpeed * dt / _zoom;
                _padTarget = null;
            }

            var step = DpadStep(pad);
            if (step != Vector2.zero)
            {
                var next = NodeToward(_padFocus != null ? _padFocus.Position : _view, step, _padFocus);
                if (next != null) _padTarget = next;
            }

            if (_padTarget != null && !_nodes.ContainsValue(_padTarget)) _padTarget = null;
            if (_padTarget != null) _view = Vector2.Lerp(_view, _padTarget.Position, 1f - Mathf.Exp(-glide * dt));
            _padFocus = _padTarget ?? FocusedNode();
        }
        else _padFocus = _padTarget = null;

        _zoom = Mathf.Clamp(_zoom, MinZoom, maxZoom);
        _view = ClampView(_view);
    }

    private static Vector2 DpadStep(Gamepad pad)
    {
        if (pad.dpad.up.wasPressedThisFrame) return Vector2.up;
        if (pad.dpad.down.wasPressedThisFrame) return Vector2.down;
        if (pad.dpad.left.wasPressedThisFrame) return Vector2.left;
        if (pad.dpad.right.wasPressedThisFrame) return Vector2.right;
        return Vector2.zero;
    }

    private Node NodeToward(Vector2 origin, Vector2 direction, Node skip)
    {
        Node best = null;
        float bestScore = float.MaxValue;
        foreach (var node in _nodes.Values)
        {
            if (node == skip) continue;
            var offset = node.Position - origin;
            float distance = offset.magnitude;
            if (distance < 1f) continue;
            float alignment = Vector2.Dot(offset / distance, direction);
            if (alignment < 0.5f) continue;
            float score = distance * (2f - alignment);
            if (score >= bestScore) continue;
            bestScore = score;
            best = node;
        }
        return best;
    }

    private Node FocusedNode()
    {
        Node best = null;
        float bestDistance = float.MaxValue;
        foreach (var node in _nodes.Values)
        {
            float distance = (node.Shown - _view).magnitude;
            if (distance > node.Half.magnitude * 1.2f || distance >= bestDistance) continue;
            bestDistance = distance;
            best = node;
        }
        return best;
    }

    private Vector2 ClampView(Vector2 view)
    {
        var space = Space;
        var half = View * 0.5f / _zoom;
        return new Vector2(ClampAxis(view.x, half.x, space.x), ClampAxis(view.y, half.y, space.y));
    }

    private static float ClampAxis(float value, float reach, float size) =>
        reach * 2f >= size ? size * 0.5f : Mathf.Clamp(value, reach, size - reach);

    private void ZoomAt(Vector2 display, float zoom)
    {
        var anchor = FromDisplay(display);
        _zoom = Mathf.Clamp(zoom, MinZoom, maxZoom);
        _view = anchor - (display - View * 0.5f) / _zoom;
    }

    private static float Edge(Node node, Vector2 direction)
    {
        float length = direction.magnitude;
        return length > 0.0001f ? Extent(node.Half * node.Views[0].Root.localScale.x, direction / length) / length : 0f;
    }

    private float SpineInSpace => FromDisplay(new Vector2(SpineX, 0f)).x;

    private Vector2 LocalIn(int panel, Vector2 position)
    {
        position = ToDisplay(position);
        var rect = _panels[panel].rect;
        float x = panel == 0 ? position.x : position.x - SpineX;
        return new Vector2(rect.xMin + x, rect.yMin + position.y * rect.height / View.y);
    }

    private static Color WithAlpha(Color color, float alpha)
    {
        color.a *= alpha;
        return color;
    }
}
