using Controllers;
using States;
using Systems;
using UnityEngine;

public class TakeHitState : BasicState, IState
{
    public AnimationComponentsComposer anim;
    public SpriteFlipSystem sfs;
    public AttackSystem AttkSys;
    private MoveComponent _move;
    private ControllersBaseFields _baseFields;
        
    public TakeHitState(AbstractEntity entity) : base(entity)
    {
        anim = entity.GetControllerComponent<AnimationComponentsComposer>();
        sfs = entity.GetControllerSystem<SpriteFlipSystem>();
        AttkSys = entity.GetControllerSystem<AttackSystem>();
        _move = entity.GetControllerComponent<MoveComponent>();
        _baseFields = entity.GetControllerComponent<ControllersBaseFields>();
    }
    
    public override void Enter()
    {
        AttkSys.ForceStopAttack();
        anim.Tick();
        sfs.IsActive = false;
    }
    
    public void FixedUpdate()
    {
        if (_move.direction.x == 0f)
            return;
        var rb = _baseFields.rb;
        rb.linearVelocityX = Mathf.MoveTowards(rb.linearVelocityX, 0f, Mathf.Abs(_move.frictionAmount) * TimeManager.FixedStepScale);
    }

    public override void Exit()
    {
        sfs.IsActive = true;
        anim.Tick();
    }
}
