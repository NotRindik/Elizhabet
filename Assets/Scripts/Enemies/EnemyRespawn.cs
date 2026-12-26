using Systems;
using UnityEngine;

[DisallowMultipleComponent]
public class EnemyRespawn : MonoBehaviour
{
    private const string LocalKey = "respawn";

    [SerializeField, Min(0f)] private float respawnMinutes = 10f;

    private HealthComponent _health;
    private bool _notSave;

    private WorldScope WorldSave => SaveManager.Instance.GetModule<WorldScope>();

    public bool IsAlive => isActiveAndEnabled && _health != null && !_health.IsDie;

    public void SetNotSave(bool value) => _notSave = value;

    private void Start()
    {
        if (!_notSave && WorldSave.IsTimerRunning(this, LocalKey, ManifestSaver.Instance.playtime))
        {
            gameObject.SetActive(false);
            return;
        }

        _health = GetComponent<AbstractEntity>().GetControllerComponent<HealthComponent>();
        _health.OnDie += HandleDie;
    }

    private void HandleDie(AbstractEntity entity)
    {
        if (!_notSave)
            WorldSave.SetTimer(this, LocalKey, ManifestSaver.Instance.playtime + respawnMinutes * 60f);
    }

    private void OnDestroy()
    {
        if (_health != null)
            _health.OnDie -= HandleDie;
    }
}
