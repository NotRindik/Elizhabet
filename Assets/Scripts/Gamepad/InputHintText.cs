using TMPro;
using UnityEngine;

[RequireComponent(typeof(TMP_Text))]
public class InputHintText : MonoBehaviour
{
    [TextArea] public string template;
    [TextArea] public string gamepadTemplate;

    private TMP_Text _text;

    private void Awake()
    {
        _text = GetComponent<TMP_Text>();
        if (string.IsNullOrEmpty(template))
            template = _text.text;
    }

    private void OnEnable()
    {
        InputHints.OnChanged += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        InputHints.OnChanged -= Refresh;
    }

    public void SetTemplate(string value, string gamepadValue = null)
    {
        template = value;
        gamepadTemplate = gamepadValue;
        Refresh();
    }

    public void Refresh()
    {
        if (_text == null)
            return;
        bool gamepad = InputDevices.UsingGamepad;
        var source = gamepad && !string.IsNullOrEmpty(gamepadTemplate) ? gamepadTemplate : template;
        _text.text = InputHints.Format(source, gamepad);
    }
}
