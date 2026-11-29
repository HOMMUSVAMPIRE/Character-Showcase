using System;
using UnityEngine;
using static MeridianMotion.Characters.MovementRules;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// Ledges: catching hold of a ledge in mid-air, hanging from it, and climbing up onto it (and climbing over the top
    /// of a climbable surface: see WallClimbing).
    /// </summary>
    [Serializable]
    public class Ledges : MovementComponent
    {
        [Tooltip("Seconds a climb from hanging up onto the ledge takes, at the character's authored size. 0 turns ledge " +
                 "grabbing off")]
        [SerializeField] private float ledgeClimbDuration = 0.7f;
        [Tooltip("The lowest a ledge can be to grab, above the character's feet, as a share of its standing height")]
        [SerializeField] private float ledgeGrabMinHeight = 0.7f;
        [Tooltip("The highest a ledge can be to grab, above the character's feet, as a share of its standing height " +
                 "(about as high as its hands reach)")]
        [SerializeField] private float ledgeGrabMaxHeight = 1.3f;
        [Tooltip("How far below a ledge the character's feet hang from it, as a share of its standing height")]
        [SerializeField] private float ledgeHangHeight = 1.1f;
        [Tooltip("How far (m) in front of the character a ledge's wall can be to grab, at its authored size")]
        [SerializeField] private float ledgeGrabReach = 0.3f;
        [Tooltip("A ledge is only grabbed while the character is rising slower than this (m/s), so a jump passes ledges on " +
                 "the way up and catches them near the top of the jump or falling")]
        [SerializeField] private float ledgeMaxGrabRiseSpeed = 2f;
        [Tooltip("How far (degrees) from facing a ledge's wall head-on the character can be heading and still grab it")]
        [Range(0f, 90f)] [SerializeField] private float ledgeMaxGrabAngle = 50f;
        [Tooltip("How fast (m/s) the character moves into its hanging position once it grabs a ledge, straight below the " +
                 "point of the edge it grabbed, against the wall")]
        [SerializeField] private float ledgeSnapSpeed = 12f;
        [Tooltip("How far (m) past the ledge's edge the character's collider ends up after climbing onto it, at its " +
                 "authored size")]
        [SerializeField] private float ledgeClimbInset = 0.1f;
        [Tooltip("Seconds after letting go of a ledge before one can be grabbed again, so dropping doesn't catch the same ledge")]
        [SerializeField] private float ledgeRegrabDelay = 0.4f;

        [Header("Climbing on input")]
        [Tooltip("Whether a ledge grabbed (or hung from) with the move input toward its wall is climbed at once, without " +
                 "waiting for Jump. With no input, or input away, the character hangs as before")]
        [SerializeField] private bool ledgeClimbOnInput = true;
        [Tooltip("How far (degrees) from straight at the wall the move input can point and still climb at once")]
        [Range(0f, 90f)] [SerializeField] private float ledgeClimbInputAngle = 50f;
        [Tooltip("Seconds a climb started by the move input takes, at the character's authored size: quicker than a climb " +
                 "from hanging (Ledge Climb Duration), as the character goes straight over")]
        [Min(0.05f)] [SerializeField] private float ledgeQuickClimbDuration = 0.4f;
        [Tooltip("The share of the character's speed into the grab it carries on over the top, climbing on input soon " +
                 "enough after grabbing (Ledge Quick Climb Window): 0 stops it dead on top, as a climb from hanging does")]
        [Range(0f, 1f)] [SerializeField] private float ledgeClimbSpeedKept = 0.6f;
        [Tooltip("How soon (s) after grabbing a climb on input still keeps the speed into the grab (Ledge Climb Speed Kept); " +
                 "later, it's a climb from hanging and keeps none")]
        [Min(0f)] [SerializeField] private float ledgeQuickClimbWindow = 0.25f;

        // The share of a climb spent rising to the ledge's height, before moving forward onto it.
        private const float ClimbRiseShare = 0.6f;

        /// <summary>Seconds a climb from hanging up onto the ledge takes, at the character's authored size. 0 turns ledge grabbing off.</summary>
        public float LedgeClimbDuration { get => ledgeClimbDuration; set => ledgeClimbDuration = value; }
        /// <summary>The lowest a ledge can be to grab, above the character's feet, as a share of its standing height.</summary>
        public float LedgeGrabMinHeight => ledgeGrabMinHeight;
        /// <summary>The highest a ledge can be to grab, above the character's feet, as a share of its standing height.</summary>
        public float LedgeGrabMaxHeight => ledgeGrabMaxHeight;
        /// <summary>How far (m) in front of the character a ledge's wall can be to grab, at its authored size.</summary>
        public float LedgeGrabReach => ledgeGrabReach;
        /// <summary>A ledge is only grabbed while the character is rising slower than this (m/s).</summary>
        public float LedgeMaxGrabRiseSpeed => ledgeMaxGrabRiseSpeed;

        public override bool IsActive(MMotionMotor motor) => motor.ledge.IsActive;
        /// <summary>Hanging from a ledge (or climbing up it), the character holds on, and is held up.</summary>
        public override AbilityTraits Traits => AbilityTraits.Supported | AbilityTraits.Attached;
        /// <summary>The events of LedgeHanging and LedgeClimbing starting and ending (see MovementComponent.StateEvents).</summary>
        public override StateEventPair[] StateEvents => stateEvents;
        private static readonly StateEventPair[] stateEvents =
        {
            new(CharacterState.LedgeHanging, MovementEvents.LedgeGrabbed, MovementEvents.LedgeReleased),
            new(CharacterState.LedgeClimbing, MovementEvents.LedgeClimbStarted, MovementEvents.LedgeClimbEnded),
        };

        public override void AdvanceTimers(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            motor.ledge.regrabCooldown = MovementRules.CountDown(motor.ledge.regrabCooldown, step.deltaTime);
        }

        public override void Interrupt(MovementStep step, MMotionMotor motor)
        {
            if (motor.ledge.IsActive) { LetGoOfLedge(motor); }
        }

        /// <summary>
        /// Grabs a ledge the character reaches for in mid-air (heading toward it, its top within reach of the
        /// character's hands, and room to hang below it), and carries on hanging or climbing: hanging, the character
        /// holds still below the ledge (moving with it, if it moves); Jump climbs up onto it (crouched, if there's only
        /// room to crouch on top), and Crouch or steering away from the wall lets go, as does the ledge's object going.
        /// </summary>
        public override bool TakeOver(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            LedgeState ledge = motor.ledge;
            if (!ledge.IsActive && !TryGrabLedge(step, inputs, motor)) { return false; }
            if (ledge.ledge == null || !ledge.ledge.gameObject.activeInHierarchy)
            {
                LetGoOfLedge(motor); // What it belonged to is gone.
                return false;
            }

            MMotionMotor.GetPhysicsPose(ledge.ledge, out Vector3 ledgePosition, out Quaternion ledgeRotation);
            Vector3 wallNormal = ledgeRotation * ledge.localWallNormal;
            wallNormal.y = 0f;
            wallNormal = NormalizedOr(wallNormal, -Facing(step));
            step.directMovementVector = Vector3.zero;
            step.targetRotation = Quaternion.LookRotation(-wallNormal, Vector3.up);

            if (ledge.IsHanging)
            {
                // Standing on something while hanging (a floor just below the hanging position) lets go too.
                bool letGo = step.initialGrounded
                             || Mode.ConsumeCrouchPress(inputs, motor)
                             || Vector3.Dot(InputDirection(step, inputs), wallNormal) > 0.5f;
                if (letGo)
                {
                    LetGoOfLedge(motor);
                    step.initialInertia = Vector3.zero;
                    return false;
                }
                if (Mode.HasFreshJumpPress(inputs, motor))
                {
                    motor.jump.press.Use();
                    TryStartClimb(step, motor, ledgePosition, ledgeRotation);
                }
                else if (ledgeClimbOnInput && ledge.grabTick != motor.StepIndex && TowardTheWall(InputDirection(step, inputs), wallNormal))
                {
                    // Steering into the wall climbs straight over, from the step after the grab (the hands catch first),
                    // keeping some of its speed if it's soon after grabbing (playtests: a hang for a second lost it all).
                    TryStartClimb(step, motor, ledgePosition, ledgeRotation, quick: true);
                }
            }

            if (ledge.IsClimbing) { return Climb(step, motor, ledgePosition, ledgeRotation); }

            // Hanging: move into the hanging position (quickly, but not in one jump), then hold it, without gravity.
            Vector3 hang = ledgePosition + ledgeRotation * ledge.localHangPosition;
            Vector3 move = Vector3.ClampMagnitude(hang - step.initialPosition, ledgeSnapSpeed * motor.SpeedScale * step.deltaTime);
            step.velocityOverride = move / step.deltaTime;
            step.state |= CharacterState.LedgeHanging;
            return true;
        }

        /// <summary>
        /// Grabs a ledge if the character is in mid-air, not rising fast, and heading toward a wall whose top is within
        /// reach of its hands, with room to hang below it.
        /// </summary>
        private bool TryGrabLedge(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            LedgeState ledge = motor.ledge;
            // A wall being slid down doesn't stop its top being grabbed, once the slide has brought it within reach.
            if (ledgeClimbDuration <= 0f || step.initialGrounded || ledge.regrabCooldown > 0f
                || Mode.AbilityInProgressExcept<WallSliding>(motor)) { return false; }
            if (step.initialVelocity.y > ledgeMaxGrabRiseSpeed * motor.SpeedScale) { return false; }

            Vector3 heading = InputDirection(step, inputs);
            heading = NormalizedOr(heading, Facing(step), 0.01f);
            Vector3 feet = step.initialPosition;
            float height = motor.Body.StandingHeight;
            if (!FindLedge(motor, feet, heading, ledgeGrabMinHeight * height, ledgeGrabMaxHeight * height,
                    motor.Body.FrontExtent + ledgeGrabReach * motor.HeightScale, out RaycastHit top, out Vector3 wallNormal, out Vector3 edge))
            {
                return false;
            }

            Vector3 hang = HangPosition(motor, wallNormal, edge);
            if (!motor.CanFitAt(hang)) { return false; }
            HoldLedge(motor, top, wallNormal, edge, hang);
            ledge.grabTick = motor.StepIndex;
            ledge.grabSpeed = Flat(step.initialVelocity).magnitude;
            Mode.InterruptOthers(step, motor, this); // A slide down the wall, the only other thing it can be doing.
            return true;
        }

        /// <summary>Whether the move input points at the wall (its normal toward the character), within Ledge Climb Input Angle.</summary>
        private bool TowardTheWall(Vector3 input, Vector3 wallNormal)
        {
            if (input.sqrMagnitude < 0.25f) { return false; }  // Under half the stick: no climb.
            return Vector3.Angle(input, -wallNormal) <= ledgeClimbInputAngle;
        }

        /// <summary>Where the character's feet hang from a ledge with the given edge and wall normal below it.</summary>
        private Vector3 HangPosition(MMotionMotor motor, Vector3 wallNormal, Vector3 edge)
        {
            Vector3 hang = edge + wallNormal * (motor.Body.FrontExtent + 2f * motor.Skin);
            hang.y = edge.y - ledgeHangHeight * motor.Body.StandingHeight;
            return hang;
        }

        /// <summary>
        /// Takes hold of a ledge found by FindLedge (its top's hit, the wall's normal below it, the point on its edge),
        /// hanging with the feet at hang: from here on the ledge has the character.
        /// </summary>
        private void HoldLedge(MMotionMotor motor, RaycastHit top, Vector3 wallNormal, Vector3 edge, Vector3 hang)
        {
            LedgeState ledge = motor.ledge;
            Vector3 climbTarget = edge - wallNormal * (motor.Body.BackExtent + ledgeClimbInset * motor.HeightScale);
            climbTarget.y = edge.y + motor.Skin;

            // Kept in the ledge's space, so the character hangs on and climbs ledges that move.
            ledge.ledge = top.transform;
            MMotionMotor.GetPhysicsPose(ledge.ledge, out Vector3 ledgePosition, out Quaternion ledgeRotation);
            Quaternion toLedgeSpace = Quaternion.Inverse(ledgeRotation);
            ledge.localHangPosition = toLedgeSpace * (hang - ledgePosition);
            ledge.localClimbTarget = toLedgeSpace * (climbTarget - ledgePosition);
            ledge.localEdge = toLedgeSpace * (edge - ledgePosition);
            ledge.localWallNormal = toLedgeSpace * wallNormal;
            ledge.phase = LedgeState.Phase.Hanging;
            // Taken now, with no speed into it (TryGrabLedge sets the speed, for a grab out of the air), so a hang this
            // falls back to (from a climb over a top) reads its own grab, not the last one.
            ledge.grabTick = motor.StepIndex;
            ledge.grabSpeed = 0f;
            // Holding onto a ledge counts as touching the ground: the character's jumps and air dashes come back.
            GiveBackAirMoves(motor);
            // Hanging is done standing up: a character crouched in the air (walked off an edge crouched) stands to grab.
            motor.crouch.IsCrouched = false;
            motor.crouch.wantsToStand = false;
        }

        /// <summary>
        /// Climbs up over the top of a surface the character is climbing (see WallClimbing), if it has
        /// a walkable top heading toward it, with room to stand or crouch on it: withinReach, a top in the window a ledge
        /// is grabbed in (its hands reaching it, as hanging: the ledge climb's animation starts from there); otherwise
        /// any top from low on the body up (once the grip has climbed past it). With requireFloor, only where there's
        /// something to stand on where the climb ends (off a ladder's top). The ledge climb carries on from where the
        /// character is, as from hanging, and this step is its first. Without room on top
        /// to stand or crouch, the character hangs from the edge instead, holding still this step. Returns whether the
        /// ledge has the character (climbing or hanging).
        /// </summary>
        internal bool TryClimbOverTop(MovementStep step, MMotionMotor motor, Vector3 heading, bool withinReach, bool requireFloor = false)
        {
            if (ledgeClimbDuration <= 0f) { return false; }
            Vector3 feet = step.initialPosition;
            float height = motor.Body.StandingHeight;
            // From low on the body (the wall is there, as the character is climbing it), or the lowest a ledge is grabbed
            // at, to as high as the hands reach.
            float low = (withinReach ? ledgeGrabMinHeight : 0.25f) * height;
            if (!FindLedge(motor, feet, heading, low, ledgeGrabMaxHeight * height,
                    motor.Body.FrontExtent + ledgeGrabReach * motor.HeightScale, out RaycastHit top, out Vector3 wallNormal, out Vector3 edge))
            {
                return false;
            }
            if (requireFloor)
            {
                // Something to stand on where the climb ends (see HoldLedge and TryDropOntoLedge), not open air behind.
                Vector3 target = edge - wallNormal * (motor.Body.BackExtent + ledgeClimbInset * motor.HeightScale);
                target.y = edge.y + motor.Skin;
                if (!TryDropOntoLedge(motor, target, out _)) { return false; }
            }
            HoldLedge(motor, top, wallNormal, edge, HangPosition(motor, wallNormal, edge));
            LedgeState ledge = motor.ledge;
            MMotionMotor.GetPhysicsPose(ledge.ledge, out Vector3 ledgePosition, out Quaternion ledgeRotation);
            TryStartClimb(step, motor, ledgePosition, ledgeRotation);
            step.directMovementVector = Vector3.zero;
            step.targetRotation = Quaternion.LookRotation(-wallNormal, Vector3.up);
            if (ledge.IsClimbing) { return Climb(step, motor, ledgePosition, ledgeRotation); }
            step.velocityOverride = Vector3.zero;
            step.state |= CharacterState.LedgeHanging;
            return true;
        }

        /// <summary>
        /// Looks for a ledge in front of the character: a wall within reach (of its axis) at the bottom of a window of
        /// heights above its feet (low to high: for grabbing, the lowest and highest ledge heights), open space above it
        /// at the top of the window, and a walkable top between the two. Gives the top's hit, the wall's normal
        /// (flattened, pointing toward the character), and the point on the ledge's edge in front of the character.
        /// </summary>
        internal bool FindLedge(MMotionMotor motor, Vector3 feet, Vector3 heading, float low, float high, float reach,
            out RaycastHit top, out Vector3 wallNormal, out Vector3 edge)
        {
            top = default;
            wallNormal = Vector3.zero;
            edge = Vector3.zero;
            if (high <= low) { return false; }

            // A wall in front, low in the window, facing the character.
            if (!motor.Raycast(feet + Vector3.up * low, heading, reach, out RaycastHit wall)) { return false; }
            wallNormal = Flat(wall.normal);
            if (Mathf.Abs(wall.normal.y) > 0.3f || wallNormal.sqrMagnitude < 1e-6f) { return false; }
            wallNormal.Normalize();
            if (Vector3.Angle(heading, -wallNormal) > ledgeMaxGrabAngle) { return false; }

            // Open space above it at the top of the window, out to a little past the wall's face, so the ledge's top is
            // somewhere in between.
            float inset = Mathf.Min(0.1f * motor.HeightScale, motor.Body.FrontExtent);
            float depth = wall.distance + inset;
            Vector3 above = feet + Vector3.up * high;
            if (motor.Raycast(above, heading, depth, out _)) { return false; }

            // The ledge's top, straight down from there: walkable, within the window.
            if (!motor.Raycast(above + heading * depth, Vector3.down, high - low, out top)) { return false; }
            if (!motor.IsWalkable(top.normal)) { return false; }

            edge = new Vector3(wall.point.x, top.point.y, wall.point.z);
            return true;
        }

        /// <summary>
        /// Starts climbing up onto the ledge, if there's room on top to stand, or else to crouch (the climb then ends
        /// crouched). Without room for either, the character keeps hanging.
        /// </summary>
        private void TryStartClimb(MovementStep step, MMotionMotor motor, Vector3 ledgePosition, Quaternion ledgeRotation, bool quick = false)
        {
            LedgeState ledge = motor.ledge;
            Vector3 target = ledgePosition + ledgeRotation * ledge.localClimbTarget;
            // Where the character stands once up: dropped onto whatever is there, so a ledge that's the edge of rising
            // stairs (or any rise within a step) climbs onto them, resting on their edges as walking does. Their next
            // step leaves no room at the edge's own height, so without this the character could hang there but never
            // climb up.
            if (TryDropOntoLedge(motor, target, out Vector3 standing)) { target = standing; ledge.climbToCrouch = false; }
            else if (motor.CanFitAt(target)) { ledge.climbToCrouch = false; }
            else if (motor.CanFitAt(target, BodyPosture.Low(CrouchedHeight))) { ledge.climbToCrouch = true; }
            else { return; }
            ledge.localClimbTarget = Quaternion.Inverse(ledgeRotation) * (target - ledgePosition);

            ledge.phase = LedgeState.Phase.Climbing;
            ledge.climbElapsed = 0f;
            ledge.climbDuration = Mathf.Max((quick ? ledgeQuickClimbDuration : ledgeClimbDuration) * motor.DurationScale, 1e-4f);
            // A quick climb soon after grabbing carries on over the top at a share of the speed into the grab.
            ledge.keepSpeed = quick && motor.SecondsSince(ledge.grabTick) <= ledgeQuickClimbWindow ? ledge.grabSpeed * ledgeClimbSpeedKept : 0f;
            // The climb starts from wherever the character is (it may not have settled into its hanging position yet).
            ledge.localHangPosition = Quaternion.Inverse(ledgeRotation) * (step.initialPosition - ledgePosition);
            if (ledge.climbToCrouch)
            {
                // Crouched from the start, so the collider fits under whatever is low over the ledge.
                motor.crouch.IsCrouched = true;
                motor.crouch.wantsToStand = true;
            }
        }

        /// <summary>
        /// Finds where the character would stand, standing up, on top of the ledge near target: its collider lowered from
        /// up to two steps' height above (clear of stairs' next step, as well as their first) onto the first thing under it, walkable (or the edge of a step, as stairs' are),
        /// with room to stand there.
        /// </summary>
        private static bool TryDropOntoLedge(MMotionMotor motor, Vector3 target, out Vector3 standing)
        {
            standing = target;
            if (!motor.Posture.IsStanding) { return false; } // The sweep would be of a crouched (or lying) body.
            float stepHeight = motor.MaxStepHeight * motor.HeightScale;
            Vector3 from = target + Vector3.up * (2f * stepHeight);
            if (!motor.CanFitAt(from)) { return false; }
            // Target is a skin above the edge's height, and the sweep's collider starts a skin above its feet, so the top
            // is exactly 2 steps and 2 skins below where the sweep starts. A sweep of only that much reached it or missed
            // it by float rounding, depending on the ledge's height: off a ladder whose top was level with a floor, at 3, 8,
            // 10 or 12 m the floor was missed and the character was stuck at the ladder's top (at 4 to 6 m it was found).
            // Two skins further makes sure of it. Hovering over steps, the body's bottom starts the body lift higher still.
            if (!motor.SweepBody(from, Vector3.down, 2f * stepHeight + 4f * motor.Skin + motor.BodyLift, out RaycastHit hit)) { return false; }
            standing = from + Vector3.down * Mathf.Max(0f, hit.distance - motor.Skin);
            // Hovering over steps, the body rests a step above the feet: they go on the ground under it.
            standing = motor.FeetOnGround(standing);
            return motor.CanFitAt(standing);
        }

        /// <summary>
        /// Climbs up onto the ledge: rising up the wall to the ledge's height, then moving forward onto it, over the
        /// climb's duration, without gravity. The character's collision still applies, so nothing is passed through.
        /// </summary>
        private bool Climb(MovementStep step, MMotionMotor motor, Vector3 ledgePosition, Quaternion ledgeRotation)
        {
            LedgeState ledge = motor.ledge;
            ledge.climbElapsed += step.deltaTime;
            // At the end on the step its time runs out (see MovementRules.HasElapsed), not a step after.
            float t = MovementRules.HasElapsed(ledge.climbElapsed, ledge.climbDuration, step.deltaTime) ? 1f : ledge.ClimbProgress;

            Vector3 start = ledgePosition + ledgeRotation * ledge.localHangPosition;
            Vector3 end = ledgePosition + ledgeRotation * ledge.localClimbTarget;
            Vector3 overEdge = new Vector3(start.x, end.y, start.z);
            Vector3 point = t < ClimbRiseShare
                ? Vector3.Lerp(start, overEdge, Mathf.SmoothStep(0f, 1f, t / ClimbRiseShare))
                : Vector3.Lerp(overEdge, end, Mathf.SmoothStep(0f, 1f, (t - ClimbRiseShare) / (1f - ClimbRiseShare)));

            step.velocityOverride = (point - step.initialPosition) / step.deltaTime;
            step.state |= CharacterState.LedgeClimbing;
            if (t >= 1f)
            {
                // On top: the character stands (or crouches) there from the next step, with no momentum left over, but for
                // a quick climb's kept speed, carried on over the top the way it was climbing (away from the wall).
                ledge.phase = LedgeState.Phase.None;
                ledge.ledge = null;
                step.velocityOverride = Vector3.zero;
                step.directMovementVector = point - step.initialPosition;
                if (ledge.keepSpeed > 0f)
                {
                    Vector3 over = NormalizedOr(Flat(-(ledgeRotation * ledge.localWallNormal)), Facing(step));
                    step.velocityOverride = over * ledge.keepSpeed;
                    ledge.keepSpeed = 0f;
                }
            }
            return true;
        }

        /// <summary>The character's collider height crouched, as a share of its standing height (see Crouching).</summary>
        private float CrouchedHeight => SettingsOf<Crouching>().CrouchHeight;

        private void LetGoOfLedge(MMotionMotor motor)
        {
            LedgeState ledge = motor.ledge;
            ledge.phase = LedgeState.Phase.None;
            ledge.ledge = null;
            ledge.regrabCooldown = ledgeRegrabDelay;
        }
    }

    /// <summary>
    /// A ledge being hung from or climbed. Positions are kept in the ledge's own space (the object it belongs to), so
    /// the character hangs on and climbs ledges that move.
    /// </summary>
    public class LedgeState
    {
        /// <summary>Not on a ledge; hanging from one; or climbing up onto it.</summary>
        public enum Phase { None, Hanging, Climbing }

        /// <summary>What the character is doing on the ledge (None when it isn't on one).</summary>
        public Phase phase;
        /// <summary>The object the ledge belongs to (its Rigidbody's, if it has one).</summary>
        public Transform ledge;
        /// <summary>Where the character's feet hang, in the ledge's space.</summary>
        public Vector3 localHangPosition;
        /// <summary>The wall's normal below the ledge, in the ledge's space (pointing out, toward the character).</summary>
        public Vector3 localWallNormal;
        /// <summary>
        /// The point on the ledge's edge the character grabbed (on its top, straight in front of the character), in the
        /// ledge's space: where its hands hold on.
        /// </summary>
        public Vector3 localEdge;
        /// <summary>Where the character's feet end up on top of the ledge after climbing, in the ledge's space.</summary>
        public Vector3 localClimbTarget;
        /// <summary>Seconds since the climb started.</summary>
        public float climbElapsed;
        /// <summary>How long the climb takes, in seconds.</summary>
        public float climbDuration;
        /// <summary>Whether the climb ends crouched (there's room on top to crouch, but not to stand).</summary>
        public bool climbToCrouch;
        /// <summary>Seconds until a ledge can be grabbed again after letting go of one.</summary>
        public float regrabCooldown;
        /// <summary>The step (MMotionMotor.StepIndex) the ledge was grabbed in (NeverTick if never).</summary>
        public long grabTick = MMotionMotor.NeverTick;
        /// <summary>How fast (m/s) the character was moving across the ground's plane as it grabbed.</summary>
        public float grabSpeed;
        /// <summary>The speed (m/s) a quick climb carries on over the top once it's up (0: none).</summary>
        public float keepSpeed;

        /// <summary>Whether the character is hanging from or climbing a ledge.</summary>
        public bool IsActive => phase != Phase.None;

        /// <summary>
        /// Where the grabbed edge is now, in world space, and the wall's normal below it (horizontal, toward the
        /// character), from the ledge's transform: its rendered pose, for visuals such as placing the hands on it.
        /// False when not on a ledge.
        /// </summary>
        public bool TryGetEdge(out Vector3 edge, out Vector3 wallNormal)
        {
            edge = wallNormal = Vector3.zero;
            if (!IsActive || ledge == null) { return false; }
            edge = ledge.position + ledge.rotation * localEdge;
            wallNormal = ledge.rotation * localWallNormal;
            wallNormal.y = 0f;
            if (wallNormal.sqrMagnitude < 1e-6f) { return false; }
            wallNormal.Normalize();
            return true;
        }
        /// <summary>Whether the character is hanging from a ledge.</summary>
        public bool IsHanging => phase == Phase.Hanging;
        /// <summary>Whether the character is climbing up onto a ledge.</summary>
        public bool IsClimbing => phase == Phase.Climbing;
        /// <summary>How far through the climb the character is: 0 at its start, 1 on top.</summary>
        public float ClimbProgress => climbDuration > 0f ? Mathf.Clamp01(climbElapsed / climbDuration) : 0f;
    }

    // This state's place on the character (see MMotionMotor): declared here, beside its ability, so a new
    // ability adds its state in its own file rather than in MMotionMotor.cs.
    public partial class MMotionMotor
    {
        /// <summary>The character's ledge hanging and climbing state (Ledges).</summary>
        public LedgeState ledge { get; } = new LedgeState();
    }
}
