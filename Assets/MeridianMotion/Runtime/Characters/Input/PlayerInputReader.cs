using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.InputSystem;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// Reads the player's device (through a PlayerInput) each render frame, and gives the character one input frame per
    /// physics step (FrameFor: see InputLatch), so a tap between two physics steps still counts and a frame that runs two
    /// steps doesn't press a button twice. The look in each frame is the main camera's (the player's view), so the move
    /// input is relative to it; the movement itself never reads a camera. Sprint is held or toggled as the control scheme in
    /// use has it (Scheme, the Player Input's, which follows the device: a gamepad's toggles, the keyboard's is held, by
    /// default), decided before the frame's made, so the movement never knows the device. One per scene (a second
    /// destroys itself): instance.
    /// </summary>
    [AddComponentMenu("Meridian Motion/Characters/Player Input Reader")]
    public class PlayerInputReader : MonoBehaviour
    {
        /// <summary>The singleton instance of the input manager (set in Awake; a second one destroys itself).</summary>
        public static PlayerInputReader instance;

        /// <summary>The PlayerInput component that allows access to the unity input system.</summary>
        [Tooltip("The PlayerInput the character's actions are read from.")]
        [FormerlySerializedAs("inputSource")] public PlayerInput playerInput = null;

        [Header("Sprint")]
        [Tooltip("Whether Sprint toggles sprinting rather than having to be held, on the keyboard and mouse (and any control " +
                 "scheme but a gamepad's): a press starts it, and the next press, or stopping after moving, ends it. The " +
                 "player can change it, for the scheme they're using, on the pause menu's controls page")]
        [SerializeField] private bool toggleSprint;
        [Tooltip("Whether Sprint toggles sprinting rather than having to be held, on a gamepad (a control scheme that needs " +
                 "one): pressing the stick to toggle is what gamepad players expect. The player can change it on the pause " +
                 "menu's controls page while using the gamepad")]
        [SerializeField] private bool toggleSprintOnGamepad = true;

        private readonly InputLatch latch = new();
        private readonly InputSuppression suppression = new();
        private readonly SprintToggle sprintToggle = new();

        // The player's choices of held or toggled, by control scheme (its name; "" for none), over the defaults.
        private readonly Dictionary<string, bool> chosenToggleSprint = new();
        // The scheme last applied (Refresh), so a switch is noticed.
        private string appliedScheme;

        /// <summary>
        /// The control scheme the player's using now: the Player Input's (which follows the device used, as it switches
        /// schemes), or null without one. Sprint is held or toggled as this scheme's is.
        /// </summary>
        public string Scheme => playerInput != null ? playerInput.currentControlScheme : null;

        /// <summary>Raised when the scheme in use changes (so what shows its Sprint mode can show the new one's).</summary>
        public event Action SchemeChanged;

        /// <summary>
        /// Whether Sprint toggles sprinting rather than having to be held (see SprintToggle), in the scheme in use (Scheme).
        /// Setting it sets that scheme's; a change ends a toggled sprint.
        /// </summary>
        public bool ToggleSprint
        {
            get => ToggleSprintFor(Scheme);
            set => SetToggleSprintFor(Scheme, value);
        }

        /// <summary>Whether Sprint is toggled on now (always false while it's held instead).</summary>
        public bool SprintToggledOn => sprintToggle.Sprinting;

        /// <summary>
        /// Whether Sprint toggles in a control scheme (by its name): the player's choice for it, if they've made one, else
        /// Toggle Sprint On Gamepad for a scheme that needs a gamepad, and Toggle Sprint for any other (or none).
        /// </summary>
        public bool ToggleSprintFor(string scheme)
        {
            if (chosenToggleSprint.TryGetValue(scheme ?? "", out bool chosen)) { return chosen; }
            return IsGamepadScheme(scheme) ? toggleSprintOnGamepad : toggleSprint;
        }

        /// <summary>Sets whether Sprint toggles in a control scheme (the player's choice; a change in the scheme in use ends a toggled sprint).</summary>
        public void SetToggleSprintFor(string scheme, bool value)
        {
            chosenToggleSprint[scheme ?? ""] = value;
            Refresh();
        }

        /// <summary>Whether the player's chosen held or toggled for a control scheme (else its default stands).</summary>
        public bool HasToggleSprintChoiceFor(string scheme) => chosenToggleSprint.ContainsKey(scheme ?? "");

        /// <summary>Forgets the player's choices of held or toggled: every scheme's Sprint as it is by default (a change in the scheme in use ends a toggled sprint).</summary>
        public void ClearToggleSprintChoices()
        {
            chosenToggleSprint.Clear();
            Refresh();
        }

        /// <summary>The names of the Player Input's actions' control schemes (none without them).</summary>
        public string[] SchemeNames()
        {
            InputActionAsset actions = playerInput != null ? playerInput.actions : null;
            if (actions == null) { return Array.Empty<string>(); }
            var names = new string[actions.controlSchemes.Count];
            for (int i = 0; i < names.Length; i++) { names[i] = actions.controlSchemes[i].name; }
            return names;
        }

        /// <summary>Whether the input actions' control scheme of the name needs a gamepad (a device of the Gamepad layout, or one based on it).</summary>
        public bool IsGamepadScheme(string scheme)
        {
            if (string.IsNullOrEmpty(scheme) || playerInput == null) { return false; }
            // Asked every frame (Refresh), and working it out parses paths: kept once worked out, per actions asset.
            InputActionAsset actions = playerInput.actions;
            if (actions != gamepadSchemesOf) { gamepadSchemes.Clear(); gamepadSchemesOf = actions; }
            if (gamepadSchemes.TryGetValue(scheme, out bool known)) { return known; }
            bool needsGamepad = false;
            InputControlScheme? found = actions != null ? actions.FindControlScheme(scheme) : null;
            if (found != null)
            {
                foreach (InputControlScheme.DeviceRequirement requirement in found.Value.deviceRequirements)
                {
                    string layout = InputControlPath.TryGetDeviceLayout(requirement.controlPath);
                    if (!string.IsNullOrEmpty(layout) && InputSystem.IsFirstLayoutBasedOnSecond(layout, "Gamepad")) { needsGamepad = true; }
                }
            }
            gamepadSchemes[scheme] = needsGamepad;
            return needsGamepad;
        }

        // Which schemes need a gamepad (IsGamepadScheme), of the actions asset they were worked out for.
        private readonly Dictionary<string, bool> gamepadSchemes = new();
        private InputActionAsset gamepadSchemesOf;

        /// <summary>
        /// Puts Sprint as the scheme in use has it (held or toggled), and raises SchemeChanged if the scheme's changed. A
        /// switch to a scheme that holds Sprint ends a toggled sprint: Sprint is then read as its button is, so it stops unless
        /// it's held. Run each render frame before the reading, so the movement only ever sees Sprint held or not.
        /// </summary>
        private void Refresh()
        {
            string scheme = Scheme;
            bool toggles = ToggleSprintFor(scheme);
            if (sprintToggle.Enabled != toggles) { sprintToggle.Enabled = toggles; }
            if (scheme != appliedScheme)
            {
                appliedScheme = scheme;
                SchemeChanged?.Invoke();
            }
        }

        /// <summary>
        /// Whether the player's input stops reaching the character (a window open over the game: the UI's On Game Input
        /// Blocked Changed sets it): nothing held, nothing pressed. A button held through it counts again only once it's let
        /// go and pressed again (see InputSuppression). The look still follows the camera.
        /// </summary>
        public bool Suppressed { get => suppression.Suppressed; set => suppression.Suppressed = value; }

        /// <summary>Sets Suppressed (for a UnityEvent&lt;bool&gt; to call).</summary>
        public void SetSuppressed(bool suppressed) => Suppressed = suppressed;

        // The actions read, looked up by name once (FindAction searches by string) and again only if the action map
        // changes; null for one the map doesn't have, which reads as never pressed.
        private InputActionMap actionMap;
        private InputAction move, jump, dash, sprint, crouch, roll, interact, attack;

        /// <summary>
        /// Set up the singleton instance
        /// </summary>
        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this.gameObject);
                return;
            }
            instance = this;
            Refresh();
        }

        private void OnValidate()
        {
            // Only playing: in the editor the Player Input's actions aren't to be set up by reading them.
            if (Application.isPlaying) { Refresh(); }
        }

        /// <summary>
        /// The input frame for the character's physics step tick (its MMotionMotor.Tick): see InputLatch. The same
        /// frame for every character asking within one physics step.
        /// </summary>
        public CharacterInputFrame FrameFor(uint tick) => latch.Take(tick, Time.fixedTime);

        /// <summary>Reads the device for this render frame into the latch.</summary>
        private void Update()
        {
            if (playerInput.currentActionMap != actionMap) { FindActions(playerInput.currentActionMap); }
            // Sprint held or toggled as the device in use has it, before this frame's reading.
            Refresh();

            Vector2 moveInput = move != null ? move.ReadValue<Vector2>() : Vector2.zero;
            InputButtons down = InputButtons.None, pressed = InputButtons.None;
            ReadButton(jump, InputButtons.Jump, ref down, ref pressed);
            ReadButton(dash, InputButtons.Dash, ref down, ref pressed);
            ReadButton(sprint, InputButtons.Sprint, ref down, ref pressed);
            ReadButton(crouch, InputButtons.Crouch, ref down, ref pressed);
            ReadButton(roll, InputButtons.Roll, ref down, ref pressed);
            // Grabbing objects to push or pull is the Interact button, held.
            ReadButton(interact, InputButtons.Interact, ref down, ref pressed);
            ReadButton(attack, InputButtons.Attack, ref down, ref pressed);
            suppression.Apply(ref moveInput, ref down, ref pressed);
            // Sprint held while it's toggled on (not while the input's suppressed: a menu open over the game leaves it as it was).
            if (!Suppressed) { sprintToggle.Apply(moveInput, ref down, ref pressed); }

            // The player looks the way their camera does: the move input is relative to it. Without one, along +Z.
            Camera view = Camera.main;
            CharacterInputFrame look = view != null ? default(CharacterInputFrame).LookingAlong(view.transform.rotation) : default;
            latch.Sample(moveInput, look.lookYaw, look.lookPitch, down, pressed);
        }

        private void FindActions(InputActionMap map)
        {
            actionMap = map;
            move = map?.FindAction("Move");
            jump = map?.FindAction("Jump");
            dash = map?.FindAction("Dash");
            sprint = map?.FindAction("Sprint");
            crouch = map?.FindAction("Crouch");
            roll = map?.FindAction("Roll");
            interact = map?.FindAction("Interact");
            attack = map?.FindAction("Attack");
        }

        /// <summary>
        /// Reads a button action: into down if it's down now, into pressed if it went down this frame (a tap that was
        /// pressed and let go within one frame included). A missing action reads as never pressed.
        /// </summary>
        private static void ReadButton(InputAction action, InputButtons button, ref InputButtons down, ref InputButtons pressed)
        {
            if (action == null) { return; }
            if (action.ReadValue<float>() > 0.1f) { down |= button; }
            if (action.WasPressedThisFrame()) { pressed |= button; }
        }
    }
}
