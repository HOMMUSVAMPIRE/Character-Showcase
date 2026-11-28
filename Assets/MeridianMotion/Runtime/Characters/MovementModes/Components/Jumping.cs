using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// How high one jump rises: the least (a tap of Jump) and the most (Jump held to the top), at the character's
    /// authored size. Jumping's Ground Jump is one, and each of its Air Jumps another.
    /// </summary>
    [Serializable]
    public struct JumpHeights
    {
        [Tooltip("How high (m) the character's feet rise on the shortest jump, a tap of Jump, at its authored size (it scales " +
                 "with size). Letting go of Jump partway up cuts the rise short, but never below this")]
        [Min(0f)] public float minJumpHeight;
        [Tooltip("How high (m) the character's feet rise with Jump held to the top of the jump, at its authored size (it scales " +
                 "with size). 0 on the Ground Jump turns jumping off (the air jumps with it); 0 on an air jump ends the air jumps there")]
        [Min(0f)] public float maxJumpHeight;
        [Tooltip("The most time (s) this jump hangs at its peak, if Jump is still held as it starts to come down: falling " +
                 "under only Apex Hang Gravity's share of gravity, for a little more air time. Letting go of Jump, landing, or " +
                 "anything else taking the character (a dash, a wall run, a ledge) ends it sooner. It starts only once the " +
                 "jump stops rising, so the jump's height is unchanged. At the character's authored size (it scales with size, " +
                 "as other durations do). 0 for no hang")]
        [Min(0f)] public float apexHangTime;
        [Tooltip("The share of gravity the character falls under while this jump hangs at its peak (see Apex Hang Time): 0 " +
                 "hovers, 1 is full gravity (no hang at all)")]
        [Range(0f, 1f)] public float apexHangGravity;

        /// <summary>A jump rising min metres on a tap, and up to max held, with no hang at its peak.</summary>
        public JumpHeights(float min, float max) : this(min, max, 0f, 0f) { }

        /// <summary>
        /// A jump rising min metres on a tap, and up to max held, that hangs at its peak for up to hangTime seconds under
        /// hangGravity's share of gravity while Jump is held.
        /// </summary>
        public JumpHeights(float min, float max, float hangTime, float hangGravity)
        {
            minJumpHeight = min;
            maxJumpHeight = max;
            apexHangTime = hangTime;
            apexHangGravity = hangGravity;
        }
    }

    /// <summary>
    /// Jumping: a fresh press of Jump makes the ground jump on the ground (or within Coyote Time of walking or dashing off
    /// it, if the character hasn't jumped since), else the next of its air jumps, if it has one left, launching the
    /// character up to a height between that jump's min jump height (a tap) and its max (held). A jump off something (a
    /// wall, a rope, a zipline, a bounce pad, water) is the ground jump too, with its own launch: see MovementRules.JumpOff.
    /// The air jumps come back on landing, or on catching hold of something (MovementRules.GiveBackAirMoves). It runs once
    /// the character has walked and dashed (see MovementComponent.AfterLocomotion), and not while it's dashing or crouched
    /// with no room to stand. Other abilities jump through it (a jump out of a slide: see Crouching). A jump it starts can
    /// hang at its peak while Jump is held (that jump's Apex Hang Time and Apex Hang Gravity: see UpdateApexHang).
    /// </summary>
    [Serializable]
    public class Jumping : MovementComponent
    {
        [Tooltip("The jump from the ground, or off a wall, rope, zipline, bounce pad or water (whose launches are their own: " +
                 "it's used up all the same). A Max Jump Height of 0 turns jumping off")]
        [SerializeField] private JumpHeights groundJump = new(0.63f, 1.81f);
        [Tooltip("The jumps in mid-air, in order, after the ground jump is used or lost (by leaving the ground without jumping, " +
                 "past Coyote Time); their number is the list's length. They come back on landing or catching hold of something. " +
                 "One with a Max Jump Height of 0 ends them")]
        [SerializeField] private List<JumpHeights> airJumps = new();
        [Tooltip("A jump starts if the button was pressed at most this many seconds ago, so a press just before landing still jumps. Holding the button doesn't start new jumps.")]
        [SerializeField] private float jumpInputBuffer = 0.1f;
        [Tooltip("How long (s) after walking or dashing off an edge the character can still make the ground jump, as if on the " +
                 "ground; for the ground jump only. Letting go of a wall, rope or zipline without jumping gives none")]
        [SerializeField] private float coyoteTime;

        /// <summary>How long (s) after walking or dashing off an edge the ground jump can still be made (Coyote Time).</summary>
        public float CoyoteTime => coyoteTime;
        /// <summary>The ground jump's heights. A Max Jump Height of 0 turns jumping off.</summary>
        public JumpHeights GroundJump { get => groundJump; set => groundJump = value; }
        /// <summary>The air jumps' heights, in the order they're used (never null).</summary>
        public List<JumpHeights> AirJumps
        {
            get => airJumps ??= new List<JumpHeights>();
            set => airJumps = value ?? new List<JumpHeights>();
        }
        /// <summary>How long (s) a press of Jump counts for, after it's made.</summary>
        public float JumpInputBuffer => jumpInputBuffer;

        /// <summary>The events of a moment it raises (see MovementComponent.OneOffEvents): a jump from the ground (or in its coyote time), and one in the air.</summary>
        public override MovementEvents OneOffEvents => MovementEvents.Jumped | MovementEvents.AirJumped;

        /// <summary>
        /// Gives back the air jumps on the ground, every step, including while another ability has the character (a roll
        /// or a slide on the ground gives them back as standing does).
        /// </summary>
        public override void AdvanceTimers(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            if (step.initialGrounded) { MovementRules.GiveBackAirJumps(motor); }
            UpdateApexHang(step, inputs, motor);
        }

        /// <summary>
        /// Starts, carries on or ends the hang at the peak of a jump this started (see JumpState.apexHangReady), before
        /// gravity acts (Fall &amp; Air Handling asks MovementRules.ApexHangGravity). It starts on the first step the
        /// character isn't rising (its vertical momentum no more than 0) with Jump still held, so the jump's height, which
        /// its launch speed is solved for under full gravity, is unchanged: the hang adds only air time. It ends, for good
        /// until the next jump, once the jump's Apex Hang Time has passed, or Jump is let go, the character lands, bumps a
        /// ceiling (as a jump ended early doesn't float: see Fall &amp; Air Handling), or another ability has it (a dash, a
        /// wall run, a ledge). Run every step, whatever has the character, so an ability that took it ends the hang.
        /// </summary>
        private void UpdateApexHang(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            JumpState jump = motor.jump;
            if (!jump.apexHangReady && !jump.IsApexHanging) { return; }
            bool held = inputs.jump != null && inputs.jump.held;
            if (!held || step.initialGrounded || step.previousCollisions.HasFlag(CollisionFlags.Above) || Mode.AbilityInProgress(motor))
            {
                jump.EndApexHang();
                return;
            }
            if (jump.apexHangReady)
            {
                // Still rising: not yet.
                if (step.initialInertia.y > 0f) { return; }
                jump.apexHangReady = false;
                jump.apexHangStartTick = motor.StepIndex;
            }
            float hangTime = jump.current.apexHangTime * motor.DurationScale;
            if (MovementRules.HasElapsed(motor.SecondsSince(jump.apexHangStartTick), hangTime, step.deltaTime)) { jump.EndApexHang(); }
        }

        /// <summary>
        /// Jumps once the character has walked and dashed: not while dashing (including the dash's last step, where its
        /// velocity override would make the jump use up a jump without any effect), nor while crouched with no room to
        /// stand up for it (see Crouching).
        /// </summary>
        public override void AfterLocomotion(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            if (step.state.HasAny(CharacterState.Dashing) || motor.crouch.IsCrouched) { return; }
            Jump(step, inputs, motor);
        }

        /// <summary>
        /// Jumps: a fresh press of Jump makes the ground jump, if it's there to make (on the ground, or within Coyote Time
        /// of walking or dashing off it without jumping: see MovementRules.GroundJumpAvailable), else the next air jump,
        /// if there's one left (MovementRules.TryUseAirJump). It launches the character straight up fast enough that its
        /// feet would rise that jump's max jump height, under its gravity (worked out for the physics steps, so the
        /// height is exact; see LaunchSpeedFor). Held, the jump rises all the way; let go of while rising, it's cut short,
        /// to what's left of that jump's min jump height above where it started (or straight to falling, if it's already
        /// past that), so a tap rises the min jump height and a press held longer anything up to the max. Bumping a
        /// ceiling ends the rise (the collision takes its momentum). Heights scale with the character's size, and with
        /// the square of the MMotionMotor's jump strength modifier (a multiplier on the launch speed).
        /// </summary>
        public void Jump(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            float g = Mode.GravityAcceleration(motor);
            float heightScale = motor.HeightScale * motor.jumpSpeedMultiplier * motor.jumpSpeedMultiplier;
            Vector3 inertia = step.initialInertia;
            if (Mode.HasFreshJumpPress(inputs, motor))
            {
                // The ground jump if it's there (checked before it's used: using it records the jump, which ends its
                // coyote time), else the next air jump. A quick tap jump that lands back inside the coyote window has
                // jumped since leaving the ground, so it doesn't get the ground jump again.
                bool fromGround = MovementRules.GroundJumpAvailable(step, motor);
                JumpHeights heights = groundJump;
                if (fromGround) { MovementRules.UseGroundJump(motor); }
                bool startingJump = fromGround || MovementRules.TryUseAirJump(motor, out heights);
                if (startingJump)
                {
                    JumpState jump = motor.jump;
                    jump.press.Use();
                    jump.startHeight = step.initialPosition.y;
                    jump.current = heights;
                    // This jump may hang at its peak (see UpdateApexHang), unlike one off a wall, rope or bounce pad
                    // (MovementRules.JumpOff), which ends any hang.
                    jump.EndApexHang();
                    jump.apexHangReady = heights.apexHangTime > 0f;
                    step.events |= fromGround ? MovementEvents.Jumped : MovementEvents.AirJumped;
                    // The launch speed outright, replacing whatever the character was rising or falling at (horizontal
                    // momentum is carried into the air by the movement controller as it leaves the ground).
                    float launch = JumpSpeedFor(heights.maxJumpHeight * heightScale, g, step.deltaTime);
                    step.velocityChange = new Vector3(step.velocityChange.x, launch - inertia.y, step.velocityChange.z);
                    step.state = (step.state | CharacterState.Jumping) & ~CharacterState.Grounded;
                    return;
                }
            }

            // Still rising from a jump (not stopped by a ceiling): it carries on, under gravity (applied already).
            bool rising = step.previousState.HasAny(CharacterState.Jumping) && inertia.y > 0f
                          && !step.previousCollisions.HasFlag(CollisionFlags.Above);
            if (!rising) { return; }
            step.state |= CharacterState.Jumping;
            if (inputs.jump != null && inputs.jump.held) { return; }

            // Let go of: no faster than it takes to rise the rest of the jump's min jump height. Once cut, the rise under
            // gravity keeps to that from step to step on its own (see LaunchSpeedFor), so this changes it only once.
            float risen = step.initialPosition.y - motor.jump.startHeight;
            float remaining = motor.jump.current.minJumpHeight * heightScale - risen;
            float cut = remaining > 0f ? JumpSpeedFor(remaining, g, step.deltaTime) : 0f;
            float rise = inertia.y + step.velocityChange.y;
            if (rise > cut)
            {
                step.velocityChange = new Vector3(step.velocityChange.x, cut - inertia.y, step.velocityChange.z);
                if (cut <= 0f) { step.state &= ~CharacterState.Jumping; }
            }
        }

        /// <summary>
        /// The launch speed that rises height metres under gravity g in physics steps (see LaunchSpeedFor). Without
        /// gravity no speed reaches a height, so a jump then launches as it would under Earth's, and drifts on.
        /// </summary>
        private static float JumpSpeedFor(float height, float g, float deltaTime) =>
            g > 0f ? MovementRules.LaunchSpeedFor(height, g, deltaTime) : Mathf.Sqrt(2f * EarthGravity * Mathf.Max(0f, height));

        // Earth's gravity (m/s²), which a jump's launch speed is worked out under when the character has none.
        private const float EarthGravity = 9.81f;
    }

    /// <summary>
    /// The character's jumps: how many air jumps it has used since landing (or catching hold of something), when it last
    /// started a jump (which uses up the ground jump: see MMotionMotor.HasJumpedSinceGrounded), the heights of the jump
    /// it's in and the height it started from (for cutting it short), its hang at the peak (see Jumping.UpdateApexHang),
    /// and whether the current press of Jump has started something already. Jumps off walls, ropes and ziplines, and
    /// bounce pads, are the ground jump (see MovementRules.JumpOff, UseGroundJump and TryUseAirJump).
    /// </summary>
    public class JumpState
    {
        /// <summary>How many of Jumping's Air Jumps the character has used, in order (given back on the ground).</summary>
        public int airJumpsUsed;
        /// <summary>The step (MMotionMotor.StepIndex) the character last started a jump in (NeverTick if it never has).</summary>
        public long lastJumpTick = MMotionMotor.NeverTick;
        /// <summary>How high the character's feet were when it last started a jump (for cutting a jump short: see Jumping).</summary>
        public float startHeight;
        /// <summary>The heights of the jump the character last started (for cutting it short: see Jumping).</summary>
        public JumpHeights current;
        /// <summary>
        /// Whether the jump the character is in may still hang at its peak: Jumping started it, with an Apex Hang Time,
        /// and it hasn't reached its peak (or ended the hang) yet. A jump off something (MovementRules.JumpOff) never may.
        /// </summary>
        public bool apexHangReady;
        /// <summary>The step (MMotionMotor.StepIndex) the hang at the jump's peak started in; NeverTick while it isn't hanging.</summary>
        public long apexHangStartTick = MMotionMotor.NeverTick;

        /// <summary>Whether the character is hanging at the peak of its jump (see Jumping.UpdateApexHang).</summary>
        public bool IsApexHanging => apexHangStartTick != MMotionMotor.NeverTick;

        /// <summary>Ends the hang at the jump's peak, or its chance of one: it won't start again until the next jump.</summary>
        public void EndApexHang()
        {
            apexHangReady = false;
            apexHangStartTick = MMotionMotor.NeverTick;
        }
        /// <summary>
        /// The press of Jump: one press starts one thing, never two (for example when a jump ends early against a ceiling
        /// while the press is still within the jump buffer), and only within Jumping's Jump Input Buffer of being made.
        /// </summary>
        public readonly PressBuffer press = new();
    }

    // This state's place on the character (see MMotionMotor): declared here, beside its ability, so a new
    // ability adds its state in its own file rather than in MMotionMotor.cs.
    public partial class MMotionMotor
    {
        /// <summary>The character's jumping state (Jumping).</summary>
        public JumpState jump { get; } = new JumpState();
    }
}
