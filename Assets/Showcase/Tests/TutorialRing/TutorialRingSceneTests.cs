using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using MeridianMotion.Showcase.TutorialRing;
using MeridianMotion.Tests;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace MeridianMotion.Showcase.Tests.TutorialRing
{
    /// <summary>
    /// Tests of the Tutorial Ring's scene, as it's built and set up (Assets/Showcase/Scenes/TutorialRing), played in the
    /// game's own loop with the player's character driven from the test, the scene loaded afresh for each (they leave
    /// state behind: lessons done, ghosts shown, the shortcut open): it spawns at the hub with one jump (its own tuned
    /// copy of the movement); every lesson zone is a lesson of the catalog's; the lessons shortcut opens from the lessons'
    /// end and not from the hub; falling off the ring respawns the character at the checkpoint it reached last; and the
    /// lessons' ghosts show, run and go as they should. The lessons' locks are TutorialRingLockTests'.
    /// </summary>
    [Category(TestArea.Levels)]
    [TestTiming]
    public class TutorialRingSceneTests : TutorialRingPlay
    {
        [UnitySetUp]
        public IEnumerator LoadTheScene() => Begin(hidePrompts: false);

        [UnityTearDown]
        public IEnumerator UnloadTheScene() => End();

        [UnityTest]
        public IEnumerator ThePlayer_SpawnsAtTheHub_WithOneJump()
        {
            yield return Steps(2);
            Checkpoint hub = Checkpoint.Start;
            Assert.That(hub, Is.Not.Null);
            Assert.That(Vector3.Distance(motor.Feet, hub.Feet), Is.LessThan(1.5f), $"The player should spawn at the hub (it's at {motor.Feet}).");
            var mode = (AbilityMovementMode)motor.movementMode;
            Assert.That(mode.Get<Jumping>().AirJumps.Count, Is.EqualTo(0), "The tutorial's character has one jump: no air jumps.");
            Assert.That(player.GetComponent<OwnedMovementMode>(), Is.Not.Null, "It should move with its own tuned copy of the movement.");
        }


        [UnityTest]
        public IEnumerator EveryLessonZone_IsALessonOfTheCatalogs()
        {
            yield return null;
            TutorialRingSetup setup = Object.FindAnyObjectByType<TutorialRingSetup>();
            Assert.That(setup, Is.Not.Null, "Set Up Scene should add the tutorial's game.");
            Assert.That(setup.Lessons, Is.Not.Null, "The player's character should have its lessons tracked.");
            LessonZone[] zones = Object.FindObjectsByType<LessonZone>();
            Assert.That(zones.Length, Is.EqualTo(setup.Catalog.Lessons.Count));
            foreach (LessonZone zone in zones) { Assert.That(setup.Catalog.Find(zone.LessonId), Is.Not.Null, $"'{zone.LessonId}' should be in the catalog."); }
        }


        [UnityTest]
        public IEnumerator TheLessonsShortcut_OpensFromTheLessonsEnd_NotFromTheHub()
        {
            yield return Steps(2);
            ShortcutGate gate = ShortcutGate.Find("lessons");
            Assert.That(gate, Is.Not.Null);
            // Standing at the gate on the hub's side doesn't open it.
            Vector3 gateFeet = gate.transform.position;
            Vector3 hub = Checkpoint.Start.Feet;
            motor.Respawn(new Vector3(gateFeet.x, hub.y, gateFeet.z) + (hub - gateFeet).WithY(0f).normalized * 2f, Quaternion.identity);
            yield return Steps(20);
            Assert.That(gate.IsOpen, Is.False, "From the hub's side, the gate should stay shut.");
            ShortcutTrigger trigger = Object.FindObjectsByType<ShortcutTrigger>().First(t => t.Gate == gate);
            motor.Respawn(new Vector3(trigger.transform.position.x, hub.y, trigger.transform.position.z), Quaternion.identity);
            yield return Steps(4);
            Assert.That(gate.IsOpen, Is.True, "Reaching its trigger at the lessons' end should open it.");
        }

        [UnityTest]
        public IEnumerator FallingOffTheRing_RespawnsAtTheLastCheckpoint()
        {
            yield return RespawnAt("L03-sprint");
            Checkpoint reached = motor.levelPresence.active;
            int respawns = motor.levelPresence.respawns;
            // Over the ground, well away from the shortcut's bridge across the middle.
            motor.Respawn(new Vector3(60f, 12f, 60f), Quaternion.identity);
            yield return Until(() => motor.levelPresence.respawns != respawns, 5f);
            Assert.That(motor.levelPresence.respawns, Is.EqualTo(respawns + 1), "Falling into the ground's hazard should respawn the character.");
            yield return Steps(2);
            Assert.That(Vector3.Distance(motor.Feet, reached.Feet), Is.LessThan(1f), $"It should be back at '{reached.Id}' (it's at {motor.Feet}).");
        }


        // ---- The lessons' ghosts (LessonGhost) ----

        private TutorialGhostRecorder Recorder => player.GetComponent<TutorialGhostRecorder>();
        // Which way the character faces, by its physics pose (a ghost starts facing so).
        private Quaternion Facing() => motor.TryGetComponent(out Rigidbody body) ? body.rotation : motor.transform.rotation;
        private LessonGhost Ghosts => Object.FindAnyObjectByType<LessonGhost>();

        /// <summary>Records a pass through the roll lesson: the scripted roll that gets through, then on out of its zone.</summary>
        private IEnumerator RecordARollPass(Action<TutorialGhostPass> recorded)
        {
            TutorialGhostRecorder recorder = Recorder;
            Assert.That(recorder, Is.Not.Null, "The player's character should have a ghost recorder (TutorialRingSetup).");
            Vector3 forward = Checkpoint.Find("L06-roll").Facing * Vector3.forward;
            attemptStarting = () => recorder.BeginPass("L06-roll", motor.Feet, Facing());
            bool rolled = false;
            yield return TryTheRollLesson(() => CharacterTestRig.Roll(forward), p => rolled = p);
            attemptStarting = null;
            Assume.That(rolled, Is.True, "Test setup: the scripted roll should get through the blockers.");
            driver.Inputs = () => CharacterTestRig.Move(forward);
            yield return Until(() => recorder.LastPass("L06-roll") != null, 6f);
            driver.Inputs = CharacterTestRig.Idle;
            recorded(recorder.LastPass("L06-roll"));
        }

        /// <summary>Runs a ghost of the pass; whether it left the lesson's zone through its far end, its lesson done, before respawning.</summary>
        private IEnumerator RunAGhost(TutorialGhostPass pass, Action<bool> through)
        {
            LessonGhost ghosts = Ghosts;
            Assert.That(ghosts, Is.Not.Null, "The scene should have a Lesson Ghost (Set Up Scene).");
            Assert.That(ghosts.Show(pass), Is.True, "The ghost should show.");
            MMotionMotor ghost = ghosts.Ghost.GetComponent<MMotionMotor>();
            TutorialLesson lesson = Object.FindAnyObjectByType<TutorialRingSetup>().Catalog.Find(pass.LessonId);
            LessonZone zone = TutorialGhostRecorder.ZoneOf(pass.LessonId);
            bool done = lesson.clearsOnLeavingAhead;
            void Heard(MovementEvents raised, MovementStep step) { if (lesson.ClearedBy(raised, step.state)) { done = true; } }
            ghost.MovementEventRaised += Heard;
            int respawns = ghost.levelPresence.respawns;
            float seconds = pass.Frames.Count * Time.fixedDeltaTime + 8f;  // Its settling and its wait for the beat, too.
            yield return Until(() => TutorialLessonTracker.IsPastFarEnd(zone, ghost.Feet) || ghost.levelPresence.respawns != respawns, seconds);
            bool past = TutorialLessonTracker.IsPastFarEnd(zone, ghost.Feet) && ghost.levelPresence.respawns == respawns;
            ghost.MovementEventRaised -= Heard;
            ghosts.Hide();
            through(past && done);
        }

        /// <summary>A recorded pass, run by a ghost, gets the ghost through its lesson as it got the player through.</summary>
        [UnityTest]
        public IEnumerator ALessonsGhost_RunsItsRecordedPass_ThroughTheLesson()
        {
            yield return Steps(2);
            TutorialGhostPass pass = null;
            yield return RecordARollPass(p => pass = p);
            Assert.That(pass, Is.Not.Null, "Leaving the roll lesson's zone through its far end, having rolled, should keep the pass.");
            bool through = false;
            yield return RunAGhost(pass, t => through = t);
            Assert.That(through, Is.True, "The ghost should roll through the blockers and out of the lesson, in step with them.");
        }

        /// <summary>
        /// Respawned twice in a lesson it hasn't done, the player is shown its ghost (playtests: the roll lesson took two or
        /// three respawns each); doing the lesson takes the ghost away.
        /// </summary>
        [UnityTest]
        public IEnumerator RespawnsInALesson_ShowItsGhost_AndDoingItTakesItAway()
        {
            yield return Steps(2);
            LessonGhost ghosts = Ghosts;
            Assert.That(ghosts, Is.Not.Null, "The scene should have a Lesson Ghost (Set Up Scene).");
            Assume.That(ghosts.Passes != null && ghosts.Passes.Find("L06-roll") != null, "No roll lesson ghost recorded yet.");
            TutorialLessonTracker lessons = Object.FindAnyObjectByType<TutorialRingSetup>().Lessons;
            try
            {
                yield return RespawnAt("L06-roll");
                Assume.That(lessons.IsCompleted("L06-roll"), Is.False, "Test setup: the roll lesson shouldn't be done yet this session.");
                Assume.That(lessons.Current?.id, Is.EqualTo("L06-roll"), "Test setup: the character should be in the roll lesson.");
                for (int i = 0; i < ghosts.RespawnsBeforeGhost - 1; i++)
                {
                    motor.levelPresence.RespawnAtCheckpoint(motor);
                    yield return Steps(5);
                }
                Assert.That(ghosts.Ghost, Is.Null, "One respawn short, there should be no ghost yet.");
                motor.levelPresence.RespawnAtCheckpoint(motor);
                yield return Steps(5);
                Assert.That(ghosts.Showing, Is.EqualTo("L06-roll"), "Respawned enough times in the lesson, its ghost should show.");
                lessons.Heard(MovementEvents.RollStarted, CharacterState.None);
                yield return Steps(2);
                Assert.That(ghosts.Ghost, Is.Null, "Doing the lesson should take its ghost away.");
            }
            finally { ghosts.Hide(); }
        }

        /// <summary>
        /// Showing a ghost leaves the game's idea of the player alone: the spawner's character and every course timer's
        /// racer are as they were (spawned through the spawner's On Character Spawned, it was handed to the course timer
        /// and the audio as the player, and they stayed broken after it went).
        /// </summary>
        [UnityTest]
        public IEnumerator ShowingAGhost_LeavesThePlayersCharacterAndTheCoursesRacerAsTheyWere()
        {
            yield return Steps(2);
            LessonGhost ghosts = Ghosts;
            Assume.That(ghosts.Passes != null && ghosts.Passes.Find("L06-roll") != null, "No roll lesson ghost recorded yet.");
            CharacterSpawner spawner = Object.FindAnyObjectByType<CharacterSpawner>();
            CourseTimer[] timers = Object.FindObjectsByType<CourseTimer>(FindObjectsSortMode.None);
            Transform[] racers = timers.Select(c => c.Racer).ToArray();
            GameObject character = spawner.Character, playerCharacter = spawner.PlayerCharacter;
            try
            {
                Assert.That(ghosts.Show(ghosts.Passes.Find("L06-roll")), Is.True, "The ghost should show.");
                yield return Steps(5);
                Assert.That(spawner.Character, Is.SameAs(character), "The spawner's character should still be the player's.");
                Assert.That(spawner.PlayerCharacter, Is.SameAs(playerCharacter));
                Assert.That(timers.Select(c => c.Racer), Is.EqualTo(racers), "Every course timer should still be timing the player.");
            }
            finally { ghosts.Hide(); }
        }

        /// <summary>
        /// A fall in a lesson counts toward its ghost: the character drops out of the lesson's zone through its bottom
        /// before the hazard below respawns it, so it's in no zone as it's respawned (the wall-run lesson, missed).
        /// </summary>
        [UnityTest]
        public IEnumerator FallingInALesson_CountsTowardItsGhost()
        {
            yield return Steps(2);
            LessonGhost ghosts = Ghosts;
            Assume.That(ghosts.Passes != null && ghosts.Passes.Find("L09-wallrun") != null, "No wall-run lesson ghost recorded yet.");
            TutorialLessonTracker lessons = Object.FindAnyObjectByType<TutorialRingSetup>().Lessons;
            WallRunGap gap = FindTheWallRunGap();
            try
            {
                for (int fall = 0; fall < ghosts.RespawnsBeforeGhost; fall++)
                {
                    yield return RespawnAt("L09-wallrun");
                    Assume.That(lessons.IsCompleted("L09-wallrun"), Is.False, "Test setup: the wall-run lesson shouldn't be done yet this session.");
                    int respawns = motor.levelPresence.respawns;
                    driver.Inputs = () => CharacterTestRig.Move(gap.forward);  // Walks off the lip into the gap.
                    yield return Until(() => motor.levelPresence.respawns != respawns, 10f);
                    driver.Inputs = CharacterTestRig.Idle;
                    Assume.That(motor.levelPresence.respawns, Is.Not.EqualTo(respawns), "Test setup: walking off the lip should fall into the hazard.");
                    yield return Steps(5);
                }
                Assert.That(ghosts.Showing, Is.EqualTo("L09-wallrun"), "Falling in the lesson enough times should show its ghost.");
            }
            finally { ghosts.Hide(); }
        }

        /// <summary>Every lesson's recorded ghost pass (the scene's catalog) gets its ghost through its lesson.</summary>
        [UnityTest]
        public IEnumerator EveryRecordedGhost_GetsThroughItsLesson()
        {
            yield return Steps(2);
            LessonGhost ghosts = Ghosts;
            Assert.That(ghosts, Is.Not.Null, "The scene should have a Lesson Ghost (Set Up Scene).");
            Assume.That(ghosts.Passes != null && ghosts.Passes.Passes.Count > 0, "No ghost passes recorded yet.");
            var failed = new List<string>();
            foreach (TextAsset file in ghosts.Passes.Passes)
            {
                TutorialGhostPass pass = TutorialGhostPass.FromBytes(file.bytes);
                bool through = false;
                yield return RunAGhost(pass, t => through = t);
                if (!through) { failed.Add(pass.LessonId); }
            }
            Assert.That(failed, Is.Empty, $"These lessons' ghosts didn't get through (record them again: TutorialRingDevKeys): {string.Join(", ", failed)}.");
        }

        /// <summary>
        /// Records the roll and wall-run lessons' ghost passes from the scripted attempts that get through, into the Tutorial
        /// Ring's Ghosts folder (then Create Tutorial Ring Assets lists them). Run by name, after a change to either lesson:
        /// -testFilter RecordTheScriptedGhostPasses.
        /// </summary>
        [UnityTest]
        [Explicit("Writes the ghost passes: run by name.")]
        public IEnumerator RecordTheScriptedGhostPasses()
        {
            // Explicit isn't enough: a filter naming the fixture (-testFilter TutorialRingSceneTests) runs it too.
            RunByName.Require(nameof(RecordTheScriptedGhostPasses));
            yield return Steps(2);
            string folder = Path.Combine(Application.dataPath, "Showcase", "TutorialRing", "Ghosts");
            TutorialGhostPass roll = null;
            yield return RecordARollPass(p => roll = p);
            Assert.That(roll, Is.Not.Null, "The roll lesson's pass should be recorded.");
            TutorialGhostRecorder.Save(roll, folder);

            WallRunGap gap = FindTheWallRunGap();
            int leave = -1;
            yield return StepLeavingTheLip(gap, l => leave = l);
            Assume.That(leave, Is.GreaterThan(0), "Test setup: a sprint from the checkpoint should run off the lip.");
            TutorialGhostRecorder recorder = Recorder;
            attemptStarting = () => recorder.BeginPass("L09-wallrun", motor.Feet, Facing());
            bool reached = false, ran = false;
            yield return TryTheWallRunGap(gap, 3f, 20f, leave - 4, (r, w) => (reached, ran) = (r, w));
            attemptStarting = null;
            Assert.That(reached && ran, Is.True, "The scripted wall run should get across.");
            driver.Inputs = () => CharacterTestRig.Move(gap.forward);
            yield return Until(() => recorder.LastPass("L09-wallrun") != null, 6f);
            driver.Inputs = CharacterTestRig.Idle;
            Assert.That(recorder.LastPass("L09-wallrun"), Is.Not.Null, "Leaving the wall-run lesson through its far end should keep the pass.");
            TutorialGhostRecorder.Save(recorder.LastPass("L09-wallrun"), folder);
        }
    }

    internal static class VectorExtensions
    {
        public static Vector3 WithY(this Vector3 v, float y) => new(v.x, y, v.z);

    }
}
