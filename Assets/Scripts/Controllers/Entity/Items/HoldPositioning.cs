using Controllers;
using States;
using Systems;
using UnityEngine;

public enum HoldStyle
{
    Hand,
    Shoulder,
    Reverse
}

public abstract class HoldPositioning : OneHandPositioning
{
    private const float RaiseTime = 0.16f;
    private const float SnapTime = 0.05f;

    protected AttackComponent _attack;
    protected FsmComponent _fsm;
    protected float _weight;

    public override void Initialize(AbstractEntity owner)
    {
        base.Initialize(owner);
        var holder = _itemComponent.currentOwner;
        _attack = holder.GetControllerComponent<AttackComponent>();
        _fsm = holder.GetControllerComponent<FsmComponent>();
    }

    private bool CanHold => (_attack == null || !_attack.isAttackAnim && !_attack.HandAutorative)
                            && (_fsm == null || _fsm.state is IdleState or WalkState or JumpState or JumpUpState or FallState or FallUpState or DashState);

    public override void ItemPositioning()
    {
        base.ItemPositioning();
        if (_colorPositioning == null)
            return;

        bool hold = CanHold;
        _weight = Mathf.MoveTowards(_weight, hold ? 1f : 0f, Time.deltaTime / (hold ? RaiseTime : SnapTime));
        if (_weight > 0f)
            Hold(Mathf.SmoothStep(0f, 1f, _weight));
    }

    protected abstract void Hold(float weight);

    protected void Turn(float angle, float weight)
    {
        float from = _itemOwner.transform.eulerAngles.z;
        _itemOwner.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(from, angle, weight));
    }
}

public class ReverseHoldPositioning : HoldPositioning
{
    protected override void Hold(float weight)
    {
        _itemOwner.transform.rotation *= Quaternion.Euler(0f, 0f, 180f * weight * _itemComponent.currentOwner.transform.FacingSign());
    }
}

public class ShoulderHoldPositioning : HoldPositioning
{
    private static readonly Vector2 HandOffset = new(0.27f, -0.17f);
    private static readonly Vector2 RestOffset = new(-0.05f, 0.09f);

    private HandRotatoning _arm;
    private ColorPositioningSystem _points;

    public override void Initialize(AbstractEntity owner)
    {
        base.Initialize(owner);
        var holder = _itemComponent.currentOwner;
        _points = holder.GetControllerSystem<ColorPositioningSystem>();
        var arms = holder.GetControllerComponent<HandsRotatoningComponent>();
        if (arms != null && arms.handRotatoning != null)
            arms.handRotatoning.TryGetValue(Side.Right, out _arm);
    }

    protected override void Hold(float weight)
    {
        if (!_arm || _points == null)
            return;

        float facing = _itemComponent.currentOwner.transform.FacingSign();
        Vector2 shoulder = _arm.shoulderPivot.position;
        var upper = _arm.shoulderPivot.localRotation;
        var fore = _arm.elbowPivot.localRotation;
        _arm.RotateHand(shoulder + new Vector2(HandOffset.x * facing, HandOffset.y));
        _arm.shoulderPivot.localRotation = Quaternion.Slerp(upper, _arm.shoulderPivot.localRotation, weight);
        _arm.elbowPivot.localRotation = Quaternion.Slerp(fore, _arm.elbowPivot.localRotation, weight);

        if (!_points.TryGetLocal(ColorPosNameConst.RIGHT_HAND_POS, out var hand, out var grip, out _))
            return;

        Vector2 position = hand.TransformPoint(grip);
        _itemOwner.transform.position = new Vector3(position.x, position.y, _itemOwner.transform.position.z);

        Vector2 blade = shoulder + new Vector2(RestOffset.x * facing, RestOffset.y) - position;
        Turn(Mathf.Atan2(blade.y, blade.x) * Mathf.Rad2Deg - 90f * facing, weight);
    }
}
