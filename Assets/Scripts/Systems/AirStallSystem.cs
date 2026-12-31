using Controllers;
using UnityEngine;

namespace Systems
{
    [System.Serializable]
    public class AirStallComponent : IComponent
    {
        [Tooltip("Сколько секунд удар держит в воздухе, вместе с торможением")]
        [Min(0f)] public float holdTime = 0.25f;
        [Tooltip("За сколько секунд вертикальная скорость плавно гаснет до нуля. 0 — мгновенно")]
        [Min(0f)] public float smoothTime = 0.12f;
    }

    [System.Serializable]
    public class AirStallSystem : BaseSystem, System.IDisposable
    {
        private AirStallComponent _airStallComponent;
        private MeleeComponent _meleeComponent;
        private AttackAnimationSystem _animSystem;
        private AttackComponent _attackComponent;
        private ControllersBaseFields _ownerFields;
        private GroundingComponent _groundingComponent;
        private Item _item;

        private float _holdTimer;
        private float _smoothTimer;
        private float _startVelocity;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _item = (Item)owner;
            _airStallComponent = owner.GetControllerComponent<AirStallComponent>();
            _meleeComponent = owner.GetControllerComponent<MeleeComponent>();
            _animSystem = owner.GetControllerSystem<AttackAnimationSystem>();

            _item.OnTake += HandleEquip;
            _item.OnReferenceClean += HandleUnequip;
            _animSystem.OnDamageWindowStart += StartHold;
            _animSystem.OnDamageWindowEnd += EndHold;
            _meleeComponent.OnFirstHit.AddListener(OnFirstHit);
            owner.OnFixedUpdate += Update;
        }

        private void HandleEquip(AbstractEntity playerOwner)
        {
            _attackComponent = playerOwner.GetControllerComponent<AttackComponent>();
            _ownerFields = playerOwner.GetControllerComponent<ControllersBaseFields>();
            _groundingComponent = playerOwner.GetControllerComponent<GroundingComponent>();
        }

        private void HandleUnequip()
        {
            EndHold();
            _attackComponent = null;
            _ownerFields = null;
            _groundingComponent = null;
        }

        private void StartHold()
        {
            if (!IsActive || _ownerFields == null)
                return;

            _holdTimer = _airStallComponent.holdTime;
            _smoothTimer = 0f;
            _startVelocity = _ownerFields.rb.linearVelocityY;
        }

        private void EndHold() => _holdTimer = 0f;

        public override void OnUpdate()
        {
            if (_holdTimer <= 0f)
                return;

            _holdTimer -= Time.fixedDeltaTime;
            _smoothTimer += Time.fixedDeltaTime;
            Hold();
        }

        private void Hold()
        {
            if (!_animSystem.IsAttacking || _groundingComponent.IsReallyGrounded)
            {
                EndHold();
                return;
            }

            float progress = _airStallComponent.smoothTime > 0f ? _smoothTimer / _airStallComponent.smoothTime : 1f;
            _ownerFields.rb.linearVelocityY = Mathf.SmoothStep(_startVelocity, 0f, progress);
        }

        private void OnFirstHit(HitInfo hit)
        {
            if (_attackComponent != null && _attackComponent.IsPogo)
                EndHold();
        }

        public void Dispose()
        {
            _item.OnTake -= HandleEquip;
            _item.OnReferenceClean -= HandleUnequip;
            _animSystem.OnDamageWindowStart -= StartHold;
            _animSystem.OnDamageWindowEnd -= EndHold;
            _meleeComponent.OnFirstHit.RemoveListener(OnFirstHit);
            owner.OnFixedUpdate -= Update;
        }
    }
}
