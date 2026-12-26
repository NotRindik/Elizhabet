using System;
using Controllers;
using UnityEngine;

namespace Systems
{
    internal class StepClimbSystem : BaseSystem, IDisposable
    {
        private const float LandingStep = 0.03f;

        private StepClimbComponent _stepClimbComponent;
        private ControllersBaseFields _baseFields;
        private GroundingComponent _groundC;
        private MoveComponent moveC;
        private DashComponent dashC;
        private WallRunComponent wllRunC;
        private PlatformComponent platformC;

        private Rigidbody2D Rb => _baseFields.rb;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _stepClimbComponent = owner.GetControllerComponent<StepClimbComponent>();
            _baseFields = owner.GetControllerComponent<ControllersBaseFields>();
            _groundC = owner.GetControllerComponent<GroundingComponent>();
            moveC = owner.GetControllerComponent<MoveComponent>();
            dashC = owner.GetControllerComponent<DashComponent>();
            wllRunC = owner.GetControllerComponent<WallRunComponent>();
            platformC = owner.GetControllerComponent<PlatformComponent>();
            owner.OnFixedUpdate += Update;
        }

        public override void OnUpdate()
        {
            if (wllRunC != null && wllRunC.wallRunProcess != null)
                return;

            bool isDashing = dashC != null && dashC.isDash;
            
            bool isLanding = !_groundC.isGround && !isDashing;
            float facing = transform.FacingSign();

            bool movesForward = isDashing || (moveC != null && moveC.direction.x * facing > 0.01f);
            if (!movesForward)
                return;

            if (Rb.linearVelocity.y > 0.1f)
                return;

            if (TryStepOnPlatform(facing, isLanding ? LandingStep : _stepClimbComponent.tinyStepHeight) || isLanding || TryClimbContact(facing))
                return;

            Vector2 normal = _groundC.groundNormal;
            if (normal.y <= 0.01f)
                return;

            if (Vector2.Angle(normal, Vector2.up) > _stepClimbComponent.maxWalkableAngle)
                return;

            float distance = _stepClimbComponent.stepCheckDistance;
            float maxHeight = _stepClimbComponent.maxStepHeight;

            Vector2 groundOrigin = _groundC.origin;
            float slope = -normal.x / normal.y;
            float expectedY = groundOrigin.y + slope * distance * facing;

            Vector2 downOrigin = new Vector2(
                groundOrigin.x + facing * distance,
                expectedY + maxHeight);

            RaycastHit2D down = Physics2D.Raycast(
                downOrigin,
                Vector2.down,
                maxHeight * 2f,
                _stepClimbComponent.groundLayer);

            Debug.DrawRay(downOrigin, Vector2.down * maxHeight * 2f, Color.cyan);

            if (down.collider == null || down.fraction <= 0f)
                return;

            if (Vector2.Angle(down.normal, Vector2.up) > _stepClimbComponent.maxWalkableAngle)
                return;

            float extra = down.point.y - expectedY;

            if (extra < _stepClimbComponent.minStepHeight || extra > maxHeight)
                return;

            Vector2 offsetFromFeet = Rb.position - groundOrigin;
            Vector2 targetPosition = down.point + offsetFromFeet;

            if (targetPosition.y <= Rb.position.y)
                return;

            Rb.position = targetPosition;
        }

        private bool TryStepOnPlatform(float facing, float height)
        {
            if (platformC != null && platformC.IgnoreProcess != null)
                return false;

            var bounds = _baseFields.collider[0].bounds;
            float probe = Mathf.Abs(Rb.linearVelocity.x) * Time.fixedDeltaTime + 0.03f;
            var origin = new Vector2(bounds.center.x + facing * (bounds.extents.x + probe), bounds.min.y + height);

            var hit = Physics2D.Raycast(origin, Vector2.down, height + 0.002f, _groundC.groundLayer);
            if (!hit || hit.fraction <= 0f || hit.normal.y < 0.7f || !hit.collider.TryGetComponent<PlatformEffector2D>(out _))
                return false;

            Rb.position += Vector2.up * (hit.point.y - bounds.min.y + 0.012f);
            Rb.linearVelocityY = Mathf.Max(0f, Rb.linearVelocityY);
            return true;
        }

        private bool TryClimbContact(float facing)
        {
            var body = _baseFields.collider[0];
            var filter = BodySweep.Solid(_groundC.groundLayer | _stepClimbComponent.groundLayer);
            Vector2 position = Rb.position;
            Vector2 ahead = Vector2.right * facing;
            float probe = Mathf.Abs(Rb.linearVelocity.x) * Time.fixedDeltaTime + 0.03f;

            if (!BodySweep.Cast(body, position, ahead, probe, filter, out var wall) || Mathf.Abs(wall.normal.x) < 0.7f)
                return false;

            bool ground = (_stepClimbComponent.groundLayer.value & (1 << wall.collider.gameObject.layer)) != 0;
            float limit = ground ? _stepClimbComponent.maxStepHeight : _stepClimbComponent.tinyStepHeight;
            float lift = limit + 0.02f;

            if (BodySweep.Cast(body, position, Vector2.up, lift, filter, out _))
                return false;

            Vector2 raised = position + Vector2.up * lift;
            if (BodySweep.Cast(body, raised, ahead, probe, filter, out _))
                return false;

            if (!BodySweep.Cast(body, raised + ahead * probe, Vector2.down, lift + 0.02f, filter, out var top))
                return false;

            if (Vector2.Angle(top.normal, Vector2.up) > _stepClimbComponent.maxWalkableAngle)
                return false;

            float height = Mathf.Max(0f, lift - top.distance);
            Rb.position = position + Vector2.up * (height + 0.012f);
            return true;
        }

        public void Dispose()
        {
            owner.OnFixedUpdate -= Update;
        }
    }

    [System.Serializable]
    public class StepClimbComponent : IComponent
    {
        public float maxStepHeight = 0.3f;
        public float minStepHeight = 0.03f;
        [Tooltip("Высота стыка между предметами, через который Элиза просто перешагивает")]
        public float tinyStepHeight = 0.1f;
        public float stepCheckDistance = 0.4f;
        public float maxWalkableAngle = 50f;
        public float hightOffset;
        public LayerMask groundLayer;
    }
}