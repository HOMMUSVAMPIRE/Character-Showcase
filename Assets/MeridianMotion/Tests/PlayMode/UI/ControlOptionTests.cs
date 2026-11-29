using System.Collections;
using System.Linq;
using MeridianMotion.CharacterUI;
using MeridianMotion.Characters;
using MeridianMotion.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MeridianMotion.Tests.UI
{
    /// <summary>
    /// Tests of the controls page's options (ControlOptions, ControlOptionToggle, and the Sprint option, SprintModeOption):
    /// the button hidden while the game's registered no option of its name, shown with the option's name and state once
    /// it has, and pressing it flipping the option; and the Sprint option, per control scheme: a gamepad's toggling and the
    /// keyboard's held by default, following the scheme in use, choosing one keeping it for that scheme only (and putting it
    /// back as it starts), the one choice from before schemes dropped, and a toggled sprint ended by switching to the keyboard
    /// unless Shift is held; and Reset Controls (ControlOptions.ResetAll) forgetting every scheme's choice.
    /// </summary>
    [Category(TestArea.UI)]
    public class ControlOptionTests : UITestsBase
    {
        private const string SavedKey = "MeridianMotion.Tests.ControlOptionTests";

        private sealed class Option : IControlOption
        {
            public string Name => "Sprint";
            public string OffText => "Hold";
            public string OnText => "Toggle";
            public bool Value { get; set; }
            public void ResetToDefault() => Value = false;
        }

        [TearDown]
        public void ForgetTheSavedChoice() => PlayerPrefs.DeleteKey(SavedKey);

        private ControlOptionToggle Toggle()
        {
            var holder = Track(new GameObject("Sprint Option", typeof(RectTransform)));
            holder.transform.SetParent(manager.defaultCanvas, false);
            var buttonObject = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(holder.transform, false);
            new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).transform.SetParent(buttonObject.transform, false);
            var toggle = holder.AddComponent<ControlOptionToggle>();
            toggle.Button = buttonObject.GetComponent<Button>();
            return toggle;
        }

        [UnityTest]
        public IEnumerator TheButton_ShowsAndFlipsTheOption_AndHidesWithoutIt()
        {
            ControlOptionToggle toggle = Toggle();
            yield return null;
            Assert.That(toggle.Button.gameObject.activeSelf, Is.False, "With no Sprint option registered, its button should be hidden.");

            var option = new Option();
            ControlOptions.Register(option);
            try
            {
                Assert.That(toggle.Button.gameObject.activeSelf, Is.True);
                Assert.That(toggle.Text, Is.EqualTo("SPRINT: HOLD"));
                toggle.Button.onClick.AddListener(toggle.Flip);
                toggle.Button.onClick.Invoke();
                Assert.That(option.Value, Is.True, "Pressing it should flip the option.");
                Assert.That(toggle.Text, Is.EqualTo("SPRINT: TOGGLE"));
            }
            finally
            {
                ControlOptions.Unregister(option);
            }
            Assert.That(toggle.Button.gameObject.activeSelf, Is.False, "Unregistered, its button should hide again.");
        }

        // The player's input made in code: a Player Input on actions with a keyboard-and-mouse and a gamepad scheme (Move and
        // Sprint bound in each), the input reader on it and the Sprint option beside it; the devices the test's own (the
        // machine's turned off: VirtualGamepad), and the scheme switched by the test (no auto-switching), as the device in
        // use would switch it.
        private VirtualGamepad gamepad;
        private Keyboard keyboard;
        private GameObject inputObject;
        private PlayerInput playerInput;
        private bool settingsChanged;
        private InputSettings.BackgroundBehavior originalBackground;
#if UNITY_EDITOR
        private InputSettings.EditorInputBehaviorInPlayMode originalEditorBehavior;
#endif

        private const string KeyboardScheme = "Keyboard&Mouse", GamepadScheme = "Gamepad";

        private (PlayerInputReader reader, SprintModeOption sprint) PlayerInputWithTheSprintOption()
        {
            gamepad = new VirtualGamepad();
            // The test's keyboard heard with no Game view focused (in batch mode there's none): the settings changed in place
            // (a settings object assigned in their stead would destroy the one in use) and put back after.
            InputSettings settings = InputSystem.settings;
            originalBackground = settings.backgroundBehavior;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            originalEditorBehavior = settings.editorInputBehaviorInPlayMode;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            settingsChanged = true;
            keyboard = InputSystem.AddDevice<Keyboard>();
            // Unfocused, a keyboard's turned off as it's added (it's not one that runs in the background): on again.
            if (!keyboard.enabled) { InputSystem.EnableDevice(keyboard); }
            var actions = Track(ScriptableObject.CreateInstance<InputActionAsset>());
            actions.AddControlScheme(KeyboardScheme).WithRequiredDevice("<Keyboard>").WithOptionalDevice("<Mouse>");
            actions.AddControlScheme(GamepadScheme).WithRequiredDevice("<Gamepad>");
            InputActionMap player = actions.AddActionMap("Player");
            InputAction move = player.AddAction("Move", InputActionType.Value);
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w", KeyboardScheme).With("Down", "<Keyboard>/s", KeyboardScheme)
                .With("Left", "<Keyboard>/a", KeyboardScheme).With("Right", "<Keyboard>/d", KeyboardScheme);
            move.AddBinding("<Gamepad>/leftStick", groups: GamepadScheme);
            InputAction sprintAction = player.AddAction("Sprint", InputActionType.Button);
            sprintAction.AddBinding("<Keyboard>/leftShift", groups: KeyboardScheme);
            sprintAction.AddBinding("<Gamepad>/leftStickPress", groups: GamepadScheme);

            inputObject = Track(new GameObject("Input Manager"));
            inputObject.SetActive(false);
            playerInput = inputObject.AddComponent<PlayerInput>();
            playerInput.actions = actions;
            playerInput.defaultActionMap = "Player";
            playerInput.neverAutoSwitchControlSchemes = true;
            var reader = inputObject.AddComponent<PlayerInputReader>();
            reader.playerInput = playerInput;
            var sprint = inputObject.AddComponent<SprintModeOption>();
            sprint.Reader = reader;
            sprint.Key = SavedKey;
            inputObject.SetActive(true);
            return (reader, sprint);
        }

        // What the player's input was on, for a failure's message.
        private string InputState()
        {
            InputAction sprintAction = playerInput.actions.FindAction("Sprint");
            return $"Scheme {playerInput.currentControlScheme}; paired [{string.Join(", ", playerInput.user.pairedDevices.Select(d => d.name))}]; "
                + $"Sprint {sprintAction.ReadValue<float>()} on [{string.Join(", ", sprintAction.controls.Select(c => c.path))}]; keyboard enabled {keyboard.enabled}.";
        }

        private IEnumerator Use(InputDevice device)
        {
            Assert.That(playerInput.SwitchCurrentControlScheme(device), Is.True, $"The player's input should switch to the {device.name}.");
            yield return null; // The reader's Update: Sprint as the new scheme has it.
        }

        [UnityTearDown]
        public IEnumerator RemoveThePlayerInputAndDevices()
        {
            if (inputObject != null) { Object.Destroy(inputObject); }
            inputObject = null;
            playerInput = null;
            yield return null;
            if (keyboard != null && keyboard.added) { InputSystem.RemoveDevice(keyboard); }
            keyboard = null;
            gamepad?.Dispose();
            gamepad = null;
            if (settingsChanged)
            {
                InputSystem.settings.backgroundBehavior = originalBackground;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = originalEditorBehavior;
#endif
                settingsChanged = false;
            }
            ControlSchemeTracker.Forget();
            foreach (string scheme in new[] { KeyboardScheme, GamepadScheme }) { PlayerPrefs.DeleteKey($"{SavedKey}.{scheme}"); }
        }

        [UnityTest]
        public IEnumerator EachScheme_HasItsOwnDefault_GamepadToggles_KeyboardHolds()
        {
            (PlayerInputReader reader, SprintModeOption sprint) = PlayerInputWithTheSprintOption();
            yield return null;
            Assert.That(ControlOptions.Find("Sprint"), Is.SameAs(sprint), "It should register with the UI.");
            Assert.That(reader.ToggleSprintFor(GamepadScheme), Is.True, "A gamepad's Sprint should toggle by default.");
            Assert.That(reader.ToggleSprintFor(KeyboardScheme), Is.False, "The keyboard's Sprint should be held by default.");
            Assert.That(reader.ToggleSprintFor("Joystick"), Is.False, "Any other scheme's Sprint should be held by default.");

            yield return Use(keyboard);
            Assert.That(reader.Scheme, Is.EqualTo(KeyboardScheme));
            Assert.That(reader.ToggleSprint, Is.False);
            Assert.That(sprint.Value, Is.False, "The Sprint option should show the keyboard's: Hold.");
            yield return Use(gamepad.Device);
            Assert.That(reader.Scheme, Is.EqualTo(GamepadScheme));
            Assert.That(reader.ToggleSprint, Is.True, "Switching to the gamepad should switch Sprint to its toggle.");
            Assert.That(sprint.Value, Is.True, "The Sprint option should show the gamepad's: Toggle.");
        }

        [UnityTest]
        public IEnumerator ChoosingAMode_KeepsItForTheSchemeInUseOnly_AndPutsItBack()
        {
            (PlayerInputReader reader, SprintModeOption sprint) = PlayerInputWithTheSprintOption();
            yield return Use(keyboard);
            int changes = 0;
            void Count() => changes++;
            ControlOptions.Changed += Count;
            try
            {
                ControlOptions.Set(sprint, true);
                Assert.That(reader.ToggleSprintFor(KeyboardScheme), Is.True, "On the keyboard, choosing Toggle should set the keyboard's.");
                Assert.That(PlayerPrefs.GetInt(sprint.KeyFor(KeyboardScheme), 0), Is.EqualTo(1), "The keyboard's choice should be kept.");
                Assert.That(PlayerPrefs.HasKey(sprint.KeyFor(GamepadScheme)), Is.False, "The gamepad's shouldn't be touched.");
                Assert.That(reader.ToggleSprintFor(GamepadScheme), Is.True, "The gamepad's should keep its default.");

                changes = 0;
                yield return Use(gamepad.Device);
                Assert.That(changes, Is.GreaterThan(0), "A switch of device should have the controls page show the new scheme's Sprint.");
                ControlOptions.Set(sprint, false);
                Assert.That(PlayerPrefs.GetInt(sprint.KeyFor(GamepadScheme), 1), Is.EqualTo(0), "The gamepad's choice should be kept apart.");
                Assert.That(reader.ToggleSprintFor(KeyboardScheme), Is.True, "Choosing the gamepad's shouldn't change the keyboard's.");
            }
            finally
            {
                ControlOptions.Changed -= Count;
            }

            // Starting again (another run), each scheme's choice comes back.
            inputObject.SetActive(false);
            Assert.That(ControlOptions.Find("Sprint"), Is.Null, "Turned off, it should unregister.");
            reader.SetToggleSprintFor(KeyboardScheme, false);
            reader.SetToggleSprintFor(GamepadScheme, true);
            inputObject.SetActive(true);
            Assert.That(reader.ToggleSprintFor(KeyboardScheme), Is.True, "Starting again, the keyboard's kept choice should come back.");
            Assert.That(reader.ToggleSprintFor(GamepadScheme), Is.False, "...and the gamepad's.");
        }

        [UnityTest]
        public IEnumerator ResettingTheControls_ForgetsEverySchemesChoice()
        {
            (PlayerInputReader reader, SprintModeOption sprint) = PlayerInputWithTheSprintOption();
            yield return Use(keyboard);
            ControlOptions.Set(sprint, true);
            yield return Use(gamepad.Device);
            ControlOptions.Set(sprint, false);
            Assert.That(PlayerPrefs.HasKey(sprint.KeyFor(KeyboardScheme)) && PlayerPrefs.HasKey(sprint.KeyFor(GamepadScheme)), Is.True,
                "Test setup: both schemes' choices should be kept.");

            AssumeOnlyTestControlsAreKept();
            int changes = 0;
            void Count() => changes++;
            ControlOptions.Changed += Count;
            try { ControlOptions.ResetAll(); }
            finally { ControlOptions.Changed -= Count; }
            Assert.That(changes, Is.GreaterThan(0), "Resetting should have the controls page show the options again.");
            Assert.That(reader.ToggleSprintFor(GamepadScheme), Is.True, "The gamepad's Sprint should be back to its default, Toggle.");
            Assert.That(reader.ToggleSprintFor(KeyboardScheme), Is.False, "The keyboard's should be back to its default, Hold.");
            Assert.That(reader.HasToggleSprintChoiceFor(GamepadScheme) || reader.HasToggleSprintChoiceFor(KeyboardScheme), Is.False);
            Assert.That(PlayerPrefs.HasKey(sprint.KeyFor(KeyboardScheme)) || PlayerPrefs.HasKey(sprint.KeyFor(GamepadScheme)), Is.False,
                "What's kept of the choices should be forgotten.");
            Assert.That(sprint.Value, Is.True, "On the gamepad, the option should show its default.");
        }

        [UnityTest]
        public IEnumerator TheOneChoiceFromBeforeSchemes_IsDropped()
        {
            PlayerPrefs.SetInt(SavedKey, 1);
            (PlayerInputReader reader, SprintModeOption _) = PlayerInputWithTheSprintOption();
            yield return null;
            Assert.That(PlayerPrefs.HasKey(SavedKey), Is.False, "The one choice for every device should be dropped.");
            Assert.That(reader.ToggleSprintFor(KeyboardScheme), Is.False, "Each scheme should start from its default.");
            Assert.That(reader.ToggleSprintFor(GamepadScheme), Is.True);
        }

        [UnityTest]
        public IEnumerator SwitchingToTheKeyboard_EndsAToggledSprint_UnlessShiftIsHeld()
        {
            (PlayerInputReader reader, SprintModeOption _) = PlayerInputWithTheSprintOption();
            yield return Use(gamepad.Device);

            // Stick forward, pressed and let go: sprinting, toggled on.
            InputSystem.QueueStateEvent(gamepad.Device, new GamepadState { leftStick = Vector2.up }.WithButton(GamepadButton.LeftStick));
            for (int i = 0; i < 3; i++) { yield return null; }
            InputSystem.QueueStateEvent(gamepad.Device, new GamepadState { leftStick = Vector2.up });
            for (int i = 0; i < 3; i++) { yield return null; }
            Assert.That(reader.SprintToggledOn, Is.True, "On the gamepad, a press of the stick should toggle Sprint on.");
            yield return new WaitForFixedUpdate();
            Assert.That(reader.FrameFor(0).Holds(InputButtons.Sprint), Is.True, "Toggled on, Sprint should reach the character as held.");

            yield return Use(keyboard);
            Assert.That(reader.SprintToggledOn, Is.False, "Switching to the keyboard (Sprint held) should end the toggled sprint.");
            yield return new WaitForFixedUpdate();
            Assert.That(reader.FrameFor(1).Holds(InputButtons.Sprint), Is.False, "With Shift not held, the character shouldn't sprint.");

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift, Key.W));
            for (int i = 0; i < 3; i++) { yield return null; }
            yield return new WaitForFixedUpdate();
            Assert.That(reader.FrameFor(2).Holds(InputButtons.Sprint), Is.True, "With Shift held, it sprints as the keyboard has it. " + InputState());
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            for (int i = 0; i < 3; i++) { yield return null; }
            yield return new WaitForFixedUpdate();
            Assert.That(reader.FrameFor(3).Holds(InputButtons.Sprint), Is.False, "Let go, it stops.");
        }
    }
}
