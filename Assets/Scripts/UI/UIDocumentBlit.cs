using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
[DefaultExecutionOrder(-50)]
public class UIDocumentBlit : MonoBehaviour
{
    private UIDocument _document;
    private PanelSettings _sourceSettings;
    private PanelSettings _settings;
    private RenderTexture _texture;
    private UICamera _target;

    private void Awake()
    {
        _document = GetComponent<UIDocument>();
        if (UICamera.Instance)
            Apply(UICamera.Instance);
        UICamera.OnInited += Apply;
    }

    private void OnDestroy()
    {
        UICamera.OnInited -= Apply;
        if (_target)
            _target.overlays.Remove(_texture);
        if (_document && _sourceSettings)
            _document.panelSettings = _sourceSettings;
        if (_settings)
            Destroy(_settings);
        if (_texture)
        {
            _texture.Release();
            Destroy(_texture);
        }
    }

    private void Update()
    {
        if (_texture && (_texture.width != Screen.width || _texture.height != Screen.height))
            Resize();
    }

    private void Apply(UICamera target)
    {
        if (_target || !target || !_document.panelSettings)
            return;

        _target = target;
        _sourceSettings = _document.panelSettings;
        _settings = Instantiate(_sourceSettings);
        _settings.name = _sourceSettings.name + " (Blit)";
        _settings.clearColor = true;
        _settings.colorClearValue = Color.clear;
        Resize();
        _document.panelSettings = _settings;
    }

    private void Resize()
    {
        int w = Mathf.Max(1, Screen.width);
        int h = Mathf.Max(1, Screen.height);
        if (_texture)
        {
            _target.overlays.Remove(_texture);
            _texture.Release();
            Destroy(_texture);
        }
        _texture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = name + " UI" };
        _texture.Create();
        _settings.targetTexture = _texture;
        if (_target)
            _target.overlays.Add(_texture);
    }
}
