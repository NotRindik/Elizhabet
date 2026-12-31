using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Systems;
using UnityEngine;
using UnityEngine.Rendering.VirtualTexturing;

public abstract class AbstractEntity : MonoBehaviour
{
    [HideInInspector] public Dictionary<Type, IComponent> Components = new Dictionary<Type, IComponent>();
    [HideInInspector] public Dictionary<Type, ISystem> Systems = new Dictionary<Type, ISystem>();

    public abstract void AddControllerComponent<T>(T component) where T : IComponent;

    public abstract T GetControllerComponent<T>() where T : IComponent;


    public abstract void AddControllerSystem<T>(T system) where T : ISystem;

    public abstract T GetControllerSystem<T>() where T : class, ISystem;

    public abstract bool ExistSys<T>();
    public abstract bool ExistCom<T>();

    public Action OnUpdate;   
    public Action OnFixedUpdate;
    public Action OnLateUpdate;
    public Action<Collision2D> OnCollisionEnter2DHandle;

    public Action OnGizmosUpdate;
    public void SetActiveAllSys(bool active)
    {
        foreach (var system in Systems.Values)
        {
            if (system is BaseSystem systemBase)
                systemBase.IsActive = active;
        }
    }
    public void SetSystemsActive(bool active, params Type[] systems)
    {
        foreach (var type in systems)
        {
            var sys = Systems[type];
            if (sys is BaseSystem systemBase)
                systemBase.IsActive = active;
        }
    }
    public abstract T GetControllerComponentDirect<T>();

    public event Action<string> SoundRequested;

    public EventInstance PlaySound(string key)
    {
        SoundRequested?.Invoke(key);
        var sounds = GetControllerComponent<EntitySoundsComponent>();
        return sounds != null ? sounds.Play(key, transform) : default;
    }

    public EventInstance CreateSound(string key)
    {
        var sounds = GetControllerComponent<EntitySoundsComponent>();
        return sounds != null ? sounds.Create(key, transform) : default;
    }

    public virtual void OnEnable()
    {
        SetActiveAllSys(true);
    }
    
    public virtual void OnDisable()
    {
        SetActiveAllSys(false);
    }
    public MonoBehaviour mono { get; set; }
}


namespace Controllers
{
    public abstract class Controller : AbstractEntity
    {
        [HideInInspector] public Dictionary<Type, IntPtr> ComponentsPtr = new Dictionary<Type, IntPtr>();

        [HideInInspector]public FieldInfo[] FieldInfos;
        
        protected virtual void OnValidate() { }
        protected virtual void OnDrawGizmos()
        {
            OnGizmosUpdate?.Invoke();
        }
        protected virtual void Awake()
        {
            EntitySetup();
        }

        protected virtual void EntitySetup()
        {
            mono = this;
            FieldInfos = GetAllFields(GetType()).ToArray();
            AddComponentsToList();
            AddSystemToList();
            InitSystems();
        }

        public override T GetControllerComponentDirect<T>()
        {
            Debug.LogError("DONT USE IT IN SIMPLE CONTROLLER");
            
            return Components.ContainsKey(typeof(T)) ? (T)Components[typeof(T)] : default;
        }
        
        public virtual void Update()
        {
            OnUpdate?.Invoke();
        }
        public virtual void FixedUpdate()
        {
            OnFixedUpdate?.Invoke();
        }

        public virtual void LateUpdate()
        {
            OnLateUpdate?.Invoke();
        }
        protected virtual void InitSystems()
        {
            foreach (var system in Systems)
            {
                system.Value.Initialize(this);
            }
        }
        
        protected unsafe virtual void AddComponentsToList()
        {
            foreach (FieldInfo field in FieldInfos)
            {
                if (typeof(IComponent).IsAssignableFrom(field.FieldType))
                {
                    IComponent fieldValue = (IComponent)field.GetValue(this);
                    if (fieldValue == null)
                    {
                        continue;
                    }
                    AddControllerComponent(fieldValue);

/*                    if(fieldValue.GetType().IsValueType)
                        ComponentsPtr.Add(fieldValue.GetType(), (IntPtr)field.GetValueDirect(System.TypedReference.MakeTypedReference(this,FieldInfos)).GetPointer());*/
                }
            }
        }
        
        protected virtual void AddSystemToList()
        {
            foreach (FieldInfo field in  FieldInfos)
            {
                if (typeof(ISystem).IsAssignableFrom(field.FieldType))
                {
                    ISystem fieldValue = (ISystem)field.GetValue(this);
                    if (fieldValue == null)
                    {
                        continue;
                    }
                    AddControllerSystem(fieldValue);
                }
            }
        }
        public override unsafe void AddControllerComponent<T>(T component)
        {
            Components[component.GetType()] = component;
        }

        public override T GetControllerComponent<T>()
        {
            return Components.ContainsKey(typeof(T)) ? (T)Components[typeof(T)] : default;
        }
        public unsafe T* GetControllerComponentPtr<T>() where T : unmanaged, IComponent
        {
            return ComponentsPtr.ContainsKey(typeof(T)) ? (T*)ComponentsPtr[typeof(T)] : default;
        }

        public override void AddControllerSystem<T>(T system)
        {
            Systems[system.GetType()] = system;
        }

        public void RemoveControllerSystem<T>(T val) where T : ISystem
        {
            Systems.Remove(val.GetType());
        }
        public void RemoveControllerComponent<T>(T val) where T : IComponent
        {
            Components.Remove(val.GetType());
        }

        public override T GetControllerSystem<T>()
        {
            if (Systems.TryGetValue(typeof(T), out var exactMatch))
                return exactMatch as T;
            
            foreach (var system in Systems.Values)
            {
                if (system is T match)
                    return match;
            }

            return null;
        }
        private IEnumerable<FieldInfo> GetAllFields(Type type)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            while (type != null)
            {
                if(type == typeof(Controller))
                    break;
                foreach (var field in type.GetFields(flags))
                {
                    yield return field;
                }

                type = type.BaseType;
            }
        }
        protected virtual void ReferenceClean()
        {

        }

        public virtual void OnDestroy()
        {
            foreach (var sys in Systems.Values)
            {
                if (sys is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }

            ReferenceClean();
        }

        public override bool ExistSys<T>() => Systems.ContainsKey(typeof(T));

        public override bool ExistCom<T>() => Components.ContainsKey(typeof(T));
    }
}