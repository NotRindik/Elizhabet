using System.Collections;
using System.Collections.Generic;
using Controllers;
using UnityEngine;

namespace Systems
{
    public class PlatformSystem: BaseSystem
    {
        private PlatformComponent _platformComponent;
        private GroundingComponent _groundingComponent;
        private ControllersBaseFields _baseFields;
        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _groundingComponent = owner.GetControllerComponent<GroundingComponent>();
            _baseFields = owner.GetControllerComponent<ControllersBaseFields>();
            _platformComponent = owner.GetControllerComponent<PlatformComponent>();
        }

        public override void OnUpdate()
        {
            base.OnUpdate();

            if (_platformComponent.IgnoreProcess != null)
                return;

            List<Collider2D> platforms = null;
            for (int i = 0; i < _groundingComponent.rayHitCounts[1]; i++)
            {
                var col = _groundingComponent.rayHits[1][i].collider;
                if (col.TryGetComponent(out PlatformEffector2D _))
                {
                    platforms ??= new List<Collider2D>();
                    if (!platforms.Contains(col))
                        platforms.Add(col);
                }
            }

            if (platforms != null)
                _platformComponent.IgnoreProcess = mono.StartCoroutine(IgnoreCollisionProcess(platforms));
        }

        private IEnumerator IgnoreCollisionProcess(List<Collider2D> platforms)
        {
            yield return new WaitForFixedUpdate();
            foreach (var col in platforms)
            foreach (var entityCol in _baseFields.collider)
            {
                Physics2D.IgnoreCollision(col,entityCol,true);   
            }
            _baseFields.rb.linearVelocity = new Vector2(_baseFields.rb.linearVelocity.x, -0.1f);
            yield return new WaitForSeconds(_platformComponent.unCollisionTime);
            foreach (var col in platforms)
            foreach (var entityCol in _baseFields.collider)
            {
                if (col)
                    Physics2D.IgnoreCollision(col,entityCol,false);   
            }
            _platformComponent.IgnoreProcess = null;
        } 
    }

    [System.Serializable]
    public class PlatformComponent : IComponent
    {
        public float unCollisionTime = 0.2f;
        [Range(0.1f, 1f)] public float dropThreshold = 0.5f;
        public Coroutine IgnoreProcess;
    }
}