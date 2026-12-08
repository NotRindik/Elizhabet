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

    public WorldUIElement Element => _element;
    public bool IsBuilding => _architect != null && _architect.isBuilding;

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

        label.text = string.Empty;
        HideContinuePrompt();
    }

    public void Build(string text, bool append)
    {
        HideContinuePrompt();
        text = DialogueMarkup.Strip(text);
        if (append) _architect.Append(text);
        else _architect.Build(text);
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
        _bobPhase = Random.value * Mathf.PI * 2f;
    }

    private void Update()
    {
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
        _bob = 0f;
        SetStackOffset(0f);
        if (visual) visual.localScale = Vector3.one;
        if (_prompt) _prompt.anchoredPosition = _promptBase;
    }
}
