using System.Collections.Generic;
using DIALOGUE;
using DIALOGUE.Lang;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(DialogueBubble))]
public class DialogueChoiceList : MonoBehaviour
{
    [SerializeField] private RectTransform answers;
    [SerializeField] private RectTransform variant;
    [SerializeField] private TMP_Text variantLabel;
    [SerializeField] private GameObject variantMark;
    [SerializeField, Range(0f, 1f)] private float unselectedAlpha = 0.5f;
    [SerializeField] private EventSound openSound;
    [SerializeField] private EventSound moveSound;
    [SerializeField] private EventSound confirmSound;
    private int _selectedIndex = -1;

    private class Row
    {
        public RectTransform Rect;
        public TMP_Text Label;
        public GameObject Mark;
    }

    private readonly List<Row> _rows = new();
    private readonly Vector3[] _corners = new Vector3[4];
    private DialogueBubble _bubble;
    private string _labelPath;
    private string _markPath;
    private int _count;
    private float _rowHeight;

    public int Count => _count;

    private void Awake()
    {
        _bubble = GetComponent<DialogueBubble>();
        _labelPath = PathFrom(variant, variantLabel.transform);
        _markPath = variantMark ? PathFrom(variant, variantMark.transform) : null;
        _rowHeight = variant.rect.height;
        variant.gameObject.SetActive(false);
    }

    public void SetOptions(IReadOnlyList<string> options)
    {
        _selectedIndex = -1;
        UISound.Play(openSound);
        _count = options.Count;
        while (_rows.Count < _count) _rows.Add(CreateRow());

        for (int i = 0; i < _rows.Count; i++)
        {
            bool used = i < _count;
            _rows[i].Rect.gameObject.SetActive(used);
            if (used) Fill(_rows[i], DialogueMarkup.Strip(options[i]));
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(answers);
        UpdateHeight();
    }

    public void PlayConfirm() => UISound.Play(confirmSound);

    public void Select(int index)
    {
        if (_selectedIndex >= 0 && index != _selectedIndex)
            UISound.Play(moveSound);
        _selectedIndex = index;
        for (int i = 0; i < _count; i++)
        {
            bool selected = i == index;
            if (_rows[i].Mark) _rows[i].Mark.SetActive(selected);
            _rows[i].Label.alpha = selected ? 1f : unselectedAlpha;
        }
    }

    public int IndexAt(Vector2 canvasPoint, RectTransform canvas)
    {
        for (int i = 0; i < _count; i++)
        {
            _rows[i].Rect.GetWorldCorners(_corners);
            Vector2 min = canvas.InverseTransformPoint(_corners[0]);
            Vector2 max = canvas.InverseTransformPoint(_corners[2]);
            if (Rect.MinMaxRect(min.x, min.y, max.x, max.y).Contains(canvasPoint)) return i;
        }
        return -1;
    }

    private void LateUpdate() => UpdateHeight();

    private void OnDisable()
    {
        _count = 0;
        if (_bubble) _bubble.ExtraHeight = 0f;
    }

    private void UpdateHeight()
    {
        _bubble.ExtraHeight = _count > 0 ? answers.rect.height : 0f;
    }

    private void Fill(Row row, string text)
    {
        row.Label.text = text;
        var labelRect = row.Label.rectTransform;
        float width = variant.rect.width + labelRect.sizeDelta.x;
        float labelPad = -labelRect.sizeDelta.y;
        float height = row.Label.GetPreferredValues(text, width, 0f).y + labelPad;
        row.Rect.sizeDelta = new Vector2(row.Rect.sizeDelta.x, Mathf.Max(_rowHeight, height));
    }

    private Row CreateRow()
    {
        var rect = Instantiate(variant, answers, false);
        rect.name = variant.name;
        return new Row
        {
            Rect = rect,
            Label = rect.Find(_labelPath).GetComponent<TMP_Text>(),
            Mark = _markPath != null ? rect.Find(_markPath).gameObject : null
        };
    }

    private static string PathFrom(Transform root, Transform child)
    {
        var path = child.name;
        for (var t = child.parent; t && t != root; t = t.parent) path = t.name + "/" + path;
        return path;
    }
}
