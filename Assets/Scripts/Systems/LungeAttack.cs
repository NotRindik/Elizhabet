using System;
using Controllers;
using UnityEngine;
using DG.Tweening;
namespace Systems
{
    [System.Serializable]
    public class LungeAttackSystem : BaseSystem
    {
        private LungeAttackComponent _lungeAttackComponent;
        private IInputProvider _inputProvider => _itemComponent._currentOwner.GetControllerSystem<IInputProvider>();
        private ItemComponent _itemComponent => owner.GetControllerComponent<ItemComponent>();
        private Ease ease = Ease.OutCubic;
        private Tween _lungeTween;
        private bool _completedNaturally;

        private Collider2D[] CollidersBuffer = new Collider2D[32];
        private ContactFilter2D filter;

        public bool IsLunging => _lungeTween != null && _lungeTween.IsActive();

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);

            _lungeAttackComponent = owner.GetControllerComponent<LungeAttackComponent>();
            filter = new()
            {
                layerMask = _lungeAttackComponent.enemyLayer,
                useLayerMask = true
            };
        }

        public bool TryLungeAttack(Action<Vector2> onArrived, Action onCancelled = null)
        {
            var ownerRb = _itemComponent._currentOwner.GetControllerComponent<ControllersBaseFields>().rb;
            if (ownerRb != null && ownerRb.bodyType != RigidbodyType2D.Dynamic)
                return false;

            if (!TryFindTarget(out Vector2 lungeTarget, out Vector2 aimTarget))
                return false;

            LungeTo(lungeTarget, aimTarget, onArrived, onCancelled);
            return true;
        }

        private Rigidbody2D _playerRb;
        private Collider2D _playerBody;
        private AttackComponent _ownerAttack;
        private RigidbodyType2D _rbTypeBeforeLunge;

        public void LungeTo(in Vector2 lungeTarget, Vector2 aimTarget, Action<Vector2> onArrived, Action onCancelled = null)
        {
            CancelLunge();

            var player = _itemComponent._currentOwner;
            _playerRb = player.GetControllerComponent<ControllersBaseFields>().rb;
            player.PlaySound(EntitySoundKeys.Lunge);

            _playerBody = player.GetControllerComponent<ControllersBaseFields>().collider[0];

            Vector2 start = player.transform.position;
            Vector2 targetPosition = lungeTarget;
            var walls = BodySweep.Solid(_lungeAttackComponent.wallLayer);

            Vector2 direction = (targetPosition - start).normalized;
            if (direction.sqrMagnitude < 0.0001f)
                direction = Vector2.right;

            float distance = Vector2.Distance(start, targetPosition);

            if(distance <= _lungeAttackComponent.stopDistance)
            {
                onArrived?.Invoke(aimTarget);
                return;
            }

            targetPosition -= direction * _lungeAttackComponent.stopDistance;

            if (_playerRb != null)
            {
                _rbTypeBeforeLunge = _playerRb.bodyType;
                _playerRb.bodyType = RigidbodyType2D.Kinematic;
                _playerRb.linearVelocity = Vector2.zero;
            }

            _completedNaturally = false;
            _virtualT = 0f;
            _ownerAttack = player.GetControllerComponent<AttackComponent>();
            _ownerAttack?.SetLunging(true);

            _lungeTween = DOTween.To(
                    () => _virtualT,
                    x => _virtualT = x,
                    1f,
                    _lungeAttackComponent.duration
                )
                .SetEase(ease)
                .SetUpdate(UpdateType.Fixed)
                .OnUpdate(() =>
                    {
                        Vector2 position = Vector2.Lerp(start, targetPosition, _virtualT);
                        Vector2 current = _playerRb.position;
                        _playerRb.MovePosition(BodySweep.Slide(_playerBody, current, position - current, walls));
                    }
                )
                .OnComplete(() =>
                    {
                        _completedNaturally = true;
                        RestoreRigidbody();
                        onArrived?.Invoke(aimTarget);
                    }
                )
                .OnKill(() =>
                    {
                        _lungeTween = null;
                        RestoreRigidbody();
                        _ownerAttack?.SetLunging(false);
                        _ownerAttack = null;

                        if (!_completedNaturally)
                            onCancelled?.Invoke();
                    }
                );
        }

        private float _virtualT;

        private void RestoreRigidbody()
        {
            if (_playerRb == null) return;
            _playerRb.bodyType = _rbTypeBeforeLunge;
            _playerRb = null;
        }

        public void CancelLunge()
        {
            if (_lungeTween != null && _lungeTween.IsActive())
                _lungeTween.Kill(false);
        }

        private bool TryFindTarget(out Vector2 lungeTarget, out Vector2 aimTarget)
        {
            lungeTarget = default;
            aimTarget = default;

            Vector2 origin = _itemComponent._currentOwner.transform.position;
            var hits = Physics2D.OverlapCircle(origin, _lungeAttackComponent.searchRadius, filter, CollidersBuffer);
            if (hits == 0) return false;

            var walls = BodySweep.Solid(_lungeAttackComponent.wallLayer);

            var pointScreenPos = _inputProvider.GetState().Point.ReadValue<Vector2>();
            Vector2 pointPos = ContextManager.Instance.mainCamera.ScreenToWorldPoint(pointScreenPos);
            var aimDir = (pointPos - origin).normalized;

            var bestKind = HitTargetKind.Prop;
            var bestScore = float.MaxValue;
            var found = false;

            for (var i = 0; i < hits; i++)
            {
                var hit = CollidersBuffer[i];
                if (!hit.TryGetComponent(out AbstractEntity entity) || !HitTarget.IsAlive(entity)) continue;

                var kind = HitTarget.Kind(entity);
                if (!Allowed(kind) || (found && kind < bestKind)) continue;

                var closest = hit.ClosestPoint(origin);
                var toClosest = closest - origin;
                var dist = toClosest.magnitude;

                var facing = dist > 0.0001f ? Vector2.Dot(aimDir, toClosest / dist) : 1f;
                if (facing < 0.3f) continue;

                var score = dist * Mathf.Lerp(1.6f, 1f, facing);
                if (found && kind == bestKind && score >= bestScore) continue;
                if (Physics2D.Linecast(origin, closest, walls, _sight) > 0) continue;

                lungeTarget = closest;
                aimTarget = hit.transform.position;
                bestKind = kind;
                bestScore = score;
                found = true;
            }

            return found;
        }

        private readonly RaycastHit2D[] _sight = new RaycastHit2D[1];

        private bool Allowed(HitTargetKind kind) => kind switch
        {
            HitTargetKind.Enemy => true,
            HitTargetKind.Obstacle => _lungeAttackComponent.aimAtObstacles,
            HitTargetKind.Prop => _lungeAttackComponent.aimAtProps,
            _ => false
        };
    }

    [System.Serializable]
    public class LungeAttackComponent : IComponent
    {
        public float searchRadius = 4f;
        public float stopDistance = 1.2f;
        public float duration = 0.12f;
        public float wallBuffer = 0.15f; 
        public LayerMask enemyLayer,wallLayer;
        [Tooltip("Если врага рядом нет — доводить удар до преграды, которая мешает пройти")]
        public bool aimAtObstacles = true;
        [Tooltip("Доводить удар до мелочи: грибы, бутылки, лампы")]
        public bool aimAtProps;
        public float groundProbeHeight = 2f;
    }
}
