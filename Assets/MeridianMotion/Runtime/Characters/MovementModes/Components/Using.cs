using System;
using System.Collections.Generic;
using MeridianMotion.Levels;
using UnityEngine;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// Using a switch (a MeridianMotion.Levels.LevelSwitch: a lever, a button): a press of Interact on the ground, in front
    /// of a switch within Using Reach, takes the character over for Using Duration. It stands where it is, turns square to
    /// the switch's front, and at Use Moment uses it (LevelSwitch.Use, raising SwitchUsed), then lets go. Of several switches in
    /// reach, the nearest (two as near chosen by StableOrder). Made with New Ability, as its first real test
    /// (ReferenceAssets/OpenTasks.md, category W).
    /// </summary>
    [Serializable]
    public class Using : MovementComponent
    {
        [Tooltip("How long (s) using a switch takes, at the character's authored size. 0 turns using switches off")]
        [Min(0f)] [SerializeField] private float usingDuration = 0.6f;
        [Tooltip("How far (s) into using a switch it's used (the lever's pulled, the button's pressed): when the hand reaches it. At most its last step")]
        [Min(0f)] [SerializeField] private float useMoment = 0.25f;
        [Tooltip("If Interact is pressed this many seconds before a switch can be used, it's used as soon as it can be")]
        [Min(0f)] [SerializeField] private float usingInputBuffer = 0.1f;
        [Tooltip("How far (m) across the floor from a switch the character can be, at its authored size, to use it")]
        [Min(0f)] [SerializeField] private float usingReach = 1.2f;
        [Tooltip("How far (degrees) to the side of a switch's front the character can be and still use it (90: anywhere in front of it)")]
        [Range(0f, 180f)] [SerializeField] private float usingMaxAngle = 70f;

        // How high a switch can be, in standing heights above the feet, and how far below them, to be in reach.
        private const float HighestReach = 1.25f, LowestReach = 0.25f;

        public override bool IsActive(MMotionMotor motor) => motor.use.IsActive;
        /// <summary>Under way, it holds the character where it stands.</summary>
        public override AbilityTraits Traits => AbilityTraits.Supported;
        /// <summary>
        /// How far through it is (0 to 1), published for its look: an Animator Parameter Translator's float parameter shows
        /// it (Shows > Ability Value > Using Progress), with no animation code.
        /// </summary>
        private static readonly AbilityValueId ProgressValue = new("Using Progress");
        /// <summary>
        /// How far the hand has reached for the switch (0 to 1): up to 1 at Use Moment and back to 0 at the end, for
        /// Switch Reach IK (ReachValueName), so the hand's at the switch when it's used however the timing is tuned.
        /// </summary>
        private static readonly AbilityValueId ReachValue = new(ReachValueName);
        /// <summary>The name of the reach published (see ReachValue).</summary>
        public const string ReachValueName = "Using Reach";
        public override string[] AbilityValueNames => abilityValueNames;
        private static readonly string[] abilityValueNames = { ProgressValue.name, ReachValue.name };

        /// <summary>The events of Using starting and ending (see MovementComponent.StateEvents).</summary>
        public override StateEventPair[] StateEvents => stateEvents;
        private static readonly StateEventPair[] stateEvents =
        {
            new(CharacterState.Using, MovementEvents.UsingStarted, MovementEvents.UsingEnded),
        };
        /// <summary>The events of a moment it raises (see MovementComponent.OneOffEvents): the switch used.</summary>
        public override MovementEvents OneOffEvents => MovementEvents.SwitchUsed;

        public override void AdvanceTimers(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            UsingState state = motor.use;
            state.press.Track(inputs.interact);
            if (!state.IsActive) { return; }
            state.timeLeft = MovementRules.CountDown(state.timeLeft, step.deltaTime);
            if (!state.IsActive) { state.target = null; }
        }

        /// <summary>Ends it at once: another ability took the character, or it was turned off while under way.</summary>
        public override void Interrupt(MovementStep step, MMotionMotor motor)
        {
            motor.use.timeLeft = 0f;
            motor.use.target = null;
        }

        /// <summary>Carries on while it lasts, or starts if it can: the character stands, faces the switch, and uses it at Use Moment.</summary>
        public override bool TakeOver(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            UsingState state = motor.use;
            if (!state.IsActive)
            {
                if (!TryStart(step, inputs, motor)) { return false; }
                Mode.InterruptOthers(step, motor, this);
            }
            else if (state.target == null || !state.target.isActiveAndEnabled)
            {
                // The switch went (disabled, destroyed) partway through: nothing left to use.
                Interrupt(step, motor);
                return false;
            }

            float duration = usingDuration * motor.DurationScale;
            float elapsed = duration - state.timeLeft;
            // No later than its last step (the step its time runs out on, it's already over), so a Use Moment as long as the
            // use still uses the switch.
            if (!state.used && elapsed + 1e-5f >= Mathf.Min(useMoment * motor.DurationScale, duration - step.deltaTime))
            {
                state.used = true;
                if (state.target.Use()) { step.events |= MovementEvents.SwitchUsed; }
            }

            step.velocityOverride = Vector3.zero;
            // Square to the switch's front (as to a lever on a wall), so one off to a side stays on that side; one with
            // no front across the floor (a button facing up) faced itself.
            MMotionMotor.GetPhysicsPoseOn(state.target.transform, out Vector3 targetAt, out Quaternion targetFacing);
            Vector3 toward = targetFacing * Vector3.back;
            toward.y = 0f;
            if (toward.sqrMagnitude < 1e-6f)
            {
                toward = targetAt - step.initialPosition;
                toward.y = 0f;
            }
            if (toward.sqrMagnitude > 1e-6f) { step.targetRotation = Quaternion.LookRotation(toward, Vector3.up); }
            step.state |= CharacterState.Using;
            float progress = duration > 0f ? 1f - state.timeLeft / duration : 1f;
            float moment = duration > 0f ? Mathf.Clamp01(useMoment * motor.DurationScale / duration) : 0f;
            motor.AbilityValues.Set(ProgressValue, progress);
            motor.AbilityValues.Set(ReachValue, progress <= moment ? (moment > 0f ? progress / moment : 1f) : (1f - progress) / Mathf.Max(1f - moment, 1e-4f));
            return true;
        }

        /// <summary>Starts using the switch in reach, if there's one and Interact was pressed, with the character free on the ground.</summary>
        private bool TryStart(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            if (usingDuration <= 0f || !step.initialGrounded || motor.crouch.IsCrouched || Mode.AbilityInProgress(motor)) { return false; }
            if (!FindSwitch(step.initialPosition, motor, out LevelSwitch target, out _)) { return false; }
            if (!motor.use.press.Consume(inputs.interact, usingInputBuffer)) { return false; }
            UsingState state = motor.use;
            state.target = target;
            state.used = false;
            state.timeLeft = usingDuration * motor.DurationScale;
            return true;
        }

        /// <summary>
        /// The switch the character could use from feet: one that can be used, in front of it (within Using Max Angle of its
        /// front), within Using Reach across the floor and in reach up and down, the nearest; two as near chosen by
        /// StableOrder, so every machine chooses alike. A query only: what TryStart uses and what AddOffers offers.
        /// </summary>
        public bool FindSwitch(Vector3 feet, MMotionMotor motor, out LevelSwitch found, out float distance)
        {
            found = null;
            distance = 0f;
            Vector3 foundAt = default;
            if (usingDuration <= 0f) { return false; }
            float reach = usingReach * motor.HeightScale;
            float height = motor.Body.StandingHeight;
            float minDot = Mathf.Cos(usingMaxAngle * Mathf.Deg2Rad);
            IReadOnlyList<LevelSwitch> switches = LevelSwitch.All;
            // By index: a foreach over the list (an interface) would allocate every step.
            for (int i = 0; i < switches.Count; i++)
            {
                LevelSwitch candidate = switches[i];
                if (candidate == null || !candidate.CanUse) { continue; }
                MMotionMotor.GetPhysicsPoseOn(candidate.transform, out Vector3 position, out Quaternion rotation);
                Vector3 across = feet - position;
                float up = -across.y;
                if (up > HighestReach * height || up < -LowestReach * height) { continue; }
                across.y = 0f;
                float d = across.magnitude;
                if (d > reach) { continue; }
                Vector3 front = rotation * Vector3.forward;
                front.y = 0f;
                // A switch facing straight up or down (a floor button) can be used from any side.
                if (front.sqrMagnitude > 1e-6f && d > 1e-4f && Vector3.Dot(front.normalized, across / d) < minDot) { continue; }
                if (!InteractionOffers.Nearer(d, position, found != null, distance, foundAt)) { continue; }
                found = candidate;
                foundAt = position;
                distance = d;
            }
            return found != null;
        }

        /// <summary>Offers using the switch in reach (a press of Interact), when the character's free to: on the ground, standing, no ability under way.</summary>
        public override void AddOffers(MMotionMotor motor, float hintReach, List<InteractionOffer> offers)
        {
            if (motor.use.IsActive || !InteractionOffers.FreeOnTheGround(motor, this)) { return; }
            InteractionOffers.PoseOf(motor, out Vector3 feet, out _, out _);
            if (!FindSwitch(feet, motor, out LevelSwitch target, out float distance)) { return; }
            offers.Add(new InteractionOffer(OfferKind.Press, PressAction, UseLabel, UseIcon, target, target.transform.position, distance));
        }

        /// <summary>The offer's action (the player's input action pressed to use it), label and icon (the UI icon library's).</summary>
        public const string PressAction = "Interact", UseLabel = "Use", UseIcon = "grab";
    }

    /// <summary>What each character is doing with Using (modes are shared assets, so it lives on the character).</summary>
    public class UsingState
    {
        /// <summary>Seconds left of using a switch (0 when it isn't under way).</summary>
        public float timeLeft;
        /// <summary>The switch being used (null when it isn't under way).</summary>
        public LevelSwitch target;
        /// <summary>Whether the switch has been used yet, this time (at Use Moment).</summary>
        public bool used;
        /// <summary>Interact's presses, so each press starts it at most once.</summary>
        public readonly PressBuffer press = new();

        /// <summary>Whether Using is under way.</summary>
        public bool IsActive => timeLeft > 0f;
    }

    // This state's place on the character (see MMotionMotor): declared here, beside its ability.
    public partial class MMotionMotor
    {
        /// <summary>The character's Using state (Using).</summary>
        public UsingState use { get; } = new UsingState();
    }
}
