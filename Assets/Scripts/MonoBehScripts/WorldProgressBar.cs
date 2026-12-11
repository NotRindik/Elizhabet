using UnityEngine;

public class WorldProgressBar
{
    public const string Key = "progress";

    private WorldUIElement _element;

    public bool IsShown => _element;

    public void Show(Transform target, Vector3 offset)
    {
        if (!target || !WorldUIManager.Instance) return;
        if (!_element)
            _element = WorldUIManager.Instance.Spawn(Key, target).FadeIn(0.1f).Keep().Play();
        _element.SetTarget(target, offset);
        _element.SetProgress(0f);
    }

    public void Set(float value)
    {
        if (_element) _element.SetProgress(value);
    }

    public void Hide()
    {
        if (!_element) return;
        var element = _element;
        _element = null;
        element.Hide(0.15f);
    }
}
