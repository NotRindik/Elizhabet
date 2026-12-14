using Assets.Scripts;
using Controllers;
using Systems;
using UnityEngine;

namespace States
{
    public class SlideState : IState
    {
        private PlayerController _playerController;
        public SlideState(PlayerController playerController) => _playerController = playerController;
        public FrictionSystem FrictionSystem;
        private EventInstance slideSound;
        private DashComponent _dashComponent;

        public void Enter()
        {
            FrictionSystem = _playerController.GetControllerSystem<FrictionSystem>();
            _dashComponent = _playerController.GetControllerComponent<DashComponent>();
            FrictionSystem.IsActive = false;
            _playerController.GetControllerSystem<SlideSystem>().Update();
            if (slideSound == null || slideSound.IsDone)
                slideSound = AudioManager.instance.PlayEvent($"{FileManager.Events}Player/Slide");
        }
        public void Update()
        {
            if (slideSound != null)
            {
                float velocityX = Mathf.Abs(_playerController.baseFields.rb.linearVelocity.x);
                slideSound.SetParameter("speed", Mathf.Clamp01(velocityX), true);
            }
        }
        public void Exit()
        {
            if (slideSound != null)
            {
                slideSound.StopImmediate();
                slideSound = null;
            }
            
            FrictionSystem.IsActive = true;
        }
    }
}