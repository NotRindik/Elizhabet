using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using Systems;
using UnityEngine;
using UnityEngine.SceneManagement;


[Serializable]
public abstract class SaveWhen
{
    public virtual void Enable(AutoSaveManager manager) { }
    public virtual void Disable(AutoSaveManager manager) { }
    public virtual void OnSaved(AutoSaveManager manager) { }
    public abstract bool ShouldSave(AutoSaveManager manager);
}

[Serializable]
public abstract class SaveBlocker
{
    public virtual void Enable(AutoSaveManager manager) { }
    public virtual void Disable(AutoSaveManager manager) { }
    public abstract bool IsBlocking(AutoSaveManager manager);
}

public class AutoSaveManager : MonoBehaviour, IGameService
{
    public static AutoSaveManager Instance { get; private set; }

    [SerializeField, Min(0.05f)] private float checkInterval = 0.25f;
    [SerializeField, Min(0f)] private float minSaveGap = 10f;

    [SerializeReference, ListDrawerSettings(DraggableItems = true, ShowFoldout = false)]
    private List<SaveWhen> triggers = new();

    [SerializeReference, ListDrawerSettings(DraggableItems = true, ShowFoldout = false)]
    private List<SaveBlocker> blockers = new();

    private readonly HashSet<string> signals = new();
    private Func<bool> blockCheck;
    private float nextCheck;
    private float lastSaveTime;
    private bool pending;

    private GameModeManager gameModeManager;

    public bool HasPending => pending;
    public float TimeSinceLastSave => Time.unscaledTime - lastSaveTime;

    public static void Raise(string signalId)
    {
        if (Instance != null)
            Instance.signals.Add(signalId);
    }

    public bool HasSignal(string signalId) => signals.Contains(signalId);
    public void ClearSignal(string signalId) => signals.Remove(signalId);

    public bool IsBlocked()
    {
        for (int i = 0; i < blockers.Count; i++)
        {
            if (blockers[i] != null && blockers[i].IsBlocking(this))
                return true;
        }
        return false;
    }

    private void OnEnable()
    {
        if (Instance != this)
            return;

        lastSaveTime = Time.unscaledTime;
        nextCheck = 0f;

        foreach (var t in triggers)
            t?.Enable(this);
        foreach (var b in blockers)
            b?.Enable(this);

        blockCheck = () => !IsBlocked();
        SaveService.Instance.ExtraCanSave = blockCheck;
        SaveService.Instance.Saved += HandleSaved;
    }

    private void OnDisable()
    {
        if (Instance != this)
            return;

        SaveService.Instance.Saved -= HandleSaved;
        if (SaveService.Instance.ExtraCanSave == blockCheck)
            SaveService.Instance.ExtraCanSave = null;

        foreach (var t in triggers)
            t?.Disable(this);
        foreach (var b in blockers)
            b?.Disable(this);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void OnApplicationQuit()
    {
        SaveManager.Instance.Flush();
    }

    private void Update()
    {
        if (Time.unscaledTime < nextCheck)
            return;

        nextCheck = Time.unscaledTime + checkInterval;

        if (!pending)
            pending = EvaluateTriggers();

        var requested = SaveService.Instance.HasPending;

        if (!pending && !requested)
            return;

        if (!requested && TimeSinceLastSave < minSaveGap)
            return;

        if (SaveManager.Instance.IsWriting)
            return;

        if (!SaveService.Instance.CanSave)
            return;

        Fire(requested ? SaveReason.Request : SaveReason.Auto);
    }

    private bool EvaluateTriggers()
    {
        for (int i = 0; i < triggers.Count; i++)
        {
            if (triggers[i] != null && triggers[i].ShouldSave(this))
                return true;
        }
        return false;
    }

    private void Fire(SaveReason reason)
    {
        if (!SaveService.Instance.TrySave(reason))
            return;

        pending = false;
        lastSaveTime = Time.unscaledTime;
        NotifySaved();
    }

    private void HandleSaved(SaveReason reason, bool ok)
    {
        if (reason == SaveReason.Auto || !ok)
            return;

        pending = false;
        lastSaveTime = Time.unscaledTime;
        NotifySaved();
    }

    private void NotifySaved()
    {
        foreach (var t in triggers)
            t?.OnSaved(this);
    }



    public void Init()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        gameModeManager = App.Instance.GetService<GameModeManager>();
    }
}

[Serializable]
public class SaveOnInterval : SaveWhen
{
    [Min(1f)] public float seconds = 120f;

    public override bool ShouldSave(AutoSaveManager manager) => manager.TimeSinceLastSave >= seconds;
}

[Serializable]
public class SaveOnSceneChange : SaveWhen
{
    [NonSerialized] private bool changed;

    public override void Enable(AutoSaveManager manager)
    {
        changed = false;
        SceneLoader.SceneFlow.Changed += OnSceneChanged;
    }

    public override void Disable(AutoSaveManager manager)
    {
        SceneLoader.SceneFlow.Changed -= OnSceneChanged;
    }

    private void OnSceneChanged(Scene scene) => changed |= !string.IsNullOrEmpty(SceneLoader.pendingEntry);

    public override bool ShouldSave(AutoSaveManager manager) => changed;

    public override void OnSaved(AutoSaveManager manager) => changed = false;
}

[Serializable]
public class SaveOnSignal : SaveWhen
{
    public string signalId = "combat_end";

    public override bool ShouldSave(AutoSaveManager manager) => manager.HasSignal(signalId);

    public override void OnSaved(AutoSaveManager manager) => manager.ClearSignal(signalId);
}

[Serializable]
public class BlockOnScenes : SaveBlocker
{
    public List<string> sceneNames = new();

    public override bool IsBlocking(AutoSaveManager manager) => sceneNames.Contains(ContextManager.Instance.LevelName);
}

[Serializable]
public class BlockOnPlayerDeath : SaveBlocker
{
    public override bool IsBlocking(AutoSaveManager manager) => ContextManager.Instance.player == null || ContextManager.Instance.player.GetControllerComponent<HealthComponent>().IsDie;
}

[Serializable]
public class BlockWhenPaused : SaveBlocker
{
    public override bool IsBlocking(AutoSaveManager manager) => Time.timeScale <= 0f;
}

[Serializable]
public class BlockWhenNotFullyGrounded : SaveBlocker
{
    public override bool IsBlocking(AutoSaveManager manager)
    {
        var player = ContextManager.Instance.player;
        if (player == null)
            return true;

        var grounding = player.GetControllerComponent<GroundingComponent>();
        if (grounding == null)
            return true;

        var rays = grounding.rayGrounded;
        for (int i = 0; i < rays.Length; i++)
        {
            if (!rays[i])
                return true;
        }
        return false;
    }
}

[Serializable]
public class BlockInFight : SaveBlocker
{
    [Min(0f)] public float calmTime = 5f;
    [Min(0f)] public float enemyRadius = 8f;
    public LayerMask enemyLayer;
    public LayerMask wallLayer;

    [NonSerialized] private float lastHitTime = float.NegativeInfinity;
    [NonSerialized] private Collider2D[] found;

    public override void Enable(AutoSaveManager manager) => EventBus.OnDamageApplied += OnDamage;

    public override void Disable(AutoSaveManager manager) => EventBus.OnDamageApplied -= OnDamage;

    private void OnDamage(HitInfo hit)
    {
        var player = ContextManager.Instance.player;
        if (player == null || hit.Target == null)
            return;

        if (hit.Target == player || hit.Attacker == player && hit.Target.TryGetComponent<EnemyRespawn>(out _))
            lastHitTime = Time.time;
    }

    public override bool IsBlocking(AutoSaveManager manager)
    {
        var player = ContextManager.Instance.player;
        if (player == null)
            return true;

        return Time.time - lastHitTime < calmTime || SeesEnemy(player.transform.position);
    }

    private bool SeesEnemy(Vector2 origin)
    {
        found ??= new Collider2D[32];
        var filter = new ContactFilter2D { useLayerMask = true, layerMask = enemyLayer, useTriggers = true };
        int count = Physics2D.OverlapCircle(origin, enemyRadius, filter, found);
        for (int i = 0; i < count; i++)
        {
            var enemy = found[i].GetComponentInParent<EnemyRespawn>();
            if (enemy != null && enemy.IsAlive && !Physics2D.Linecast(origin, found[i].bounds.center, wallLayer))
                return true;
        }
        return false;
    }
}

[Serializable]
public class BlockOnSmallSurface : SaveBlocker
{
    private const float Step = 0.25f;

    [Min(0f)] public float sideLength = 3f;
    [Min(0f)] public float maxHeightStep = 0.5f;

    [NonSerialized] private RaycastHit2D[] hits;

    public override bool IsBlocking(AutoSaveManager manager)
    {
        var player = ContextManager.Instance.player;
        if (player == null)
            return true;

        var grounding = player.GetControllerComponent<GroundingComponent>();
        if (grounding == null)
            return true;

        return !HasSurface(grounding, 1f) || !HasSurface(grounding, -1f);
    }

    private bool HasSurface(GroundingComponent grounding, float side)
    {
        hits ??= new RaycastHit2D[1];
        var filter = new ContactFilter2D { useLayerMask = true, layerMask = grounding.groundLayer, useTriggers = false };
        var point = grounding.origin;
        int steps = Mathf.CeilToInt(sideLength / Step);
        for (int i = 0; i < steps; i++)
        {
            var start = point + new Vector2(side * Step, maxHeightStep);
            if (Physics2D.Raycast(start, Vector2.down, filter, hits, maxHeightStep * 2f) == 0 || hits[0].fraction <= 0f)
                return false;
            point = hits[0].point;
        }
        return true;
    }
}
