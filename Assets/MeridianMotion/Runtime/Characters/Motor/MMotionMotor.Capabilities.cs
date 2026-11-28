using System.Collections.Generic;
using System.Globalization;
using Unity.Profiling;
using UnityEngine;

namespace MeridianMotion.Characters
{
    // Capabilities: what the character can do, measured with its own movement (see MovementSimulation).
    public partial class MMotionMotor
    {
        private static readonly ProfilerMarker MeasureMarker = new("Movement.MeasureCapabilities");
        private MovementCapabilities capabilities, capabilitiesWithGaps;
        private string capabilitiesKey, capabilitiesWithGapsKey;

        // Capabilities already measured, by everything they depend on (CapabilitiesKey), shared by every character: one
        // with the same tuning, size and collider as one measured before (another character, or this one back as it
        // was) reuses its measurement. Measurements are deterministic, so they're the same however often they're made,
        // and read-only, so they can be shared. Forgotten once it holds MaxSharedCapabilities, to stay small.
        private static readonly Dictionary<string, MovementCapabilities> sharedCapabilities = new();
        private const int MaxSharedCapabilities = 64;

        /// <summary>
        /// What the character can do as it's tuned and sized now: how far it jumps, how high it climbs, how far it slides,
        /// rolls and wall-runs, what it steps up and fits under (see MovementCapabilities). Measured by running a copy of
        /// the character's own movement in a world of its own (MovementSimulation), so it can't drift from what the
        /// movement does; worked out the first time it's asked for, and again after the movement mode's settings, the
        /// character's size or its body change. Measuring takes a moment (a few hundred physics steps of movement,
        /// without rendering), so ask for it when it's needed rather than every frame.
        /// </summary>
        public MovementCapabilities Capabilities => Measured(ref capabilities, ref capabilitiesKey, gaps: false);

        /// <summary>
        /// The capabilities with the widest gaps the single jumps and the wall run cross between decks as well (see
        /// MovementCapabilities.Move.WidestGap and WallRunGap): what a level's gaps are checked against. Measuring those
        /// takes as long again as the rest (each searches the timing of its jump, and its air dash, at every width it
        /// tries), so they're measured only when this is asked for, not for Capabilities; otherwise as Capabilities.
        /// </summary>
        public MovementCapabilities CapabilitiesWithGaps => Measured(ref capabilitiesWithGaps, ref capabilitiesWithGapsKey, gaps: true);

        private MovementCapabilities Measured(ref MovementCapabilities measured, ref string measuredKey, bool gaps)
        {
            string key = gaps ? CapabilitiesKey() + "|gaps" : CapabilitiesKey();
            if (measured == null || key != measuredKey)
            {
                if (!sharedCapabilities.TryGetValue(key, out measured))
                {
                    using (MeasureMarker.Auto()) { measured = MovementSimulation.Measure(this, gaps: gaps); }
                    if (sharedCapabilities.Count >= MaxSharedCapabilities) { sharedCapabilities.Clear(); }
                    sharedCapabilities[key] = measured;
                }
                measuredKey = key;
            }
            return measured;
        }

        /// <summary>
        /// A fingerprint of the character's tuning: everything its movement depends on (CapabilitiesKey), hashed (64-bit
        /// FNV-1a), so a recording of its input can say what it was recorded with (see InputRecording). Allocates (it
        /// builds the key): ask once, not every step.
        /// </summary>
        public ulong TuningFingerprint()
        {
            ulong hash = 14695981039346656037UL;
            foreach (char c in CapabilitiesKey())
            {
                hash = (hash ^ c) * 1099511628211UL;
            }
            return hash;
        }

        /// <summary>
        /// Everything the capabilities depend on, to know when they need measuring again, and which measurements another
        /// character can share: the movement mode (its type and settings), and everything MovementSimulation copies from
        /// the character (see CopyForSimulation, and its layer). Numbers are written in full, so a tiny change of size
        /// counts as a change. Something new that a measurement depends on must be added here.
        /// </summary>
        private string CapabilitiesKey()
        {
            CultureInfo invariant = CultureInfo.InvariantCulture;
            string F(float value) => value.ToString("R", invariant);
            string V(Vector3 value) => $"{F(value.x)},{F(value.y)},{F(value.z)}";
            string mode = movementMode != null ? $"{movementMode.GetType().FullName}:{JsonUtility.ToJson(movementMode)}" : "";
            return string.Join("|", mode, V(Scale), Body.CapabilitiesKey(), sizeScaling.ToString(), F(maxStepHeight), hoverOverSteps.ToString(),
                F(maxSlopeAngle), F(skinWidth), F(groundSnapDistance), F(groundCheckRadius), F(speedMultiplier), F(jumpSpeedMultiplier),
                movementLayerMask.value.ToString(invariant), moveWithGround.ToString(), rotateWithGround.ToString(),
                inheritGroundVelocity.ToString(), F(maxGroundCarryPerStep), gameObject.layer.ToString(invariant));
        }

        /// <summary>
        /// Makes this controller (on a bare object with the given Rigidbody, not yet active) a copy of source for
        /// simulating its movement: the same settings, movement mode, body (a collider of its kind, as authored, and at the
        /// same size; or, given a shape as authored, that body: see CharacterBody.CopyFor),
        /// but none of its state. See MovementSimulation.
        /// </summary>
        internal void CopyForSimulation(MMotionMotor source, Rigidbody body, MovementMode mode,
            BodyShape? authoredShape = null)
        {
            rb = body;
            this.body = source.Body.CopyFor(this, authoredShape ?? source.AuthoredBody);
            movementMode = mode;
            speedMultiplier = source.speedMultiplier;
            jumpSpeedMultiplier = source.jumpSpeedMultiplier;
            groundCheckRadius = source.groundCheckRadius;
            movementLayerMask = source.movementLayerMask;
            maxStepHeight = source.maxStepHeight;
            hoverOverSteps = source.hoverOverSteps;
            maxSlopeAngle = source.maxSlopeAngle;
            skinWidth = source.skinWidth;
            groundSnapDistance = source.groundSnapDistance;
            sizeScaling = source.sizeScaling;
            moveWithGround = source.moveWithGround;
            rotateWithGround = source.rotateWithGround;
            inheritGroundVelocity = source.inheritGroundVelocity;
            maxGroundCarryPerStep = source.maxGroundCarryPerStep;
            posture = BodyPosture.Standing;
            bodyPitch = 0f;
            ApplyScale(source.Scale);
        }
    }
}
