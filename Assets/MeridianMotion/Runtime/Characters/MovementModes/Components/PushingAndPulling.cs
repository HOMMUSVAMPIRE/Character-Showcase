using System;
using MeridianMotion.Levels;
using UnityEngine;
using static MeridianMotion.Characters.MovementRules;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// Pushing and pulling: holding the grab button by a large object (a MeridianMotion.Levels.PushableBlock) takes hold of it, and
    /// movement input toward or away from it pushes or pulls it along the ground.
    /// </summary>
    [Serializable]
    public class PushingAndPulling : MovementComponent
    {
        [Tooltip("How fast (m/s) the character pushes or pulls an object, at its authored size, before the object's own " +
                 "speed multiplier (lower for heavier objects)")]
        [SerializeField] private float pushPullSpeed = 1.8f;
        [Tooltip("How far (m) in front of the character an object can be to take hold of it, at its authored size. 0 turns " +
                 "pushing and pulling off")]
        [SerializeField] private float grabReach = 0.25f;
        [Tooltip("How far (degrees) from facing an object's side head-on the character can be and still take hold of it")]
        [Range(0f, 90f)] [SerializeField] private float grabMaxAngle = 50f;

        // How far (m, at the authored size) the character can end up from where it holds the object (the object was
        // stopped by something the character wasn't, say) before it lets go.
        private const float MaxHoldDrift = 0.15f;

        /// <summary>How fast (m/s) the character pushes or pulls an object, before the object's own speed multiplier.</summary>
        public float PushPullSpeed { get => pushPullSpeed; set => pushPullSpeed = value; }

        public override bool IsActive(MMotionMotor motor) => motor.pushPull.IsGrabbing;
        /// <summary>Pushing or pulling, the character holds on to the crate.</summary>
        public override AbilityTraits Traits => AbilityTraits.Attached;
        /// <summary>The events of Grabbing starting and ending (see MovementComponent.StateEvents).</summary>
        public override StateEventPair[] StateEvents => stateEvents;
        private static readonly StateEventPair[] stateEvents =
        {
            new(CharacterState.Grabbing, MovementEvents.GrabStarted, MovementEvents.GrabEnded),
        };

        public override void Interrupt(MovementStep step, MMotionMotor motor)
        {
            if (motor.pushPull.IsGrabbing) { LetGo(motor); }
        }

        /// <summary>
        /// Takes hold of an object in front of the character while the grab button is held on the ground, and moves
        /// with it: movement input toward the object pushes it, and away from it pulls it (if it can be pulled), at
        /// the push and pull speed; sideways input does nothing. The character faces the object and can't jump, dash,
        /// crouch or roll while holding it. Letting go of the button, leaving the ground, or the object losing the
        /// ground under it (pushed off an edge, it falls) lets go.
        /// </summary>
        public override bool TakeOver(MovementStep step, StepInputs inputs, MMotionMotor motor)
        {
            PushPullState grab = motor.pushPull;
            bool held = inputs.interact != null && inputs.interact.held;
            if (!grab.IsGrabbing)
            {
                if (!TryGrab(step, held, motor)) { return false; }
            }
            else if (!held || !step.initialGrounded || !grab.target.isActiveAndEnabled || !grab.target.IsSupported)
            {
                LetGo(motor);
                return false;
            }

            PushableBlock target = grab.target;
            Vector3 toward = -grab.faceNormal;
            // Where the character holds the object, which it keeps to as the object moves.
            Vector3 drift = target.Position + target.Rotation * grab.localHoldOffset - step.initialPosition;
            drift.y = 0f;
            if (drift.magnitude > MaxHoldDrift * motor.HeightScale)
            {
                LetGo(motor);
                return false;
            }

            float along = Vector3.Dot(InputDirection(step, inputs), toward);
            if (along < 0f && !target.CanBePulled) { along = 0f; }
            Vector3 direction = along >= 0f ? toward : -toward;
            float distance = Mathf.Abs(along) * pushPullSpeed * motor.SpeedScale * target.SpeedMultiplier * step.deltaTime;
            // Pushing goes only as far as the object can: the character's own collision ignores the object it holds.
            if (along > 0f) { distance = target.FreeDistance(direction, distance); }

            Vector3 inertia = step.initialInertia;
            step.initialInertia = new Vector3(0f, inertia.y, 0f);
            // The drift is made up by the character alone (see AfterMovementResolved).
            grab.holdCorrection = drift;
            step.directMovementVector = direction * distance + drift;
            step.targetRotation = Quaternion.LookRotation(toward, Vector3.up);
            step.state |= CharacterState.Grabbing | CharacterState.Moving;
            return true;
        }

        /// <summary>
        /// Moves the held object with the character, by however far the character moved toward or away from it this step
        /// (it may have been blocked; the object goes no further than it can either).
        /// </summary>
        public override void AfterMovementResolved(MovementStep step, MMotionMotor motor)
        {
            PushPullState grab = motor.pushPull;
            if (!grab.IsGrabbing || !step.state.HasAny(CharacterState.Grabbing)) { return; }
            Vector3 toward = -grab.faceNormal;
            float along = Vector3.Dot(step.finalMovementVector - grab.holdCorrection, toward);
            if (Mathf.Abs(along) > 1e-6f) { grab.target.Move(toward * along); }
        }

        /// <summary>
        /// Takes hold of an object if the grab button is held on the ground and the character faces one of its sides,
        /// close enough to reach it.
        /// </summary>
        private bool TryGrab(MovementStep step, bool held, MMotionMotor motor)
        {
            if (!held || !step.initialGrounded || motor.crouch.IsCrouched || Mode.AbilityInProgress(motor)) { return false; }
            Vector3 feet = step.initialPosition;
            if (!FindGrab(feet, Facing(step), motor, out PushableBlock target, out Vector3 normal, out _)) { return false; }

            PushPullState grab = motor.pushPull;
            grab.target = target;
            grab.faceNormal = normal;
            grab.localHoldOffset = Quaternion.Inverse(target.Rotation) * (feet - target.Position);
            target.SetHolder(motor.transform);
            motor.IgnoredCollisionRoot = target.transform;
            return true;
        }

        /// <summary>
        /// The object the character could take hold of from feet, facing that way: one in reach in front of it, whose side
        /// it faces within Grab Max Angle (normal: that side's, toward the character; distance: how far off it is). A query
        /// only: what TryGrab takes hold of, and what AddOffers offers.
        /// </summary>
        private bool FindGrab(Vector3 feet, Vector3 facing, MMotionMotor motor, out PushableBlock target, out Vector3 normal, out float distance)
        {
            target = null;
            normal = Vector3.zero;
            distance = 0f;
            // A reach of 0 turns it off, as every ability's 0 does (the sweep's skin would otherwise still find a touching object).
            if (grabReach <= 0f) { return false; }
            if (!motor.SweepBody(feet, facing, grabReach * motor.HeightScale + motor.Skin, out RaycastHit hit)) { return false; }
            target = hit.collider.GetComponentInParent<PushableBlock>();
            if (target == null || !target.isActiveAndEnabled) { target = null; return false; }

            // The side held is the object's face nearest the hit's normal (a hit on an edge or corner has a normal
            // between two faces).
            normal = NearestSide(target.Rotation, hit.normal);
            if (Vector3.Angle(facing, -normal) > grabMaxAngle) { target = null; return false; }
            distance = hit.distance;
            return true;
        }

        /// <summary>
        /// Offers taking hold of the crate in reach (a press of Interact, held), when the character's free to: on the
        /// ground, standing, not holding one already, and no other ability under way.
        /// </summary>
        public override void AddOffers(MMotionMotor motor, float hintReach, System.Collections.Generic.List<InteractionOffer> offers)
        {
            if (motor.pushPull.IsGrabbing || !InteractionOffers.FreeOnTheGround(motor, this)) { return; }
            InteractionOffers.PoseOf(motor, out Vector3 feet, out Vector3 facing, out _);
            if (!FindGrab(feet, facing, motor, out PushableBlock target, out _, out float distance)) { return; }
            offers.Add(new InteractionOffer(OfferKind.Press, PressAction, PushLabel, PushIcon, target, target.Position, distance));
        }

        /// <summary>The offer's action (the player's input action held to take hold), label and icon (the UI icon library's).</summary>
        public const string PressAction = "Interact", PushLabel = "Push", PushIcon = "push";

        private static readonly Vector3[] SideAxes = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };

        /// <summary>Of an object's four sides (its local ±x and ±z, flattened), the one whose normal is nearest the given direction.</summary>
        private static Vector3 NearestSide(Quaternion rotation, Vector3 direction)
        {
            Vector3 best = Vector3.zero;
            float bestDot = float.NegativeInfinity;
            foreach (Vector3 axis in SideAxes)
            {
                Vector3 side = rotation * axis;
                side.y = 0f;
                if (side.sqrMagnitude < 1e-6f) { continue; }
                side.Normalize();
                float dot = Vector3.Dot(side, direction);
                if (dot > bestDot) { bestDot = dot; best = side; }
            }
            return best;
        }

        private static void LetGo(MMotionMotor motor)
        {
            PushPullState grab = motor.pushPull;
            if (grab.target != null) { grab.target.SetHolder(null); }
            grab.target = null;
            motor.IgnoredCollisionRoot = null;
        }
    }

    /// <summary>An object held to push or pull.</summary>
    public class PushPullState
    {
        /// <summary>The object held (null when not grabbing).</summary>
        public MeridianMotion.Levels.PushableBlock target;
        /// <summary>The normal of the object's face the character holds (horizontal, unit length, pointing toward the character).</summary>
        public Vector3 faceNormal;
        /// <summary>Where the character's feet are relative to the object, in the object's space: kept while holding it.</summary>
        public Vector3 localHoldOffset;
        /// <summary>This step's move back to where the character holds the object, which the object doesn't share.</summary>
        public Vector3 holdCorrection;

        /// <summary>Whether the character is holding an object.</summary>
        public bool IsGrabbing => target != null;
    }

    // This state's place on the character (see MMotionMotor): declared here, beside its ability, so a new
    // ability adds its state in its own file rather than in MMotionMotor.cs.
    public partial class MMotionMotor
    {
        /// <summary>The character's state grabbing an object to push or pull it (PushingAndPulling).</summary>
        public PushPullState pushPull { get; } = new PushPullState();
    }
}
