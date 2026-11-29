using System;
using System.Collections.Generic;
using MeridianMotion.Levels;
using UnityEngine;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// Ziplines (see MeridianMotion.Levels.ZiplineCable): catching hold of a zipline's cable in mid-air, and riding along it, downhill, to its
    /// end.
    /// </summary>
    [Serializable]
    public class Ziplines : MovementComponent
    {
        [Tooltip("How far (m) from the character's hands a zipline's cable can pass, at its authored size, for the " +
                 "character to catch hold of it in mid-air. 0 turns ziplines off")]
        [Min(0f)] [SerializeField] private float ziplineGrabReach = 0.6f;
        [Tooltip("How far below the cable the character's feet hang, as a share of its standing height (its hands are on the cable)")]
        [Min(0.1f)] [SerializeField] private float ziplineHangHeight = 1.15f;
        [Tooltip("The slowest (m/s) a ride goes, downhill, at the character's authored size, so a ride along a gentle cable still " +
                 "gets to its end. Uphill (caught heading up the cable) it slows to a stop and comes back down")]
        [Min(0f)] [SerializeField] private float ziplineMinSpeed = 3f;
        [Tooltip("The share of its speed a ride loses each second, to the cable's friction and the air (each zipline also has a top speed)")]
        [Range(0f, 2f)] [SerializeField] private float ziplineDrag = 0.1f;
        [Tooltip("How fast (m/s) the character moves into its hanging position under the cable once it catches hold, at its authored size")]
        [Min(0.1f)] [SerializeField] private float ziplineSnapSpeed = 6f;
        [Tooltip("How fast (m/s) jumping off a zipline sends the character up, at its authored size, on top of the ride's speed")]
        [Min(0f)] [SerializeField] private float ziplineJumpUpSpeed = 8f;
        [Tooltip("Seconds after letting go of a zipline before the same one can be caught again (another can be caught at once)")]
        [Min(0f)] [SerializeField] private float ziplineRegrabDelay = 0.5f;

        // How far (m, at the authored size) from a cable's ends the character lets go of it, so its hands stop short of
        // what holds the cable up.
        private const float ZiplineEndMargin = 0.4f;

        /// <summary>How far (m) from the character's hands a cable can be to catch hold of it, at its authored size. 0 turns ziplines off.</summary>
        public float ZiplineGrabReach { get => ziplineGrabReach; set => ziplineGrabReach = value; }

        /// <summary>The events of a moment it raises (see MovementComponent.OneOffEvents): a jump off the cable.</summary>
        public override MovementEvents OneOffEvents => MovementEvents.Jumped;
        public override bool IsActive(MMotionMotor motor) => motor.zipline.IsRiding;

        /// <summary>The hint's action (jumping up to the cable catches it), label and icon (the UI icon library's).</summary>
        public const string HintAction = "Jump", HintLabel = "Jump to the zipline", HintIcon = "zipline";

        /// <summary>A hint for the nearest cable within hintReach (across the floor, and no higher than a jump: InteractionOffers.JumpHintRise), while the character's free on the ground.</summary>
        public override void AddOffers(MMotionMotor motor, float hintReach, System.Collections.Generic.List<InteractionOffer> offers)
        {
            if (hintReach <= 0f || ziplineGrabReach <= 0f || !InteractionOffers.FreeOnTheGround(motor, this)) { return; }
            InteractionOffers.PoseOf(motor, out Vector3 feet, out _, out _);
            MeridianMotion.Levels.ZiplineCable nearest = null;
            Vector3 at = Vector3.zero;
            float best = 0f;
            System.Collections.Generic.IReadOnlyList<MeridianMotion.Levels.ZiplineCable> all = MeridianMotion.Levels.ZiplineCable.All;
            for (int i = 0; i < all.Count; i++)
            {
                MeridianMotion.Levels.ZiplineCable candidate = all[i];
                Vector3 point = candidate.ClosestPoint(feet, out _);
                if (!InteractionOffers.InHintReach(motor, feet, point, hintReach, InteractionOffers.JumpHintRise, out float distance)) { continue; }
                if (!InteractionOffers.Nearer(distance, point, nearest != null, best, at)) { continue; }
                nearest = candidate; at = point; best = distance;
            }
            if (nearest != null) { offers.Add(new InteractionOffer(OfferKind.Hint, HintAction, HintLabel, HintIcon, nearest, at, best)); }
        }
        /// <summary>Riding, the character holds on to the cable, which holds it up.</summary>
        public override AbilityTraits Traits => AbilityTraits.Supported | AbilityTraits.Attached;
        /// <summary>The events of Ziplining starting and ending (see MovementComponent.StateEvents).</summary>
        public override StateEventPair[] StateEvents => stateEvents;
        private static readonly StateEventPair[] stateEvents =
        {
            new(CharacterState.Ziplining, MovementEvents.ZiplineStarted, MovementEvents.ZiplineEnded),
        };

        public override void AdvanceTimers(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            motor.zipline.regrabCooldown = MovementRules.CountDown(motor.zipline.regrabCooldown, step.deltaTime);
        }

        public override void Interrupt(MovementStep step, MMotionMotor motor)
        {
            if (motor.zipline.IsRiding) { LetGoOfZipline(motor); }
        }

        /// <summary>
        /// Catches hold of a zipline's cable the character's hands reach in mid-air, and rides it: hanging below the cable,
        /// facing the way it rides, speeding up downhill (gravity along the cable, less drag, at least the ride's
        /// slowest speed downhill, at most the zipline's top speed), until it reaches the end it's heading for and lets go,
        /// carrying on at the ride's speed. Jump lets go with a jump; Crouch lets go and drops; so does touching the
        /// ground, or being stopped by a wall or ceiling. Catching hold gives back the character's jumps and air dashes.
        /// </summary>
        public override bool TakeOver(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            ZiplineState ride = motor.zipline;
            bool caught = false;
            if (!ride.IsRiding)
            {
                if (!TryCatchZipline(step, motor)) { return false; }
                caught = true;
            }
            ZiplineCable line = ride.line;
            if (line == null || !line.isActiveAndEnabled)
            {
                LetGoOfZipline(motor); // What it was riding is gone: it falls on at the speed it was going.
                return false;
            }

            float dt = step.deltaTime;
            Vector3 direction = line.Direction;
            if (!caught)
            {
                ride.elapsed += dt;
                bool stopped = (step.previousCollisions & (CollisionFlags.Sides | CollisionFlags.Above)) != 0;
                if (step.initialGrounded || stopped || Mode.ConsumeCrouchPress(inputs, motor))
                {
                    LetGoOfZipline(motor);
                    return false;
                }
                if (Mode.HasFreshJumpPress(inputs, motor))
                {
                    LetGoOfZipline(motor);
                    MovementRules.JumpOff(step, motor,
                        direction * ride.speed + Vector3.up * (ziplineJumpUpSpeed * motor.SpeedScale), MovementEvents.Jumped);
                    return true;
                }
            }

            // Gravity along the cable speeds the ride up downhill and slows it uphill; drag takes a share of its speed.
            float g = Mode.GravityAcceleration(motor);
            ride.speed += -g * direction.y * dt;
            ride.speed -= ride.speed * ziplineDrag * dt;
            // The way the cable runs downhill (along a level one, the way the ride is going): at least the slowest speed
            // that way, so a ride never stops part way. Heading uphill, it's left to slow, stop and come back.
            float downhill = direction.y < -1e-3f ? 1f : direction.y > 1e-3f ? -1f : (ride.speed >= 0f ? 1f : -1f);
            float slowest = ziplineMinSpeed * motor.SpeedScale;
            if (ride.speed * downhill >= 0f && Mathf.Abs(ride.speed) < slowest) { ride.speed = downhill * slowest; }
            ride.speed = Mathf.Clamp(ride.speed, -line.MaxSpeed, line.MaxSpeed);

            float length = line.Length;
            float margin = Mathf.Min(ZiplineEndMargin * motor.HeightScale, 0.5f * length);
            ride.along += ride.speed * dt;
            bool reachedEnd = (ride.speed > 0f && ride.along >= length - margin) || (ride.speed < 0f && ride.along <= margin);
            ride.along = Mathf.Clamp(ride.along, margin, length - margin);

            // Along the cable at the ride's speed, closing in on hanging straight below it (quickly, but not in one jump,
            // from wherever the character caught hold).
            Vector3 feet = step.initialPosition;
            Vector3 travel = direction * (ride.speed * dt);
            Vector3 hang = line.PointAt(ride.along) - Vector3.up * (ziplineHangHeight * motor.Body.StandingHeight);
            Vector3 correction = Vector3.ClampMagnitude(hang - (feet + travel), ziplineSnapSpeed * motor.SpeedScale * dt);
            step.velocityOverride = (travel + correction) / dt;
            step.directMovementVector = Vector3.zero;

            Vector3 facing = direction * (ride.speed < 0f ? -1f : 1f);
            facing.y = 0f;
            if (facing.sqrMagnitude > 1e-4f) { step.targetRotation = Quaternion.LookRotation(facing.normalized, Vector3.up); }

            if (reachedEnd)
            {
                // Off the end, carrying on at the ride's speed.
                LetGoOfZipline(motor);
                step.velocityOverride = direction * ride.speed;
                return true;
            }
            step.state |= CharacterState.Ziplining;
            return true;
        }

        /// <summary>
        /// Catches hold of the nearest zipline cable the character's hands reach in mid-air this step (between where they
        /// are and where they're going: a fast fall passes a cable in less than a step), with room to hang below it. Not
        /// the one let go of last, until the regrab delay is over.
        /// </summary>
        private bool TryCatchZipline(MovementStep step, MMotionMotor motor)
        {
            ZiplineState ride = motor.zipline;
            if (ziplineGrabReach <= 0f || step.initialGrounded
                || Mode.AbilityInProgressExcept<WallSliding, Dashing>(motor)) { return false; }

            float dt = step.deltaTime;
            float hangHeight = ziplineHangHeight * motor.Body.StandingHeight;
            Vector3 grip = step.initialPosition + Vector3.up * hangHeight;
            Vector3 gripNext = grip + step.initialVelocity * dt;
            float reach = ziplineGrabReach * motor.HeightScale;
            float margin = ZiplineEndMargin * motor.HeightScale;

            ZiplineCable best = null;
            float bestSqrDistance = reach * reach, bestAlong = 0f;
            // Indexed, not foreach: All is an IReadOnlyList, whose enumerator is boxed, an allocation every step in the air.
            IReadOnlyList<ZiplineCable> lines = ZiplineCable.All;
            for (int i = 0; i < lines.Count; i++)
            {
                ZiplineCable line = lines[i];
                if (line == null || (line == ride.lastLine && ride.regrabCooldown > 0f)) { continue; }
                float length = line.Length;
                if (length <= 2f * margin) { continue; }
                Vector3 direction = line.Direction;
                Vector3 from = line.Start + direction * margin, to = line.End - direction * margin;
                float sqrDistance = MovementRules.SqrDistanceBetweenSegments(from, to, grip, gripNext, out float onCable, out _);
                // The nearest; of two as near, the first by where it is (StableOrder), not the order they were enabled in.
                if (sqrDistance > bestSqrDistance || (sqrDistance == bestSqrDistance && best != null && StableOrder.Compare(line.Start, best.Start) >= 0)) { continue; }
                best = line;
                bestSqrDistance = sqrDistance;
                bestAlong = margin + onCable * (length - 2f * margin);
            }
            if (best == null) { return false; }
            Vector3 hang = best.PointAt(bestAlong) - Vector3.up * hangHeight;
            if (!motor.CanFitAt(hang)) { return false; }

            ride.line = best;
            ride.along = bestAlong;
            // The ride starts at the character's speed along the cable, either way.
            ride.speed = Vector3.Dot(step.initialVelocity, best.Direction);
            ride.elapsed = 0f;
            MovementRules.AttachToLine(step, motor, this);
            return true;
        }

        /// <summary>Lets go of the zipline ridden; the same one can't be caught again for the regrab delay.</summary>
        private void LetGoOfZipline(MMotionMotor motor)
        {
            ZiplineState ride = motor.zipline;
            ride.lastLine = ride.line;
            ride.line = null;
            ride.regrabCooldown = ziplineRegrabDelay;
        }
    }

    /// <summary>
    /// A zipline being ridden, and the delay before the last one let go of can be caught again. The character hangs from
    /// a point on the cable, the given distance along it from its start, moving along it at speed (m/s, positive toward
    /// its end).
    /// </summary>
    public class ZiplineState
    {
        /// <summary>The zipline ridden (null when not riding one).</summary>
        public MeridianMotion.Levels.ZiplineCable line;
        /// <summary>How far (m) along the cable from its start the character hangs.</summary>
        public float along;
        /// <summary>How fast (m/s) the character moves along the cable, positive toward its end.</summary>
        public float speed;
        /// <summary>Seconds since catching hold.</summary>
        public float elapsed;
        /// <summary>The zipline last let go of, which can't be caught again until regrabCooldown runs out.</summary>
        public MeridianMotion.Levels.ZiplineCable lastLine;
        /// <summary>Seconds until lastLine can be caught again.</summary>
        public float regrabCooldown;

        /// <summary>Whether the character is riding a zipline.</summary>
        public bool IsRiding => line != null;

        /// <summary>
        /// Where the hands hold the cable for a character whose feet are at feet (its rendered pose: the cable doesn't
        /// move, but the character's rendered position lags its physics one): the point straight above them. And the way
        /// it's riding along the cable (unit length). False when not riding.
        /// </summary>
        public bool TryGetGrip(Vector3 feet, out Vector3 point, out Vector3 travel)
        {
            point = travel = Vector3.zero;
            if (line == null) { return false; }
            point = line.PointAbove(feet);
            travel = line.Direction * (speed < 0f ? -1f : 1f);
            return true;
        }
    }

    // This state's place on the character (see MMotionMotor): declared here, beside its ability, so a new
    // ability adds its state in its own file rather than in MMotionMotor.cs.
    public partial class MMotionMotor
    {
        /// <summary>The character's zipline riding state (Ziplines).</summary>
        public ZiplineState zipline { get; } = new ZiplineState();
    }
}
