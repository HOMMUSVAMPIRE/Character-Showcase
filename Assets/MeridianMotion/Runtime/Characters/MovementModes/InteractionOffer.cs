using System;
using System.Collections.Generic;
using MeridianMotion.Levels;
using UnityEngine;

namespace MeridianMotion.Characters
{
    /// <summary>What an offer asks of the player: a press that starts it, or a hint at how to get it going.</summary>
    public enum OfferKind
    {
        /// <summary>Pressing its action starts it (holding Interact by a crate takes hold of it).</summary>
        Press,
        /// <summary>Something in reach the character gets going some other way (jumping to a rope, walking into a ladder): a hint.</summary>
        Hint,
    }

    /// <summary>
    /// Something the character could do with what's near it, as a prompt would show it: its kind, the input action that
    /// does it (by name, as the player's input actions have it: "Interact", "Jump", "Move"), what to say and the icon to show
    /// (by name, the UI's icon library's), where it is, what it's of (the level element: a crate, a rope), and how far off.
    /// The level element can say otherwise (an InteractionLabel on it or a parent).
    /// </summary>
    public struct InteractionOffer
    {
        public OfferKind kind;
        public string action;
        public string label;
        public string icon;
        public Vector3 where;
        public Component target;
        public float distance;

        public InteractionOffer(OfferKind kind, string action, string label, string icon, Component target, Vector3 where, float distance)
        {
            this.kind = kind;
            this.action = action;
            this.label = label;
            this.icon = icon;
            this.target = target;
            this.where = where;
            this.distance = distance;
        }
    }

    /// <summary>
    /// Something besides the character's movement that can offer it something (a door's opener, a lever): registered with
    /// InteractionOffers.Register, asked with the movement's components each time offers are gathered.
    /// </summary>
    public interface IInteractionOfferSource
    {
        /// <summary>Adds what the character could do with this now (hints only within hintReach m), changing nothing.</summary>
        void AddOffers(MMotionMotor motor, float hintReach, List<InteractionOffer> offers);
    }

    /// <summary>
    /// Gathers what the character could do with what's near it, for a prompt (an interact prompt: the UI's, through the
    /// bridge). Each turned-on movement component says what it could start (MovementComponent.AddOffers, worked out from the
    /// same queries its take-over makes), then each registered source; a level element's InteractionLabel then says what
    /// its prompt reads, or hides it. Read-only: gathering changes nothing the movement keeps, so it can be asked any time
    /// between steps (never from the movement's own step).
    /// </summary>
    public static class InteractionOffers
    {
        private static readonly List<IInteractionOfferSource> sources = new();

        // Without a domain reload between play sessions, a source left registered would be asked again.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ForgetSources() => sources.Clear();

        /// <summary>
        /// How far above the feet (in the character's standing heights) something jumped to can be for a hint (a rope's
        /// end, a cable): about what a jump reaches, so a cable high overhead isn't hinted at.
        /// </summary>
        public const float JumpHintRise = 2f;
        /// <summary>How far above or below the feet (in standing heights) something walked into can be for a hint (a ladder's foot).</summary>
        public const float WalkHintRise = 0.5f;

        /// <summary>Adds a source of offers besides the movement's (once: registering it again does nothing).</summary>
        public static void Register(IInteractionOfferSource source)
        {
            if (source != null && !sources.Contains(source)) { sources.Add(source); }
        }

        public static void Unregister(IInteractionOfferSource source) => sources.Remove(source);

        /// <summary>Fills offers (cleared first) with what the character could do now: hints only within hintReach m (0: none).</summary>
        public static void Gather(MMotionMotor motor, float hintReach, List<InteractionOffer> offers)
        {
            offers.Clear();
            if (motor == null) { return; }
            // Indexed, not foreach: an IReadOnlyList's enumerator is boxed, and this runs every frame.
            if (motor.movementMode is AbilityMovementMode mode)
            {
                IReadOnlyList<MovementComponent> components = mode.Components;
                for (int i = 0; i < components.Count; i++)
                {
                    MovementComponent component = components[i];
                    if (component != null && component.Enabled) { component.AddOffers(motor, hintReach, offers); }
                }
            }
            for (int i = 0; i < sources.Count; i++) { sources[i].AddOffers(motor, hintReach, offers); }
            for (int i = offers.Count - 1; i >= 0; i--)
            {
                InteractionOffer offer = offers[i];
                if (offer.kind == OfferKind.Hint && hintReach <= 0f) { offers.RemoveAt(i); continue; }
                InteractionLabel label = offer.target != null ? offer.target.GetComponentInParent<InteractionLabel>() : null;
                if (label == null) { continue; }
                if (label.HidesPrompt) { offers.RemoveAt(i); continue; }
                string text = offer.kind == OfferKind.Press ? label.PressLabel : label.HintLabel;
                if (!string.IsNullOrEmpty(text)) { offer.label = text; }
                if (!string.IsNullOrEmpty(label.Icon)) { offer.icon = label.Icon; }
                offers[i] = offer;
            }
        }

        /// <summary>
        /// The offer a prompt shows: a press before any hint, then the nearest, then by where it is (StableOrder), so two as
        /// near choose the same every time. False if there's none.
        /// </summary>
        public static bool Best(List<InteractionOffer> offers, out InteractionOffer best)
        {
            best = default;
            bool found = false;
            foreach (InteractionOffer offer in offers)
            {
                if (!found || Better(offer, best)) { best = offer; found = true; }
            }
            return found;
        }

        private static bool Better(in InteractionOffer a, in InteractionOffer b)
        {
            if (a.kind != b.kind) { return a.kind == OfferKind.Press; }
            if (!Mathf.Approximately(a.distance, b.distance)) { return a.distance < b.distance; }
            return StableOrder.Compare(a.where, b.where) < 0;
        }

        /// <summary>
        /// What offers are worked out from: where the character's feet are and which way it faces (its physics pose,
        /// flattened), whether it's on the ground, and whether something else has it (an ability under way, or crouched).
        /// </summary>
        public static void PoseOf(MMotionMotor motor, out Vector3 feet, out Vector3 facing, out bool grounded)
        {
            MMotionMotor.GetPhysicsPose(motor.transform, out feet, out Quaternion rotation);
            facing = rotation * Vector3.forward;
            facing.y = 0f;
            facing = facing.sqrMagnitude > 1e-6f ? facing.normalized : Vector3.forward;
            grounded = motor.lastStep != null && motor.lastStep.state.HasAny(CharacterState.Grounded);
        }

        /// <summary>
        /// Whether point is within a hint's reach of the feet: at most hintReach across the floor, and between rise standing
        /// heights below and above them (distance: how far across the floor).
        /// </summary>
        public static bool InHintReach(MMotionMotor motor, Vector3 feet, Vector3 point, float hintReach, float rise, out float distance)
        {
            Vector3 across = point - feet;
            float up = across.y;
            across.y = 0f;
            distance = across.magnitude;
            float height = rise * motor.Body.StandingHeight;
            return distance <= hintReach && up <= height && up >= -Mathf.Min(height, motor.Body.StandingHeight);
        }

        /// <summary>Whether a candidate (at point, distance away) is nearer than the best so far, two as near chosen by StableOrder.</summary>
        public static bool Nearer(float distance, Vector3 point, bool haveBest, float best, Vector3 bestPoint)
        {
            if (!haveBest) { return true; }
            if (Mathf.Abs(distance - best) > TieDistance) { return distance < best; }
            return StableOrder.Compare(point, bestPoint) < 0;
        }

        // How near (m) two distances are counted as the same, for Nearer's tie-break.
        private const float TieDistance = 1e-4f;

        /// <summary>Whether the character's free to start something: on the ground, standing, and no ability has it.</summary>
        public static bool FreeOnTheGround(MMotionMotor motor, MovementComponent asking)
        {
            PoseOf(motor, out _, out _, out bool grounded);
            return grounded && !motor.crouch.IsCrouched && (asking.Mode == null || !asking.Mode.AbilityInProgress(motor));
        }
    }
}
