using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using CHARACTERS;
using DIALOGUE.Lang;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(WorldUIElement))]
public class DialogueBubble : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI label;
    [SerializeField] private TextMeshProUGUI nameLabel;
    [SerializeField] private string hiddenName = "???";
    [SerializeField] private GameObject portraitRoot;
    [SerializeField] private Image portrait;
    [SerializeField] private GameObject[] border = Array.Empty<GameObject>();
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
    [SerializeField] private float frameThickness = 2f;
    [SerializeField] private float framePadding = 3f;
    [SerializeField] private Color frameIdle = new(1f, 1f, 1f, 0.35f);
    [SerializeField] private Color frameSelected = Color.white;
    [SerializeField] private Color frameFill = new Color32(255, 214, 110, 255);
    [SerializeField] private float learnedPopDuration = 0.3f;
    [SerializeField] private float learnedPopScale = 1.3f;

    private TextArchitect _architect;
    private WorldUIElement _element;
    private RectTransform _rect;
    private TMP_FontAsset _defaultFont;
    private Color _defaultColor;
    private float _defaultFontSize;
    private TMP_FontAsset _defaultNameFont;
    private float _defaultNameSize;
    private CharacterSO _character;
    private string _nameConcept;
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
    private Coroutine _reveal;
    private WordFocusFrames _frames;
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
    public float ExtraHeight { get; set; }
    public bool IsBuilding => _architect != null && _architect.isBuilding;
    public bool CanFocus => _galactic && !IsBuilding && Language;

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
            return new Rect(min.x, min.y, size.x, size.y + ExtraHeight);
        }
    }

    private void Awake()
    {
        _element = GetComponent<WorldUIElement>();
        _rect = (RectTransform)transform;
        _architect = new TextArchitect(label);
        _frames = new WordFocusFrames(label, this, frameThickness, framePadding, frameIdle, frameSelected, frameFill);
        _defaultFont = label.font;
        _defaultColor = label.color;
        _defaultFontSize = label.fontSize;
        if (nameLabel)
        {
            _defaultNameFont = nameLabel.font;
            _defaultNameSize = nameLabel.fontSize;
        }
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
        _frames.Hide();

        label.text = string.Empty;
        HideContinuePrompt();

        _character = character;
        _nameConcept = character ? character.nameConcept : null;
        Subscribe();
        RefreshName();
        SetPortrait(character ? character.portrait : null);
        SetBorder(!character || character.showBorder);
    }

    public void SetText(string text) => Build(text, false);

    public void SetName(string value)
    {
        if (!nameLabel) return;
        bool show = !string.IsNullOrEmpty(value);
        nameLabel.gameObject.SetActive(show);
        if (show) nameLabel.text = value;
    }

    public void SetPortrait(Sprite sprite)
    {
        if (portrait) portrait.sprite = sprite;
        var root = portraitRoot ? portraitRoot : portrait ? portrait.gameObject : null;
        if (root) root.SetActive(sprite);
    }

    public void SetBorder(bool visible)
    {
        foreach (var part in border)
            if (part) part.SetActive(visible);
    }

    private void Subscribe()
    {
        if (_subscribed || !Language) return;
        Language.VocabularyChanged += OnVocabularyChanged;
        _subscribed = true;
    }

    private void RefreshName()
    {
        if (!nameLabel) return;

        bool show = _character && _character.showName;
        nameLabel.gameObject.SetActive(show);
        if (!show) return;

        nameLabel.font = _character.nameFont ? _character.nameFont : _defaultNameFont;
        nameLabel.color = _character.nameColor;
        nameLabel.fontSize = _defaultNameSize * _character.nameFontScale;
        nameLabel.text = NameKnown() ? _character.CharacterName : hiddenName;
    }

    public void SetNameConcept(string concept)
    {
        _nameConcept = concept;
        RefreshName();
    }

    private bool NameKnown() =>
        string.IsNullOrEmpty(_nameConcept) || (Language && Language.KnowsConcept(_nameConcept));

    public void SetGalactic(bool galactic, string locale, string lineId, bool reportsUnderstood)
    {
        _galactic = galactic && Language;
        _locale = locale;
        _lineId = lineId;
        _reportsUnderstood = reportsUnderstood;
        if (_galactic) Subscribe();
    }

    public void Build(string text, bool append)
    {
        HideContinuePrompt();

        if (!append)
        {
            StopReveal();
            _lines.Clear();
            _pendingReveal.Clear();
            _frames.Hide();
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
        return LanguageRenderer.Compose(line, language.IsReadable, label, language.RunesOpen, language.RunesClose);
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
                if (!word.Revealed && Language.CanFocus(word))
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

    public void ShowFrames(List<LanguageWord> words) => _frames.Show(words);

    public void HideFrames() => _frames.Hide();

    public void SelectFrame(LanguageWord word) => _frames.Select(word?.LinkId);

    public void SetFrameProgress(LanguageWord word, float progress) => _frames.SetProgress(word?.LinkId, progress);

    public void PlayLearned(LanguageWord word) => _frames.PlayLearned(word.LinkId, learnedPopDuration, learnedPopScale);

    private void RefreshText()
    {
        label.text = ComposeAll();
        label.ForceMeshUpdate();
        label.maxVisibleCharacters = label.textInfo.characterCount;
        _frames.Layout();
    }

    private void OnVocabularyChanged()
    {
        RefreshName();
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
        _reveal = null;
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
        _frames?.Hide();
        if (_subscribed && _language) _language.VocabularyChanged -= OnVocabularyChanged;
        _subscribed = false;
        _bob = 0f;
        SetStackOffset(0f);
        if (visual) visual.localScale = Vector3.one;
        if (_prompt) _prompt.anchoredPosition = _promptBase;
        ResetLabel();
    }

    private void ResetLabel()
    {
        if (!label || !_defaultFont) return;
        label.font = _defaultFont;
        label.color = _defaultColor;
        label.fontSize = _defaultFontSize;
        label.alpha = 1f;
        label.maxVisibleCharacters = int.MaxValue;
        _galactic = false;
        _character = null;
        _nameConcept = null;
        if (nameLabel) nameLabel.gameObject.SetActive(false);
        SetPortrait(null);
        HideContinuePrompt();
    }
}
