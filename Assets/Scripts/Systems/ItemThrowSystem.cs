
using Controllers;
using System;
using System.Collections;
using Unity.VisualScripting;
using UnityEngine;

namespace Systems
{
    internal class ItemThrowSystem : BaseSystem, IDisposable
    {

        private Coroutine chargingProcess;
        private ItemThrowComponent throwComponent;
        private AnimationComponentsComposer composer;
        private HandsRotatoningSystem handsRotatoningSystem;
        private HandsRotatoningComponent handsRotatoningComponent;
        private InventorySystem inventorySystem;
        private AttackComponent attackComponent;
        private IInputProvider inputProvider;
        private Action<InputContext> pointHandler;
        private Vector2 pointPos;
        private float time { get => throwComponent.chargingTime; set => throwComponent.chargingTime = value; }

        private EventSoundInstance _charge,_charged,_throw;
        private readonly WorldProgressBar _bar = new();
        private ThrowTrajectoryPreview _preview;
        private InventoryComponent _inventory;
        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            throwComponent = owner.GetControllerComponent<ItemThrowComponent>();
            handsRotatoningComponent = owner.GetControllerComponent<HandsRotatoningComponent>();
            attackComponent = owner.GetControllerComponent<AttackComponent>();
            composer = owner.GetControllerComponent<AnimationComponentsComposer>();
            handsRotatoningSystem = owner.GetControllerSystem<HandsRotatoningSystem>();
            inventorySystem = owner.GetControllerSystem<InventorySystem>();
            _inventory = owner.GetControllerComponent<InventoryComponent>();
            _preview = new ThrowTrajectoryPreview(throwComponent);
            inputProvider = owner.GetControllerSystem<IInputProvider>();
            pointHandler = c => pointPos = c.ReadValue<Vector2>();
            owner.OnGizmosUpdate += OnDrawGizmos;
            inputProvider.GetState().Point.performed += pointHandler;
            
            _charge = new EventSoundInstance(throwComponent.charge);
            _throw = new EventSoundInstance(throwComponent.@throw);
            _charged = new EventSoundInstance(throwComponent.charged);
        }

        public override void OnUpdate()
        {
            base.OnUpdate();

            BeginCharge();
        }
        
        public void BeginCharge()
        {
            if (throwComponent.isThrowing) return;

            if (chargingProcess != null)
            {
                mono.StopCoroutine(chargingProcess);
                chargingProcess = null;
            }
            chargingProcess = mono.StartCoroutine(ChargingProcess());
        }

        public void Throw()
        {
            if (throwComponent.isThrowing) return;
            throwComponent.isThrowing = true;
            mono.StartCoroutine(ThrowProcess());
        }

        public IEnumerator ThrowProcess()
        {
            if (chargingProcess != null) 
                mono.StopCoroutine(chargingProcess);
            
            throwComponent.isCharging = false;
            _bar.Hide();
            _preview.Hide();

            float power = throwComponent.timeToMax - time;
            time = throwComponent.throwTime;
            startPos = handsRotatoningComponent.handRotatoning[Side.Right].transform.position;
            bool thrown = false;
            while (time > 0)
            {
                time -= Time.deltaTime;
                var t = time / (throwComponent.throwTime);
                CalculateThrowHandPos(t);

                if (!thrown && t <= 0.7f)
                {
                    thrown = true;
                    Vector3 worldPos = Camera.main.ScreenToWorldPoint(pointPos);
                    Vector2 origin = handsRotatoningComponent.handRotatoning[Side.Right].transform.position;
                    Vector2 toTarget = (Vector2)worldPos - origin;
                    AudioManager.instance.PlayEvent(_throw);
                    inventorySystem.ThrowItem(toTarget, power, throwComponent.power, throwComponent.torque);
                }
                yield return null;
            }

            yield return null;
            chargingProcess = null;
            
            if (!attackComponent.isAttackAnim)
            {
                composer.animations["RightPivot"].animator.enabled = true;
                composer.ReleaseControl("RightPivot");
            }
            
            throwComponent.isThrowing = false;
        }

        public IEnumerator ChargingProcess()
        {
            throwComponent.isCharging = true;
            throwComponent.isThrowing = false;
            time = throwComponent.timeToMax;
            composer.animations["RightPivot"].animator.enabled = false;
            composer.TakeControl("RightPivot");
            startPos = handsRotatoningComponent.handRotatoning[Side.Right].transform.position;
            AudioManager.instance.PlayEvent(_charge);
            _bar.Show(handsRotatoningComponent.handRotatoning[Side.Right].handTip, throwComponent.barOffset);
            bool isCharged = false;
            while (throwComponent.isCharging)
            {
                time -= Time.fixedDeltaTime;
                var t = time/ throwComponent.timeToMax;
                CalculateChargeHandPos(t);
                _bar.Set(1f - t);
                UpdatePreview(throwComponent.timeToMax - time);
                if (!isCharged && time <= 0)
                {
                    AudioManager.instance.PlayEvent(_charged);
                    throwComponent.chargedParticle.Emit(1);
                    isCharged = true;
                }
                yield return new WaitForFixedUpdate();
            }

            _bar.Hide();
            _preview.Hide();
            yield return null;
            
            if (!attackComponent.isAttackAnim)
            {
                composer.animations["RightPivot"].animator.enabled = true;
                composer.ReleaseControl("RightPivot");
            }

            chargingProcess = null;
        }
        Vector2 HandPos;
        Vector2 startPos;
        private void CalculateChargeHandPos(float t)
        {
            Vector3 worldPos = Camera.main.ScreenToWorldPoint(pointPos);
            worldPos.z = 0;

            Vector2 toCursor = (worldPos - transform.position).normalized;
            Vector2 opposite = -toCursor;
            Vector2 targetPos = (Vector2)transform.position + opposite + throwComponent.offset;

            HandPos = Vector2.Lerp(targetPos, startPos, t);

            handsRotatoningSystem?.RotateHand(Side.Right, HandPos);
        }
        private void CalculateThrowHandPos(float t)
        {
            Vector3 worldPos = Camera.main.ScreenToWorldPoint(pointPos);
            worldPos.z = 0;

            Vector2 toCursor = (worldPos - transform.position).normalized;
            Vector2 targetPos = (Vector2)transform.position + toCursor + throwComponent.offset;

            HandPos = Vector2.Lerp(targetPos, startPos, t);

            handsRotatoningSystem?.RotateHand(Side.Right, HandPos);
        }


        private void UpdatePreview(float power)
        {
            var item = _inventory != null ? _inventory.ActiveItem : null;
            if (!item || !(throwComponent.previewWithMouse || InputDevices.UsingGamepad))
            {
                _preview.Hide();
                return;
            }

            var cam = Camera.main;
            if (!cam)
                return;

            Vector2 origin = handsRotatoningComponent.handRotatoning[Side.Right].transform.position;
            Vector2 target = cam.ScreenToWorldPoint(pointPos);
            _preview.Show(item, origin, (target - origin) * (throwComponent.power * power));
        }

        public void OnDrawGizmos()
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(HandPos, 4/32f);
        }
        public void Dispose()
        {
            _bar.Hide();
            _preview?.Destroy();
            inputProvider.GetState().Point.performed -= pointHandler;
            owner.OnGizmosUpdate -= OnDrawGizmos;
        }
    }


    [System.Serializable] 
    public class ItemThrowComponent : IComponent
    {
        public float timeToMax,power,torque,throwTime,chargingTime;
        public ParticleSystem chargedParticle;
        public bool isCharging;
        public bool isThrowing;
        public Vector2 offset = new Vector2(0.1f, 0.7f);
        public Vector3 barOffset = new Vector3(0f, 0.25f, 0f);

        [Header("Trajectory preview")]
        public bool previewWithMouse;
        public Material previewMaterial;
        public Color previewColor = new Color(1f, 1f, 1f, 0.6f);
        public float previewWidth = 0.04f;
        public float previewMaxTime = 1.5f;
        public int previewSteps = 45;
        public float previewMarkerRadius = 0.15f;
        public string previewSortingLayer = "Default";
        public int previewSortingOrder = 50;
        
        public EventSound charge,charged,@throw;
    }
}

namespace Systems
{
    internal class ThrowTrajectoryPreview
    {
        private const int MarkerSegments = 16;

        private readonly ItemThrowComponent _settings;
        private readonly Vector3[] _points;
        private readonly Vector3[] _marker = new Vector3[MarkerSegments + 1];
        private readonly RaycastHit2D[] _hits = new RaycastHit2D[8];
        private GameObject _root;
        private LineRenderer _line;
        private LineRenderer _circle;

        public ThrowTrajectoryPreview(ItemThrowComponent settings)
        {
            _settings = settings;
            _points = new Vector3[Mathf.Max(2, settings.previewSteps + 1)];
        }

        public void Show(Item item, Vector2 origin, Vector2 impulse)
        {
            var rb = item.GetComponent<Rigidbody2D>();
            if (!rb)
            {
                Hide();
                return;
            }

            float mass = rb.mass > 0f ? rb.mass : 1f;
            ShowVelocity(rb, origin, impulse / mass, 0f);
        }

        public void ShowVelocity(Rigidbody2D rb, Vector2 origin, Vector2 velocity, float radius)
        {
            if (!rb)
            {
                Hide();
                return;
            }

            Ensure();

            Vector2 gravity = Physics2D.gravity * rb.gravityScale;
            float damping = rb.linearDamping;
            int mask = Physics2D.GetLayerCollisionMask(rb.gameObject.layer) & ~LayerMask.GetMask("Player");
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(mask);

            int steps = _points.Length - 1;
            float dt = _settings.previewMaxTime / steps;
            Vector2 pos = origin;
            _points[0] = pos;
            int count = 1;
            bool landed = false;

            for (int i = 0; i < steps; i++)
            {
                velocity += gravity * dt;
                velocity *= 1f / (1f + dt * damping);
                Vector2 next = pos + velocity * dt;
                Vector2 delta = next - pos;
                float dist = delta.magnitude;
                if (dist > 0f && TryHit(rb, pos, delta / dist, dist, radius, filter, out var hit))
                {
                    pos = radius > 0f ? hit.centroid : hit.point;
                    _points[count++] = pos;
                    landed = true;
                    break;
                }
                pos = next;
                _points[count++] = pos;
            }

            _line.positionCount = count;
            _line.SetPositions(_points);
            _line.enabled = true;

            _circle.enabled = landed;
            if (landed)
            {
                float r = _settings.previewMarkerRadius;
                for (int i = 0; i <= MarkerSegments; i++)
                {
                    float a = i * Mathf.PI * 2f / MarkerSegments;
                    _marker[i] = pos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                }
                _circle.positionCount = _marker.Length;
                _circle.SetPositions(_marker);
            }
        }

        private bool TryHit(Rigidbody2D self, Vector2 from, Vector2 dir, float dist, float radius, ContactFilter2D filter, out RaycastHit2D hit)
        {
            int n = radius > 0f
                ? Physics2D.CircleCast(from, radius, dir, filter, _hits, dist)
                : Physics2D.Raycast(from, dir, filter, _hits, dist);
            for (int i = 0; i < n; i++)
            {
                if (_hits[i].rigidbody == self || _hits[i].collider.attachedRigidbody == self)
                    continue;
                hit = _hits[i];
                return true;
            }
            hit = default;
            return false;
        }

        public void Hide()
        {
            if (_line) _line.enabled = false;
            if (_circle) _circle.enabled = false;
        }

        public void Destroy()
        {
            if (_root) UnityEngine.Object.Destroy(_root);
        }

        private void Ensure()
        {
            if (_root)
                return;

            _root = new GameObject("ThrowTrajectoryPreview");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            var material = _settings.previewMaterial ? _settings.previewMaterial : new Material(Shader.Find("Sprites/Default"));
            _line = Create("Arc", material);
            _line.textureMode = LineTextureMode.Tile;
            _circle = Create("Landing", material);
            _circle.loop = true;
        }

        private LineRenderer Create(string name, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.sharedMaterial = material;
            lr.startColor = lr.endColor = _settings.previewColor;
            lr.widthMultiplier = _settings.previewWidth;
            lr.numCapVertices = 2;
            lr.sortingLayerName = _settings.previewSortingLayer;
            lr.sortingOrder = _settings.previewSortingOrder;
            lr.enabled = false;
            return lr;
        }
    }
}
