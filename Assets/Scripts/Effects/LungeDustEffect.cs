using Systems;
using UnityEngine;

public class LungeDustEffect : MonoBehaviour
{
    public ParticleSystem prefab;
    public Vector2 feetOffset = new(0f, 0.03f);

    private ParticleSystem _instance;
    private AbstractEntity _player;
    private AttackComponent _attack;
    private GroundingComponent _grounding;
    private Vector2 _lastPos;

    private void Update()
    {
        var player = ContextManager.Instance ? ContextManager.Instance.player : null;
        if (player != _player)
            Bind(player);
    }

    private void LateUpdate()
    {
        if (!_instance || _attack == null || !_attack.isLunging)
            return;

        Vector2 pos = Feet();
        float dx = pos.x - _lastPos.x;
        if (Mathf.Abs(dx) > 0.0001f)
            _instance.transform.rotation = Quaternion.Euler(0f, dx < 0f ? 180f : 0f, 0f);
        _instance.transform.position = new Vector3(pos.x, pos.y, _instance.transform.position.z);
        _lastPos = pos;
    }

    private void Bind(AbstractEntity player)
    {
        if (_attack != null)
            _attack.OnLungeChanged -= OnLunge;

        _player = player;
        _attack = player ? player.GetControllerComponent<AttackComponent>() : null;
        _grounding = player ? player.GetControllerComponent<GroundingComponent>() : null;

        if (_attack != null)
            _attack.OnLungeChanged += OnLunge;
    }

    private void OnLunge(bool lunging)
    {
        if (lunging)
        {
            if (!_instance)
            {
                if (!prefab)
                    return;
                _instance = Instantiate(prefab, transform);
            }

            _lastPos = Feet();
            _instance.transform.position = new Vector3(_lastPos.x, _lastPos.y, _instance.transform.position.z);
            _instance.Play(true);
        }
        else if (_instance)
        {
            _instance.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    private Vector2 Feet()
    {
        Vector2 basePos = _grounding != null ? _grounding.rayOrigins[1] : (Vector2)_player.transform.position;
        return basePos + feetOffset;
    }

    private void OnDestroy()
    {
        if (_attack != null)
            _attack.OnLungeChanged -= OnLunge;
    }
}
