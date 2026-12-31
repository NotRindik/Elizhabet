using System;
using System.Collections.Generic;
using System.Linq;
using Systems;
using UnityEngine;
using UnityEngine.Events;

namespace Controllers
{
    using UnityEngine;

    public class MeleeWeapon : Weapon
    {
        protected MeleeComponent meleeComponent => GetControllerComponent<MeleeComponent>();
        protected AttackAnimationComponent attackAnimationComponent => GetControllerComponent<AttackAnimationComponent>();
        protected VelocityImpactComponent velocityImpactComponent => GetControllerComponent<VelocityImpactComponent>();

        protected override ItemPositioningSystem CreatePositioning() => meleeComponent.holdStyle switch
        {
            HoldStyle.Shoulder => new ShoulderHoldPositioning(),
            HoldStyle.Reverse => new ReverseHoldPositioning(),
            _ => base.CreatePositioning()
        };

        protected override IComponent[] DefaultComponents =>
            base.DefaultComponents
                .Concat(new IComponent[]
                {
                    new MeleeComponent{trail = GetComponentInChildren<TrailRenderer>(),polygonCollider = GetComponentInChildren<PolygonCollider2D>()},
                    new AttackAnimationComponent(),
                    new VelocityImpactComponent()
                })
                .ToArray();

        protected override ISystem[] DefaultSystems =>
            base.DefaultSystems
                .Concat(new ISystem[]
                {
                    new MeleeWeaponSystem(),
                    new AttackAnimationSystem(),
                    new MeleeAttackTriggerSystem(),
                    new OnDemandAimSystem(),
                    new MeleeImpactSystem(),
                    new VelocityImpactSystem()
                })
                .ToArray();
    }
    [System.Serializable]
public class MeleeComponent : IComponent
{
    public float attackSpeed;
    [Tooltip("Как оружие лежит в руке, пока им не бьют")]
    public HoldStyle holdStyle;
    public float pushbackForce => 4f;
    public float liftForce = 3f;
    public float finisherDamageMultiplier = 1.5f;
    public float finisherPushbackMultiplier = 1.8f;
    [System.NonSerialized] public bool isFinisherSwing;
    
    public bool IsDamageState;

    
    public TrailRenderer trail;
    public PolygonCollider2D polygonCollider;
    public List<Vector2> points = new List<Vector2>();
    
    public UnityEvent<HitInfo> OnFirstHit;
    
    public const float PogoHeight = 3.3f;
    public const float MinPogoHeight = 1.65f;
}
    [System.Serializable]
    public class MeleeWeaponSystem : BaseSystem, IDisposable
    {
        protected HashSet<GameObject> hitedList = new HashSet<GameObject>();
        protected WeaponComponent _weaponComponent;
        protected ItemComponent _itemComponent => owner.GetControllerComponent<ItemComponent>();
        protected MeleeComponent _meleeComponent;
        
        protected ControllersBaseFields _baseFields;

        protected List<Collider2D> hitCols = new (15);
        protected bool IsFirstHit => hitedList.Count == 0;
        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _meleeComponent = base.owner.GetControllerComponent<MeleeComponent>();
            _weaponComponent = base.owner.GetControllerComponent<WeaponComponent>();
            _baseFields = owner.GetControllerComponent<ControllersBaseFields>();

            _tip = BladeTip(_meleeComponent.trail, owner.GetComponent<SpriteRenderer>());
            _thickness = Mathf.Clamp(TrailWidth(_meleeComponent.trail) * 0.6f, 0.25f, 0.5f);
            _filter = new ContactFilter2D { useLayerMask = true, layerMask = _weaponComponent.attackLayer };
            if (_meleeComponent.trail)
                _meleeComponent.trail.enabled = false;

            owner.OnUpdate += Update;
        }

        private const float MaxTurn = 6f;
        private const float MaxShift = 0.15f;
        private const int MaxPieces = 60;

        private ContactFilter2D _filter;
        private Vector2 _tip;
        private float _thickness;
        private SwingArc _arc;
        private bool _free;
        private bool _hasLast;
        private Vector2 _lastPosition;
        private float _lastAngle;
        private int _step;
        private Vector2 _lastOwner;
        private Vector2 _contact;

        private static float TrailWidth(TrailRenderer trail) =>
            trail ? Mathf.Max(trail.startWidth, trail.endWidth) * trail.widthMultiplier : 0f;

        private static Vector2 BladeTip(TrailRenderer trail, SpriteRenderer view)
        {
            if (!trail)
                return Vector2.up;
            Vector2 middle = trail.transform.localPosition;
            float reach = middle.magnitude + TrailWidth(trail) * 0.5f;
            if (view && view.sprite)
                reach = Mathf.Min(reach, Mathf.Max(view.sprite.bounds.max.y, middle.magnitude) + 0.12f);
            return middle.normalized * reach;
        }

        public void BeginDamage()
        {
            hitedList.Clear();
            _meleeComponent.IsDamageState = true;
            _free = true;
            _hasLast = false;
            StartArc(false, 0f);
        }

        public void BeginSwing(SwingPath path, float from, float to)
        {
            BeginDamage();
            if (path == null)
                return;
            _free = false;
            _step = Mathf.CeilToInt(from * SwingPath.Steps);
            _lastOwner = _itemComponent.currentOwner.transform.position;
            StartArc(IsThrust(path, from, to), (to - from) * path.Duration / Mathf.Max(0.01f, _meleeComponent.attackSpeed) * 0.7f);
        }

        public void Sweep(SwingPath path, float to, float duration)
        {
            if (path == null || _free || !_meleeComponent.IsDamageState)
                return;

            var holder = _itemComponent.currentOwner;
            var hands = holder.GetControllerSystem<ColorPositioningSystem>();
            if (hands == null || !hands.TryGetLocal(ColorPosNameConst.RIGHT_HAND_POS, out _, out var grip, out var direction))
            {
                _free = true;
                return;
            }

            float facing = holder.transform.FacingSign();
            Vector2 now = holder.transform.position;
            Vector2 moved = now - _lastOwner;
            _lastOwner = now;
            int first = _step;
            int last = Mathf.FloorToInt(to * SwingPath.Steps + 0.001f);
            for (; _step <= last && _meleeComponent.IsDamageState; _step++)
            {
                var hand = path.At(_step);
                if (!((Item)owner).itemPositioningSystem.TryPose(hand.MultiplyPoint3x4(grip), hand.MultiplyVector(direction), facing, out var pose))
                {
                    _free = true;
                    return;
                }
                Vector2 lag = moved * ((last - _step) / (last - first + 1f));
                Cut(pose, (to - _step / (float)SwingPath.Steps) * duration, lag);
            }
        }

        public void EndDamage()
        {
            _meleeComponent.IsDamageState = false;
            _free = false;
        }

        public override void OnUpdate()
        {
            if (!_meleeComponent.IsDamageState || !_free)
                return;

            Vector2 position = transform.position;
            float angle = transform.eulerAngles.z;
            if (!_hasLast)
            {
                _hasLast = true;
                _lastPosition = position;
                _lastAngle = angle;
            }

            float turn = Mathf.DeltaAngle(_lastAngle, angle);
            int pieces = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(Mathf.Abs(turn) / MaxTurn, Vector2.Distance(position, _lastPosition) / MaxShift)), 1, MaxPieces);
            for (int i = 1; i <= pieces && _meleeComponent.IsDamageState; i++)
            {
                float t = i / (float)pieces;
                var pose = Matrix4x4.TRS(Vector2.Lerp(_lastPosition, position, t), Quaternion.Euler(0f, 0f, _lastAngle + turn * t), transform.lossyScale);
                Cut(pose, (1f - t) * Time.deltaTime, Vector2.zero);
            }
            _lastPosition = position;
            _lastAngle = angle;
        }

        private void StartArc(bool thrust, float swingLife)
        {
            if (!_arc)
                _arc = SwingArc.Create(19);
            var trail = _meleeComponent.trail;
            var holder = _itemComponent.currentOwner;
            float life = trail ? Mathf.Clamp(trail.time, 0.14f, 0.3f) : 0.16f;
            life = Mathf.Max(life, Mathf.Min(swingLife, 0.6f));
            _arc.Begin(holder ? holder.transform : null, trail ? trail.startColor : Color.white, life, thrust);
        }

        private bool IsThrust(SwingPath path, float from, float to)
        {
            float turn = 0f;
            int last = Mathf.FloorToInt(to * SwingPath.Steps);
            for (int i = Mathf.CeilToInt(from * SwingPath.Steps) + 1; i <= last; i++)
                turn += Mathf.Abs(Vector2.SignedAngle(path.Local(i - 1).GetColumn(0), path.Local(i).GetColumn(0)));
            return turn < 40f;
        }

        private void Cut(in Matrix4x4 pose, float age, Vector2 lag)
        {
            Vector2 grip = pose.GetColumn(3);
            Vector2 tip = pose.MultiplyPoint3x4(_tip);
            _arc.Add(Vector2.Lerp(grip, tip, 0.5f), tip, age);

            grip -= lag;
            tip -= lag;
            Vector2 blade = tip - grip;
            float length = blade.magnitude;
            _contact = Vector2.Lerp(grip, tip, 0.7f);
            Physics2D.OverlapCapsule((grip + tip) * 0.5f, new Vector2(_thickness, length + _thickness), CapsuleDirection2D.Vertical,
                Vector2.SignedAngle(Vector2.up, blade), _filter, hitCols);
            HitsDealer(hitCols, hitCols.Count);

            Vector2 right = pose.GetColumn(0);
            float angle = Mathf.Atan2(right.y, right.x) * Mathf.Rad2Deg;
            foreach (var part in _baseFields.collider)
            {
                part.Overlap(grip, angle, _filter, hitCols);
                HitsDealer(hitCols, hitCols.Count);
            }
        }

        private void HitsDealer(List<Collider2D> hits, int hitCount)    
        {
            for (int j = 0; j < hitCount; j++)
            {
                if (hits[j].TryGetComponent(out AbstractEntity controller))
                {
                    if (!hitedList.Contains(controller.mono.gameObject))
                    {
                         DealDamage(controller, hits[j]);
                    }
                }
            }
        }

        protected virtual void DealDamage(AbstractEntity target, Collider2D col) 
        {
            Vector2 hitDir = (target.mono.transform.position - transform.position).normalized;
            Vector2 hitPoint = col.ClosestPoint(_contact);

            var hs = target.GetControllerSystem<HealthSystem>();
            
            if(hs is { IsActive: false })
                return;
            
            HitInfo hitInfo = new HitInfo() 
            {
                Attacker = _itemComponent.currentOwner == null ? owner : _itemComponent.currentOwner,
                Target = target,
                hitPosition = hitPoint,
                AttackVelocity = hitDir,
                WeaponType = _weaponComponent.weaponType,
            };
            
            bool finisher = _meleeComponent.isFinisherSwing;
            hitInfo.IsFinisher = finisher;

            var damage = _weaponComponent.GetFullDamage();
            if (finisher)
                damage.BaseDamage *= _meleeComponent.finisherDamageMultiplier;

            if(hs != null)
                new Damage(damage).ApplyDamage(hs, ref hitInfo);

            var targetRb = target.GetControllerComponent<ControllersBaseFields>()?.rb;
            Vector2 dir = (target.mono.transform.position - transform.position).normalized;
            float pushback = _meleeComponent.pushbackForce * (finisher ? _meleeComponent.finisherPushbackMultiplier : 1f);

            if(targetRb)
                targetRb.linearVelocity = dir * pushback
                                                  + Vector2.up * 2f;

            if (IsFirstHit)
            {
                FirstHit(hitInfo);
            }

            hitedList.Add(target.mono.gameObject);
        }

        protected virtual void FirstHit(in HitInfo hitContext)
        {
            _meleeComponent.OnFirstHit?.Invoke(hitContext);
        }

        public void Dispose()
        {
            owner.OnUpdate -= Update;
            if (_arc)
                _arc.Finish();
        }
    }
}