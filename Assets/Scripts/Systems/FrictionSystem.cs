using Controllers;
using UnityEngine;

namespace Systems
{
    public class FrictionSystem : BaseSystem
    {
        private MoveComponent _moveComponent;

        protected EntityController entity;
        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            entity = (EntityController)base.owner;
            _moveComponent = base.owner.GetControllerComponent<MoveComponent>();
            entity.OnFixedUpdate += Update;
        }
        public override void OnUpdate()
        {
            base.OnUpdate();
            Friction();
        }

        void Friction()
        {
            if (Mathf.Abs(_moveComponent.direction.x) == 0)
            {
                float amount = Mathf.Min(Mathf.Abs(entity.baseFields.rb.linearVelocityX), Mathf.Abs(_moveComponent.frictionAmount) * TimeManager.FixedStepScale);

                amount *= Mathf.Sign(entity.baseFields.rb.linearVelocityX);
                entity.baseFields.rb.AddForce(Vector2.right * -amount, ForceMode2D.Impulse);
            }
        }
    }
}