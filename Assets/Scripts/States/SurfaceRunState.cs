using Controllers;
using Systems;

namespace States
{
    public class SurfaceRunState : IState
    {
        private readonly SurfaceRunSystem _surfaceRun;

        public SurfaceRunState(EntityController entity)
        {
            _surfaceRun = entity.GetControllerSystem<SurfaceRunSystem>();
        }

        public void Enter() => _surfaceRun.Begin();

        public void FixedUpdate() => _surfaceRun.Run();

        public void Exit() => _surfaceRun.End();
    }
}
