using MeridianMotion.Characters;
using MeridianMotion.Levels;
using MeridianMotion.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MeridianMotion.Showcase.TutorialRing
{
    /// <summary>
    /// Development keys for the Tutorial Ring, for testing it and recording footage, only in the editor and development
    /// builds (a playtest build has none: it turns itself off): Hide Prompts Key shows and hides every prompt, Open
    /// Shortcuts Key opens both shortcuts, End Session Key saves the session (its replay and results), and Reset Controls
    /// Key puts every control back as the game has it, for the next tester (as the controls page's Reset does, unasked:
    /// SavedBindings.ResetToDefaults, the rebound buttons and the Sprint choices).
    /// </summary>
    [AddComponentMenu("Meridian Motion/Showcase/Tutorial Ring Dev Keys")]
    public class TutorialRingDevKeys : MonoBehaviour
    {
        [Tooltip("Shows and hides every lesson prompt (for footage)")]
        [SerializeField] private Key hidePromptsKey = Key.F6;
        [Tooltip("Opens every shortcut gate (to reach either half straight away)")]
        [SerializeField] private Key openShortcutsKey = Key.F7;
        [Tooltip("Ends the play session: saves its replay and writes its results")]
        [SerializeField] private Key endSessionKey = Key.F8;
        [Tooltip("Puts every control back as the game has it (rebound buttons and Sprint choices forgotten), for the next tester")]
        [SerializeField] private Key resetControlsKey = Key.F9;
        [Tooltip("The scene's tutorial setup, whose session End Session Key ends")]
        [SerializeField] private TutorialRingSetup setup;

        /// <summary>Whether development keys are allowed: in the editor and development builds only. Tests may override it.</summary>
        public static System.Func<bool> Allowed = () => Application.isEditor || Debug.isDebugBuild;

        /// <summary>The scene's tutorial setup.</summary>
        public TutorialRingSetup Setup { get => setup; set => setup = value; }

        private void OnEnable()
        {
            if (!Allowed()) { enabled = false; }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) { return; }
            if (keyboard[hidePromptsKey].wasPressedThisFrame) { TutorialPromptPresenter.Hidden = !TutorialPromptPresenter.Hidden; }
            if (keyboard[openShortcutsKey].wasPressedThisFrame) { ShortcutGate.OpenAll(); }
            if (keyboard[endSessionKey].wasPressedThisFrame && setup != null && setup.Session != null)
            {
                Debug.Log($"[TutorialRingDevKeys] Session saved: {setup.Session.End()}");
            }
            if (keyboard[resetControlsKey].wasPressedThisFrame) { ResetControls(); }
        }

        /// <summary>
        /// Puts every control back as the game has it: the player's input actions' overrides removed (and what's saved of
        /// them), and every control option the game's registered (Sprint, per scheme) back to its default.
        /// </summary>
        public static void ResetControls()
        {
            PlayerInputReader reader = PlayerInputReader.instance;
            SavedBindings.ResetToDefaults(reader != null && reader.playerInput != null ? reader.playerInput.actions : null);
            Debug.Log("[TutorialRingDevKeys] Controls reset to their defaults.");
        }
    }
}
