using UnityEngine;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// Takes a hand to the switch a character uses (the Using ability): the hand on the switch's side reaches out to it as
    /// the movement's Using Reach rises to the use, and back as it falls, so the hand is on the switch at the moment it's
    /// used, however the use is timed. It eases in on starting and out on ending.
    ///
    /// The switch comes from the character's animation state (CharacterAnimationState.usingSwitch and usePoint), found in
    /// the model's parents, as CableGripIK finds the line it holds; the hand is placed through HumanoidIK's procedural goals.
    /// </summary>
    [HumanoidIK(50)]
    [RequireComponent(typeof(HumanoidIK))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Meridian Motion/IK/Switch Reach IK")]
    public class SwitchReachIK : AbilityIK
    {
        [Tooltip("How strongly the hand is taken to the switch. 0 turns it off.")]
        [Range(0f, 1f)] public float weight = 1f;
        [Tooltip("Seconds to ease in on starting to use a switch, and out on ending.")]
        [Min(0f)] [SerializeField] private float fadeTime = 0.1f;
        [Tooltip("How far (m, at the character's authored size) short of the switch the wrist stops, toward the character, so the fingers touch it.")]
        [Min(0f)] [SerializeField] private float wristFromSwitch = 0.07f;

        private static readonly AbilityValueId ReachValue = new(Using.ReachValueName);
        // How far (m, at the authored size) to the left of the body's middle a switch can be and still be reached for
        // with the right hand: one about straight ahead is the right hand's.
        private const float SideDeadZone = 0.05f;

        // The last switch used and the hand reaching for it, kept while easing out so the hand doesn't snap.
        private Vector3 point;
        private IKLimb hand = IKLimb.RightHand;
        private float reach;

        protected override float Weight => weight;
        protected override float FadeTime => fadeTime;

        protected override void Solve(Animator animator)
        {
            if (stateSource == null || !animator.isHuman) { return; }
            CharacterAnimationState state = stateSource.AnimationState;
            Vector3 body = animator.bodyPosition;
            Vector3 facing = state.facing * Vector3.forward;
            float size = state.scale.y > 0f ? state.scale.y : 1f;
            if (state.usingSwitch)
            {
                // Which hand: the one on the switch's side of the body, chosen as it starts (the right for one about ahead).
                if (point != state.usePoint)
                {
                    Vector3 right = state.facing * Vector3.right;
                    hand = Vector3.Dot(state.usePoint - body, right) >= -SideDeadZone * size ? IKLimb.RightHand : IKLimb.LeftHand;
                }
                point = state.usePoint;
                reach = state.abilityValues != null && state.abilityValues.TryGet(ReachValue, out float r) ? Mathf.Clamp01(r) : 1f;
            }
            FadeTo(state.usingSwitch ? weight : 0f);
            float goalWeight = activeWeight * reach;
            if (goalWeight <= 0f) { return; }

            Vector3 toward = point - body;
            toward.y = 0f;
            Vector3 back = toward.sqrMagnitude > 1e-6f ? -toward.normalized : -facing;
            // World positions: HumanoidIK corrects them for a stretched model. The hand keeps the animation's turn.
            ik.SetProceduralGoal(hand, point + back * (wristFromSwitch * size), Quaternion.identity, goalWeight, 0f);
        }
    }
}
