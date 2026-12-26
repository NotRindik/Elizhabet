using System;
using System.Collections;
using System.Linq;
using Controllers;
using DG.Tweening;
using States;
using UnityEngine;

namespace Systems
{
    public class LedgeClimbSystem : BaseSystem, IStopCoroutineSafely, IDisposable
{
        private ColorPositioningComponent _colorPositioning;
        private WallEdgeClimbComponent _edgeClimbComponent;
        private MoveComponent _moveComponent;
        private AnimationComponentsComposer _animationComponent;
        private GroundingComponent _groundingComponent;
        private FSMSystem _fsm;
        private FsmComponent _fsmComponent;
        private Action<InputContext> jumpHandle;
        private ControllersBaseFields _baseFields;
        private JumpComponent jumpComponent;

        private RaycastHit2D[] _hitsCache;

        private Nullable<RaycastHit2D> _surfaceHitCache;

        private bool isSecondState;

        private Coroutine _fallOptionHandler;
        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _moveComponent = owner.GetControllerComponent<MoveComponent>();
            _animationComponent = owner.GetControllerComponent<AnimationComponentsComposer>();
            _colorPositioning = owner.GetControllerComponent<ColorPositioningComponent>();
            _edgeClimbComponent = owner.GetControllerComponent<WallEdgeClimbComponent>();
            _groundingComponent = owner.GetControllerComponent<GroundingComponent>();
            _fsmComponent = owner.GetControllerComponent<FsmComponent>();
            jumpComponent = owner.GetControllerComponent<JumpComponent>();
            _fsm = owner.GetControllerSystem<FSMSystem>();
            _baseFields = owner.GetControllerComponent<ControllersBaseFields>();
            jumpHandle = c =>
            {
                if (_edgeClimbComponent.EdgeStuckProcess != null)
                {
                    var secTemp = isSecondState;
                    StopCoroutineSafely();
                    _baseFields.rb.linearVelocityY = 0;
                    if (!secTemp)
                    {
                        float extraBoost = 1.3f; // подбери под себя
                        _baseFields.rb.linearVelocity = new Vector2(_baseFields.rb.linearVelocity.x, extraBoost);
                    }
                    _baseFields.rb.AddForce(jumpComponent.jumpDirection * jumpComponent.jumpForce, ForceMode2D.Impulse);
                }
            };
            owner.GetControllerSystem<IInputProvider>().GetState().Jump.started += jumpHandle;
            owner.OnGizmosUpdate += OnDrawGizmos;
            _hitsCache = new RaycastHit2D[_edgeClimbComponent.rayCount];
        }

        public override void OnUpdate()
        {
            if (_edgeClimbComponent.EdgeStuckProcess == null && _edgeClimbComponent.allowClimb)
                _edgeClimbComponent.EdgeStuckProcess = mono.StartCoroutine(EdgeStuckProcess());
        }

        private IEnumerator EdgeStuckProcess()
        {
            OffPhysics();
            SetDataBeforeStuck();
            StickToWall();
            owner.PlaySound(EntitySoundKeys.LedgeGrab);
            yield return WaitUntilClimbPossible();

            if (!_surfaceHitCache.HasValue)
            {
                StopCoroutineSafely();
                yield break;
            }

            yield return ClimbProcess();
        }

        private void SetDataBeforeStuck()
        {
            _edgeClimbComponent.allowClimb = false;
            jumpComponent.isJumpCuted = false;
        }

        private IEnumerator WaitUntilClimbPossible()
        {
            yield return null;
            _animationComponent.SetSpeed("LedgeClimb", 0);
            bool headClear;
            bool surfaceExist;
            int flip = (int)transform.FacingSign();
            _fallOptionHandler = mono.StartCoroutine(WaitFallOption(a => StopCoroutineSafely()));
            do
            {
                yield return null;
                headClear = CheckCeil();
                surfaceExist = CheckEdgeSurface();
            }
            while (!headClear && surfaceExist);


            mono.StopCoroutine(_fallOptionHandler);
            _animationComponent.ClearSpeed("LedgeClimb");
        }

        private IEnumerator ClimbProcess()
        {
            while (_colorPositioning.pointsGroup[ColorPosNameConst.TAZ].searchingRenderer.sprite != _edgeClimbComponent.waitSprite)
            {
                yield return null;
            }
            isSecondState = true;

            // Берём точку удара, а не центр объекта


            Vector2 hitPoint = _surfaceHitCache.Value.point;


            float offset = 0.4f; // подстрой под рост персонажа
            transform.position = new Vector2(transform.position.x, hitPoint.y + offset);


            Action<bool> afterClimb = result => 
            {
                if (result)
                    Climb();
                else
                    StopCoroutineSafely();
            };

            yield return WaitForClimbDecision(afterClimb);
        }

        private void Climb()
        {
            Vector2 hitPoint = _surfaceHitCache.Value.point;

            float offset = 0.8f;
            transform.position = new Vector2(hitPoint.x, hitPoint.y + offset);
            owner.PlaySound(EntitySoundKeys.LedgeClimb);
            StopCoroutineSafely();
        }

        private IEnumerator WaitForClimbDecision(Action<bool> onResult)
        {
            int flip = (int)transform.FacingSign();

            while (true)
            {

                var headClear = CheckCeil();

                if (headClear && _moveComponent.direction.x == flip && _surfaceHitCache.HasValue)
                {
                    yield return new WaitForSeconds(0.2f);
                    onResult?.Invoke(true);
                    yield break;
                }

                if (_moveComponent.direction.x != flip && _moveComponent.direction.x != 0)
                {
                    yield return new WaitForSeconds(0.3f);
                    onResult?.Invoke(false);
                    yield break;
                }
                yield return null;
            }
        }


        private IEnumerator WaitClimbOption(Action<bool> onResult)
        {
            int flip = (int)transform.FacingSign();

            var headClear = CheckCeil();
            var surfaceExist = CheckEdgeSurface();
            while (true)
            {
                if (headClear && _moveComponent.direction.x == flip && !surfaceExist)
                {
                    yield return new WaitForSeconds(0.2f);
                    onResult?.Invoke(true);
                }
                yield return null;
            }
        }

        private IEnumerator WaitFallOption(Action<bool> onResult)
        {
            int flip = (int)transform.FacingSign();
            while (true)
            {
                if (_moveComponent.direction.x != flip && _moveComponent.direction.x != 0)
                {
                    yield return new WaitForSeconds(0.3f);
                    onResult?.Invoke(false);
                    yield break;
                }
                yield return null;
            }
        }

        private bool CheckCeil()
        {
            Vector2 size = isSecondState ? _edgeClimbComponent.ceilCheckSizeAfter : _edgeClimbComponent.ceilCheckSize;
            var hit = Physics2D.BoxCast(_colorPositioning.pointsGroup[ColorPosNameConst.HEAD].FirstActivePoint() + Vector2.up * _edgeClimbComponent.ceilCheckRayDistance, size, 0, Vector2.up,0, _edgeClimbComponent.wallLayer);
            bool headClear = !hit.collider;
            return headClear;
        }

        public bool CheckEdgeSurface()
        {
            var point = _edgeClimbComponent.rayPoint;

            var viewDir = (Vector2)transform.right;

            var pos = (Vector2)_edgeClimbComponent.rayPoint.position + (viewDir * 0.3f);

            float capsuleRadius = 0.0625f; // ~2 пикселя
            Vector2 capsuleSize = new Vector2(capsuleRadius * 2f, capsuleRadius * 2f);

            var hit = Physics2D.CapsuleCast(
                    pos,               // центр
                    capsuleSize,                  // размер капсулы
                    CapsuleDirection2D.Vertical,  // направление "длинной оси" капсулы (тут всё равно т.к. она почти круглая)
                    0f,                           // угол поворота капсулы
                            transform.up * -1,                      // направление
                    _edgeClimbComponent.surfaceCheckDist,                     // длина "луча"
                    _edgeClimbComponent.wallLayer // слой стены
                );

            Debug.DrawRay(pos, transform.up * -1 * _edgeClimbComponent.surfaceCheckDist, hit ? Color.green : Color.yellow);
            _surfaceHitCache = hit && hit.fraction > 0f ? hit : null;
            return _surfaceHitCache.HasValue;
        }

        private void OffPhysics()
        {
            var rb = _baseFields.rb;

            rb.linearVelocity = Vector2.zero;
            rb.bodyType = RigidbodyType2D.Kinematic;
        }

        private void OnPhysics()
        {
            var rb = _baseFields.rb;

            rb.bodyType = RigidbodyType2D.Dynamic;
        }

        public void StickToWall()
        {
            RaycastHit2D nearestHit = default;
            bool found = false;
            foreach (var hit in _hitsCache)
            {
                if (hit.collider == null || found && hit.distance >= nearestHit.distance)
                    continue;
                nearestHit = hit;
                found = true;
            }
            if (!found)
                return;

            mono.transform.position =  new Vector2(nearestHit.point.x + -mono.transform.FacingSign() * 0.2f, transform.position.y);
        }


        public bool WantsGrab() => Mathf.Approximately(_moveComponent.direction.x, transform.FacingSign());

        public bool CanGrabLedge()
        {
            var point = _edgeClimbComponent.rayPoint;

            var viewDir = (Vector2)mono.transform.right;
            var downDir = (Vector2)mono.transform.up * -1;
            int rayCount = _edgeClimbComponent.rayCount;
            float distance = _edgeClimbComponent.raydistance;
            int hitCount = 0;

            // радиус сенсора
            float capsuleRadius = 0.0625f;
            Vector2 capsuleSize = new Vector2(capsuleRadius * 2f, capsuleRadius * 2f);


            for (int i = 0; i < rayCount; i++)
            {
                float t = i / (float)rayCount;
                Vector2 currDir = ((1 - t) * viewDir + t * downDir).normalized;

                var hit = Physics2D.CapsuleCast(
                    point.position,
                    capsuleSize,
                    CapsuleDirection2D.Vertical,
                    0f,
                    currDir,
                    distance,
                    _edgeClimbComponent.wallLayer
                );

                _hitsCache[i] = hit;

                // визуализация
                Debug.DrawRay(point.position, currDir * distance, hit ? Color.green : Color.red);

                if (hit.collider != null)
                {

                    if (i != 0 && i != rayCount - 1)
                        hitCount++;
                }
            }

            bool viewFree = _hitsCache[0].collider == null;
            bool downFree = _hitsCache[rayCount - 1].collider == null;

            // "доля попаданий"
            int midCount = rayCount - 2;
            float ratio = midCount > 0 ? hitCount / (float)midCount : 0f;

            // базовая проверка
            if (!(viewFree && downFree && ratio >= 0.1f))
                return false;

            return CheckEdgeSurface();
        }



        public void Dispose()
        {
            ((PlayerController)owner).input.GetState().Jump.started -= jumpHandle;
        }

        public void StopCoroutineSafely()
        {
            if(_edgeClimbComponent.EdgeStuckProcess != null) 
                mono.StopCoroutine(_edgeClimbComponent.EdgeStuckProcess);
            if(_fallOptionHandler != null)
                mono.StopCoroutine(_fallOptionHandler);

            OnPhysics();
            _animationComponent.ClearSpeed("LedgeClimb");
            _edgeClimbComponent.EdgeStuckProcess = null;
            isSecondState = false;
            _surfaceHitCache = null;
            if(_edgeClimbComponent.allowClimb == false)
                mono.StartCoroutine(Delay());
        }

        public IEnumerator Delay()
        {
            yield return new WaitForSeconds(0.1f);
            _edgeClimbComponent.allowClimb = true;
        }

        public void OnDrawGizmos()
        {
            Vector2 origin = _colorPositioning.pointsGroup[ColorPosNameConst.HEAD].FirstActivePoint();
            Vector2 size = isSecondState ? _edgeClimbComponent.ceilCheckSizeAfter : _edgeClimbComponent.ceilCheckSize;
            Vector2 direction = Vector2.up;
            float distance = _edgeClimbComponent.ceilCheckRayDistance;

            Gizmos.color = CheckCeil() ? Color.cyan : Color.green;
            Gizmos.DrawWireCube(origin + direction * distance, size);

            Gizmos.color = Color.white;
        }


    }

    [System.Serializable]
    public class WallEdgeClimbComponent : IComponent
    {
        public Coroutine EdgeStuckProcess;

        [Header("Rays Setting")]
        public Transform rayPoint;
        public int rayCount;
        public float raydistance,ceilCheckRayDistance,surfaceCheckDist;
        public Vector2 ceilCheckSize = new Vector2(0.5f, 1);
        public Vector2 ceilCheckSizeAfter = new Vector2(0.5f, 1);

        [Header("Other")]

        public bool allowClimb;

        public LayerMask wallLayer;

        public Sprite waitSprite;
    }

    [System.Serializable]
    public struct StickyHandsComponent : IComponent
    {
        public LayerMask stickyWallLayer;
        public Transform leftHandPivot, RightHandPivot;
    }


    public class StickyHandsSystem : BaseSystem
    {

        private GroundingComponent _groundingComponent;
        private StickyHandsComponent _stickyHandsComponent;
        private ColorPositioningComponent _colorPositioning;
        private readonly Collider2D[] _hits = new Collider2D[16];

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _groundingComponent = owner.GetControllerComponent<GroundingComponent>();
            _stickyHandsComponent = owner.GetControllerComponent<StickyHandsComponent>();
            _colorPositioning = owner.GetControllerComponent<ColorPositioningComponent>();
        }

        public override void OnUpdate()
        {
            StickyHands();
        }

        private static void ResetHand(Transform handPivot)
        {
            handPivot.DOKill();
            handPivot.rotation = Quaternion.identity;
        }

        private static void SmoothHand(Transform handPivot, float targetAngle)
        {
            handPivot.DOKill();
            float k = Mathf.Sin(Mathf.Clamp01(Time.deltaTime / 0.2f) * Mathf.PI * 0.5f);
            handPivot.rotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(handPivot.eulerAngles.z, targetAngle, k));
        }

        float RotateHandPivot(Transform handPivot, Vector2 dir, Vector2 lookDir)
        {
            // целевой угол (сдвинутый, т.к. 0° = вниз)
            float targetAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;

            // текущий угол пивота
            float currentAngle = handPivot.eulerAngles.z;

            // нормализуем углы в диапазон [-180,180]
            float delta = Mathf.DeltaAngle(currentAngle, targetAngle);

            // ограничиваем поворот так, чтобы рука не заезжала "за спину"
            // например, ±100° относительно направления взгляда
            float maxFrontAngle = 100f;

            // смотрим, совпадает ли рука с направлением взгляда
            if (lookDir.x > 0) // смотрим вправо
            {
                delta = Mathf.Clamp(delta, -maxFrontAngle, maxFrontAngle);
            }
            else // смотрим влево
            {
                delta = Mathf.Clamp(delta, -maxFrontAngle, maxFrontAngle);
            }

            return currentAngle + delta;
        }

        private bool AdjustHand(Transform handPivot, Vector2 handPos, float reachRadius, Vector2 lookDir, ref float targetAngle)
        {
            Collider2D wall = Physics2D.OverlapCircle(handPos, reachRadius, _stickyHandsComponent.stickyWallLayer);

            if (wall != null)
            {
                RaycastHit2D hit = Physics2D.Raycast(handPos, handPivot.right, 0.2f, _stickyHandsComponent.stickyWallLayer);
                if (hit.collider != null)
                {
                    // считаем две касательные
                    Vector2 tangentA = new Vector2(-hit.normal.y, hit.normal.x);
                    Vector2 tangentB = new Vector2(hit.normal.y, -hit.normal.x);

                    // выбираем касательную, совпадающую с направлением взгляда
                    Vector2 chosenTangent = Vector2.Dot(tangentA, lookDir) > Vector2.Dot(tangentB, lookDir)
                        ? tangentA
                        : tangentB;

                    targetAngle = Mathf.Atan2(chosenTangent.y, chosenTangent.x) * Mathf.Rad2Deg;
                }
                return true;
            }
            return false;
        }

        public void ReturnToNormal()
        {
            Transform leftPivot = _stickyHandsComponent.leftHandPivot;
            Transform rightPivot = _stickyHandsComponent.RightHandPivot;

            if (leftPivot.rotation == Quaternion.Euler(0, 0, 0) && rightPivot.rotation == Quaternion.Euler(0, 0, 0))
                return;

            leftPivot.DOKill();
            rightPivot.DOKill();

            leftPivot.rotation = Quaternion.Euler(0, 0, 0);
            rightPivot.rotation = Quaternion.Euler(0, 0, 0);
        }

        private void StickyHands()
        {
            Transform leftPivot = _stickyHandsComponent.leftHandPivot;
            Transform rightPivot = _stickyHandsComponent.RightHandPivot;

            // === Если на земле, руки возвращаются в нейтральное положение ===
            Collider2D collider2D = Physics2D.OverlapCircle(transform.position, 0.6f, _stickyHandsComponent.stickyWallLayer);

            Vector2 lookDir = transform.IsFacingLeft() ? Vector2.right : Vector2.left;
            float lookAngle = transform.IsFacingLeft() ? 180f : 0f;

            // === ДОПОЛНИТЕЛЬНЫЙ ФИЛЬТР (рейкасты вверх/вниз) ===
            float checkDistance = 0.6f; // длина лучей, можешь менять
            LayerMask mask = _stickyHandsComponent.stickyWallLayer;

            RaycastHit2D hitUp = Physics2D.Raycast(transform.position, Vector2.up, checkDistance, mask);
            RaycastHit2D hitDown = Physics2D.Raycast(transform.position, Vector2.down, checkDistance, mask);

            if (hitUp.collider != null || hitDown.collider != null)
            {
                // есть стена строго сверху или снизу → сбрасываем руки и выходим
                ResetHand(leftPivot);
                ResetHand(rightPivot);
                return;
            }

            // === Если на земле, тоже сброс ===
            float sectorHalfAngle = 90f;
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = mask, useTriggers = Physics2D.queriesHitTriggers };
            int count = Physics2D.OverlapCircle(transform.position, 0.6f, filter, _hits);

            Collider2D chosen = null;
            for (int i = 0; i < count; i++)
            {
                var hit = _hits[i];
                Vector2 dirToHit = ((Vector2)hit.ClosestPoint(transform.position) - (Vector2)transform.position).normalized;
                float hitAngle = Mathf.Atan2(dirToHit.y, dirToHit.x) * Mathf.Rad2Deg;
                float delta = Mathf.DeltaAngle(lookAngle, hitAngle);

                if (Mathf.Abs(delta) <= sectorHalfAngle)
                {
                    chosen = hit;
                    break;
                }
            }

            if (_groundingComponent.isGround || chosen == null)
            {
                ResetHand(leftPivot);
                ResetHand(rightPivot);
                return;
            }

            // === Получаем позиции рук ===
            Vector2 leftHandPos = _colorPositioning.pointsGroup[ColorPosNameConst.LEFT_HAND].FirstActivePoint();
            Vector2 rightHandPos = _colorPositioning.pointsGroup[ColorPosNameConst.RIGHT_HAND_POS].FirstActivePoint();

            // === Базовое направление: вверх + в сторону взгляда ===
            Vector2 targetDir = (-Vector2.up + lookDir).normalized;

            float leftAngle = RotateHandPivot(leftPivot, targetDir, lookDir);
            float rightAngle = RotateHandPivot(rightPivot, targetDir, lookDir);

            AdjustHand(leftPivot, leftHandPos, 0.1f, lookDir, ref leftAngle);
            AdjustHand(rightPivot, rightHandPos, 0.1f, lookDir, ref rightAngle);

            SmoothHand(leftPivot, leftAngle);
            SmoothHand(rightPivot, rightAngle);
        }

    }
}
