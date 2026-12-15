using Assets.Scripts.Systems;
using Controllers;
using UnityEngine;

namespace Systems
{
    public class WallGlideSystem : BaseModificator
    {
        private ColorPositioningComponent _colorPositioningComponent;
        private WallGlideComponent _wallGlideComponent;
        private ControllersBaseFields _baseFields;
        private AnimationComponentsComposer _animation;
        public WallEdgeClimbComponent wallEdgeClimbComponent;

        private bool wasLocked;
        private EventInstance _glideSound;
        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _colorPositioningComponent = owner.GetControllerComponent<ColorPositioningComponent>();
            _wallGlideComponent = (WallGlideComponent)_modComponent.GetModBySystem(this).modComponent;
            _baseFields = owner.GetControllerComponent<ControllersBaseFields>();
            _animation = owner.GetControllerComponent<AnimationComponentsComposer>();
            wallEdgeClimbComponent = owner.GetControllerComponent<WallEdgeClimbComponent>();
            owner.OnUpdate += Update;
        }

        public override void OnUpdate()
        {
            base.OnUpdate();

            if (!CanWallGlide() || wallEdgeClimbComponent.EdgeStuckProcess != null)
            {
                wasLocked = false;
                StopGlideSound();
                _animation.SetRequest("WallGlide", false);
                return;
            }

            if (_baseFields.rb.linearVelocityY > -0.5f)
                StopGlideSound();
            else if (_glideSound.IsDone)
                _glideSound = owner.PlaySound(EntitySoundKeys.WallGlide);
            wasLocked = true;
            _animation.SetRequest("WallGlide", true);
            Vector2 vel = _baseFields.rb.linearVelocity;
            vel.y = Mathf.Max(vel.y, -2.4f);
            _baseFields.rb.linearVelocity = vel;
        }

        public override void OnDisable()
        {
            base.OnDisable();
            wasLocked = false;
            StopGlideSound();
            _animation?.SetRequest("WallGlide", false);
        }

        private void StopGlideSound()
        {
            if (!_glideSound.IsValid)
                return;
            _glideSound.Stop(0.1f);
            _glideSound = default;
        }

        public bool CanWallGlide() =>  Physics2D.Raycast(_colorPositioningComponent.pointsGroup[ColorPosNameConst.TAZ].FirstActivePoint(), transform.right, _wallGlideComponent.rayDist, _wallGlideComponent.wallLayer);

    }
    [System.Serializable]
    public struct WallGlideComponent : IComponent
    {
        public float rayDist;
        public LayerMask wallLayer;

        public WallGlideComponent(float dist, LayerMask layaer)
        {
            rayDist = dist;
            wallLayer = layaer;
        }
    }
}