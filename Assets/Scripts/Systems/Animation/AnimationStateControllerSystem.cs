using AYellowpaper.SerializedCollections;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Events;

namespace Systems
{
    [System.Serializable]
    public struct AnimationEvent
    {
        public string name;

        [Range(0f, 1f)]
        public float normalizedTime;

        public UnityEvent onEvent;

        public bool fired;

    }


    public class AnimationEventsUpdater : BaseSystem, IDisposable
    {
        private AnimationComponentsComposer _composer;

        private  AnimationComponent[] _animationList;

        private string currstate;
        public void Dispose()
        {
            owner.OnLateUpdate -= Update;
        }

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);

            _composer = owner.GetControllerComponent<AnimationComponentsComposer>();

            owner.OnLateUpdate += Update;

            if(_composer != null)
            {
                _animationList = _composer.animations.Values.ToArray();
            }
            else
            {
                _animationList = new AnimationComponent[1] { owner.GetControllerComponent<AnimationComponent>() };
            }
        }
        

        public override void OnUpdate()
        {
            base.OnUpdate();

            foreach (var composer in _animationList)
            {
                if(composer.events == null || composer.events?.Length == 0)
                    continue;

                var state = composer.animator.GetCurrentAnimatorStateInfo(0);
                if (!state.IsName(composer.currentState))
                    continue;

                float t = state.normalizedTime % 1f;

                bool looped = t < composer.previousNormalizedTime && state.loop;
                bool stateChanged = state.fullPathHash != composer.previousStateHash;

                if (looped /*|| stateChanged */)
                {
                    for (int i = 0; i < composer.events.Length; i++)
                    {
                        var e = composer.events[i];
                        e.fired = false;
                        composer.events[i] = e;
                    }
                }

                composer.previousNormalizedTime = t;
                composer.previousStateHash = state.fullPathHash;

                for (int i = 0; i < composer.events.Length; i++)
                {
                    if(composer.currentState != composer.events[i].name)
                    {
                        continue;
                    }
                    if (composer.events[i].fired)
                    {
                        continue;
                    }

                    if (t >= composer.events[i].normalizedTime)
                    {
                        composer.events[i].onEvent?.Invoke();
                        composer.events[i].fired = true;
                    }
                }
            }
        }
    }

    [System.Serializable]
    public class AnimationComponent : IComponent
    {

        public string currentState;

        public Animator animator;
        public Action<string> OnAnimationStateChange;

        public AnimationEvent[] events;
        [HideInInspector] public float previousNormalizedTime;
        [HideInInspector] public int previousStateHash;

        public void SetAnimationSpeed(float speed)
        {
            animator.speed = speed;
        }

        public void CrossFade(string name, float delta)
        {
            if (currentState == name)
                return;
            currentState = name;
            ResetEvents();
            animator.CrossFade(name, delta, 0);
            OnAnimationStateChange?.Invoke(name);
        }
        public void ResetEvents()
        {
            if (events == null)
                return;
            for (int i = 0; i < events.Length; i++)
            {
                events[i].fired = false;
            }
        }
        
        public void SetAllFired()
        {
            if (events != null)
                for (int i = 0; i < events.Length; i++)
                    events[i].fired = true;

            previousStateHash = Animator.StringToHash(currentState);
        }
        
        public void Play(string stateName, int layer = -1, float normalizedTime = float.NegativeInfinity)
        {
            currentState = stateName;
            ResetEvents();
            animator.Play(stateName, layer, normalizedTime);

            animator.Update(0f);
            OnAnimationStateChange?.Invoke(stateName);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetProgress( int layer = 0)
        {
            var info = animator.GetCurrentAnimatorStateInfo(layer);

            if (!info.IsName(currentState))
                return 0f;

            return info.normalizedTime % 1f;;
        }
        
        public float GetProgressRaw(int layer = 0)
        {
            var info = animator.GetCurrentAnimatorStateInfo(layer);
            if (!info.IsName(currentState))
                return 0f;

            return info.normalizedTime;
        }

        public bool IsTransitioning(int layer = 0)
        {
            return animator.IsInTransition(layer);
        }
    }

    public class AnimationComposerSystem : BaseSystem,IDisposable
    {
        private AnimationComponentsComposer _animationComponentsComposer;
        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);

            _animationComponentsComposer = owner.GetControllerComponent<AnimationComponentsComposer>();
            owner.OnLateUpdate += Tick;
        }

        private void Tick()
        {
            if (!IsActive || _animationComponentsComposer == null)
                return;

            _animationComponentsComposer.Tick();
        }

        public void Dispose()
        {
            owner.OnLateUpdate -= Tick;
        }
    }

    public enum AnimationRuleMode
    {
        CrossFade,
        Play,
        Hold,
        Clear
    }

    public class AnimationRule
    {
        public string State;
        public Func<string> StateGetter;
        public AnimationRuleMode Mode;
        public float Fade;
        public bool FromStart;
        public Func<bool> When;

        public string ResolveState() => StateGetter != null ? StateGetter() : State;
    }

    public class AnimationRules
    {
        private readonly AnimationComponent _animation;
        public readonly List<AnimationRule> Rules = new();

        public AnimationRules(AnimationComponent animation)
        {
            _animation = animation;
        }

        public AnimationRules CrossFade(string state, float fade, Func<bool> when)
        {
            Rules.Add(new AnimationRule { State = state, Mode = AnimationRuleMode.CrossFade, Fade = fade, When = when });
            return this;
        }

        public AnimationRules Play(string state, Func<bool> when, bool fromStart = false)
        {
            Rules.Add(new AnimationRule { State = state, Mode = AnimationRuleMode.Play, FromStart = fromStart, When = when });
            return this;
        }

        public AnimationRules Hold(Func<bool> when)
        {
            Rules.Add(new AnimationRule { Mode = AnimationRuleMode.Hold, When = when });
            return this;
        }

        public void Tick()
        {
            if (_animation == null)
                return;

            foreach (var rule in Rules)
            {
                if (rule.When != null && !rule.When())
                    continue;

                if (rule.Mode == AnimationRuleMode.Hold || rule.Mode == AnimationRuleMode.Clear)
                    return;

                var state = rule.ResolveState();
                if (string.IsNullOrEmpty(state) || _animation.currentState == state)
                    return;

                if (rule.Mode == AnimationRuleMode.CrossFade)
                    _animation.CrossFade(state, rule.Fade);
                else if (rule.FromStart)
                    _animation.Play(state, 0, 0f);
                else
                    _animation.Play(state);
                return;
            }
        }
    }

    public class AnimationLayerRules
    {
        public readonly string Layer;
        public readonly List<AnimationRule> Rules = new();

        public AnimationLayerRules(string layer)
        {
            Layer = layer;
        }

        public AnimationLayerRules CrossFade(string state, float fade, Func<bool> when)
        {
            Rules.Add(new AnimationRule { State = state, Mode = AnimationRuleMode.CrossFade, Fade = fade, When = when });
            return this;
        }

        public AnimationLayerRules Play(string state, Func<bool> when)
        {
            Rules.Add(new AnimationRule { State = state, Mode = AnimationRuleMode.Play, When = when });
            return this;
        }

        public AnimationLayerRules Play(Func<string> state, Func<bool> when, bool fromStart = false)
        {
            Rules.Add(new AnimationRule { StateGetter = state, Mode = AnimationRuleMode.Play, FromStart = fromStart, When = when });
            return this;
        }

        public AnimationLayerRules Hold(Func<bool> when)
        {
            Rules.Add(new AnimationRule { Mode = AnimationRuleMode.Hold, When = when });
            return this;
        }

        public AnimationLayerRules Clear(Func<bool> when)
        {
            Rules.Add(new AnimationRule { Mode = AnimationRuleMode.Clear, When = when });
            return this;
        }
    }

    public class AnimationLayer
    {
        public readonly string Name;
        public readonly HashSet<string> Mask = new(); // какие части этот слой вообще вправе трогать
        public AnimationStateConfig CurrentStateConfig;

        // Обычные слои (Locomotion/Action/Reaction): CurrentStateConfig == null
        // значит "слой сейчас просто ничем не занят" — резолвер должен смотреть
        // ниже, а не молчать. Override — противоположный случай: у него
        // ПРИНЦИПИАЛЬНО никогда нет CurrentStateConfig (TakeControl только
        // трогает маску), но именно отсутствие анимации там и есть его смысл —
        // часть должна замолчать, а не провалиться вниз к Action/Locomotion.
        public bool BlocksWhenInactive;

        public AnimationLayer(string name)
        {
            Name = name;
        }
    }

     [Serializable]
    public class AnimationComponentsComposer : IComponent
    {
        public SerializedDictionary<string, AnimationComponent> animations;

        [SerializeField]
        public AnimationComposerConfig config;

        public string CurrentState { get; private set; }

        public event Action<string> OnAnimationStateChange;
        

        private readonly List<AnimationLayer> _layers = new();
        private readonly Dictionary<string, AnimationLayer> _layersByName = new();

        private const string OverrideLayerName = "Override";

        [NonSerialized] private readonly List<AnimationLayerRules> _rules = new();
        [NonSerialized] private readonly HashSet<string> _requests = new();
        [NonSerialized] private readonly Dictionary<string, SpeedSource> _speedSources = new();

        public void SetRequest(string key, bool active)
        {
            if (active)
                _requests.Add(key);
            else
                _requests.Remove(key);
        }

        public bool HasRequest(string key) => _requests.Contains(key);

        public AnimationLayerRules Rules(string layerName)
        {
            foreach (var layerRules in _rules)
                if (layerRules.Layer == layerName)
                    return layerRules;

            var created = new AnimationLayerRules(layerName);
            _rules.Add(created);
            return created;
        }

        private void ApplyRule(string layerName, AnimationRule rule)
        {
            var current = GetLayerState(layerName);

            switch (rule.Mode)
            {
                case AnimationRuleMode.Hold:
                    return;
                case AnimationRuleMode.Clear:
                    if (current != null)
                        ClearLayer(layerName);
                    return;
            }

            var state = rule.ResolveState();
            if (string.IsNullOrEmpty(state) || current == state)
                return;

            if (rule.Mode == AnimationRuleMode.CrossFade)
                CrossFadeState(layerName, state, rule.Fade);
            else if (rule.FromStart)
                PlayState(layerName, state, 0, 0f);
            else
                PlayState(layerName, state);
        }

        public void Tick()
        {
            foreach (var layerRules in _rules)
            {
                foreach (var rule in layerRules.Rules)
                {
                    if (rule.When != null && !rule.When())
                        continue;

                    ApplyRule(layerRules.Layer, rule);
                    break;
                }
            }
        }

        private void EnsureLayersInitialized()
        {
            if (_layers.Count > 0 || config == null || config.layers == null)
                return;

            foreach (var layerCfg in config.layers)
            {
                if (layerCfg == null || string.IsNullOrEmpty(layerCfg.layerName))
                    continue;

                var layer = new AnimationLayer(layerCfg.layerName);
                if (layerCfg.maskParts != null)
                    foreach (var part in layerCfg.maskParts)
                        layer.Mask.Add(part);

                _layersByName[layerCfg.layerName] = layer;
                _layers.Add(layer);
            }
        }
        
        private AnimationLayer GetOrCreateOverrideLayer()
        {
            EnsureLayersInitialized();

            if (!_layersByName.TryGetValue(OverrideLayerName, out var layer))
            {
                layer = new AnimationLayer(OverrideLayerName) { BlocksWhenInactive = true };
                _layersByName[OverrideLayerName] = layer;
                _layers.Add(layer);
            }

            return layer;
        }

        public void ClearLayer(string layerName)
        {
            EnsureLayersInitialized();
            if (!_layersByName.TryGetValue(layerName, out var layer))
                return;

            layer.CurrentStateConfig = null;
            ResolveAllTouchedParts();
        }
        
        public AnimationStateConfig GetLayerStateConfig(string layerName)
        {
            EnsureLayersInitialized();
            return _layersByName.TryGetValue(layerName, out var layer) ? layer.CurrentStateConfig : null;
        }

        public string GetLayerState(string layerName)
        {
            EnsureLayersInitialized();
            return _layersByName.TryGetValue(layerName, out var layer)
                ? layer.CurrentStateConfig?.stateName
                : null;
        }

        // Замена GetLockedProgressOfStateRaw — та же семантика (минимальный raw-прогресс
        // среди частей), но скоуп по слою вместо _lockedParts.
        public float GetLayerStateProgressRaw(string layerName, string stateName, int animatorLayer = 0)
        {
            EnsureLayersInitialized();
            if (!_layersByName.TryGetValue(layerName, out var layer))
                return 0f;

            var cfg = layer.CurrentStateConfig;
            if (cfg == null || cfg.stateName != stateName)
                return 0f;

            float minProgress = float.MaxValue;
            float minElapsed = float.MaxValue;
            bool any = false;

            foreach (var part in cfg.parts)
            {
                if (part.clip == null) continue;
                if (!animations.TryGetValue(part.partName, out var anim)) continue;
                if (anim.currentState != part.AnimatorStateAlias) continue;

                any = true;
                float progress = anim.GetProgressRaw(animatorLayer);
                if (progress < minProgress) minProgress = progress;
                minElapsed = Mathf.Min(minElapsed, progress * part.clip.length);
            }

            if (!any)
                return 0f;
            return cfg.HasEndTime ? minElapsed / cfg.endTime : minProgress;
        }

        // TakeControl/ReleaseControl теперь просто добавляют/убирают часть из
        // маски служебного слоя Override — того же самого механизма, который
        // используется для обычной композиции, а не отдельной системы поверх.
        public void TakeControl(string partName)
        {
            GetOrCreateOverrideLayer().Mask.Add(partName);
            ResolvePart(partName);
        }

        public void ReleaseControl(string partName)
        {
            if (_layersByName.TryGetValue(OverrideLayerName, out var layer))
                layer.Mask.Remove(partName);
            ResolvePart(partName);
        }

        public void TakeControl(params string[] partNames)
        {
            var layer = GetOrCreateOverrideLayer();
            foreach (var p in partNames)
                layer.Mask.Add(p);

            foreach (var p in partNames)
                ResolvePart(p);
        }

        public void ReleaseControl(params string[] partNames)
        {
            if (_layersByName.TryGetValue(OverrideLayerName, out var layer))
                foreach (var p in partNames)
                    layer.Mask.Remove(p);

            foreach (var p in partNames)
                ResolvePart(p);
        }

        // Порядок = приоритет: последний в списке, чья МАСКА содержит эту
        // часть, побеждает — независимо от того, есть ли у него анимация на
        // эту часть в текущем присвоенном состоянии. Если маску выиграл, а
        // анимации для части нет — часть НЕ анимируется вообще (провала вниз,
        // к следующему слою, нет). Это и даёт эксклюзивность бесплатно: слой
        // с частью в маске, но без активного состояния (Override), просто
        // затыкает часть — её отдаёт внешний код (IK, ручная поза и т.п.).
        private bool TryGetWinner(string partName, out string winningAlias)
        {
            winningAlias = null;
            EnsureLayersInitialized();

            for (int i = _layers.Count - 1; i >= 0; i--)
            {
                var layer = _layers[i];
                if (!layer.Mask.Contains(partName))
                    continue;

                var cfg = layer.CurrentStateConfig;
                if (cfg == null)
                {
                    // Слой просто сейчас ничем не занят (Reaction без активного
                    // TakeHit, Action между атаками) — не мешаем нижним слоям.
                    // Override — исключение: у него cfg всегда null по
                    // конструкции, но его смысл именно в том, чтобы молчать.
                    if (layer.BlocksWhenInactive)
                        return false;
                    continue;
                }

                foreach (var part in cfg.parts)
                {
                    if (part.partName == partName && part.clip != null)
                    {
                        winningAlias = part.AnimatorStateAlias;
                        return true;
                    }
                }

                return false; // слой активен, но именно эту часть сейчас не анимирует — тишина, не провал
            }

            return false; // ни один слой не претендует на эту часть маской вообще
        }

        private void ResolvePart(string partName, int animatorLayer = -1, float normalizedTime = float.NegativeInfinity)
        {
            if (!TryGetWinner(partName, out var winningAlias)) return;
            if (!animations.TryGetValue(partName, out var anim)) return;
            
            if (anim.currentState != winningAlias)
                anim.Play(winningAlias, animatorLayer, normalizedTime);
        }

        private void ResolvePartCrossFade(string partName, float duration)
        {
            if (!TryGetWinner(partName, out var winningAlias)) return;
            if (!animations.TryGetValue(partName, out var anim)) return;

            anim.CrossFade(winningAlias, duration); 
        }

        // Раньше собирала "затронутые части" из cfg.parts всех слоёв — но теперь
        // композиция управляется МАСКОЙ, а не тем, что конкретно сейчас играет.
        // Часть может нуждаться в пересчёте просто потому, что она в чьей-то
        // маске (например, Override освободил её) — даже если ни у одного слоя
        // сейчас нет активного состояния с этой частью.
        private void ResolveAllTouchedParts()
        {
            EnsureLayersInitialized();
            var touched = new HashSet<string>();

            foreach (var layer in _layers)
                touched.UnionWith(layer.Mask);

            foreach (var partName in touched)
                ResolvePart(partName);
        }
        
        private AnimationStateConfig GetState(string layerName, string stateName)
        {
            if (config == null || config.layers == null)
                return null;

            AnimationLayerConfig layerCfg = null;
            for (int i = 0; i < config.layers.Count; i++)
            {
                if (config.layers[i] != null && config.layers[i].layerName == layerName)
                {
                    layerCfg = config.layers[i];
                    break;
                }
            }

            if (layerCfg == null || layerCfg.states == null)
                return null;

            for (int i = 0; i < layerCfg.states.Count; i++)
            {
                var state = layerCfg.states[i];
                if (state != null && state.stateName == stateName)
                    return state;
            }

            return null;
        }
        
        public void PlayState(string layerName, string stateName, int animatorLayer = -1, float normalizedTime = float.NegativeInfinity)
        {
            EnsureLayersInitialized();
            var state = GetState(layerName, stateName);
            if (state == null) return;

            if (!_layersByName.TryGetValue(layerName, out var targetLayer))
            {
                Debug.LogWarning($"[AnimationComponentsComposer] Слой '{layerName}' не найден в конфиге — PlayState('{stateName}') проигнорирован.");
                return;
            }

            targetLayer.CurrentStateConfig = state;
            CurrentState = stateName;
            
            foreach (var partName in targetLayer.Mask)
                ResolvePart(partName, animatorLayer, normalizedTime);

            OnAnimationStateChange?.Invoke(stateName);
        }

        public void CrossFadeState(string layerName, string stateName, float duration)
        {
            EnsureLayersInitialized();
            var state = GetState(layerName, stateName);
            if (state == null) return;

            if (!_layersByName.TryGetValue(layerName, out var targetLayer))
            {
                Debug.LogWarning($"[AnimationComponentsComposer] Слой '{layerName}' не найден в конфиге — CrossFadeState('{stateName}') проигнорирован.");
                return;
            }

            targetLayer.CurrentStateConfig = state;
            CurrentState = stateName;

            foreach (var partName in targetLayer.Mask)
                ResolvePartCrossFade(partName, duration);

            OnAnimationStateChange?.Invoke(stateName);
        }
        
        public void SetSpeed(string source, float multiplier, params string[] parts)
        {
            if (!_speedSources.TryGetValue(source, out var entry))
            {
                entry = new SpeedSource();
                _speedSources[source] = entry;
            }

            entry.Multiplier = multiplier;
            entry.Parts = parts != null && parts.Length > 0 ? parts : null;
            ApplySpeeds();
        }

        public void ClearSpeed(string source)
        {
            if (_speedSources.Remove(source))
                ApplySpeeds();
        }

        private void ApplySpeeds()
        {
            foreach (var pair in animations)
            {
                float speed = 1f;
                foreach (var entry in _speedSources.Values)
                    if (entry.Parts == null || Array.IndexOf(entry.Parts, pair.Key) >= 0)
                        speed *= entry.Multiplier;

                var animator = pair.Value.animator;
                if (animator != null && !Mathf.Approximately(animator.speed, speed))
                    pair.Value.SetAnimationSpeed(speed);
            }
        }

        private class SpeedSource
        {
            public float Multiplier = 1f;
            public string[] Parts;
        }
    }
}