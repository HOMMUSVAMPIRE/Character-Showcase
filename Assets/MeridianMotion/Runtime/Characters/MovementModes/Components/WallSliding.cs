using System;
using UnityEngine;
using static MeridianMotion.Characters.MovementRules;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// Wall sliding: running into a wall head-on in mid-air slides slowly down it, and jumping kicks off it, upward.
    /// </summary>
    [Serializable]
    public class WallSliding : MovementComponent
    {
        [Tooltip("The fastest (m/s) the character slides down a wall, at its authored size")]
        [SerializeField] private float wallSlideSpeed = 2.5f;
        [Tooltip("How quickly (m/s²) a fall is braked down to the slide speed on hitting a wall, at the character's authored size")]
        [SerializeField] private float wallSlideBraking = 30f;
        [Tooltip("The longest a slide down a wall lasts, in seconds, before the character falls off it. 0 turns wall sliding off")]
        [SerializeField] private float wallSlideMaxDuration = 3f;
        [Tooltip("How far (degrees) from heading straight into a wall the character can be and still slide down it (more " +
                 "glancing, it can wall-run along it instead)")]
        [Range(0f, 80f)] [SerializeField] private float wallSlideMaxAngle = 45f;
        [Tooltip("How far (m) in front of the character a wall can be to slide down it, at its authored size")]
        [SerializeField] private float wallSlideCheckDistance = 0.2f;
        [Tooltip("Whether every wall can be slid down (and jumped off). Off, only walls marked for it can (a Traversable " +
                 "Wall with Wall Slide on, on the wall or a parent), so a level says where wall slides and wall jumps go")]
        [SerializeField] private bool wallSlideOnAnyWall;
        [Tooltip("A slide down a wall only starts this high (m) or more above the ground, at the character's authored size")]
        [SerializeField] private float wallSlideMinHeight = 0.5f;
        [Tooltip("How fast (m/s) jumping off a wall the character is sliding down launches it upward")]
        [SerializeField] private float wallSlideJumpUpSpeed = 12f;
        [Tooltip("How fast (m/s) jumping off a wall the character is sliding down pushes it away from the wall")]
        [SerializeField] private float wallSlideJumpAwaySpeed = 9f;
        [Tooltip("How many times in a row the character can jump off the same wall it's sliding down before it touches the " +
                 "ground again (steering back into the wall after a jump slides down it again, so this limits climbing a " +
                 "wall in hops). Kicking off another wall, as up a chimney, starts the count again. 0 = no jumping off walls.")]
        [Min(0)] [SerializeField] private int wallSlideMaxJumps = 3;
        [Tooltip("Seconds after letting go of a wall (or jumping off it) before the character can slide down one again")]
        [SerializeField] private float wallSlideCooldown = 0.25f;
        [Tooltip("Seconds the character has to keep steering away from the wall before it lets go of a slide, so turning " +
                 "toward where to jump doesn't drop it off. Jumping and Crouch are at once")]
        [Min(0f)] [SerializeField] private float wallSlideReleaseDelay = 0.25f;
        [Tooltip("A slide starts on hitting a wall moving into it at least this fast (m/s, at the character's authored " +
                 "size), within the slide's angle of head-on, whatever the steering; slower, steering into the wall starts it")]
        [SerializeField] private float wallSlideMinApproachSpeed = 1f;
        [Tooltip("A slide only starts rising slower than this (m/s, at the character's authored size): a jump into a wall " +
                 "carries on up it, and is caught near the top of its rise, carrying on rising under gravity into the slide")]
        [SerializeField] private float wallSlideMaxStartRiseSpeed = 3f;

        // How long (seconds, at the authored size) the speed the character hit a wall with is remembered for starting a
        // slide: the wall removes it at once, and a slide can't always start the moment it's hit (a kick off one wall
        // reaches the other side of a chimney before the slide's cooldown is over).
        private const float WallSlideApproachMemory = 0.3f;

        // How far into the ledge-grab window (0 = its lowest height, 1 = its highest) a wall has to reach, above the
        // character's feet, to be slid down: high enough that it's against the body, not a low wall's top caught with the
        // legs (see TryStartWallSlide), and a little above the window's bottom so a top just coming within reach is
        // grabbed rather than slid past.
        private const float WallSlideBodyReachShare = 0.25f;

        /// <summary>The fastest (m/s) the character slides down a wall, at its authored size.</summary>
        public float WallSlideSpeed { get => wallSlideSpeed; set => wallSlideSpeed = value; }
        /// <summary>The longest a slide down a wall lasts, in seconds. 0 turns wall sliding off.</summary>
        public float WallSlideMaxDuration { get => wallSlideMaxDuration; set => wallSlideMaxDuration = value; }
        /// <summary>Whether every wall can be slid down, or only those marked for it (a Levels.TraversableWall with Wall Slide on).</summary>
        public bool WallSlideOnAnyWall { get => wallSlideOnAnyWall; set => wallSlideOnAnyWall = value; }

        /// <summary>The events of a moment it raises (see MovementComponent.OneOffEvents): a jump off the wall (MovementRules.JumpOffWall).</summary>
        public override MovementEvents OneOffEvents => MovementEvents.WallJumped;
        public override bool IsActive(MMotionMotor motor) => motor.wallSlide.IsWallSliding;
        /// <summary>Sliding down it, the wall holds the character up (it slides, rather than falls).</summary>
        public override AbilityTraits Traits => AbilityTraits.Supported;
        /// <summary>The events of WallSliding starting and ending (see MovementComponent.StateEvents).</summary>
        public override StateEventPair[] StateEvents => stateEvents;
        private static readonly StateEventPair[] stateEvents =
        {
            new(CharacterState.WallSliding, MovementEvents.WallSlideStarted, MovementEvents.WallSlideEnded),
        };

        public override void AdvanceTimers(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            WallSlideState slide = motor.wallSlide;
            if (step.initialGrounded) { slide.jumpsUsed = 0; slide.hasLastWall = false; }
            slide.cooldownRemaining = MovementRules.CountDown(slide.cooldownRemaining, step.deltaTime);
        }

        public override void Interrupt(MovementStep step, MMotionMotor motor)
        {
            if (motor.wallSlide.IsWallSliding) { EndWallSlide(motor); }
        }

        /// <summary>
        /// Starts a slide down a wall when the character, in mid-air (falling, or rising slowly) and high enough above the
        /// ground, hits a wall in front of it near head-on (moving into it, as it hit it, or steering into it if it isn't
        /// moving much), and carries it on: the character
        /// is pressed against the wall facing it, its fall braked down to the slide speed, until it lands, the wall ends,
        /// it has steered away from the wall for the release delay, presses Crouch, or has slid for the slide's longest
        /// time. Jumping kicks off the wall, upward and away from it, up to a number of times before landing, and gives
        /// back the character's air jumps only off a different wall from the last one jumped off (since landing): so
        /// kicking between facing walls climbs them, but hopping back up the same wall takes the character's own jumps
        /// (or dashes) each time. Air steering comes back only gradually after a kick. Having slid off the end of its time on a wall, or dropped from
        /// it with Crouch, the character doesn't slide down that wall again before landing. Only walls that reach up the
        /// character's body are slid down, and the wall's top can still be grabbed during a slide, if it's within reach.
        /// </summary>
        public override bool TakeOver(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            WallSlideState slide = motor.wallSlide;
            RememberApproach(step, slide, motor.StepIndex);
            if (!slide.IsWallSliding && !TryStartWallSlide(step, inputs, motor)) { return false; }

            Vector3 feet = step.initialPosition;
            if (step.initialGrounded || !FindWallAhead(motor, feet, -slide.wallNormal, out Vector3 normal, out Vector3 point))
            {
                EndWallSlide(motor);
                return false;
            }
            slide.wallNormal = normal;
            slide.wallPoint = point;
            slide.elapsed += step.deltaTime;

            Vector3 steer = InputDirection(step, inputs);
            // Sliding off the end of its time, or dropping off with Crouch, the character falls: it doesn't slide down
            // the same wall again before it touches the ground (or that time would mean nothing). Steering away is
            // only letting go, and steering back in slides on.
            bool dropped = slide.elapsed > wallSlideMaxDuration * motor.DurationScale
                           || Mode.ConsumeCrouchPress(inputs, motor);
            // Steering away only lets go once it's lasted the release delay.
            bool steeringAway = Vector3.Dot(steer, normal) > 0.5f;
            slide.releaseTime = steeringAway ? slide.releaseTime + step.deltaTime : 0f;
            if (dropped || (steeringAway && slide.releaseTime >= wallSlideReleaseDelay))
            {
                EndWallSlide(motor);
                if (dropped)
                {
                    slide.lastWallNormal = normal;
                    slide.hasLastWall = true;
                }
                return false;
            }

            // Only so many kicks in a row off the same wall; off another wall (up a chimney), the count starts again.
            int jumpsInARow = JumpedOffThisWallLast(motor, normal) ? slide.jumpsUsed : 0;
            if (Mode.HasFreshJumpPress(inputs, motor) && jumpsInARow < wallSlideMaxJumps)
            {
                slide.jumpsUsed = jumpsInARow;
                WallSlideJump(step, motor, normal);
                return true;
            }

            // Slide down: a faster fall is braked down to the slide speed, a slower one speeds up to it under gravity.
            float slideSpeed = wallSlideSpeed * motor.SpeedScale;
            float fall = step.initialInertia.y;
            fall = fall > -slideSpeed
                ? Mathf.Max(-slideSpeed, fall - Mode.GravityAcceleration(motor) * step.deltaTime)
                : Mathf.MoveTowards(fall, -slideSpeed, wallSlideBraking * motor.AccelerationScale * step.deltaTime);
            step.velocityOverride = Vector3.up * fall - normal * (WallStickSpeed * motor.SpeedScale);
            step.directMovementVector = Vector3.zero;
            step.targetRotation = Quaternion.LookRotation(-normal, Vector3.up);
            step.state |= CharacterState.WallSliding;
            return true;
        }

        /// <summary>
        /// Starts a slide down a wall if the character is falling in mid-air, high enough above the ground, and heading
        /// into a wall just in front of it near head-on: steering into it, or moving toward it.
        /// </summary>
        private bool TryStartWallSlide(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            WallSlideState slide = motor.wallSlide;
            if (wallSlideMaxDuration <= 0f || step.initialGrounded || slide.cooldownRemaining > 0f
                || motor.crouch.IsCrouched || Mode.AbilityInProgress(motor))
            {
                return false;
            }
            Vector3 inertia = step.initialInertia;
            // Rising fast into a wall carries on rising; the slide starts near the top of the rise, or falling.
            if (inertia.y > wallSlideMaxStartRiseSpeed * motor.SpeedScale) { return false; }

            // Which way the character is heading: as it hit (or is moving toward) the wall, if that's fast enough, so a
            // slide comes of running or jumping into a wall whatever the steering; or else as steered, or as it faces.
            Vector3 steer = InputDirection(step, inputs);
            Vector3 approach = Approach(step, slide, motor);
            bool approaching = approach.magnitude >= wallSlideMinApproachSpeed * motor.SpeedScale;
            Vector3 heading = approaching ? approach.normalized
                : NormalizedOr(steer, Facing(step), 0.01f);
            Vector3 feet = step.initialPosition;
            if (!FindWallAhead(motor, feet, heading, out Vector3 normal, out Vector3 point)) { return false; }
            if (Vector3.Angle(heading, -normal) > wallSlideMaxAngle) { return false; }
            if (slide.hasLastWall && Vector3.Angle(normal, slide.lastWallNormal) < SameWallAngle) { return false; }
            bool movingIn = approaching && Vector3.Dot(approach, -normal) >= wallSlideMinApproachSpeed * motor.SpeedScale;
            bool steeringIn = !approaching && Vector3.Dot(steer, -normal) >= 0.5f;
            if (!steeringIn && !movingIn) { return false; }
            // Only a wall up against the character's body: one reaching a little higher than the lowest ledge it could
            // grab. The capsule sweep above also finds the top edge of a low wall caught with the legs, and sliding down
            // that, the character hung beside it from its knees, and was still sliding once the top came within reach
            // of its hands. A wall that low is vaulted over (see Vaulting), or fallen past until its
            // top can be grabbed. A little higher, so a top just coming within reach is grabbed (the ledge is tried
            // first) rather than slid past on the step it's at the very bottom of the grab window.
            // The window a ledge is grabbed in, whether or not ledges are (see Ledges).
            Ledges ledges = SettingsOf<Ledges>();
            float bodyHeight = Mathf.Lerp(ledges.LedgeGrabMinHeight, ledges.LedgeGrabMaxHeight, WallSlideBodyReachShare) * motor.Body.StandingHeight;
            float bodyReach = motor.Body.FrontExtent + wallSlideCheckDistance * motor.HeightScale + 2f * motor.Skin;
            if (!motor.Raycast(feet + Vector3.up * bodyHeight, -normal, bodyReach, out _)) { return false; }

            float minHeight = wallSlideMinHeight * motor.HeightScale;
            if (motor.Raycast(feet + Vector3.up * motor.Skin, Vector3.down, minHeight + motor.Skin, out _)) { return false; }

            slide.IsWallSliding = true;
            slide.elapsed = 0f;
            slide.releaseTime = 0f;
            slide.wallNormal = normal;
            slide.wallPoint = point;
            return true;
        }

        /// <summary>
        /// Remembers how the character is moving (horizontally) while it's moving: hitting a wall stops it, and the
        /// speed it hit with is what a slide starts from (see Approach).
        /// </summary>
        private static void RememberApproach(MovementStep step, WallSlideState slide, long now)
        {
            Vector3 inertia = step.initialInertia;
            Vector3 horizontal = Flat(inertia);
            if (step.initialGrounded) { slide.approachTick = MMotionMotor.NeverTick; return; }
            if (horizontal.sqrMagnitude > 0.25f)
            {
                slide.approachVelocity = horizontal;
                slide.approachTick = now;
            }
        }

        /// <summary>
        /// How the character is coming at a wall (horizontally): as it's moving now, or the faster of that and how it
        /// was moving within the approach memory (before a wall stopped it).
        /// </summary>
        internal static Vector3 Approach(MovementStep step, WallSlideState slide, MMotionMotor motor)
        {
            Vector3 inertia = step.initialInertia;
            Vector3 moving = Flat(inertia);
            bool remembered = motor.SecondsSince(slide.approachTick) <= WallSlideApproachMemory * motor.DurationScale;
            return remembered && slide.approachVelocity.sqrMagnitude > moving.sqrMagnitude ? slide.approachVelocity : moving;
        }

        /// <summary>
        /// Whether there's a wall to slide down in front of the character in the given direction (within the check
        /// distance, and upright enough), its normal, flattened (pointing away from the wall), and where it was hit.
        /// </summary>
        private bool FindWallAhead(MMotionMotor motor, Vector3 feet, Vector3 direction, out Vector3 normal, out Vector3 point)
        {
            normal = point = Vector3.zero;
            float reach = wallSlideCheckDistance * motor.HeightScale + motor.Skin;
            // As upright as a wall run's wall, whether or not walls are run along (see WallRunning).
            float maxTilt = SettingsOf<WallRunning>().WallRunMaxWallTilt;
            if (!MovementRules.FindUprightWall(motor, feet, direction, reach, maxTilt, out RaycastHit hit, out normal)) { return false; }
            // Only down a wall marked for it, unless any will do (see WallRunning's the same).
            if (!wallSlideOnAnyWall && !Levels.TraversableWall.AllowsWallSlide(hit.collider)) { return false; }
            point = hit.point;
            return true;
        }

        /// <summary>
        /// Kicks off the wall: upward, and away from it. The jump is the ground jump, and gives the air jumps back (see
        /// MovementRules.JumpOff), and its air dashes too, as a wall run does, but only off a different wall from the last one
        /// jumped off since landing: kicking off a wall, jumping back onto it higher and kicking off again, the jumps given back
        /// each time climbed any wall.
        /// Air steering comes back gradually, as after a wall run's jump.
        /// </summary>
        private void WallSlideJump(MovementStep step, MMotionMotor motor, Vector3 normal)
        {
            EndWallSlide(motor);
            motor.wallSlide.jumpsUsed++;
            // Air dashes come back with the jumps, under the same rule (off a different wall from the last): given back
            // for every slide, hopping up one wall would have a dash each time on top of the character's own jumps.
            bool newWall = !JumpedOffThisWallLast(motor, normal);
            if (newWall) { GiveBackAirMoves(motor); }
            MovementRules.JumpOffWall(step, motor,
                normal * (wallSlideJumpAwaySpeed * motor.SpeedScale) + Vector3.up * (wallSlideJumpUpSpeed * motor.SpeedScale),
                normal, normal, givesBackJumps: newWall);
        }

        private void EndWallSlide(MMotionMotor motor)
        {
            motor.wallSlide.IsWallSliding = false;
            motor.wallSlide.cooldownRemaining = wallSlideCooldown;
        }
    }

    /// <summary>A slide down a wall in progress, the cooldown before the next, and the jumps off walls made since landing.</summary>
    public class WallSlideState
    {
        /// <summary>Whether the character is sliding down a wall.</summary>
        public bool IsWallSliding;
        /// <summary>Seconds since the slide started.</summary>
        public float elapsed;
        /// <summary>How long, in seconds, the character has been steering away from the wall.</summary>
        public float releaseTime;
        /// <summary>Seconds until the character can slide down a wall again.</summary>
        public float cooldownRemaining;
        /// <summary>The wall's normal (horizontal, unit length, pointing away from the wall toward the character).</summary>
        public Vector3 wallNormal;
        /// <summary>The point of the wall in front of the character.</summary>
        public Vector3 wallPoint;
        /// <summary>Jumps in a row off the same wall while sliding down it since the character last touched the ground.</summary>
        public int jumpsUsed;
        /// <summary>
        /// How the character was last moving (horizontally, m/s) in mid-air: what it hit a wall with, after the wall
        /// stopped it.
        /// </summary>
        public Vector3 approachVelocity;
        /// <summary>The step (MMotionMotor.StepIndex) approachVelocity was last recorded in (NeverTick for none).</summary>
        public long approachTick = MMotionMotor.NeverTick;
        /// <summary>
        /// A wall (its normal) the character slid off the end of, or dropped from: not slid down again until it touches
        /// the ground.
        /// </summary>
        public Vector3 lastWallNormal;
        /// <summary>Whether lastWallNormal holds a wall.</summary>
        public bool hasLastWall;
    }

    // This state's place on the character (see MMotionMotor): declared here, beside its ability, so a new
    // ability adds its state in its own file rather than in MMotionMotor.cs.
    public partial class MMotionMotor
    {
        /// <summary>The character's wall sliding state (WallSliding).</summary>
        public WallSlideState wallSlide { get; } = new WallSlideState();
    }
}
