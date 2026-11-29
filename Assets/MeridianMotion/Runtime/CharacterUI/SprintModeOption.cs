using MeridianMotion.Characters;
using MeridianMotion.UI;
using UnityEngine;

namespace MeridianMotion.CharacterUI
{
    /// <summary>
    /// The controls page's Sprint option (beside the player's input reader: Set Up Scene puts it there): whether Sprint is
    /// held or toggled in the control scheme the player's using now (PlayerInputReader.ToggleSprint, which is per scheme:
    /// a gamepad's toggles and the keyboard's is held, unless the player's chosen otherwise). It registers with the UI
    /// (ControlOptions), so the controls page's Sprint button shows and flips the scheme in use's, and shows the new
    /// scheme's when the player switches device. It keeps each scheme's choice between runs (in PlayerPrefs, under its Key
    /// and the scheme's name: KeyFor), putting them back as it starts. Reset Controls (ResetToDefault) forgets them all.
    /// </summary>
    [AddComponentMenu("Meridian Motion/Character UI/Sprint Mode Option")]
    public class SprintModeOption : MonoBehaviour, IControlOption
    {
        [Tooltip("The input reader whose Sprint it sets (none: the one beside it, else the scene's)")]
        [SerializeField] private PlayerInputReader reader;
        [Tooltip("Where the player's choices are kept between runs (PlayerPrefs keys: this, a dot and the control scheme's " +
                 "name, one per scheme; this alone with no schemes)")]
        [SerializeField] private string key = "MeridianMotion.ToggleSprint";

        // The reader whose SchemeChanged it's listening to.
        private PlayerInputReader listeningTo;

        /// <summary>The input reader whose Sprint it sets.</summary>
        public PlayerInputReader Reader { get => reader; set => reader = value; }
        /// <summary>Where the player's choices are kept (see KeyFor).</summary>
        public string Key { get => key; set => key = value; }

        public string Name => "Sprint";
        public string OffText => "Hold";
        public string OnText => "Toggle";

        /// <summary>Whether Sprint toggles in the scheme in use (the reader's Toggle Sprint); setting it keeps the choice for that scheme.</summary>
        public bool Value
        {
            get => Find() != null && reader.ToggleSprint;
            set
            {
                if (Find() == null) { return; }
                string scheme = reader.Scheme;
                reader.SetToggleSprintFor(scheme, value);
                PlayerPrefs.SetInt(KeyFor(scheme), value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>The PlayerPrefs key a control scheme's choice is kept under: Key and the scheme's name (Key alone for none).</summary>
        public string KeyFor(string scheme) => string.IsNullOrEmpty(scheme) ? key : $"{key}.{scheme}";

        private void OnEnable()
        {
            if (Find() != null)
            {
                Restore();
                listeningTo = reader;
                listeningTo.SchemeChanged += OnSchemeChanged;
            }
            ControlOptions.Register(this);
        }

        private void OnDisable()
        {
            if (listeningTo != null) { listeningTo.SchemeChanged -= OnSchemeChanged; }
            listeningTo = null;
            ControlOptions.Unregister(this);
        }

        /// <summary>
        /// Forgets the player's choices (Reset Controls): every scheme's Sprint back to its default (a gamepad's toggled, the
        /// keyboard's held), and what's kept of them deleted.
        /// </summary>
        public void ResetToDefault()
        {
            if (Find() != null)
            {
                foreach (string scheme in reader.SchemeNames()) { PlayerPrefs.DeleteKey(KeyFor(scheme)); }
                reader.ClearToggleSprintChoices();
            }
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }

        // The player's choices from earlier runs, each scheme's that they made; else the reader's defaults stand.
        private void Restore()
        {
            string[] schemes = reader.SchemeNames();
            if (schemes.Length == 0)
            {
                if (PlayerPrefs.HasKey(key)) { reader.SetToggleSprintFor(null, PlayerPrefs.GetInt(key) != 0); }
                return;
            }
            foreach (string scheme in schemes)
            {
                string schemeKey = KeyFor(scheme);
                if (PlayerPrefs.HasKey(schemeKey)) { reader.SetToggleSprintFor(scheme, PlayerPrefs.GetInt(schemeKey) != 0); }
            }
            // The one choice for every device, from before Sprint was per scheme, is dropped: each scheme starts from its
            // own default (the playtests' one saved choice was a tester's, carried over to the next on the machine).
            if (PlayerPrefs.HasKey(key))
            {
                PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }

        // The page shows the new scheme's Sprint.
        private void OnSchemeChanged() => ControlOptions.NotifyChanged();

        private PlayerInputReader Find()
        {
            if (reader == null) { reader = GetComponent<PlayerInputReader>(); }
            if (reader == null) { reader = PlayerInputReader.instance; }
            return reader;
        }
    }
}
