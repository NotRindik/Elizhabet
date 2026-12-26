using System.Collections.Generic;
using Systems;
using UnityEngine;

public class ContactDamageOutline : MonoBehaviour
{
    [SerializeField] private SpriteRenderer[] renderers;
    [SerializeField] private Material material;
    [SerializeField] private Color color = Color.red;
    [SerializeField, Min(0.25f)] private float thickness = 1f;

    private static readonly Vector2[] Directions = { Vector2.right, Vector2.left, Vector2.up, Vector2.down };

    private struct Copy
    {
        public SpriteRenderer source;
        public SpriteRenderer outline;
        public Vector2 direction;
    }

    private readonly List<Copy> _copies = new();
    private ContactDamageSystem _damage;
    private HealthComponent _health;

    private bool IsDangerous => _damage != null && _damage.IsActive && (_health == null || _health.currHealth > 0f);

    private void Start()
    {
        var entity = GetComponent<AbstractEntity>();
        if (entity)
        {
            _damage = entity.GetControllerSystem<ContactDamageSystem>();
            _health = entity.GetControllerComponent<HealthComponent>();
        }

        if (_damage == null || !material)
        {
            enabled = false;
            return;
        }

        Build();
        Sync();
    }

    private void Build()
    {
        int order = int.MaxValue;
        foreach (var source in renderers)
            if (source)
                order = Mathf.Min(order, source.sortingOrder);

        foreach (var source in renderers)
        {
            if (!source)
                continue;
            foreach (var direction in Directions)
            {
                var go = new GameObject("Contact Outline") { layer = source.gameObject.layer };
                go.transform.SetParent(source.transform, false);
                var outline = go.AddComponent<SpriteRenderer>();
                outline.sharedMaterial = material;
                outline.sortingLayerID = source.sortingLayerID;
                outline.sortingOrder = order - 1;
                _copies.Add(new Copy { source = source, outline = outline, direction = direction });
            }
        }
    }

    private void LateUpdate() => Sync();

    private void Sync()
    {
        bool dangerous = IsDangerous;
        foreach (var copy in _copies)
        {
            if (!copy.source || !copy.outline)
                continue;

            var sprite = copy.source.sprite;
            bool visible = dangerous && copy.source.enabled && sprite;
            copy.outline.enabled = visible;
            if (!visible)
                continue;

            copy.outline.sprite = sprite;
            copy.outline.flipX = copy.source.flipX;
            copy.outline.flipY = copy.source.flipY;
            copy.outline.color = new Color(color.r, color.g, color.b, color.a * copy.source.color.a);
            copy.outline.transform.localPosition = copy.direction * (thickness / sprite.pixelsPerUnit);
        }
    }

    private void OnDisable()
    {
        foreach (var copy in _copies)
            if (copy.outline)
                copy.outline.enabled = false;
    }
}
