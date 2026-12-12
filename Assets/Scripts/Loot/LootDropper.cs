using System.Collections.Generic;
using Systems;
using UnityEngine;
using UnityEngine.SceneManagement;

public class LootDropper : MonoBehaviour
{
    public LootTable table;
    public bool dropOnDeath = true;
    public Vector2 spawnOffset = new Vector2(0f, 0.3f);
    public Vector2 horizontalSpeed = new Vector2(-2f, 2f);
    public Vector2 verticalSpeed = new Vector2(3f, 6f);
    public float torque = 6f;

    private readonly List<Item> _rolled = new();
    private HealthComponent _health;
    private bool _dropped;

    private void Start()
    {
        if (!dropOnDeath || !TryGetComponent(out AbstractEntity entity))
            return;
        _health = entity.GetControllerComponent<HealthComponent>();
        if (_health != null)
            _health.OnDie += OnDie;
    }

    private void OnDestroy()
    {
        if (_health != null)
            _health.OnDie -= OnDie;
    }

    private void OnDie(AbstractEntity _) => Drop();

    public void Drop()
    {
        if (_dropped || !table)
            return;
        _dropped = true;

        _rolled.Clear();
        table.Roll(_rolled);

        Vector2 origin = (Vector2)transform.position + spawnOffset;
        var scene = gameObject.scene.IsValid() ? gameObject.scene : SceneManager.GetActiveScene();
        foreach (var prefab in _rolled)
        {
            var item = Instantiate(prefab, origin, Quaternion.identity);
            if (item.gameObject.scene != scene)
                SceneManager.MoveGameObjectToScene(item.gameObject, scene);
            if (item.TryGetComponent(out Rigidbody2D rb))
            {
                rb.bodyType = RigidbodyType2D.Dynamic;
                rb.linearVelocity = new Vector2(
                    Random.Range(horizontalSpeed.x, horizontalSpeed.y),
                    Random.Range(verticalSpeed.x, verticalSpeed.y));
                rb.angularVelocity = Random.Range(-torque, torque) * Mathf.Rad2Deg;
            }
        }
    }

    public void ResetDrop() => _dropped = false;
}
