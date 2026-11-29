using System.Collections.Generic;
using MeridianMotion.Characters;
using MeridianMotion.UI;
using UnityEngine;

namespace MeridianMotion.CharacterUI
{
    /// <summary>
    /// The bridge from what the player's character could do with what's near it (InteractionOffers: its abilities', and
    /// any registered source's) to the UI's interact prompt: each frame, the best offer (a press before a hint, then the
    /// nearest) shown with its label, icon and its action's binding, and the prompt hidden when there's none, while the
    /// UI stops the game's input (the pause menu, a dialog) or captures it (a rebind), or with no character. Hints (a rope to jump to, a ladder to walk into) are
    /// optional, a scene's own choice (Show Hints), and give way while something holds them back
    /// (InteractPrompt.HintsHeldBack: a lesson's prompt). Set Up Scene adds one to every scene it sets up.
    /// </summary>
    [AddComponentMenu("Meridian Motion/Character UI/Interaction Prompts")]
    public class InteractionPrompts : PlayerCharacterLink
    {
        [Header("Prompts")]
        [Tooltip("Whether hints show too (a rope to jump to, a ladder to walk into), not only what a press starts (a crate to push)")]
        [SerializeField] private bool showHints = true;
        [Tooltip("How near (m, across the floor) something must be for a hint about it")]
        [Min(0f)] [SerializeField] private float hintReach = 2.5f;

        private readonly List<InteractionOffer> offers = new();
        private InteractPrompt prompt;
        private bool showing;
        private InteractionOffer shown;

        /// <summary>Whether hints show too, not only what a press starts.</summary>
        public bool ShowHints { get => showHints; set => showHints = value; }
        /// <summary>How near (m) something must be for a hint about it.</summary>
        public float HintReach { get => hintReach; set => hintReach = Mathf.Max(0f, value); }
        /// <summary>Whether a prompt's showing, and the offer it shows.</summary>
        public bool Showing => showing;
        public InteractionOffer Shown => shown;

        private void OnDisable() => Hide();

        private void Update()
        {
            MMotionMotor motor = Motor;
            if (motor == null || UIManager.instance == null || UIManager.instance.GameInputBlocked || UIManager.IsInputCaptured)
            {
                Hide();
                return;
            }
            float reach = showHints && !InteractPrompt.HintsHeldBack ? hintReach : 0f;
            InteractionOffers.Gather(motor, reach, offers);
            if (InteractionOffers.Best(offers, out InteractionOffer best)) { Show(best); }
            else { Hide(); }
        }

        private void Show(in InteractionOffer offer)
        {
            if (showing && prompt != null && prompt.Showing && Same(offer, shown)) { return; }
            if (prompt == null) { prompt = UIManager.instance.Open<InteractPrompt>(); }
            if (prompt == null) { return; }
            prompt.UseAction(offer.action);
            prompt.Show(offer.label, offer.icon);
            shown = offer;
            showing = true;
        }

        private void Hide()
        {
            if (showing && prompt != null) { prompt.Hide(); }
            showing = false;
            shown = default;
        }

        private static bool Same(in InteractionOffer a, in InteractionOffer b) =>
            a.kind == b.kind && a.target == b.target && a.action == b.action && a.label == b.label && a.icon == b.icon;
    }
}
