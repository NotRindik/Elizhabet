using System;
using Controllers;
using States;
using UnityEngine;

namespace Systems
{
    [System.Serializable]
    public class MeleeAttackTriggerSystem : AttackTriggerSystem
    {
        [SerializeReference, SubclassSelector]
        public IAttackTriggerPolicy policy = new ComboAttackPolicy();

        [NonSerialized] public MeleeWeaponSystem WeaponSystem;
        public MeleeComponent MeleeComponent;
        [NonSerialized] public LungeAttackSystem LungeAttackSystem;
        public SpriteFlipSystem flipSystem;
        
        private OnDemandAimSystem _aim;
        private GroundingComponent groundingComponent;

        private bool isAttacking;
        private float _bufferedUntil = -1f;

        private InputState state;
        
        

        protected override void OnEquip()
        {
            WeaponSystem = owner.GetControllerSystem<MeleeWeaponSystem>();
            MeleeComponent = owner.GetControllerComponent<MeleeComponent>();
            groundingComponent = itemComponent._currentOwner.GetControllerComponent<GroundingComponent>();
            _aim = owner.GetControllerSystem<OnDemandAimSystem>();
            LungeAttackSystem = owner.GetControllerSystem<LungeAttackSystem>();
            flipSystem = itemComponent._currentOwner.GetControllerSystem<SpriteFlipSystem>();

            animSystem.OnAnimEnd += HandleAttackEnd;
            animSystem.OnDamageWindowStart += WindowBegin;
            animSystem.OnDamageWindowEnd += WindowEnd;
            animSystem.OnSwing += WeaponSystem.Sweep;
            
            item.itemComponent.DestroyCondition = () => MeleeComponent.IsDamageState == false;
            state = inputComponent.input.GetState();
            state.Attack.started += OnAttackTriggered;

            attackComponent.AttackForceStopped += ForceStopped;
        }

        bool IsAttacking() => !isAttacking;

        private void PlaySwing()
        {
            string key = MeleeComponent.isFinisherSwing && owner.GetControllerComponent<EntitySoundsComponent>()?.Has(EntitySoundKeys.SwingFinisher) == true
                ? EntitySoundKeys.SwingFinisher
                : EntitySoundKeys.Swing;
            if (!owner.PlaySound(key).IsValid)
                itemComponent._currentOwner?.PlaySound(EntitySoundKeys.Swing);
        }

        private void WindowBegin()
        {
            WeaponSystem.BeginSwing(animSystem.Path, animSystem.DamageWindow.x, animSystem.DamageWindow.y);
            PlaySwing();
            var fx = ContextManager.Instance ? ContextManager.Instance.FxForces : null;
            if (fx)
            {
                var ownerTransform = itemComponent.currentOwner.transform;
                fx.Swing(ownerTransform.position, ownerTransform.FacingSign(), MeleeComponent.isFinisherSwing);
            }
        }
        private void WindowEnd() => WeaponSystem.EndDamage();

        private void BeginDamageUnlessWindow()
        {
            if (!animSystem.HasDamageWindow)
            {
                WeaponSystem.BeginDamage();
                PlaySwing();
            }
        }

        private void OnAttackTriggered(InputContext ctx)
        {
            if (animSystem.IsAttacking)
            {
                _bufferedUntil = Time.time + animSystem.InputBufferTime;
                return;
            }

            if (!policy.CanTrigger(owner))
                    return;
            
            if (!IsDownAttack())
            {
                if (!animSystem.BeginAttack())
                    return;
            }
            else
            {
                animSystem.BeginPogoAttack();
            }

            if (LungeAttackSystem != null && !attackComponent.IsPogo)
            {
                if (!LungeAttackSystem.TryLungeAttack(target =>
                    {
                        if (itemComponent.currentOwner == null)
                            return;
                        flipSystem.SetFacing(target.x > itemComponent.currentOwner.transform.position.x ? 1 : -1);
                        flipSystem.IsActive = false;
                            
                        _aim?.StartAimToPoint(target);

                        BeginDamageUnlessWindow();

                        attackComponent.isAttackFrameThisFrame = true;
                        attackComponent.isAttackFrame = true;
                    }, HandleAttackEnd))
                {
                        

                    Vector2 mouseScreenPos = inputComponent.input.GetState().Point.ReadValue<Vector2>();

                    Vector2 mouseWorldPos = ContextManager.Instance.mainCamera.ScreenToWorldPoint(mouseScreenPos);
                        
                    Vector2 playerPos = itemComponent.currentOwner.transform.position;
                    flipSystem.SetFacing(mouseWorldPos.x >= playerPos.x ? 1 : -1);
                    flipSystem.IsActive = false;
                    var dir = mouseWorldPos - playerPos;
                    dir.x = Mathf.Abs(dir.x);
                        
                    _aim?.StartAimDirection(dir);

                    owner.StartCoroutine(std.Utilities.Invoke(BeginDamageUnlessWindow, 0.1f));

                    attackComponent.isAttackFrameThisFrame = true;
                    attackComponent.isAttackFrame = true;
                }
            }
            else
            {
                Vector2 mouseScreenPos = inputComponent.input.GetState().Point.ReadValue<Vector2>();

                Vector2 mouseWorldPos = ContextManager.Instance.mainCamera.ScreenToWorldPoint(mouseScreenPos);

                Vector2 playerBefore = itemComponent.currentOwner.transform.position;
                    
                flipSystem.SetFacing(mouseWorldPos.x >= playerBefore.x ? 1 : -1);
                
                
                _aim?.StartAimToCursor();
                
                owner.StartCoroutine(std.Utilities.Invoke(BeginDamageUnlessWindow, 0.04f));
            }
            attackComponent.SetPlayersTakeControl(true);
            fsmSystem.SetState(new AttackState(item.itemComponent.currentOwner));
        }

        public void ForceStopped()
        {
            _bufferedUntil = -1f;
            animSystem.EndAttack();
            attackComponent.SetPlayersTakeControl(false);
            WeaponSystem.EndDamage();
            _aim?.StopAim();
            flipSystem.IsActive = true;
        }
        

        public bool IsDownAttack()
        {
            Vector2 mouseScreenPos = inputComponent.input.GetState().Point.ReadValue<Vector2>();
            Camera cam = ContextManager.Instance.mainCamera;

            float playerBottomY = groundingComponent.rayOrigins[1].y;

            float playerScreenY = cam.WorldToScreenPoint(new Vector3(0f, playerBottomY, 0f)).y;

            const float playerThreshold = 0.15f;
            const float cursorThreshold = 0.08f;

            if (playerScreenY < Screen.height * playerThreshold)
                return mouseScreenPos.y < Screen.height * cursorThreshold;

            Vector3 mouseWorldPos = cam.ScreenToWorldPoint(mouseScreenPos);

            float dx = Mathf.Abs(mouseWorldPos.x - groundingComponent.rayOrigins[1].x);
            float dy = playerBottomY - mouseWorldPos.y;

            const float downThreshold = 0.1f;
            const float verticalBias = 1.2f;

            return dy > downThreshold && dy > dx * verticalBias;
        }
        
        private void HandleAttackEnd()
        {
            animSystem.EndAttack();
            WeaponSystem.EndDamage();
            _aim?.StopAim();
            attackComponent.SetPlayersTakeControl(false);
            isAttacking = false;
            flipSystem.IsActive = true;
            attackComponent.isAttackFrame = true; 
            attackComponent.isAttackAnim = false;

            if (_bufferedUntil >= Time.time)
            {
                _bufferedUntil = -1f;
                owner.StartCoroutine(TriggerNextFrame());
            }
        }

        private System.Collections.IEnumerator TriggerNextFrame()
        {
            yield return null;
            if (state != null && attackComponent != null)
                OnAttackTriggered(default);
        }

        protected override void OnUnequip()
        {
            if (isAttacking || animSystem.IsAttacking || (attackComponent != null && attackComponent.isAttackAnim))
            {
                ForceStopped();
                isAttacking = false;
                if (attackComponent != null)
                    attackComponent.isAttackAnim = false;
            }

            state.Attack.started -= OnAttackTriggered;
            state = null;
            groundingComponent = null;
            animSystem.OnAnimEnd -= HandleAttackEnd;
            animSystem.OnDamageWindowStart -= WindowBegin;
            animSystem.OnDamageWindowEnd -= WindowEnd;
            animSystem.OnSwing -= WeaponSystem.Sweep;
            attackComponent.OnAttackEnd -= HandleAttackEnd;
            attackComponent.AttackForceStopped -= ForceStopped;;
        }
    }
    
    
        [System.Serializable]
        public class OnDemandAimSystem : BaseSystem, System.IDisposable
        {
            private HandRotatorsComponent _hands;
            private AbstractEntity _player;
            private Item _item;

            private Vector2 _pointPos;
            private Action<InputContext> _pointHandler;
            private Quaternion _restRotation;
            
            private bool _isAiming;
            private float _angleOffset;
            
            private Vector2 _aimPoint;
            private Vector2 _aimDirection;
            private bool _aimAtPoint;
            private bool _aimAtCursor;
            
            public override void Initialize(AbstractEntity owner)
            {
                base.Initialize(owner);
                _item = (Item)owner;
                _item.OnTake += HandleEquip;
                _item.OnReferenceClean += OnRefClean;
                _item.OnLateUpdate += Update;
            }
            
            public override void OnUpdate()
            {
                if (_isAiming)
                    ApplyCurrentAim();
            }
            
            public void StartAimToCursor(float angleOffset = 0f)
            {
                _angleOffset = angleOffset;

                _isAiming = true;
                _aimAtPoint = false;
                _aimAtCursor = true;

                ApplyCurrentAim();
            }
            
            public void StartAimDirection(Vector2 worldDir, float angleOffset = 0f)
            {
                
                _aimDirection = worldDir;
                _angleOffset = angleOffset;

                _isAiming = true;
                _aimAtPoint = false;
                _aimAtCursor = false;

                ApplyCurrentAim();
            }
            
            public void StartAimToPoint(Vector2 point, float angleOffset = 0f)
            {
                _aimPoint = point;
                _angleOffset = angleOffset;

                _isAiming = true;
                _aimAtPoint = true;
                _aimAtCursor = false;

                ApplyCurrentAim();
            }
            
            public void StopAim()
            {
                _isAiming = false;
                _aimAtPoint = false;
                _aimAtCursor = false;

                ResetAngle();
            }
            
            private void ApplyCurrentAim()
            {
                if (_aimAtPoint)
                {
                    Vector2 dir = _aimPoint - (Vector2)_player.mono.transform.position;
                    dir.x = Mathf.Abs(dir.x);
                    ApplyAngleToDirection(dir, _angleOffset);
                }
                else if (_aimAtCursor)
                {
                    Vector3 screenPos = _pointPos;

                    Camera cam = ContextManager.Instance.mainCamera;

                    screenPos.z = Mathf.Abs(cam.transform.position.z - _player.mono.transform.position.z);

                    Vector3 worldPos = cam.ScreenToWorldPoint(screenPos);

                    Vector2 dir = worldPos - _player.mono.transform.position;
                    dir.x = Mathf.Abs(dir.x);
                    ApplyAngleToDirection(dir, _angleOffset);
                }
                else if (_isAiming)
                {
                    ApplyAngleToDirection(_aimDirection, _angleOffset);
                }
            }
                
            private void HandleEquip(AbstractEntity playerOwner)
            {
                _player = playerOwner;
                _hands = playerOwner.GetControllerComponent<HandRotatorsComponent>();
                _restRotation = _hands.RightRest;

                var point = _item.inputComponent.input.GetState().Point;
                if (point.IsValid())
                    _pointPos = point.ReadValue<Vector2>();
                _pointHandler = c => _pointPos = c.ReadValue<Vector2>();
                _item.inputComponent.input.GetState().Point.performed += _pointHandler;
            }
            

            public void ApplyAngleToDirection(Vector2 worldDir, float angleOffset = 0f)
            {
                if (_hands == null || worldDir.sqrMagnitude < 0.0001f)
                    return;

                float worldAngle = Mathf.Atan2(worldDir.y, worldDir.x) * Mathf.Rad2Deg;

                float parentZ = _hands.right.parent.eulerAngles.z;

                float localAngle = worldAngle - parentZ;
                

                _hands.right.localRotation = Quaternion.Euler(0f, 0f, localAngle + angleOffset);
            }
            
            public void ApplyAngleToPoint(Vector2 worldPoint, float angleOffset = 0f)
            {
                if (_player == null) return;
                Vector2 dir = worldPoint - (Vector2)_player.mono.transform.position;
                ApplyAngleToDirection(dir, angleOffset);
            }
            
            public void ApplyAngleToCursor(float angleOffset = 0f)
            {
                if (_hands == null)
                    return;

                Vector3 screenPos = _pointPos;
                screenPos.z = Mathf.Abs(ContextManager.Instance.mainCamera.transform.position.z);

                Vector3 worldPos = ContextManager.Instance.mainCamera.ScreenToWorldPoint(screenPos);
                Vector2 dir = worldPos - _player.mono.transform.position;

                ApplyAngleToDirection(dir, angleOffset);
            }

            public void ResetAngle()
            {
                if (_hands == null) return;
                _hands.right.localRotation = _restRotation;
            }

            public void OnRefClean()
            {
                if (_isAiming)
                    StopAim();
                if (_pointHandler != null)
                    _item.inputComponent.input.GetState().Point.performed -= _pointHandler;
            }

            public void Dispose()
            {
                _item.OnTake -= HandleEquip;
                _item.OnLateUpdate -= Update;
            }
        }
}