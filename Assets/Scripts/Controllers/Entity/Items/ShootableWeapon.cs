using Assets.Scripts;
using System;
using System.Collections.Generic;
using System.Linq;
using Systems;
using UnityEngine;

namespace Controllers
{
    public class ShootableWeapon : Weapon
    {
        protected override IComponent[] DefaultComponents =>
            base.DefaultComponents
                .Concat(new IComponent[] { new ShootableComponent() })
                .ToArray();

        protected override ISystem[] DefaultSystems =>
            base.DefaultSystems
                .Concat(new ISystem[] { new ShootableSystem(), new ShootableAimSystem() })
                .ToArray();

        public ShootableComponent shootableComponent => GetControllerComponentDirect<ShootableComponent>();

        public override void InitAfterSpawnFromInventory(Dictionary<Type, ISaveSerialize> invComponents)
        {
            nonInitComponents.Add(typeof(ShootableComponent));
            base.InitAfterSpawnFromInventory(invComponents);
        }

        public override void Throw(Vector2 dir = default, float force = 15)
        {
            var owner = itemComponent.currentOwner;
            if (dir == default && owner != null)
                dir = transform.position - owner.mono.transform.position;
            base.Throw(dir, force);
        }
    }

    [Serializable]
    public class ShootableComponent : IComponent
    {
        public float ManaCost;
        public float Cooldown;
        public float LastShotTime;

        public Vector2 recoilOffset;
        public float currentRecoil;
        public float recoilStrength = 0.3f;
        public float recoilRecovery = 2f;
        public float projectileSpeed = 10f;
        public float selfDamage = 1f;

        public Vector2 pointPos;

        public Transform firePos, gilsapos;

        public ProjectileController projectilePrefab;
        public ProjectileComponent projectile;
        public ParticleSystem shotFireParticle, gilzaParticle, boomParticle;

        public EventSoundInstance shootEvent;
    }

    [Serializable]
    public class ShootableSystem : BaseSystem, IDisposable
    {
        private Item _item;
        private ShootableComponent _shootable;
        private WeaponComponent _weapon;
        private HealthSystem _health;
        private HealthComponent _durability;
        private ManaSystem _mana;
        private CarryComponent _carry;
        private IInputProvider _input;
        private Action<InputContext> _onAttack;
        private Action<AbstractEntity> _onTake;
        private Action _onRelease;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _item = (Item)owner;
            _shootable = owner.GetControllerComponent<ShootableComponent>();
            _weapon = owner.GetControllerComponent<WeaponComponent>();
            _health = owner.GetControllerSystem<HealthSystem>();
            _durability = owner.GetControllerComponent<HealthComponent>();

            var sound = _shootable.shootEvent;
            if (sound?.asset != null && (sound.sequence == null || sound.sequence.Length == 0))
                sound.sequence = sound.asset.clipSequence;

            _onAttack = _ => TryShoot();
            _onTake = OnTake;
            _onRelease = OnRelease;
            _item.OnTake += _onTake;
            _item.OnReferenceClean += _onRelease;
        }

        private void OnTake(AbstractEntity player)
        {
            OnRelease();
            _mana = player.GetControllerSystem<ManaSystem>();
            _carry = player.GetControllerComponent<CarryComponent>();
            _input = _item.inputComponent?.input;
            if (_input != null)
                _input.GetState().Attack.performed += _onAttack;
        }

        private void OnRelease()
        {
            if (_input != null)
                _input.GetState().Attack.performed -= _onAttack;
            _input = null;
            _mana = null;
            _carry = null;
        }

        private void TryShoot()
        {
            if (!IsActive || _mana == null || Broken || (_carry != null && _carry.IsCarrying))
                return;
            if (Time.time - _shootable.LastShotTime < _shootable.Cooldown)
                return;

            _shootable.LastShotTime = Time.time;
            _mana.UseMana(_shootable.ManaCost, Shoot);
        }

        private void Shoot()
        {
            _shootable.currentRecoil = Mathf.Min(1f, _shootable.currentRecoil + _shootable.recoilStrength);

            var instance = UnityEngine.Object.Instantiate(_shootable.projectilePrefab, _shootable.firePos.position, transform.rotation);
            instance.projectileComponent = _shootable.projectile;
            instance.weaponComponent = _weapon;
            instance.shooter = _item.itemComponent.currentOwner;

            Vector2 dir = (_shootable.firePos.position - _shootable.gilsapos.position).normalized;
            var gravity = instance.GetControllerComponent<CustomGravityComponent>();
            gravity.gravityVector = dir * _shootable.projectileSpeed;

            AudioManager.instance.PlayEvent(_shootable.shootEvent);

            if (_shootable.shotFireParticle) _shootable.shotFireParticle.Emit(10);
            if (_shootable.gilzaParticle) _shootable.gilzaParticle.Emit(1);
            if (_shootable.boomParticle) _shootable.boomParticle.Emit(1);

            _health?.TakeHit(new HitInfo { finalDmg = _shootable.selfDamage });
            if (Broken)
                _item.DestroyItem();
        }

        private bool Broken => _durability != null && _durability.currHealth <= 0;

        public void Dispose()
        {
            OnRelease();
            if (_item == null)
                return;
            _item.OnTake -= _onTake;
            _item.OnReferenceClean -= _onRelease;
        }
    }

    [Serializable]
    public class ShootableAimSystem : BaseSystem, IDisposable
    {
        private const string Hand = "RightPivot";

        private Item _item;
        private ShootableComponent _shootable;
        private HandsRotatoningSystem _hands;
        private AnimationComponentsComposer _composer;
        private SpriteFlipComponent _flip;
        private CarryComponent _carry;
        private IInputProvider _input;
        private bool _equipped;
        private bool _wasCarrying;

        private Action<InputContext> _onPoint;
        private Action<Vector3> _onFlip;
        private Action<AbstractEntity> _onTake;
        private Action _onRelease;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _item = (Item)owner;
            _shootable = owner.GetControllerComponent<ShootableComponent>();

            _onPoint = c => _shootable.pointPos = c.ReadValue<Vector2>();
            _onFlip = _ =>
            {
                if (_carry == null || !_carry.IsCarrying)
                    Aim();
            };
            _onTake = OnTake;
            _onRelease = OnRelease;
            _item.OnTake += _onTake;
            _item.OnReferenceClean += _onRelease;
            _item.OnLateUpdate += Update;
        }

        public override void OnUpdate()
        {
            if (!_equipped)
                return;
            if (_carry != null && _carry.IsCarrying)
            {
                _wasCarrying = true;
                return;
            }
            if (_wasCarrying)
            {
                _wasCarrying = false;
                TakeHand();
            }
            Aim();
        }

        private void TakeHand()
        {
            if (_composer == null || !_composer.animations.TryGetValue(Hand, out var anim))
                return;
            if (anim.animator)
                anim.animator.enabled = false;
            _composer.TakeControl(Hand);
        }

        private void OnTake(AbstractEntity player)
        {
            OnRelease();
            _hands = player.GetControllerSystem<HandsRotatoningSystem>();
            _composer = player.GetControllerComponent<AnimationComponentsComposer>();
            _carry = player.GetControllerComponent<CarryComponent>();
            _wasCarrying = _carry != null && _carry.IsCarrying;
            if (!_wasCarrying)
                TakeHand();

            _input = _item.inputComponent?.input;
            if (_input != null)
            {
                _shootable.pointPos = _input.GetState().Point.ReadValue<Vector2>();
                _input.GetState().Point.performed += _onPoint;
            }

            _flip = player.GetControllerComponent<SpriteFlipComponent>();
            if (_flip != null)
                _flip.OnFlip += _onFlip;

            _equipped = true;
        }

        private void OnRelease()
        {
            if (!_equipped)
                return;
            _equipped = false;

            if (_input != null)
                _input.GetState().Point.performed -= _onPoint;
            if (_flip != null)
                _flip.OnFlip -= _onFlip;

            if (!_wasCarrying && _composer != null && _composer.animations.TryGetValue(Hand, out var anim))
            {
                _composer.ReleaseControl(Hand);
                if (anim.animator)
                    anim.animator.enabled = true;
            }

            _input = null;
            _flip = null;
            _carry = null;
            _wasCarrying = false;
            _composer = null;
            _hands = null;
        }

        private void Aim()
        {
            var owner = _item.itemComponent.currentOwner;
            var cam = ContextManager.Instance ? ContextManager.Instance.mainCamera : null;
            if (owner == null || !cam)
                return;

            Vector3 worldPos = cam.ScreenToWorldPoint(_shootable.pointPos);
            worldPos.z = 0;

            Vector2 weaponPos = owner.mono.transform.position;
            Vector2 dir = ((Vector2)worldPos - weaponPos).normalized;
            float dist = Vector2.Distance(weaponPos, worldPos);
            float recoilFactor = Mathf.Clamp01(1f - _shootable.currentRecoil);

            _hands?.RotateHand(Side.Right, weaponPos + dir * dist * recoilFactor);
            _shootable.currentRecoil = Mathf.MoveTowards(_shootable.currentRecoil, 0f, Time.deltaTime * _shootable.recoilRecovery);
        }

        public void Dispose()
        {
            OnRelease();
            if (_item == null)
                return;
            _item.OnTake -= _onTake;
            _item.OnReferenceClean -= _onRelease;
            _item.OnLateUpdate -= Update;
        }
    }
}
