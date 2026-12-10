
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
        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            throwComponent = owner.GetControllerComponent<ItemThrowComponent>();
            handsRotatoningComponent = owner.GetControllerComponent<HandsRotatoningComponent>();
            attackComponent = owner.GetControllerComponent<AttackComponent>();
            composer = owner.GetControllerComponent<AnimationComponentsComposer>();
            handsRotatoningSystem = owner.GetControllerSystem<HandsRotatoningSystem>();
            inventorySystem = owner.GetControllerSystem<InventorySystem>();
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
                if (!isCharged && time <= 0)
                {
                    AudioManager.instance.PlayEvent(_charged);
                    throwComponent.chargedParticle.Emit(1);
                    isCharged = true;
                }
                yield return new WaitForFixedUpdate();
            }

            _bar.Hide();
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


        public void OnDrawGizmos()
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(HandPos, 4/32f);
        }
        public void Dispose()
        {
            _bar.Hide();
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
        
        public EventSound charge,charged,@throw;
    }
}
