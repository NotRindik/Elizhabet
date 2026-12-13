using System.Collections.Generic;
using UnityEngine;

public class ParticlePool
{
    private readonly Transform _root;
    private readonly int _maxPerPrefab;
    private readonly Dictionary<ParticleSystem, Stack<PooledParticle>> _free = new();
    private readonly Dictionary<ParticleSystem, int> _alive = new();

    public ParticlePool(Transform root, int maxPerPrefab)
    {
        _root = root;
        _maxPerPrefab = Mathf.Max(1, maxPerPrefab);
    }

    public void Prewarm(ParticleSystem prefab, int count)
    {
        if (!prefab)
            return;
        var stack = Stack(prefab);
        for (int i = stack.Count; i < count; i++)
            stack.Push(Create(prefab));
    }

    public ParticleSystem Spawn(ParticleSystem prefab, Vector3 position, Quaternion rotation, float scale = 1f)
    {
        if (!prefab)
            return null;
        _alive.TryGetValue(prefab, out int alive);
        if (alive >= _maxPerPrefab)
            return null;

        var stack = Stack(prefab);
        PooledParticle item = null;
        while (stack.Count > 0 && !item)
            item = stack.Pop();
        if (!item)
            item = Create(prefab);

        var t = item.transform;
        t.SetPositionAndRotation(position, rotation);
        t.localScale = Vector3.one * scale;
        item.gameObject.SetActive(true);
        item.System.Clear(true);
        item.System.Play(true);
        _alive[prefab] = alive + 1;
        return item.System;
    }

    public void Clear()
    {
        foreach (var stack in _free.Values)
            foreach (var item in stack)
                if (item)
                    Object.Destroy(item.gameObject);
        _free.Clear();
        _alive.Clear();
    }

    internal void Return(PooledParticle item)
    {
        if (!item || !item.Prefab)
            return;
        item.gameObject.SetActive(false);
        if (_alive.TryGetValue(item.Prefab, out int alive))
            _alive[item.Prefab] = Mathf.Max(0, alive - 1);
        Stack(item.Prefab).Push(item);
    }

    private Stack<PooledParticle> Stack(ParticleSystem prefab)
    {
        if (!_free.TryGetValue(prefab, out var stack))
            _free[prefab] = stack = new Stack<PooledParticle>();
        return stack;
    }

    private PooledParticle Create(ParticleSystem prefab)
    {
        var system = Object.Instantiate(prefab, _root);
        system.gameObject.SetActive(false);
        var main = system.main;
        main.stopAction = ParticleSystemStopAction.Callback;
        main.playOnAwake = false;
        var item = system.gameObject.AddComponent<PooledParticle>();
        item.Init(this, prefab, system);
        return item;
    }
}

public class PooledParticle : MonoBehaviour
{
    private ParticlePool _pool;

    public ParticleSystem Prefab { get; private set; }
    public ParticleSystem System { get; private set; }

    internal void Init(ParticlePool pool, ParticleSystem prefab, ParticleSystem system)
    {
        _pool = pool;
        Prefab = prefab;
        System = system;
    }

    private void OnParticleSystemStopped() => _pool?.Return(this);
}
