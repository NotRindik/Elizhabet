using UnityEngine;

[RequireComponent(typeof(ParticleSystem))]
public class FxForceReceiver : MonoBehaviour
{
    private ParticleSystem _ps;
    private FxForceManager _manager;

    private void OnEnable()
    {
        _ps = GetComponent<ParticleSystem>();
        TryRegister();
    }

    private void Update()
    {
        if (!_manager)
            TryRegister();
    }

    private void OnDisable()
    {
        if (_manager)
            _manager.RemoveReceiver(_ps);
        _manager = null;
    }

    private void TryRegister()
    {
        var manager = ContextManager.Instance ? ContextManager.Instance.FxForces : null;
        if (!manager)
            return;
        _manager = manager;
        _manager.AddReceiver(_ps);
    }
}
