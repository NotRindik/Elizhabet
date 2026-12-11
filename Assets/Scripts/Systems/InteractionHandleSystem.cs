
using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace  Systems
{
    public class InteractionHandleSystem : BaseSystem,IDisposable
    {
        [FormerlySerializedAs("InteractionHandleComponent")] public InteractionHandleComponent InteractC;
        public IInputProvider InputProvider;
        public Action<InputContext> OnInteract;
        private ContactFilter2D _filter;

        private Collider2D _nearestCol;
        public Collider2D Nearest => _nearestCol;
        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            InteractC = owner.GetControllerComponent<InteractionHandleComponent>();
            InputProvider = base.owner.GetControllerSystem<IInputProvider>();

            OnInteract = _ => Update();

            InputProvider.GetState().Interact.performed += OnInteract;

            owner.OnUpdate += UpdateHitData;
            InteractC.hitedCols = new Collider2D[10];
            
            
            _filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = InteractC.interactMask,
                useTriggers = true
            };
        }

        public override void OnUpdate()
        {
            if (_nearestCol == null)
                return;

            var interactable = _nearestCol.GetComponent<IInteractable>();
            if (interactable != null && interactable.CanInteract(owner))
                interactable.Interact(owner);
        }

        public void UpdateHitData()
        {
            if (!IsActive)
                return;

            int len = Physics2D.OverlapCircle(
                transform.position,
                InteractC.interactionRadius,
                _filter,
                InteractC.hitedCols
            );

            if (len == 0)
            {
                if (_nearestCol != null)
                {
                    _nearestCol.TryGetComponent<OutLine>(out var oldOutline);
                    if (oldOutline != null)
                        oldOutline.Disable();
                }
                
                _nearestCol = null;
                return;
            }

            Vector2 pos = transform.position;

            Collider2D nearest = null;
            float minDist = float.MaxValue;

            for (int i = 0; i < len; i++)
            {
                var col = InteractC.hitedCols[i];

                if (!col.TryGetComponent(out IInteractable interactable))
                    continue;
                
                if (!interactable.CanInteract(owner))
                    continue;

                float dist = ((Vector2)col.transform.position - pos).sqrMagnitude;

                if (dist < minDist)
                {
                    minDist = dist;
                    nearest = col;
                }
            }

            if (nearest != _nearestCol)
            {
                if (_nearestCol != null)
                {
                    _nearestCol.TryGetComponent<OutLine>(out var oldOutline);
                    if (oldOutline) oldOutline.Disable();
                }

                _nearestCol = nearest;
                
                if (_nearestCol != null)
                {
                    _nearestCol.TryGetComponent<OutLine>(out var newOutline);
                    if (newOutline) newOutline.Enable();
                }
            }
        }
        public void Dispose()
        {
            owner.OnUpdate -= UpdateHitData;
            InputProvider.GetState().Interact.performed -= OnInteract;
        }
    }

    [System.Serializable]
    public class InteractionHandleComponent : IComponent
    {
        public float interactionRadius;
        public LayerMask interactMask;
        public Collider2D[] hitedCols;
    }
}
