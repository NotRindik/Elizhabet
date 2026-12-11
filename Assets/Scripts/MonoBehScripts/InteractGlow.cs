using UnityEngine;

public class InteractGlow : MonoBehaviour
{
    [SerializeField] private SpriteRenderer sr;
    [SerializeField] private Texture mask;
    [SerializeField] private Color color = Color.white;
    [SerializeField] private float intensity = 2f;
    [SerializeField] private float fadeIn = 0.4f;
    [SerializeField] private float fadeOut = 0.6f;

    private static readonly int EmissionTexId = Shader.PropertyToID("_EmissionTex");
    private static readonly int EmissionIntensityId = Shader.PropertyToID("_EmissionIntensity");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private MaterialPropertyBlock _block;
    private float _value;
    private float _target;

    public float FadeIn => fadeIn;
    public bool IsGlowing => _target > 0f;

    private void Awake()
    {
        if (!sr) sr = GetComponent<SpriteRenderer>();
        _block = new MaterialPropertyBlock();
        Apply();
    }

    public void GlowOn() => _target = intensity;

    public void GlowOff() => _target = 0f;

    private void Update()
    {
        if (_value == _target) return;
        float duration = _target > _value ? fadeIn : fadeOut;
        float step = duration > 0f ? intensity / duration * Time.deltaTime : float.MaxValue;
        _value = Mathf.MoveTowards(_value, _target, step);
        Apply();
    }

    private void Apply()
    {
        if (!sr) return;
        sr.GetPropertyBlock(_block);
        _block.SetTexture(EmissionTexId, mask ? mask : Texture2D.whiteTexture);
        _block.SetFloat(EmissionIntensityId, _value);
        _block.SetColor(EmissionColorId, color);
        sr.SetPropertyBlock(_block);
    }
}
