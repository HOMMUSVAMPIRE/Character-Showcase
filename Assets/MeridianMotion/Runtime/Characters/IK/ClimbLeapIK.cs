using UnityEngine;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// A leap along a climbable surface or a ladder (WallClimbing's Jump with the move input), drawn: through the leap,
    /// the hands reach ahead the way it leaps (the leading hand furthest), for where they'll catch hold; at its end, as the
    /// character catches hold, the body sags back against the leap and settles, taking the stop in the arms. It reads the
    /// leap from WallClimbing's ability values ("Wall Climb Leap", "Wall Climb Catch" and the leap's way over the surface),
    /// so the movement knows nothing of it. While neither is under way, the climb's own IK (WallContactIK, LadderIK) places
    /// the hands as before: this goes after them and leaves the hands to them.
    /// </summary>
    [HumanoidIK(35)]
    [RequireComponent(typeof(HumanoidIK))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Meridian Motion/IK/Climb Leap IK")]
    public class ClimbLeapIK : AbilityIK
    {
        [Tooltip("How strongly a leap's reach and catch are drawn. 0 turns it off.")]
        [Range(0f, 1f)] public float weight = 1f;
        [Tooltip("How far (m, at the character's authored size) the leading hand reaches ahead the way it leaps, at the leap's furthest")]
        [Min(0f)] [SerializeField] private float reach = 0.4f;
        [Tooltip("How far the trailing hand reaches, as a share of the leading hand's")]
        [Range(0f, 1f)] [SerializeField] private float trailingReach = 0.5f;
        [Tooltip("How far (m, at the character's authored size) the body sags back against the leap as it catches hold, at the deepest")]
        [Min(0f)] [SerializeField] private float catchSag = 0.12f;

        private static readonly AbilityValueId LeapValue = new("Wall Climb Leap"), CatchValue = new("Wall Climb Catch"),
            LeapXValue = new("Wall Climb Leap X"), LeapYValue = new("Wall Climb Leap Y");

        /// <summary>How far the hands reach ahead now (0 to 1), before Weight.</summary>
        public float Reaching { get; private set; }
        /// <summary>How far the body sags in the catch now (0 to 1), before Weight.</summary>
        public float Sagging { get; private set; }

        protected override float Weight => weight;
        protected override float FadeTime => 0f;

        protected override void Solve(Animator animator)
        {
            Reaching = Sagging = 0f;
            if (stateSource == null || weight <= 0f) { return; }
            CharacterAnimationState state = stateSource.AnimationState;
            if (!state.wallClimbing && !state.onLadder) { return; }
            AbilityValues values = state.abilityValues;
            if (values == null) { return; }
            values.TryGet(LeapValue, out float leap);
            values.TryGet(CatchValue, out float caught);
            if (leap <= 0f && caught <= 0f) { return; }
            values.TryGet(LeapXValue, out float x);
            values.TryGet(LeapYValue, out float y);

            float size = animator.isHuman && animator.humanScale > 0f ? animator.humanScale * transform.lossyScale.y : 1f;
            // The surface's axes as the model faces it: up, and its right across the surface.
            Vector3 right = transform.right, way = (right * x + Vector3.up * y).normalized;
            if (way.sqrMagnitude < 1e-6f) { return; }

            if (leap > 0f)
            {
                // Out and back over the leap: furthest at its middle, home as it catches (sin π t).
                Reaching = Mathf.Sin(Mathf.PI * Mathf.Clamp01(leap));
                float s = Reaching * weight;
                // The hand on the side it leaps toward leads (both alike, leaping straight up or down).
                float toRight = Vector3.Dot(way, right);
                float leftShare = toRight < -0.2f ? 1f : toRight > 0.2f ? trailingReach : 1f;
                float rightShare = toRight > 0.2f ? 1f : toRight < -0.2f ? trailingReach : 1f;
                Place(animator, IKLimb.LeftHand, AvatarIKGoal.LeftHand, way * (reach * size * s * leftShare));
                Place(animator, IKLimb.RightHand, AvatarIKGoal.RightHand, way * (reach * size * s * rightShare));
            }
            else
            {
                // Caught: a sag back against the leap that settles (sin π t, under a fading envelope).
                float t = Mathf.Clamp01(caught);
                Sagging = Mathf.Sin(Mathf.PI * t) * (1f - t * 0.5f);
                animator.bodyPosition -= way * (catchSag * size * Sagging * weight);
            }
        }

        // A hand moved offset from where its pose has it (the animation's, or the climb IK's goal if it set one).
        private void Place(Animator animator, IKLimb limb, AvatarIKGoal goal, Vector3 offset)
        {
            IKLimbSettings settings = ik.GetLimb(limb);
            bool placed = settings.proceduralPositionWeight > 0f;
            Vector3 from = placed ? settings.proceduralPosition : HumanoidIKGoals.AnimatedIKGoalPosition(animator, goal);
            Quaternion rotation = placed ? settings.proceduralRotation : animator.GetIKRotation(goal);
            ik.SetProceduralGoal(limb, from + offset, rotation, 1f, placed ? settings.proceduralRotationWeight : 0f);
        }
    }
}
