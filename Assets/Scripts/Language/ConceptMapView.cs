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
    private class Node
    {
        public string Id;
        public LanguageConcept Concept;
        public RectTransform Root;
        public TextMeshProUGUI Runes;
        public TextMeshProUGUI Word;
        public Vector2 Position;
        public Vector2 Velocity;
        public float Seed;
        public float Appear;
        public bool Known;
        public float Exposure;
        public bool Linked;
        public bool Hovered;
    }

    private class Link
    {
        public Node A;
        public Node B;
        public RectTransform Line;
        public Image Image;
    }

    [SerializeField] private BookController book;
    [SerializeField] private RectTransform leftPanel;
    [SerializeField] private RectTransform rightPanel;
    [SerializeField] private TMP_FontAsset runesFont;
    [SerializeField] private TMP_FontAsset textFont;
    [SerializeField] private Color ink = new(0.16f, 0.12f, 0.1f, 1f);

    [Header("Content")]
    [SerializeField, Min(0)] private int maxLearning = 4;
    [SerializeField] private float runesSize = 30f;
    [SerializeField] private float wordSize = 20f;
    [SerializeField] private float headerSize = 26f;

    [Header("Motion")]
    [SerializeField] private float minDistance = 110f;
    [SerializeField] private float repulsion = 6f;
    [SerializeField] private float linkLength = 120f;
    [SerializeField] private float spring = 2.5f;
    [SerializeField] private float wander = 18f;
    [SerializeField] private float damping = 2.5f;
    [SerializeField] private float maxSpeed = 90f;
    [SerializeField] private float margin = 40f;
    [SerializeField] private float headerHeight = 50f;
    [SerializeField] private float fadeDuration = 0.2f;

    private readonly Dictionary<string, Node> _nodes = new();
    private readonly List<Link> _links = new();
    private readonly List<RectTransform> _linePool = new();
    private readonly List<CanvasGroup> _groups = new();
    private RectTransform _leftNodes, _rightNodes, _leftLinks, _rightLinks;
    private TextMeshProUGUI _levelLabel, _countLabel;
    private LanguageService _language;
    private IDisposable _escape;
    private bool _open;
    private bool _bookWasOpen;
    private bool _built;
    private float _alpha;
    private Material _runesMaterial;

    public bool IsOpen => _open;

    private void Awake() => Build();

    private void OnDestroy()
    {
        if (_language) _language.VocabularyChanged -= OnVocabularyChanged;
        ReleaseEscape();
        if (_runesMaterial) Destroy(_runesMaterial);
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
        Refresh();
        if (InputManager.Instance) _escape = InputManager.Instance.Escape.Push(Close);
    }

    public void Close()
    {
        _open = false;
        ReleaseEscape();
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

        foreach (var panel in new[] { leftPanel, rightPanel })
        {
            var group = panel.GetComponent<CanvasGroup>();
            if (!group) group = panel.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
            _groups.Add(group);
        }

        _leftLinks = Container(leftPanel, "Links");
        _leftNodes = Container(leftPanel, "Nodes");
        _rightLinks = Container(rightPanel, "Links");
        _rightNodes = Container(rightPanel, "Nodes");
        _levelLabel = Label(leftPanel, "Level");
        _countLabel = Label(rightPanel, "Count");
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

    private TextMeshProUGUI Label(RectTransform parent, string name)
    {
        var text = Text(parent, name, textFont, headerSize);
        var rect = text.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 1f);
        rect.sizeDelta = new Vector2(-margin * 2f, headerHeight);
        rect.anchoredPosition = new Vector2(0f, -margin * 0.5f);
        return text;
    }

    private TextMeshProUGUI Text(RectTransform parent, string name, TMP_FontAsset font, float size)
    {
        var text = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(parent, false);
        text.gameObject.layer = parent.gameObject.layer;
        if (font) text.font = font;
        text.fontSize = size;
        text.color = ink;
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
        if (_open && _bookWasOpen && !bookOpen) ReleaseEscape();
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
        Simulate(dt);
        Layout(dt);
    }

    private float SpineX => leftPanel.rect.width;
    private Vector2 Space => new(leftPanel.rect.width + rightPanel.rect.width, Mathf.Min(leftPanel.rect.height, rightPanel.rect.height));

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
            Destroy(_nodes[id].Root.gameObject);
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
            node.Runes.text = (concept.runes ?? concept.id).ToUpperInvariant();
            node.Word.text = progress.known ? language.KnownWord(concept.id, locale) ?? string.Empty : string.Empty;
            node.Word.gameObject.SetActive(node.Word.text.Length > 0);
            node.Root.sizeDelta = new Vector2(Mathf.Max(node.Runes.preferredWidth, node.Word.preferredWidth) + 12f, runesSize + wordSize + 8f);
        }

        RebuildLinks();
        _levelLabel.text = $"Уровень языка {language.Level}";
        _countLabel.text = $"Концептов {_nodes.Values.Count(n => n.Known)}";
    }

    private Node CreateNode(LanguageConcept concept)
    {
        var root = new GameObject(concept.id, typeof(RectTransform)).GetComponent<RectTransform>();
        root.gameObject.layer = leftPanel.gameObject.layer;
        root.SetParent(_leftNodes, false);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);

        var runes = Text(root, "Runes", runesFont, runesSize);
        if (_runesMaterial) runes.fontSharedMaterial = _runesMaterial;
        runes.rectTransform.anchorMin = new Vector2(0f, 1f);
        runes.rectTransform.anchorMax = Vector2.one;
        runes.rectTransform.pivot = new Vector2(0.5f, 1f);
        runes.rectTransform.sizeDelta = new Vector2(0f, runesSize);
        runes.rectTransform.anchoredPosition = Vector2.zero;

        var word = Text(root, "Word", textFont, wordSize);
        word.rectTransform.anchorMin = Vector2.zero;
        word.rectTransform.anchorMax = new Vector2(1f, 0f);
        word.rectTransform.pivot = new Vector2(0.5f, 0f);
        word.rectTransform.sizeDelta = new Vector2(0f, wordSize);
        word.rectTransform.anchoredPosition = Vector2.zero;

        var node = new Node { Id = concept.id, Concept = concept, Root = root, Runes = runes, Word = word, Seed = UnityEngine.Random.value * 100f };
        node.Position = SpawnPosition(concept);
        root.localScale = Vector3.zero;
        return node;
    }

    private Vector2 SpawnPosition(LanguageConcept concept)
    {
        var space = Space;
        foreach (var other in _nodes.Values)
            if (Related(concept, other.Concept))
                return Clamp(other.Position + UnityEngine.Random.insideUnitCircle.normalized * linkLength * 0.6f);

        return Clamp(new Vector2(UnityEngine.Random.Range(0f, space.x), UnityEngine.Random.Range(0f, space.y)));
    }

    private static bool Related(LanguageConcept a, LanguageConcept b) =>
        a != b && (a.related.Contains(b.id) || b.related.Contains(a.id));

    private void RebuildLinks()
    {
        foreach (var link in _links) Park(link.Line);
        _links.Clear();
        foreach (var node in _nodes.Values) node.Linked = false;

        var nodes = _nodes.Values.ToList();
        for (int i = 0; i < nodes.Count; i++)
        for (int j = i + 1; j < nodes.Count; j++)
        {
            if (!Related(nodes[i].Concept, nodes[j].Concept)) continue;
            var line = TakeLine();
            _links.Add(new Link { A = nodes[i], B = nodes[j], Line = line, Image = line.GetComponent<Image>() });
            nodes[i].Linked = nodes[j].Linked = true;
        }
    }

    private RectTransform TakeLine()
    {
        RectTransform line;
        if (_linePool.Count > 0)
        {
            line = _linePool[^1];
            _linePool.RemoveAt(_linePool.Count - 1);
        }
        else
        {
            var image = new GameObject("Link", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.raycastTarget = false;
            image.gameObject.layer = leftPanel.gameObject.layer;
            line = image.rectTransform;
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
            if (distance >= minDistance) continue;
            var direction = distance > 0.01f ? delta / distance : UnityEngine.Random.insideUnitCircle.normalized;
            var push = direction * (minDistance - distance) * repulsion;
            forces[i] += push;
            forces[j] -= push;
        }

        foreach (var link in _links)
        {
            int a = nodes.IndexOf(link.A), b = nodes.IndexOf(link.B);
            var delta = link.B.Position - link.A.Position;
            float distance = delta.magnitude;
            if (distance < 0.01f) continue;
            var pull = delta / distance * (distance - linkLength) * spring;
            forces[a] += pull;
            forces[b] -= pull;
        }

        for (int i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            float angle = Mathf.PerlinNoise(node.Seed, time * 0.15f) * Mathf.PI * 4f;
            forces[i] += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * wander * (node.Linked ? 0.4f : 1f);
            forces[i] += (Clamp(node.Position) - node.Position) * 20f;

            node.Velocity += forces[i] * dt;
            node.Velocity /= 1f + damping * dt;
            node.Velocity = Vector2.ClampMagnitude(node.Velocity, maxSpeed);
            node.Position = Clamp(node.Position + node.Velocity * dt, margin * 0.5f);
        }
    }

    private Vector2 Clamp(Vector2 position) => Clamp(position, margin);

    private Vector2 Clamp(Vector2 position, float inset)
    {
        var space = Space;
        return new Vector2(
            Mathf.Clamp(position.x, inset, Mathf.Max(inset, space.x - inset)),
            Mathf.Clamp(position.y, inset, Mathf.Max(inset, space.y - headerHeight - inset)));
    }

    private void Layout(float dt)
    {
        var canvas = leftPanel.GetComponentInParent<Canvas>();
        var camera = canvas && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
        var mouse = Mouse.current != null && !InputDevices.UsingGamepad ? Mouse.current.position.ReadValue() : new Vector2(-9999f, -9999f);

        foreach (var node in _nodes.Values)
        {
            var (panel, local) = ToPanel(node.Position);
            var parent = panel == leftPanel ? _leftNodes : _rightNodes;
            if (node.Root.parent != parent) node.Root.SetParent(parent, false);
            node.Root.localPosition = local;

            node.Hovered = RectTransformUtility.RectangleContainsScreenPoint(node.Root, mouse, camera);
            node.Appear = Mathf.MoveTowards(node.Appear, 1f, dt * 3f);
            float scale = Mathf.SmoothStep(0f, 1f, node.Appear) * (node.Hovered ? 1.15f : 1f);
            node.Root.localScale = Vector3.one * scale;

            float alpha = node.Known ? 1f : Mathf.Lerp(0.25f, 0.7f, node.Exposure);
            node.Runes.color = WithAlpha(ink, alpha);
            node.Word.color = ink;
        }

        foreach (var link in _links)
        {
            var (panelA, a) = ToPanel(link.A.Position);
            var (panelB, b) = ToPanel(link.B.Position);
            var parent = panelA == leftPanel ? _leftLinks : _rightLinks;
            if (link.Line.parent != parent) link.Line.SetParent(parent, false);
            if (panelB != panelA) b = panelA.InverseTransformPoint(panelB.TransformPoint(b));

            var delta = b - a;
            link.Line.localPosition = a;
            link.Line.sizeDelta = new Vector2(delta.magnitude, 2f);
            link.Line.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            bool lit = link.A.Hovered || link.B.Hovered;
            float appear = Mathf.Min(link.A.Appear, link.B.Appear);
            link.Image.color = WithAlpha(ink, (lit ? 0.6f : 0.22f) * appear);
        }
    }

    private (RectTransform panel, Vector2 local) ToPanel(Vector2 position)
    {
        float height = Space.y;
        if (position.x < SpineX)
        {
            var rect = leftPanel.rect;
            return (leftPanel, new Vector2(rect.xMin + position.x, rect.yMin + position.y * rect.height / height));
        }

        var right = rightPanel.rect;
        return (rightPanel, new Vector2(right.xMin + position.x - SpineX, right.yMin + position.y * right.height / height));
    }

    private static Color WithAlpha(Color color, float alpha)
    {
        color.a *= alpha;
        return color;
    }
}
