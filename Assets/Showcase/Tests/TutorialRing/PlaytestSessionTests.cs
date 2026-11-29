using System.Collections;
using System.Collections.Generic;
using System.IO;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using MeridianMotion.Showcase.TutorialRing;
using MeridianMotion.Tests;
using MeridianMotion.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace MeridianMotion.Showcase.Tests.TutorialRing
{
    /// <summary>
    /// Tests of the playtest session log (PlaytestSessionLog), on the rig's character: a lesson entered and done is logged
    /// with when and how long; respawns are counted toward the lesson last in, and not once the player's been on the
    /// course; a course run is logged with its time,
    /// splits and respawns; the results are written beside the replay, saying what the player played with (the scheme they
    /// started on, each scheme's time, the devices, the rebound buttons and Sprint's mode per scheme); ending twice writes
    /// once; and the dev keys' Reset Controls puts every control back.
    /// </summary>
    [Category(TestArea.Levels)]
    public class PlaytestSessionTests : CharacterRigFixture
    {
        private TutorialLessonCatalog catalog;
        private TutorialLessonTracker tracker;
        private PlaytestSessionLog log;
        private string folder;

        private float StepLength => LevelClock.StepLength;

        private IEnumerator SetUpSession()
        {
            folder = Path.Combine(Application.temporaryCachePath, "PlaytestSessionTests");
            if (Directory.Exists(folder)) { Directory.Delete(folder, true); }
            rig.Floor();
            rig.Checkpoint("start", Vector3.zero, new Vector3(4f, 3f, 2f), isStart: true);
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, 0f));
            catalog = TutorialTestLessons.Catalog();
            tracker = rig.Character.AddComponent<TutorialLessonTracker>();
            tracker.Catalog = catalog;
            tracker.Follow(rig.Movement);
            log = rig.Character.AddComponent<PlaytestSessionLog>();
            log.Begin(tracker, null);
        }

        private const string SavedKey = "MeridianMotion.Tests.PlaytestSessionTests";
        private const string KeyboardScheme = "Keyboard&Mouse", GamepadScheme = "Gamepad";
        private readonly List<InputDevice> devices = new();
        private PlayerInput playerInput;

        [TearDown]
        public void TearDown()
        {
            if (catalog != null) { Object.Destroy(catalog); }
            if (folder != null && Directory.Exists(folder)) { Directory.Delete(folder, true); }
            // At once, and the reader forgotten: the next test's reader mustn't find this one still there (it would destroy itself).
            if (playerInput != null)
            {
                if (PlayerInputReader.instance != null && PlayerInputReader.instance.gameObject == playerInput.gameObject) { PlayerInputReader.instance = null; }
                Object.DestroyImmediate(playerInput.gameObject);
            }
            playerInput = null;
            foreach (InputDevice device in devices) { if (device.added) { InputSystem.RemoveDevice(device); } }
            devices.Clear();
            PlayerPrefs.DeleteKey(SavedKey);
        }

        // The player's input made in code: a Player Input on actions with a keyboard and a gamepad scheme (Jump, Sprint and
        // Attack bound in each), on the test's own keyboard and gamepad, switched by the test; the input reader on it.
        private PlayerInputReader MakePlayerInput(out Keyboard keyboard, out Gamepad gamepad)
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
            gamepad = InputSystem.AddDevice<Gamepad>();
            devices.Add(keyboard);
            devices.Add(gamepad);
            var actions = rig.Track(ScriptableObject.CreateInstance<InputActionAsset>());
            actions.AddControlScheme(KeyboardScheme).WithRequiredDevice("<Keyboard>").WithOptionalDevice("<Mouse>");
            actions.AddControlScheme(GamepadScheme).WithRequiredDevice("<Gamepad>");
            InputActionMap player = actions.AddActionMap("Player");
            foreach ((string name, string key, string button) in new[] { ("Jump", "space", "buttonSouth"), ("Sprint", "leftShift", "leftStickPress"), ("Attack", "f", "rightTrigger") })
            {
                InputAction action = player.AddAction(name, InputActionType.Button);
                action.AddBinding($"<Keyboard>/{key}", groups: KeyboardScheme);
                action.AddBinding($"<Gamepad>/{button}", groups: GamepadScheme);
            }
            var input = rig.Track(new GameObject("Input Manager"));
            input.SetActive(false);
            playerInput = input.AddComponent<PlayerInput>();
            playerInput.actions = actions;
            playerInput.defaultActionMap = "Player";
            playerInput.neverAutoSwitchControlSchemes = true;
            var reader = input.AddComponent<PlayerInputReader>();
            reader.playerInput = playerInput;
            input.SetActive(true);
            return reader;
        }

        private sealed class Option : IControlOption
        {
            public string Name => "Test Option";
            public string OffText => "Off";
            public string OnText => "On";
            public bool Value { get; set; }
            public void ResetToDefault() => Value = false;
        }

        [UnityTest]
        public IEnumerator TheResults_SayWhatThePlayerPlayedWith()
        {
            PlayerInputReader reader = MakePlayerInput(out Keyboard keyboard, out Gamepad gamepad);
            Assert.That(PlayerInputReader.instance, Is.SameAs(reader), "Test setup: the reader should be the scene's.");
            Assert.That(playerInput.SwitchCurrentControlScheme(keyboard), Is.True, "Test setup: the keyboard should be in use.");
            InputAction jump = playerInput.actions.FindAction("Jump");
            jump.ApplyBindingOverride(0, "<Keyboard>/j"); // A tester's rebinding from before.
            yield return SetUpSession();
            Assert.That(log.Reader, Is.SameAs(reader), "The log should find the player's input reader.");

            rig.LevelTick += 100;
            Assert.That(playerInput.SwitchCurrentControlScheme(gamepad), Is.True, "Test setup: switching to the gamepad.");
            reader.SetToggleSprintFor(GamepadScheme, false);
            yield return null; // The log's Update notes the switch.
            rig.LevelTick += 50;
            string path = log.Write(Path.Combine(folder, "Session.mmreplay"));
            var read = JsonUtility.FromJson<SessionResults>(File.ReadAllText(path));

            Assert.That(read.startScheme, Is.EqualTo(KeyboardScheme));
            Assert.That(read.schemes.ConvertAll(use => use.scheme), Is.EqualTo(new[] { KeyboardScheme, GamepadScheme }), "Every scheme used, in order.");
            Assert.That(read.schemes[0].seconds, Is.EqualTo(100 * StepLength).Within(1e-3f), "The keyboard's time.");
            Assert.That(read.schemes[1].seconds, Is.EqualTo(50 * StepLength).Within(1e-3f), "The gamepad's time.");
            Assert.That(read.devices, Has.Some.EndsWith("(Keyboard)"), "The devices used: the keyboard...");
            Assert.That(read.devices, Has.Some.EndsWith("(Gamepad)"), "...and the gamepad.");

            Assert.That(read.controlsAtStart.bindingOverrides.Count, Is.EqualTo(1));
            BindingOverrideResult rebound = read.controlsAtStart.bindingOverrides[0];
            Assert.That((rebound.action, rebound.path, rebound.overridePath), Is.EqualTo(("Player/Jump", "<Keyboard>/space", "<Keyboard>/j")));
            Assert.That(read.controlsAtStart.bindingOverridesJson, Does.Contain("<Keyboard>/j"));
            SprintModeResult StartMode(string scheme) => read.controlsAtStart.sprintModes.Find(mode => mode.scheme == scheme);
            SprintModeResult EndMode(string scheme) => read.controlsAtEnd.sprintModes.Find(mode => mode.scheme == scheme);
            Assert.That((StartMode(GamepadScheme).mode, StartMode(GamepadScheme).chosen), Is.EqualTo(("Toggle", false)), "The gamepad's default, as it started.");
            Assert.That((StartMode(KeyboardScheme).mode, StartMode(KeyboardScheme).chosen), Is.EqualTo(("Hold", false)), "The keyboard's default.");
            Assert.That((EndMode(GamepadScheme).mode, EndMode(GamepadScheme).chosen), Is.EqualTo(("Hold", true)), "The gamepad's chosen Hold, at the end.");
            Assert.That(read.controlsAtEnd.bindingOverrides.Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator TheDevKeysResetControls_PutsEveryControlBack()
        {
            foreach (SavedBindings existing in Object.FindObjectsByType<SavedBindings>(FindObjectsInactive.Exclude))
            {
                Assume.That(existing.Key, Does.StartWith("MeridianMotion.Tests"), "A Saved Bindings keeps the player's own rebinding: not to be wiped.");
            }
            Assume.That(ControlOptions.Find("Sprint"), Is.Null, "The player's Sprint option is registered: not to be wiped.");
            MakePlayerInput(out _, out _);
            InputActionAsset actions = playerInput.actions;
            var savedObject = rig.Track(new GameObject("Saved Bindings"));
            savedObject.SetActive(false);
            var saved = savedObject.AddComponent<SavedBindings>();
            saved.Actions = actions;
            saved.Key = SavedKey;
            savedObject.SetActive(true);
            actions.FindAction("Jump").ApplyBindingOverride(0, "<Keyboard>/j");
            actions.FindAction("Attack").ApplyBindingOverride(1, "<Gamepad>/buttonWest");
            saved.Save();
            var option = new Option { Value = true };
            ControlOptions.Register(option);
            try
            {
                TutorialRingDevKeys.ResetControls();
                Assert.That(actions.FindAction("Jump").bindings[0].overridePath, Is.Null.Or.Empty, "Every override should be removed.");
                Assert.That(actions.FindAction("Attack").bindings[1].overridePath, Is.Null.Or.Empty);
                Assert.That(PlayerPrefs.HasKey(SavedKey), Is.False, "What's saved of them should be forgotten.");
                Assert.That(option.Value, Is.False, "The control options should be back to their defaults.");
            }
            finally
            {
                ControlOptions.Unregister(option);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ALessonEnteredAndDone_IsLoggedWithWhenAndHowLong()
        {
            yield return SetUpSession();
            rig.LevelTick += 50;
            tracker.Enter("jump");
            rig.LevelTick += 100;
            tracker.Heard(MeridianMotion.Characters.MovementEvents.Jumped, default);
            Assert.That(log.Results.lessons.Count, Is.EqualTo(1));
            LessonResult jump = log.Results.lessons[0];
            Assert.That(jump.id, Is.EqualTo("jump"));
            Assert.That(jump.firstEntered, Is.EqualTo(50 * StepLength).Within(1e-4f));
            Assert.That(jump.completedAfter, Is.EqualTo(100 * StepLength).Within(1e-4f));
        }

        [UnityTest]
        public IEnumerator RespawnsInALesson_AreCountedThere()
        {
            yield return SetUpSession();
            tracker.Enter("jump");
            tracker.Leave("jump");
            rig.Movement.levelPresence.RespawnAtCheckpoint(rig.Movement);
            rig.Movement.levelPresence.RespawnAtCheckpoint(rig.Movement);
            yield return rig.Run(2, _ => CharacterTestRig.Idle());
            Assert.That(log.Results.respawns, Is.EqualTo(2));
            Assert.That(log.Results.lessons[0].respawns, Is.EqualTo(2), "Respawns count toward the lesson the player was last in.");
        }

        [UnityTest]
        public IEnumerator RespawnsOnTheCourse_ArentTheLastLessons()
        {
            var timerObject = rig.Track(new GameObject("Course Timer"));
            var timer = timerObject.AddComponent<CourseTimer>();
            yield return SetUpSession();
            tracker.Enter("jump");
            tracker.Leave("jump");
            rig.LevelTick += 10;
            yield return rig.Run(2, _ => CharacterTestRig.Idle());
            timer.RegisterGatePass(TimingGateRole.Start, null);
            yield return rig.Run(2, _ => CharacterTestRig.Idle());
            rig.Movement.levelPresence.RespawnAtCheckpoint(rig.Movement);
            timer.RegisterGatePass(TimingGateRole.Finish, null);
            rig.Movement.levelPresence.RespawnAtCheckpoint(rig.Movement);
            yield return rig.Run(2, _ => CharacterTestRig.Idle());
            Assert.That(log.Results.respawns, Is.EqualTo(2));
            Assert.That(log.Results.lessons[0].respawns, Is.EqualTo(0), "Respawns on the course, or after it, aren't the last lesson's.");
        }

        [UnityTest]
        public IEnumerator ACourseRun_IsLoggedWithItsSplitsAndRespawns()
        {
            var timerObject = rig.Track(new GameObject("Course Timer"));
            var timer = timerObject.AddComponent<CourseTimer>();
            timer.CourseName = "Agility";
            yield return SetUpSession();
            yield return rig.Run(2, _ => CharacterTestRig.Idle());
            timer.RegisterGatePass(TimingGateRole.Start, null);
            yield return rig.Run(2, _ => CharacterTestRig.Idle());
            rig.LevelTick += 100;
            timer.RegisterSplit(0, null);
            rig.Movement.levelPresence.RespawnAtCheckpoint(rig.Movement);
            rig.LevelTick += 100;
            timer.RegisterGatePass(TimingGateRole.Finish, null);

            Assert.That(log.Results.courseRuns.Count, Is.EqualTo(1));
            CourseRunResult run = log.Results.courseRuns[0];
            Assert.That(run.course, Is.EqualTo("Agility"));
            Assert.That(run.splits.Length, Is.EqualTo(1));
            Assert.That(run.time, Is.GreaterThan(run.splits[0]));
            Assert.That(run.respawns, Is.EqualTo(1), "The respawn during the run should be counted with it.");
        }

        [UnityTest]
        public IEnumerator Write_PutsTheResultsBesideTheReplay()
        {
            yield return SetUpSession();
            tracker.Enter("move");
            string replay = Path.Combine(folder, "Tutorial Ring 2026-11-24 10-00-00.mmreplay");
            string path = log.Write(replay);
            Assert.That(path, Is.EqualTo(Path.Combine(folder, "Tutorial Ring 2026-11-24 10-00-00" + PlaytestSessionLog.ResultsSuffix)));
            Assert.That(File.Exists(path), Is.True);
            var read = JsonUtility.FromJson<SessionResults>(File.ReadAllText(path));
            Assert.That(read.replay, Is.EqualTo(Path.GetFileName(replay)));
            Assert.That(read.lessons[0].id, Is.EqualTo("move"));
        }

        [UnityTest]
        public IEnumerator End_Twice_WritesOnce()
        {
            yield return SetUpSession();
            string first = log.End();
            Assert.That(File.Exists(first), Is.True, "Ending should write the results.");
            // With no recorder, they're written where the scene's replays go: taken away again, to see End doesn't write twice.
            File.Delete(first);
            string second = log.End();
            Assert.That(second, Is.EqualTo(first));
            Assert.That(File.Exists(second), Is.False, "Ending again shouldn't write again.");
        }
    }
}
