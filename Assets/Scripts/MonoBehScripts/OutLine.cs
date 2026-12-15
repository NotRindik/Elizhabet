using UnityEngine;

public class OutLine : MonoBehaviour
{
    [SerializeField] SpriteRenderer sr;
    [SerializeField] Material outlineMat; // один общий материал с PixelOutline
    [SerializeField] Color color = Color.white;
    [SerializeField] float thickness = 1f;

    static readonly int ColorId = Shader.PropertyToID("_OutlineColor");
    static readonly int ThicknessId = Shader.PropertyToID("_OutlineThickness");

    const string OutlineKeyword = "_OUTLINE_ON";
    const string CornersKeyword = "CORNERS_ON";

    MaterialPropertyBlock _mpb;
    Material _own;
    public bool isOutlineEnable;

    void Awake()
    {
        if (sr == null) sr = GetComponent<SpriteRenderer>();
        _mpb = new MaterialPropertyBlock();
        sr.sharedMaterial = OutlineFor(sr.sharedMaterial);
        Apply(0f);
    }

    Material OutlineFor(Material current)
    {
        if (!current || !outlineMat || current == outlineMat || current.shader != outlineMat.shader)
            return outlineMat;
        if (current.IsKeywordEnabled(OutlineKeyword))
            return current;
        _own = new Material(current) { name = current.name + " (Outline)" };
        _own.EnableKeyword(OutlineKeyword);
        _own.SetFloat("_UseOutline", 1f);
        if (outlineMat.IsKeywordEnabled(CornersKeyword)) _own.EnableKeyword(CornersKeyword);
        return _own;
    }

    void OnDestroy()
    {
        if (_own) Destroy(_own);
    }

    public void Setup(SpriteRenderer renderer, Material material)
    {
        sr = renderer;
        outlineMat = material;
    }

    public void CopyFrom(OutLine other)
    {
        sr = other.sr ? other.sr : other.GetComponent<SpriteRenderer>();
        outlineMat = other.outlineMat;
        color = other.color;
        thickness = other.thickness;
    }

    public void Enable()  { isOutlineEnable = true;  Apply(thickness); }
    public void Disable() { isOutlineEnable = false; Apply(0f); }

    void Apply(float t)
    {
        sr.GetPropertyBlock(_mpb);
        _mpb.SetColor(ColorId, color);
        _mpb.SetFloat(ThicknessId, t);
        sr.SetPropertyBlock(_mpb);
    }
}