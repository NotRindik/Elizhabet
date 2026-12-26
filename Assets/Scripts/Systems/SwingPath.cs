using UnityEngine;

namespace Systems
{
    public class SwingPath
    {
        public const int Steps = 96;
        private const string Hand = "RightPivot";

        private readonly Matrix4x4[] _hand = new Matrix4x4[Steps + 1];

        public Transform Root { get; private set; }
        public float Duration { get; private set; }

        public static SwingPath Record(AnimationComponentsComposer composer, AnimationStateConfig state, Transform root, Transform hand)
        {
            if (!TryGetHand(composer, state, out var part, out var animation))
                return null;

            var path = new SwingPath { Root = root, Duration = Length(state) };
            var animator = animation.animator;
            float current = animation.GetProgressRaw();
            for (int i = 0; i <= Steps; i++)
            {
                float time = i / (float)Steps * path.Duration / part.clip.length;
                animator.Play(part.AnimatorStateAlias, 0, Mathf.Min(time, 0.9999f));
                animator.Update(0f);
                path._hand[i] = root.worldToLocalMatrix * hand.localToWorldMatrix;
            }
            animator.Play(part.AnimatorStateAlias, 0, current);
            animator.Update(0f);
            return path;
        }

        public static float Progress(AnimationComponentsComposer composer, AnimationStateConfig state) =>
            TryGetHand(composer, state, out var part, out var animation)
                ? animation.GetProgressRaw() * part.clip.length / Length(state)
                : 0f;

        public Matrix4x4 At(int step) => Root.localToWorldMatrix * _hand[Mathf.Clamp(step, 0, Steps)];

        public Matrix4x4 Local(int step) => _hand[Mathf.Clamp(step, 0, Steps)];

        private static float Length(AnimationStateConfig state)
        {
            if (state.HasEndTime)
                return state.endTime;
            float length = 0.01f;
            foreach (var part in state.parts)
                if (part.clip)
                    length = Mathf.Max(length, part.clip.length);
            return length;
        }

        private static bool TryGetHand(AnimationComponentsComposer composer, AnimationStateConfig state, out AnimationStateConfig.PartEntry hand, out AnimationComponent animation)
        {
            hand = null;
            animation = null;
            if (!state)
                return false;
            foreach (var part in state.parts)
                if (part.partName == Hand && part.clip)
                    hand = part;
            return hand != null && composer.animations.TryGetValue(Hand, out animation) && animation.currentState == hand.AnimatorStateAlias;
        }
    }
}
