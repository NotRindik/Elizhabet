using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class GamepadMenuFocus : MonoBehaviour
{
    public CanvasGroup group;
    public Selectable firstSelected;
    public bool rememberLast = true;
    public bool addSelectFx = true;
    public Button cancelButton;

    private bool _shown;
    private GameObject _last;

    private void Awake()
    {
        if (group == null)
            group = GetComponent<CanvasGroup>();
        if (addSelectFx)
            foreach (var s in GetComponentsInChildren<Selectable>(true))
                if (s.GetComponent<GamepadSelectFx>() == null)
                    s.gameObject.AddComponent<GamepadSelectFx>();
    }

    private void OnEnable()
    {
        InputDevices.OnSchemeChanged += OnSchemeChanged;
    }

    private void OnDisable()
    {
        InputDevices.OnSchemeChanged -= OnSchemeChanged;
        Hide();
    }

    private bool IsShown()
    {
        if (!isActiveAndEnabled)
            return false;
        if (group == null)
            return true;
        return group.interactable && group.alpha > 0.01f;
    }

    private void Update()
    {
        bool shown = IsShown();
        if (shown && !_shown)
        {
            _shown = true;
            if (InputDevices.UsingGamepad)
                Focus();
        }
        else if (!shown && _shown)
            Hide();

        if (!_shown || !InputDevices.UsingGamepad)
            return;

        var es = EventSystem.current;
        if (es == null)
            return;
        var current = es.currentSelectedGameObject;
        if (current != null && current.activeInHierarchy && current.transform.IsChildOf(transform))
        {
            _last = current;
            if (addSelectFx && current.GetComponent<GamepadSelectFx>() == null && current.GetComponent<Selectable>() != null)
                current.AddComponent<GamepadSelectFx>().OnSelect(null);
        }
        else if (current == null || !current.activeInHierarchy)
            Focus();

        if (cancelButton != null && cancelButton.gameObject.activeInHierarchy && Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame)
            cancelButton.onClick.Invoke();
    }

    private void OnSchemeChanged(bool gamepad)
    {
        if (!_shown)
            return;
        if (gamepad)
            Focus();
        else if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null && EventSystem.current.currentSelectedGameObject.transform.IsChildOf(transform))
            EventSystem.current.SetSelectedGameObject(null);
    }

    private void Hide()
    {
        if (!_shown)
            return;
        _shown = false;
        var es = EventSystem.current;
        if (es != null && es.currentSelectedGameObject != null && es.currentSelectedGameObject.transform.IsChildOf(transform))
            es.SetSelectedGameObject(null);
    }

    public void Focus()
    {
        var es = EventSystem.current;
        if (es == null)
            return;
        GameObject target = null;
        if (rememberLast && _last != null && _last.activeInHierarchy && IsSelectable(_last))
            target = _last;
        else if (firstSelected != null && firstSelected.IsInteractable() && firstSelected.gameObject.activeInHierarchy)
            target = firstSelected.gameObject;
        else
            foreach (var s in GetComponentsInChildren<Selectable>())
                if (s.IsInteractable())
                {
                    target = s.gameObject;
                    break;
                }
        if (target != null)
            es.SetSelectedGameObject(target);
    }

    private static bool IsSelectable(GameObject go)
    {
        var s = go.GetComponent<Selectable>();
        return s != null && s.IsInteractable();
    }
}
