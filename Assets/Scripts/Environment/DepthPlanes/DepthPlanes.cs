using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
public class DepthPlanes : MonoBehaviour
{
    private static readonly int AirLowId = Shader.PropertyToID("_AirLow");
    private static readonly int AirHighId = Shader.PropertyToID("_AirHigh");
    private static readonly int AirGradeId = Shader.PropertyToID("_AirGrade");

    [SerializeField] private DepthPalette palette;
    [Tooltip("Низ и верх комнаты по Y: между ними переливается цвет воздуха")]
    [SerializeField] private Vector2 height = new(0f, 20f);

    private readonly List<Renderer> _painted = new();
    private MaterialPropertyBlock _block;
    private bool _dirty;

    public int Count => _painted.Count;

    private void OnEnable()
    {
        DepthPalette.Changed += OnPaletteChanged;
        Apply();
    }

    private void OnDisable()
    {
        DepthPalette.Changed -= OnPaletteChanged;
        Clear();
    }

    private void OnValidate() => MarkDirty();

    private void OnTransformChildrenChanged() => MarkDirty();

    private void LateUpdate()
    {
        if (_dirty) Apply();
    }

    private void OnPaletteChanged(DepthPalette changed)
    {
        if (changed == palette) MarkDirty();
    }

    private void MarkDirty()
    {
        _dirty = true;
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
#endif
    }

    public void Apply()
    {
        _dirty = false;
        Clear();
        if (!palette) return;
        foreach (var target in GetComponentsInChildren<Renderer>(true))
        {
            var plane = palette.Find(target.sortingOrder);
            if (plane == null || !target.sharedMaterial || !target.sharedMaterial.HasProperty(AirLowId)) continue;
            Paint(target, plane.airLow, plane.airHigh, new Vector4(plane.saturation, plane.brightness, height.x, height.y));
            _painted.Add(target);
        }
    }

    private void Clear()
    {
        foreach (var target in _painted)
            if (target)
                Paint(target, Color.clear, Color.clear, new Vector4(1f, 1f, 0f, 0f));
        _painted.Clear();
    }

    private void Paint(Renderer target, Color low, Color high, Vector4 grade)
    {
        _block ??= new MaterialPropertyBlock();
        target.GetPropertyBlock(_block);
        _block.SetColor(AirLowId, low);
        _block.SetColor(AirHighId, high);
        _block.SetVector(AirGradeId, grade);
        target.SetPropertyBlock(_block);
    }
}
