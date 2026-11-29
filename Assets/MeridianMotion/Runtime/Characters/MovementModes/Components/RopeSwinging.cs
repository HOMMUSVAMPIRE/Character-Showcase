using System;
using System.Collections.Generic;
using MeridianMotion.Levels;
using UnityEngine;
using static MeridianMotion.Characters.MovementRules;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// Rope swinging (see MeridianMotion.Levels.SwingRope): catching hold of a rope in mid-air, and swinging on it as a pendulum.
    /// </summary>
    [Serializable]
    public class RopeSwinging : MovementComponent
    {
        [Tooltip("How far (m) from the character's hands a rope can pass, at its authored size, for the character to catch " +
                 "hold of it in mid-air. 0 turns rope swinging off")]
        [Min(0f)] [SerializeField] private float ropeGrabReach = 0.5f;
        [Tooltip("Where the character's hands hold the rope, above its feet, as a share of its standing height (about as high as they reach)")]
        [Min(0.1f)] [SerializeField] private float ropeGripHeight = 1.05f;
        [Tooltip("The shortest (m) the rope above the hands can be: catching hold of a rope nearer its anchor holds it this far down")]
        [Min(0.1f)] [SerializeField] private float ropeMinGripDistance = 1f;
        [Tooltip("How quickly (m/s²) movement input pumps the swing, pushing it the way the input points, at the character's authored size")]
        [Min(0f)] [SerializeField] private float ropeSwingAcceleration = 6f;
        [Tooltip("The share of its speed the swing loses each second (with no input, a swing slowly dies away)")]
        [Range(0f, 2f)] [SerializeField] private float ropeSwingDamping = 0.15f;
        [Tooltip("How far (degrees) from hanging straight down the swing can go: it stops there and swings back")]
        [Range(10f, 89f)] [SerializeField] private float ropeMaxSwingAngle = 70f;
        [Tooltip("The fastest (m/s) the character swings, at its authored size")]
        [Min(0.1f)] [SerializeField] private float ropeMaxSwingSpeed = 14f;
        [Tooltip("How fast (m/s) jumping off a rope sends the character up, at its authored size, on top of the swing's own speed")]
        [Min(0f)] [SerializeField] private float ropeJumpUpSpeed = 8f;
        [Tooltip("Seconds after letting go of a rope before the same one can be caught again (another can be caught at once, " +
                 "so the character can swing from rope to rope)")]
        [Min(0f)] [SerializeField] private float ropeRegrabDelay = 0.6f;

        [Header("Catching")]
        [Tooltip("How near (m) the character's hands must come to a rope, at its authored size, for a jump heading toward it " +
                 "to be drawn to it: nearer than this, in the air, the character drifts sideways onto the line to the rope, " +
                 "so a jump that would pass just beside it catches it. 0 turns the pull off")]
        [Min(0f)] [SerializeField] private float ropeCatchRadius = 2f;
        [Tooltip("How fast (m/s) the pull draws the character sideways toward a rope when its hands are almost on it, at its " +
                 "authored size, easing to nothing at the Rope Catch Radius. It only turns where the character is going: it " +
                 "adds no momentum, so it never carries a jump further")]
        [Min(0f)] [SerializeField] private float ropeCatchPull = 8f;

        [Header("Sliding Down")]
        [Tooltip("How fast (m/s) the character slides down a rope after catching hold of it, at its authored size, until its " +
                 "feet are the Rope Hang Knee Height above the rope's bottom end (caught lower than that, it stays where it " +
                 "caught hold). 0 turns the slide off: it holds the rope where it caught it")]
        [Min(0f)] [SerializeField] private float ropeSlideDownSpeed = 3f;
        [Tooltip("How high above the rope's bottom end the character's feet end up once it has slid down the rope, as a share " +
                 "of its standing height (about knee height). A rope too short for it is held as low as the Rope Min Grip Distance allows")]
        [Min(0f)] [SerializeField] private float ropeHangKneeHeight = 0.28f;

        /// <summary>How far (m) from the character's hands a rope can be to catch hold of it, at its authored size. 0 turns rope swinging off.</summary>
        public float RopeGrabReach { get => ropeGrabReach; set => ropeGrabReach = value; }

        /// <summary>The events of a moment it raises (see MovementComponent.OneOffEvents): a jump off the rope.</summary>
        public override MovementEvents OneOffEvents => MovementEvents.Jumped;
        public override bool IsActive(MMotionMotor motor) => motor.ropeSwing.IsSwinging;

        /// <summary>The hint's action (jumping to the rope catches it), label and icon (the UI icon library's).</summary>
        public const string HintAction = "Jump", HintLabel = "Jump to the rope", HintIcon = "rope";

        /// <summary>A hint for the nearest rope within hintReach (across the floor, and no higher than a jump: InteractionOffers.JumpHintRise), while the character's free on the ground.</summary>
        public override void AddOffers(MMotionMotor motor, float hintReach, System.Collections.Generic.List<InteractionOffer> offers)
        {
            if (hintReach <= 0f || ropeGrabReach <= 0f || !InteractionOffers.FreeOnTheGround(motor, this)) { return; }
            InteractionOffers.PoseOf(motor, out Vector3 feet, out _, out _);
            MeridianMotion.Levels.SwingRope nearest = null;
            Vector3 at = Vector3.zero;
            float best = 0f;
            System.Collections.Generic.IReadOnlyList<MeridianMotion.Levels.SwingRope> all = MeridianMotion.Levels.SwingRope.All;
            for (int i = 0; i < all.Count; i++)
            {
                MeridianMotion.Levels.SwingRope candidate = all[i];
                Vector3 point = candidate.ClosestPoint(feet, out _);
                if (!InteractionOffers.InHintReach(motor, feet, point, hintReach, InteractionOffers.JumpHintRise, out float distance)) { continue; }
                if (!InteractionOffers.Nearer(distance, point, nearest != null, best, at)) { continue; }
                nearest = candidate; at = point; best = distance;
            }
            if (nearest != null) { offers.Add(new InteractionOffer(OfferKind.Hint, HintAction, HintLabel, HintIcon, nearest, at, best)); }
        }
        /// <summary>Swinging, the character holds on to the rope, which holds it up.</summary>
        public override AbilityTraits Traits => AbilityTraits.Supported | AbilityTraits.Attached;
        /// <summary>The events of RopeSwinging starting and ending (see MovementComponent.StateEvents).</summary>
        public override StateEventPair[] StateEvents => stateEvents;
        private static readonly StateEventPair[] stateEvents =
        {
            new(CharacterState.RopeSwinging, MovementEvents.RopeGrabbed, MovementEvents.RopeReleased),
        };

        public override void AdvanceTimers(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            motor.ropeSwing.regrabCooldown = MovementRules.CountDown(motor.ropeSwing.regrabCooldown, step.deltaTime);
        }

        public override void Interrupt(MovementStep step, MMotionMotor motor)
        {
            if (motor.ropeSwing.IsSwinging) { LetGoOfRope(motor); }
        }

        /// <summary>
        /// Catches hold of a rope the character's hands reach in mid-air, and swings on it: a pendulum about the rope's
        /// anchor, the hands where they caught hold, carrying on with the character's speed across the rope. Gravity swings
        /// it, movement input pumps it (pushing the way the input points), and it loses a little speed each second; it goes
        /// no further out than the largest swing angle. Jump lets go with the swing's speed and a jump up; Crouch, or
        /// touching the ground, lets go. The character faces the way it steers. Catching hold gives back its jumps and air
        /// dashes. Something in the way stops the swing (the character stays on the rope).
        /// </summary>
        public override bool TakeOver(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            RopeSwingState swing = motor.ropeSwing;
            bool caught = false;
            if (!swing.IsSwinging)
            {
                if (!TryCatchRope(step, motor)) { return false; }
                caught = true;
            }
            SwingRope rope = swing.rope;
            if (rope == null || !rope.isActiveAndEnabled || (rope.IsHeld && rope.Holder != motor))
            {
                LetGoOfRope(motor); // What it was swinging on is gone: it falls on at the speed it was going.
                return false;
            }

            float dt = step.deltaTime;
            if (!caught)
            {
                swing.previousGripDistance = swing.gripDistance;
                swing.elapsed += dt;
                if (step.initialGrounded || Mode.ConsumeCrouchPress(inputs, motor))
                {
                    LetGoOfRope(motor);
                    return false;
                }
                if (Mode.HasFreshJumpPress(inputs, motor))
                {
                    Vector3 launch = swing.velocity + Vector3.up * (ropeJumpUpSpeed * motor.SpeedScale);
                    LetGoOfRope(motor);
                    MovementRules.JumpOff(step, motor, launch, MovementEvents.Jumped);
                    return true;
                }
                SlideDown(swing, rope, motor, dt);
            }

            // The swing: the grip's velocity under gravity and the input's push, kept across the rope (its part along the
            // rope is what the rope holds back), losing a share of its speed, then moved on round the anchor.
            float radius = swing.gripDistance;
            Vector3 offset = swing.offset;
            Vector3 velocity = swing.velocity;
            velocity += Vector3.down * (Mode.GravityAcceleration(motor) * dt);
            velocity += MovementRules.InputDirection(step, inputs) * (ropeSwingAcceleration * motor.AccelerationScale * dt);
            Vector3 outward = offset / radius;
            velocity -= outward * Vector3.Dot(velocity, outward);
            velocity *= Mathf.Max(0f, 1f - ropeSwingDamping * dt);
            velocity = Vector3.ClampMagnitude(velocity, ropeMaxSwingSpeed * motor.SpeedScale);
            Vector3 next = offset + velocity * dt;
            next = NormalizedOr(next, outward, 1e-8f);
            // No further out than the largest swing angle: held there, it swings back.
            if (Vector3.Angle(next, Vector3.down) > ropeMaxSwingAngle)
            {
                next = Vector3.RotateTowards(Vector3.down, next, ropeMaxSwingAngle * Mathf.Deg2Rad, 0f).normalized;
            }
            next *= radius;
            // The velocity the step actually moves the grip at (round the anchor, and stopped at the largest angle).
            swing.velocity = (next - offset) / dt;
            swing.offset = next;

            Vector3 feet = rope.Anchor + next - Vector3.up * (ropeGripHeight * motor.Body.StandingHeight);
            step.velocityOverride = (feet - step.initialPosition) / dt;
            step.directMovementVector = Vector3.zero;
            Vector3 steer = MovementRules.InputDirection(step, inputs);
            if (steer.sqrMagnitude > 0.01f) { step.targetRotation = Quaternion.LookRotation(steer.normalized, Vector3.up); }
            step.state |= CharacterState.RopeSwinging;
            rope.Hold(motor, next);
            return true;
        }

        /// <summary>
        /// How far (m) down the rope from its anchor the hands hold it once the character has slid down it: its feet the
        /// Rope Hang Knee Height above the rope's bottom end (measured along the rope), but no nearer the anchor than the
        /// shortest grip distance.
        /// </summary>
        public float HangGripDistance(SwingRope rope, MMotionMotor motor)
        {
            float hang = rope.Length - (ropeHangKneeHeight + ropeGripHeight) * motor.Body.StandingHeight;
            return Mathf.Max(hang, Mathf.Min(ropeMinGripDistance, rope.Length));
        }

        /// <summary>
        /// Slides the hands down the rope (Rope Slide Down Speed) toward the hang grip distance, never up it. The swing
        /// keeps its angular momentum as the pendulum lengthens (its speed across the rope falls as the grip distance
        /// grows), so sliding never adds energy to the swing: it's what a weight moving down a swinging rope does, and it
        /// keeps the swing stable however fast the slide. Lengthened a little each step, the pendulum's period changes
        /// smoothly, and the hands' IK, which reads the grip distance (RopeSwingState.TryGetGrip), follows it down.
        /// </summary>
        private void SlideDown(RopeSwingState swing, SwingRope rope, MMotionMotor motor, float dt)
        {
            if (ropeSlideDownSpeed <= 0f) { return; }
            float target = HangGripDistance(rope, motor);
            float from = swing.gripDistance;
            if (from >= target || from <= 1e-4f) { return; }
            float to = Mathf.Min(target, from + ropeSlideDownSpeed * motor.SpeedScale * dt);
            swing.velocity *= from / to;
            swing.offset *= to / from;
            swing.gripDistance = to;
        }

        /// <summary>
        /// The pull toward a rope (Rope Catch Radius, Rope Catch Pull): in the air, holding nothing and in no other
        /// ability, with the character's hands within the catch radius of a rope it could catch (not the one let go of
        /// last, within the regrab delay) and its horizontal movement heading toward it, the character drifts sideways
        /// onto its line to the rope, the faster the nearer it is. Of two ropes as near, the first by StableOrder.
        /// </summary>
        /// <remarks>
        /// The drift is a movement this step only (step.directMovementVector), across the way the character is going,
        /// not a change to its momentum. As momentum it would be undone at once by air steering while the stick is held
        /// (which turns the horizontal velocity back to the stick's way), and a pull toward the rope would carry a jump
        /// further than it goes by itself, so gaps sized for the jumps (the Tutorial Ring's rope gaps) could be crossed
        /// without the rope. It runs after air steering (AfterLocomotion), and eases back in after a wall jump as air
        /// steering does, so it never turns a push off a wall back onto it. A jump off a rope isn't pulled back onto that
        /// rope (the regrab delay), nor is a character moving away from a rope or past it (its movement no longer heads
        /// toward it).
        /// </remarks>
        public override void AfterLocomotion(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            if (ropeCatchRadius <= 0f || ropeCatchPull <= 0f || ropeGrabReach <= 0f || step.initialGrounded
                || motor.ropeSwing.IsSwinging || Mode.AbilityInProgress(motor)) { return; }

            Vector3 velocity = step.initialInertia + step.velocityChange;
            Vector3 heading = new Vector3(velocity.x, 0f, velocity.z);
            if (heading.sqrMagnitude < 1e-6f) { return; }
            heading.Normalize();

            float radius = ropeCatchRadius * motor.HeightScale;
            Vector3 grip = step.initialPosition + Vector3.up * (ropeGripHeight * motor.Body.StandingHeight);
            RopeSwingState swing = motor.ropeSwing;
            SwingRope best = null;
            Vector3 bestPoint = default;
            float bestSqrDistance = radius * radius;
            IReadOnlyList<SwingRope> ropes = SwingRope.All; // Indexed: see TryCatchRope.
            for (int i = 0; i < ropes.Count; i++)
            {
                SwingRope rope = ropes[i];
                if (rope == null || rope.IsHeld || (rope == swing.lastRope && swing.regrabCooldown > 0f)) { continue; }
                float top = Mathf.Min(ropeMinGripDistance, rope.Length);
                Vector3 from = rope.Anchor + rope.Direction * top;
                float sqrDistance = MovementRules.SqrDistanceBetweenSegments(from, rope.Tip, grip, grip, out float along, out _);
                // The nearest; of two as near, the first by where it is (StableOrder), as TryCatchRope chooses.
                if (sqrDistance > bestSqrDistance || (sqrDistance == bestSqrDistance && best != null && StableOrder.Compare(rope.Anchor, best.Anchor) >= 0)) { continue; }
                best = rope;
                bestPoint = Vector3.Lerp(from, rope.Tip, along);
                bestSqrDistance = sqrDistance;
            }
            if (best == null) { return; }

            // Heading toward the rope: what's ahead along the character's way. Then the rope's offset across that way is
            // what the drift closes (never past the line to the rope).
            Vector3 toRope = bestPoint - grip;
            toRope.y = 0f;
            float ahead = Vector3.Dot(toRope, heading);
            if (ahead <= 0f) { return; }
            Vector3 across = toRope - heading * ahead;
            float offset = across.magnitude;
            if (offset < 1e-4f) { return; } // Already heading straight at it.

            float nearness = 1f - Mathf.Sqrt(bestSqrDistance) / radius;
            float drift = ropeCatchPull * motor.SpeedScale * nearness
                          * Mode.SettingsOf<FallAndAirHandling>().WallJumpSteeringShare(motor) * step.deltaTime;
            if (drift <= 0f) { return; }
            step.directMovementVector += across * (Mathf.Min(drift, offset) / offset);
        }

        /// <summary>
        /// Once the step's movement is resolved: if something stopped the character short of where the swing would have
        /// taken it, the swing goes from where it got to, losing the speed it was stopped of. The rope is swung to the
        /// character's hands.
        /// </summary>
        public override void AfterMovementResolved(MovementStep step, MMotionMotor motor)
        {
            RopeSwingState swing = motor.ropeSwing;
            if (!swing.IsSwinging || swing.rope == null || !step.state.HasAny(CharacterState.RopeSwinging)) { return; }
            Vector3 feet = step.initialPosition + step.finalMovementVector;
            Vector3 reached = feet + Vector3.up * (ropeGripHeight * motor.Body.StandingHeight) - swing.rope.Anchor;
            if (reached.sqrMagnitude < 1e-8f) { return; }
            reached = reached.normalized * swing.gripDistance;
            if ((reached - swing.offset).sqrMagnitude > 1e-8f)
            {
                float dt = step.deltaTime;
                Vector3 previous = swing.offset - swing.velocity * dt;
                Vector3 velocity = (reached - previous) / dt;
                Vector3 outward = reached / swing.gripDistance;
                swing.velocity = velocity - outward * Vector3.Dot(velocity, outward);
                swing.offset = reached;
            }
            swing.rope.Hold(motor, swing.offset);
        }

        /// <summary>
        /// Catches hold of the nearest rope the character's hands reach in mid-air this step (between where they are and
        /// where they're going), one no one else holds. Not the one let go of last, until the regrab delay is over. The
        /// hands hold it where they are (at least the shortest grip distance down it, at most its length), and the
        /// character's speed across the rope carries on as the swing's.
        /// </summary>
        private bool TryCatchRope(MovementStep step, MMotionMotor motor)
        {
            RopeSwingState swing = motor.ropeSwing;
            if (ropeGrabReach <= 0f || step.initialGrounded
                || Mode.AbilityInProgressExcept<WallSliding, Dashing>(motor)) { return false; }

            float dt = step.deltaTime;
            Vector3 grip = step.initialPosition + Vector3.up * (ropeGripHeight * motor.Body.StandingHeight);
            Vector3 gripNext = grip + step.initialVelocity * dt;
            float reach = ropeGrabReach * motor.HeightScale;

            SwingRope best = null;
            float bestSqrDistance = reach * reach;
            // Indexed, not foreach: All is an IReadOnlyList, whose enumerator is boxed, an allocation every step in the air.
            IReadOnlyList<SwingRope> ropes = SwingRope.All;
            for (int i = 0; i < ropes.Count; i++)
            {
                SwingRope rope = ropes[i];
                if (rope == null || rope.IsHeld || (rope == swing.lastRope && swing.regrabCooldown > 0f)) { continue; }
                float top = Mathf.Min(ropeMinGripDistance, rope.Length);
                Vector3 from = rope.Anchor + rope.Direction * top;
                float sqrDistance = MovementRules.SqrDistanceBetweenSegments(from, rope.Tip, grip, gripNext, out _, out _);
                // The nearest; of two as near, the first by where it is (StableOrder), not the order they were enabled in.
                if (sqrDistance > bestSqrDistance || (sqrDistance == bestSqrDistance && best != null && StableOrder.Compare(rope.Anchor, best.Anchor) >= 0)) { continue; }
                best = rope;
                bestSqrDistance = sqrDistance;
            }
            if (best == null) { return false; }

            // Held where the hands are: the rope swings to them (they're within reach of it).
            Vector3 offset = grip - best.Anchor;
            float radius = Mathf.Clamp(offset.magnitude, Mathf.Min(ropeMinGripDistance, best.Length), best.Length);
            Vector3 outward = NormalizedOr(offset, Vector3.down, 1e-8f);
            if (Vector3.Angle(outward, Vector3.down) > ropeMaxSwingAngle)
            {
                outward = Vector3.RotateTowards(Vector3.down, outward, ropeMaxSwingAngle * Mathf.Deg2Rad, 0f).normalized;
            }
            Vector3 velocity = step.initialVelocity;
            swing.rope = best;
            swing.gripDistance = swing.previousGripDistance = radius;
            swing.offset = outward * radius;
            swing.velocity = velocity - outward * Vector3.Dot(velocity, outward);
            swing.elapsed = 0f;
            best.Hold(motor, outward);
            MovementRules.AttachToLine(step, motor, this);
            return true;
        }

        /// <summary>
        /// Lets go of the rope swung on, which swings on by itself as it was going; the same rope can't be caught again
        /// for the regrab delay.
        /// </summary>
        private void LetGoOfRope(MMotionMotor motor)
        {
            RopeSwingState swing = motor.ropeSwing;
            if (swing.rope != null)
            {
                // The rope's end swings at the same rate as the hands do, further out.
                float radius = Mathf.Max(swing.gripDistance, 0.01f);
                swing.rope.Release(motor, swing.velocity * (swing.rope.Length / radius));
            }
            swing.lastRope = swing.rope;
            swing.rope = null;
            swing.regrabCooldown = ropeRegrabDelay;
        }
    }

    /// <summary>
    /// A rope being swung on, and the delay before the last rope let go of can be caught again. The swing is a pendulum
    /// about the rope's anchor: the character's grip (where its hands hold the rope) stays the grip distance from it.
    /// </summary>
    public class RopeSwingState
    {
        /// <summary>The rope held (null when not swinging).</summary>
        public MeridianMotion.Levels.SwingRope rope;
        /// <summary>How far (m) down the rope from its anchor the hands hold it.</summary>
        public float gripDistance;
        /// <summary>The grip distance at the step before (it changes as the character slides down the rope), for drawing between them.</summary>
        public float previousGripDistance;
        /// <summary>Where the grip is, from the anchor (gripDistance long).</summary>
        public Vector3 offset;
        /// <summary>How fast the grip is moving (m/s, across the rope).</summary>
        public Vector3 velocity;
        /// <summary>Seconds since catching hold.</summary>
        public float elapsed;
        /// <summary>
        /// The rope last let go of, which can't be caught again until regrabCooldown runs out (others can be caught at
        /// once, so the character can swing from rope to rope).
        /// </summary>
        public MeridianMotion.Levels.SwingRope lastRope;
        /// <summary>Seconds until lastRope can be caught again.</summary>
        public float regrabCooldown;

        /// <summary>Whether the character is holding a rope.</summary>
        public bool IsSwinging => rope != null;

        /// <summary>
        /// Where the hands hold the rope now, and the way up the rope from there (unit length), from the rope's rendered
        /// pose: for placing the hands on it. False when not swinging.
        /// </summary>
        public bool TryGetGrip(out Vector3 point, out Vector3 upTheRope)
        {
            point = upTheRope = Vector3.zero;
            if (rope == null) { return false; }
            Vector3 down = rope.RenderDirection;
            // Between the last two steps' grip distances, as the rope's way down and the character are drawn, so the hands
            // stay on the body as it slides down the rope.
            point = rope.Anchor + down * Mathf.Lerp(previousGripDistance, gripDistance, MeridianMotion.Levels.SwingRope.RenderFraction);
            upTheRope = -down;
            return true;
        }
    }

    // This state's place on the character (see MMotionMotor): declared here, beside its ability, so a new
    // ability adds its state in its own file rather than in MMotionMotor.cs.
    public partial class MMotionMotor
    {
        /// <summary>The character's rope swinging state (RopeSwinging).</summary>
        public RopeSwingState ropeSwing { get; } = new RopeSwingState();
    }
}
