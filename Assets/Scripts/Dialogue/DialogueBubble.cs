using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using CHARACTERS;
using DIALOGUE.Lang;
using TMPro;
using UnityEngine;

[RequireComponent(typeof(WorldUIElement))]
public class DialogueBubble : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI label;
    [SerializeField] private RectTransform visual;
    [SerializeField] private GameObject continuePrompt;
    [SerializeField] private TextArchitect.BuildMethod buildMethod = TextArchitect.BuildMethod.typewriter;
    [SerializeField] private float textSpeed = 1f;

    [Header("Bob")]
    [SerializeField] private float bobAmplitude = 2f;
    [SerializeField] private float bobFrequency = 0.35f;
    [SerializeField] private float promptBobAmplitude = 3f;
    [SerializeField] private float promptBobFrequency = 1.2f;

    [Header("Choice")]
    [SerializeField] private float selectedScale = 1.08f;
    [SerializeField, Range(0f, 1f)] private float unselectedAlpha = 0.5f;

    [Header("Rune reveal")]
    [SerializeField] private float runeOutDuration = 0.2f;
    [SerializeField] private float runeOutScale = 1.3f;
    [SerializeField] private float textInDuration = 0.3f;
    [SerializeField] private float textInStagger = 0.035f;
    [SerializeField] private float textInRise = 6f;

    [Header("Word focus")]
    [SerializeField] private float focusPulseDuration = 0.25f;
    [SerializeField] private float focusPulseScale = 1.25f;

    private TextArchitect _architect;
    private WorldUIElement _element;
    private RectTransform _rect;
    private TMP_FontAsset _defaultFont;
    private Color _defaultColor;
    private float _defaultFontSize;
    private RectTransform _prompt;
    private Vector2 _promptBase;
    private float _stackOffset;
    private float _bobPhase;
    private float _bob;

    private bool _galactic;
    private string _locale;
    private string _lineId;
    private bool _reportsUnderstood;
    private float _falloff;
    private float _knownWeight;
    private float _totalWeight;
    private int _nextWordId;
    private readonly List<LanguageLine> _lines = new();
    private readonly List<string> _pendingReveal = new();
    private readonly List<string> _animating = new();
    private readonly HashSet<string> _focused = new();
    private Coroutine _reveal;
    private Coroutine _pulse;
    private string _highlight;
    private LanguageService _language;
    private bool _subscribed;

    private LanguageService Language
    {
        get
        {
            if (!_language && App.Instance)
            {
                var service = App.Instance.GetService<DialogueService>();
                if (service) _language = service.Language;
            }
            return _language;
        }
    }

    public WorldUIElement Element => _element;
    public bool IsBuilding => _architect != null && _architect.isBuilding;
    public bool CanFocus => _galactic && !IsBuilding && _reveal == null && Language;

    public Rect VisualCanvasRect
    {
        get
        {
            var rect = CanvasRect;
            rect.y += _stackOffset;
            return rect;
        }
    }

    public Rect CanvasRect
    {
        get
        {
            var size = Vector2.Scale(_rect.rect.size, _rect.localScale);
            var min = _rect.anchoredPosition - Vector2.Scale(size, _rect.pivot);
            return new Rect(min, size);
        }
    }

    private void Awake()
    {
        _element = GetComponent<WorldUIElement>();
        _rect = (RectTransform)transform;
        _architect = new TextArchitect(label);
        _defaultFont = label.font;
        _defaultColor = label.color;
        _defaultFontSize = label.fontSize;
        if (continuePrompt)
        {
            _prompt = (RectTransform)continuePrompt.transform;
            _promptBase = _prompt.anchoredPosition;
        }
        HideContinuePrompt();
    }

    public void Setup(CharacterSO character)
    {
        _architect.Stop();
        _architect.buildMethod = buildMethod;
        _architect.speed = textSpeed;
        _architect.hurryUp = false;

        label.font = character && character.dialogueFont ? character.dialogueFont : _defaultFont;
        label.color = character ? character.dialogueColor : _defaultColor;
        label.fontSize = _defaultFontSize * (character ? character.dialogueFontScale : 1f);
        _architect.characterVoice = character ? character.voice : null;

        StopReveal();
        _galactic = false;
        _lines.Clear();
        _pendingReveal.Clear();
        _focused.Clear();
        _highlight = null;

        label.text = string.Empty;
        HideContinuePrompt();
    }

    public void SetGalactic(bool galactic, string locale, string lineId, bool reportsUnderstood)
    {
        _galactic = galactic && Language;
        _locale = locale;
        _lineId = lineId;
        _reportsUnderstood = reportsUnderstood;
        if (_galactic && !_subscribed)
        {
            Language.VocabularyChanged += OnVocabularyChanged;
            _subscribed = true;
        }
    }

    public void Build(string text, bool append)
    {
        HideContinuePrompt();

        if (!append)
        {
            StopReveal();
            _lines.Clear();
            _pendingReveal.Clear();
            _focused.Clear();
            _highlight = null;
            _knownWeight = _totalWeight = 0f;
            if (_galactic) _falloff = Language.BeginLineView(_lineId ?? "#" + StableHash(text));
        }
        else if (_reveal != null)
        {
            FinishReveal();
        }

        if (!_galactic)
        {
            if (append) _architect.Append(DialogueMarkup.Strip(text));
            else _architect.Build(DialogueMarkup.Strip(text));
            return;
        }

        var line = AddLine(text);
        string shown = Compose(line);
        if (append) _architect.Append(shown);
        else _architect.Build(shown);

        CountUnderstood(line);
        Language.Expose(line.Words, _falloff);
    }

    private LanguageLine AddLine(string text)
    {
        var language = Language;
        var line = LanguageRenderer.Analyze(text, language.MatcherFor(_locale), language.FindConcept, ref _nextWordId);
        foreach (var word in line.Words)
        {
            word.Locale = _locale;
            word.StartedHidden = !language.IsReadable(word);
        }
        _lines.Add(line);
        return line;
    }

    private void CountUnderstood(LanguageLine line)
    {
        if (!_reportsUnderstood) return;

        var language = Language;
        foreach (var word in line.Words)
        {
            if (word.Ignored || !word.HasLetters) continue;
            var concept = word.Concept != null ? language.FindConcept(word.Concept) : null;
            float weight = concept != null ? concept.importance : 1f;
            _totalWeight += weight;
            if (!word.StartedHidden) _knownWeight += weight;
        }

        if (_totalWeight > 0f) language.ReportUnderstood(_knownWeight / _totalWeight);
    }

    private static uint StableHash(string text)
    {
        uint hash = 2166136261;
        foreach (char c in text)
            hash = (hash ^ c) * 16777619;
        return hash;
    }

    private string Compose(LanguageLine line)
    {
        var language = Language;
        return LanguageRenderer.Compose(line, language.IsReadable, label, language.RunesOpen, language.RunesClose, _highlight);
    }

    private string ComposeAll()
    {
        var sb = new StringBuilder();
        foreach (var line in _lines)
            sb.Append(Compose(line));
        return sb.ToString();
    }

    public List<LanguageWord> FocusableWords()
    {
        var words = new List<LanguageWord>();
        if (!_galactic || !Language) return words;

        foreach (var line in _lines)
            foreach (var word in line.Words)
                if (!word.Revealed && !_focused.Contains(word.LinkId) && Language.CanFocus(word))
                    words.Add(word);
        return words;
    }

    public LanguageWord FocusableAt(Vector2 screenPosition, List<LanguageWord> words)
    {
        var canvas = label.canvas;
        var camera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        int index = TMP_TextUtilities.FindIntersectingLink(label, screenPosition, camera);
        if (index < 0) return null;

        string id = label.textInfo.linkInfo[index].GetLinkID();
        return words.Find(w => w.LinkId == id);
    }

    public void SetHighlight(LanguageWord word)
    {
        string id = word?.LinkId;
        if (id == _highlight) return;

        _highlight = id;
        if (IsBuilding || _reveal != null) return;
        RefreshText();
    }

    public void Focus(LanguageWord word)
    {
        if (word == null || !_focused.Add(word.LinkId)) return;

        if (_pulse != null) StopCoroutine(_pulse);
        _highlight = null;
        RefreshText();
        Language.Focus(word, _falloff);
        if (!word.Revealed) _pulse = StartCoroutine(Pulse(word.LinkId));
    }

    private void RefreshText()
    {
        label.text = ComposeAll();
        label.ForceMeshUpdate();
        label.maxVisibleCharacters = label.textInfo.characterCount;
    }

    private IEnumerator Pulse(string id)
    {
        var ids = new List<string> { id };
        yield return AnimateLinks(ids, focusPulseDuration, 0f, t => (1f + (focusPulseScale - 1f) * Mathf.Sin(t * Mathf.PI), 1f, 0f));
        label.ForceMeshUpdate();
        _pulse = null;
    }

    private void OnVocabularyChanged()
    {
        if (!_galactic) return;

        var language = Language;
        foreach (var line in _lines)
            foreach (var word in line.Words)
                if (word.StartedHidden && !word.Revealed && language.IsReadable(word) && !_pendingReveal.Contains(word.LinkId) && !_animating.Contains(word.LinkId))
                {
                    word.Revealed = true;
                    _pendingReveal.Add(word.LinkId);
                }
    }

    private IEnumerator Reveal()
    {
        if (_pulse != null) StopCoroutine(_pulse);
        _pulse = null;
        _animating.Clear();
        _animating.AddRange(_pendingReveal);
        _pendingReveal.Clear();

        yield return AnimateLinks(_animating, runeOutDuration, 0f, t => (Mathf.Lerp(1f, runeOutScale, t), 1f - t, 0f));

        RefreshText();

        yield return AnimateLinks(_animating, textInDuration, textInStagger, t =>
        {
            float eased = 1f - (1f - t) * (1f - t);
            return (1f, t, Mathf.Lerp(-textInRise, 0f, eased));
        });

        label.ForceMeshUpdate();
        _animating.Clear();
        _reveal = null;
    }

    private IEnumerator AnimateLinks(List<string> ids, float duration, float stagger, Func<float, (float scale, float alpha, float rise)> curve)
    {
        float longest = 0f;
        for (float time = 0f; time <= duration + longest; time += Time.deltaTime)
        {
            label.ForceMeshUpdate();
            var info = label.textInfo;

            for (int l = 0; l < info.linkCount; l++)
            {
                var link = info.linkInfo[l];
                if (!ids.Contains(link.GetLinkID())) continue;

                longest = Mathf.Max(longest, stagger * link.linkTextLength);
                for (int k = 0; k < link.linkTextLength; k++)
                {
                    var character = info.characterInfo[link.linkTextfirstCharacterIndex + k];
                    if (!character.isVisible) continue;

                    var (scale, alpha, rise) = curve(duration <= 0f ? 1f : Mathf.Clamp01((time - stagger * k) / duration));
                    var mesh = info.meshInfo[character.materialReferenceIndex];
                    int v = character.vertexIndex;
                    Vector3 center = (mesh.vertices[v] + mesh.vertices[v + 2]) * 0.5f;

                    for (int j = 0; j < 4; j++)
                    {
                        mesh.vertices[v + j] = center + (mesh.vertices[v + j] - center) * scale + Vector3.up * rise;
                        var color = mesh.colors32[v + j];
                        color.a = (byte)(color.a * alpha);
                        mesh.colors32[v + j] = color;
                    }
                }
            }

            label.UpdateVertexData(TMP_VertexDataUpdateFlags.All);
            yield return null;
        }
    }

    private void FinishReveal()
    {
        StopReveal();
        RefreshText();
    }

    private void StopReveal()
    {
        if (_reveal != null) StopCoroutine(_reveal);
        if (_pulse != null) StopCoroutine(_pulse);
        _reveal = null;
        _pulse = null;
        _animating.Clear();
    }

    public void ShowInstant(string text, CharacterSO character)
    {
        Setup(character);
        label.text = DialogueMarkup.Strip(text);
        label.maxVisibleCharacters = int.MaxValue;
    }

    public void SetSelected(bool selected)
    {
        if (visual) visual.localScale = Vector3.one * (selected ? selectedScale : 1f);
        label.alpha = selected ? 1f : unselectedAlpha;
    }

    public void HurryUp() => _architect.hurryUp = true;

    public void ForceComplete() => _architect.ForceComplete();

    public void ShowContinuePrompt()
    {
        if (continuePrompt) continuePrompt.SetActive(true);
    }

    public void HideContinuePrompt()
    {
        if (continuePrompt) continuePrompt.SetActive(false);
    }

    public void SetStackOffset(float y)
    {
        _stackOffset = y;
        ApplyVisualOffset();
    }

    private void OnEnable()
    {
        _bobPhase = UnityEngine.Random.value * Mathf.PI * 2f;
    }

    private void Update()
    {
        if (_pendingReveal.Count > 0 && _reveal == null && !IsBuilding)
            _reveal = StartCoroutine(Reveal());

        _bob = Bob(bobAmplitude, bobFrequency, _bobPhase);
        ApplyVisualOffset();

        if (_prompt && continuePrompt.activeSelf)
            _prompt.anchoredPosition = _promptBase + Vector2.up * Bob(promptBobAmplitude, promptBobFrequency, 0f);
    }

    private static float Bob(float amplitude, float frequency, float phase)
    {
        return Mathf.Sin(Time.time * frequency * Mathf.PI * 2f + phase) * amplitude;
    }

    private void ApplyVisualOffset()
    {
        if (!visual) return;
        visual.anchoredPosition = new Vector2(visual.anchoredPosition.x, _stackOffset + _bob);
    }

    private void OnDisable()
    {
        _architect?.Stop();
        StopReveal();
        _pendingReveal.Clear();
        if (_subscribed && _language) _language.VocabularyChanged -= OnVocabularyChanged;
        _subscribed = false;
        _bob = 0f;
        SetStackOffset(0f);
        if (visual) visual.localScale = Vector3.one;
        if (_prompt) _prompt.anchoredPosition = _promptBase;
    }
}
