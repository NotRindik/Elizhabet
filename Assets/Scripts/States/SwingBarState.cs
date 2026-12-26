using Controllers;
using Systems;

namespace States
{
    public class SwingBarState : IState
    {
        private readonly SwingBarSystem _swingBar;

        public SwingBarState(EntityController entity)
        {
            _swingBar = entity.GetControllerSystem<SwingBarSystem>();
        }

        public void Enter() => _swingBar.Begin();

        public void Update() => _swingBar.Look();

        public void FixedUpdate() => _swingBar.Swing();

        public void Exit() => _swingBar.End();
    }
}
