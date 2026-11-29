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
    /// game's own loop with the player's character driven from the test: it spawns at the hub with one jump (its own
    /// tuned copy of the movement), and what it can do is the envelope without its air jumps (what the level was sized
    /// for); every lesson zone is a lesson of the catalog's; the roll lesson stops crouch-walking and lets a roll
    /// through; the wall-run lesson's gap is crossed by a wall run and by no sprint jump, however it's timed; Course 2's
    /// gap is crossed by a bounce, an air dash and a wall run, and not by a bounce without either or by anything from its
    /// deck (whose jumps can't reach the run wall's marked band); the lessons
    /// shortcut opens from the lessons' end and not from the hub; and falling off the ring respawns the character at the
    /// checkpoint it reached last.
    /// </summary>
    [Category(TestArea.Levels)]
    [TestTiming]
    public class TutorialRingSceneTests
    {
        private const string ScenePath = "Assets/Showcase/Scenes/TutorialRing/TutorialRing.unity";
        private Scene scene;
        private FrameTimeLimit fasterThanRealTime;
        private MMotionCharacter player;
        private MMotionMotor motor;
        private Driver driver;
        private bool promptsWereHidden;
        // The volume before the scene was loaded (SilentScene): it plays silent.
        private float volumeWas = 1f;
        // Run as an attempt starts driving the character, where it stands still (for recording it as a lesson's ghost pass).
        private Action attemptStarting;

        /// <summary>Drives the character from the test: each step's inputs are Inputs' (idle by default).</summary>
        private sealed class Driver : CharacterInputSource
        {
            public Func<StepInputs> Inputs = CharacterTestRig.Idle;

            public override CharacterInputFrame FrameFor(uint tick, MMotionMotor character) => CharacterInputFrame.Holding(Inputs(), tick);
        }

        [UnitySetUp]
        public IEnumerator LoadTheScene()
        {
            volumeWas = SilentScene.Mute();
            promptsWereHidden = TutorialPromptPresenter.Hidden;
#if UNITY_EDITOR
            AsyncOperation loading = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
#else
            AsyncOperation loading = SceneManager.LoadSceneAsync("TutorialRing", LoadSceneMode.Additive);
#endif
            while (!loading.isDone) { yield return null; }
            scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(scene);
            fasterThanRealTime = FrameTimeLimit.Start(CharacterTestRig.TimeScale, CharacterTestRig.MaxFrameTime);
            CharacterSpawner spawner = Object.FindAnyObjectByType<CharacterSpawner>();
            Assert.That(spawner, Is.Not.Null, "The scene should be set up (Set Up Scene) with a spawner.");
            float giveUp = Time.realtimeSinceStartup + 20f;
            while (spawner.PlayerCharacter == null && Time.realtimeSinceStartup < giveUp) { yield return null; }
            Assert.That(spawner.PlayerCharacter, Is.Not.Null, "The player's character should spawn.");
            player = spawner.PlayerCharacter.GetComponent<MMotionCharacter>();
            motor = player.GetComponent<MMotionMotor>();
            driver = player.gameObject.AddComponent<Driver>();
            player.InputSource = driver;
        }

        [UnityTearDown]
        public IEnumerator UnloadTheScene()
        {
            if (fasterThanRealTime != null) { Object.Destroy(fasterThanRealTime.gameObject); }
            if (scene.IsValid() && scene.isLoaded)
            {
                AsyncOperation unloading = SceneManager.UnloadSceneAsync(scene);
                while (unloading != null && !unloading.isDone) { yield return null; }
            }
            TutorialPromptPresenter.Hidden = promptsWereHidden;
            SilentScene.Restore(volumeWas);
        }

        private static IEnumerator Steps(int steps)
        {
            for (int i = 0; i < steps; i++) { yield return new WaitForFixedUpdate(); }
        }

        /// <summary>Steps until done, or seconds of game time; passes whether done came true to result, if given.</summary>
        private static IEnumerator Until(Func<bool> done, float seconds, Action<bool> result = null)
        {
            int limit = CharacterTestRig.StepsFor(seconds);
            for (int i = 0; i < limit && !done(); i++) { yield return new WaitForFixedUpdate(); }
            result?.Invoke(done());
        }

        private IEnumerator RespawnAt(string checkpointId)
        {
            Checkpoint point = Checkpoint.Find(checkpointId);
            Assert.That(point, Is.Not.Null, $"The level should have the checkpoint '{checkpointId}'.");
            driver.Inputs = CharacterTestRig.Idle;
            motor.Respawn(point.Feet, point.Facing);
            yield return Steps(15);
            Assert.That(motor.levelPresence.active, Is.SameAs(point), $"Put at '{checkpointId}', the character should reach it.");
        }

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

        [Serializable] private class EnvelopeMove { public float distance, height, widestGapCatchingLip; public string move; }
        [Serializable] private class Envelope { public List<EnvelopeMove> jumps, climbs; public float slideLength, rollLength, wallRunLength; }

        [UnityTest]
        public IEnumerator TheTutorialCharactersCapabilities_MatchTheEnvelopeWithoutAirJumps()
        {
            var models = player.GetComponent<CharacterModelSlot>();
            float giveUp = Time.realtimeSinceStartup + 20f;
            while (models != null && !models.IsModelReady && Time.realtimeSinceStartup < giveUp) { yield return null; }
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", "Tools", "LevelSpec", "envelope.json");
            var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(path));
            MovementCapabilities measured = motor.Capabilities;

            Assert.That(measured.Jumps.Any(j => j.Name.Contains("double jump")) || measured.Climbs.Any(c => c.Name.Contains("double jump")), Is.False,
                "With one jump, the character should have no double jumps.");
            foreach (EnvelopeMove jump in envelope.jumps.Where(j => !j.move.Contains("double jump")))
            {
                MovementCapabilities.Move found = measured.Jumps.FirstOrDefault(j => j.Name == jump.move);
                Assert.That(found.Name, Is.EqualTo(jump.move), $"The character should be able to {jump.move}.");
                Assert.That(found.Reach, Is.EqualTo(jump.distance).Within(0.01f), $"{jump.move}: the level was sized for {jump.distance} m.");
            }
            foreach (EnvelopeMove climb in envelope.climbs.Where(c => !c.move.Contains("double jump")))
            {
                MovementCapabilities.Move found = measured.Climbs.FirstOrDefault(c => c.Name == climb.move);
                Assert.That(found.Name, Is.EqualTo(climb.move), $"The character should be able to {climb.move}.");
                Assert.That(found.Reach, Is.EqualTo(climb.height).Within(0.01f), $"{climb.move}: the level was sized for {climb.height} m.");
            }
            Assert.That(measured.SlideLength, Is.EqualTo(envelope.slideLength).Within(0.01f));
            Assert.That(measured.RollLength, Is.EqualTo(envelope.rollLength).Within(0.01f));
            Assert.That(measured.WallRunLength, Is.EqualTo(envelope.wallRunLength).Within(0.01f));
            // And the widest gaps the single jumps cross between decks, catching the far lip: what the wall-run gaps are
            // sized against.
            MovementCapabilities withGaps = motor.CapabilitiesWithGaps;
            foreach (EnvelopeMove jump in envelope.jumps.Where(j => j.widestGapCatchingLip > 0f))
            {
                MovementCapabilities.Move found = withGaps.Jumps.FirstOrDefault(j => j.Name == jump.move);
                Assert.That(found.WidestGapCatchingLip, Is.EqualTo(jump.widestGapCatchingLip).Within(0.05f),
                    $"{jump.move}: the level was sized for its widest gap, {jump.widestGapCatchingLip} m.");
            }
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

        /// <summary>
        /// From the roll lesson's start, crouches and walks up to its blocker, waits for it to open, then tries the way
        /// given through: whether the character got past the blocked stretch without being respawned.
        /// </summary>
        private IEnumerator TryTheRollLesson(Func<StepInputs> through, Action<bool> passed)
        {
            yield return RespawnAt("L06-roll");
            TickedPlatform blocker = Object.FindObjectsByType<TickedPlatform>().First(p => p.name.Contains("Roll Blocker"));
            blocker.PoseAt(0, out Vector3 start, out _);
            Vector3 forward = Checkpoint.Find("L06-roll").Facing * Vector3.forward;
            float windowStart = Vector3.Dot(start, forward) - 1.5f, windowEnd = windowStart + 3f;
            float along() => Vector3.Dot(motor.Feet, forward);
            Rigidbody body = blocker.GetComponent<Rigidbody>();
            // Open: at its trip's start, beside the lane (where it is at tick 0); closed: across it.
            blocker.PoseAt(0, out Vector3 openPosition, out _);
            bool IsOpen() => Vector3.Distance(body.position, openPosition) < 0.05f;

            attemptStarting?.Invoke();
            driver.Inputs = () => CharacterTestRig.Crouch(forward);
            yield return Until(() => along() >= windowStart - 0.9f, 12f);
            Assume.That(along(), Is.GreaterThanOrEqualTo(windowStart - 1.2f), "Test setup: the character should crouch-walk up to the blockers.");
            driver.Inputs = () => CharacterTestRig.Crouch();
            yield return Until(() => !IsOpen(), 3f);
            yield return Until(IsOpen, 3f);
            Assume.That(IsOpen(), Is.True, "Test setup: the blocker should open.");
            int respawns = motor.levelPresence.respawns;
            int step = 0;
            driver.Inputs = () => step++ < 2 ? through() : CharacterTestRig.Crouch(forward);
            yield return Until(() => along() >= windowEnd + 1f || motor.levelPresence.respawns != respawns, 3f);
            passed(along() >= windowEnd + 1f && motor.levelPresence.respawns == respawns);
        }

        /// <summary>
        /// The roll lesson's lock: crouch-walking is too slow (the blocker comes back while it's in the way, and respawns
        /// it), and a roll gets through while it's open. A dash, taught last, gets through too on a revisit: it's quicker
        /// than a roll, so no timing that lets a roll through stops it; the design accepts that (ReferenceAssets/OpenTasks.md, K).
        /// </summary>
        [UnityTest]
        public IEnumerator TheRollLesson_CrouchWalkingFails_RollingPasses()
        {
            yield return Steps(2);
            Vector3 forward = Checkpoint.Find("L06-roll").Facing * Vector3.forward;
            bool crouched = true, rolled = false;
            yield return TryTheRollLesson(() => CharacterTestRig.Crouch(forward), p => crouched = p);
            yield return TryTheRollLesson(() => CharacterTestRig.Roll(forward), p => rolled = p);
            Assert.That(rolled, Is.True, "A roll should get through the blockers while they're open.");
            Assert.That(crouched, Is.False, "Crouch-walking should be too slow to get through.");
        }

        /// <summary>
        /// The wall-run lesson's gap, as built: along the lesson's way (forward) from its checkpoint, where its run-up deck
        /// ends (lip) and its landing starts (landing), the deck's height, and which way across the lane its run wall is
        /// (toWall).
        /// </summary>
        private struct WallRunGap
        {
            public Checkpoint start;
            public Vector3 forward, toWall;
            public float lip, landing, deck;
        }

        private WallRunGap FindTheWallRunGap()
        {
            var gap = new WallRunGap { start = Checkpoint.Find("L09-wallrun") };
            Assert.That(gap.start, Is.Not.Null, "The level should have the wall-run lesson's checkpoint.");
            gap.forward = gap.start.Facing * Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, gap.forward);
            Vector3 feet = gap.start.Feet;
            gap.deck = feet.y;
            bool DeckAt(float along) => Physics.Raycast(feet + gap.forward * along + Vector3.up, Vector3.down, 1.5f, ~0, QueryTriggerInteraction.Ignore);
            float a = 1f;
            while (a < 40f && DeckAt(a)) { a += 0.02f; }
            gap.lip = a;
            while (a < 60f && !DeckAt(a)) { a += 0.02f; }
            gap.landing = a;
            Assert.That(gap.landing - gap.lip, Is.GreaterThan(3f).And.LessThan(30f), "The lesson should have a gap after its run-up.");
            bool RunWall(Vector3 side) => Physics.Raycast(feet + Vector3.up + gap.forward * gap.lip, side, out RaycastHit hit, LaneHalf + 2f, ~0,
                QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<TraversableWall>() != null;
            gap.toWall = RunWall(right) ? right : RunWall(-right) ? -right : Vector3.zero;
            Assert.That(gap.toWall, Is.Not.EqualTo(Vector3.zero), "The gap should have a wall marked for wall runs beside it.");
            return gap;
        }

        // Half the lane's width (the Tutorial Ring's LANE), for looking across it for its run wall.
        private const float LaneHalf = 6f;

        /// <summary>
        /// From the wall-run lesson's checkpoint, lateral metres toward its run wall (negative: away), sprints along the
        /// way, then from step press on (from the start of the run) holds Jump, steering steer degrees toward the wall
        /// (negative: away). Whether it reached the landing (stood on it, or hanging from, climbing or vaulting onto its lip) and
        /// whether it wall-ran.
        /// </summary>
        private IEnumerator TryTheWallRunGap(WallRunGap gap, float lateral, float steer, int press, Action<bool, bool> result)
        {
            yield return RespawnAt("L09-wallrun");
            motor.Teleport(gap.start.Feet + gap.toWall * lateral, gap.start.Facing);
            yield return Steps(10);
            attemptStarting?.Invoke();
            int respawns = motor.levelPresence.respawns;
            float radians = steer * Mathf.Deg2Rad;
            Vector3 heading = (gap.forward * Mathf.Cos(radians) + gap.toWall * Mathf.Sin(radians)).normalized;
            int step = 0;
            driver.Inputs = () =>
            {
                bool jumping = step++ >= press;
                StepInputs inputs = CharacterTestRig.Sprint(jumping ? heading : gap.forward);
                if (jumping) { inputs.jump = CharacterTestRig.Held(); }
                return inputs;
            };
            bool reached = false, ranAlongTheWall = false;
            float Along() => Vector3.Dot(motor.Feet - gap.start.Feet, gap.forward);
            bool Done()
            {
                CharacterState state = motor.lastStep != null ? motor.lastStep.state : CharacterState.None;
                if (state.HasAny(CharacterState.WallRunning)) { ranAlongTheWall = true; }
                bool onTheLip = state.HasAny(CharacterState.LedgeHanging | CharacterState.LedgeClimbing | CharacterState.Vaulting | CharacterState.SteppingUp);
                bool standing = state.HasAny(CharacterState.Grounded) && !onTheLip;
                if (Along() > gap.landing - 1f && (onTheLip || (standing && Along() > gap.landing && motor.Feet.y > gap.deck - 0.05f))) { reached = true; }
                return reached || motor.levelPresence.respawns != respawns;
            }
            yield return Until(Done, 8f);
            driver.Inputs = CharacterTestRig.Idle;
            result(reached, ranAlongTheWall);
        }

        /// <summary>The step (from the start of a run from the checkpoint) on which a sprint along the way leaves the lip.</summary>
        private IEnumerator StepLeavingTheLip(WallRunGap gap, Action<int> result)
        {
            yield return RespawnAt("L09-wallrun");
            motor.Teleport(gap.start.Feet, gap.start.Facing);
            yield return Steps(10);
            int step = 0, leave = -1;
            driver.Inputs = () => CharacterTestRig.Sprint(gap.forward);
            yield return Until(() =>
            {
                bool grounded = motor.lastStep != null && motor.lastStep.state.HasAny(CharacterState.Grounded);
                if (leave < 0 && !grounded && Vector3.Dot(motor.Feet - gap.start.Feet, gap.forward) > gap.lip) { leave = step; }
                step++;
                return leave >= 0;
            }, 6f);
            driver.Inputs = CharacterTestRig.Idle;
            result(leave);
        }

        /// <summary>
        /// The wall-run lesson's lock, on its gap as built: a sprint jump straight across (or steering a little toward or
        /// away from the run wall), with Jump pressed at every step from well before the lip to the end of coyote time
        /// after it and held through the peak, never gets onto the landing, not by stepping up, vaulting onto it or
        /// grabbing its lip either.
        /// </summary>
        [UnityTest]
        public IEnumerator TheWallRunLesson_NoSprintJumpReachesTheLanding()
        {
            yield return Steps(2);
            WallRunGap gap = FindTheWallRunGap();
            int leave = -1;
            yield return StepLeavingTheLip(gap, l => leave = l);
            Assume.That(leave, Is.GreaterThan(0), "Test setup: a sprint from the checkpoint should run off the lip.");
            int coyote = CharacterTestRig.StepsFor(((AbilityMovementMode)motor.movementMode).Get<Jumping>().CoyoteTime);
            const int Before = 10;  // Steps before the lip: 2 m at a sprint.
            var crossed = new List<string>();
            foreach (float steer in new[] { 0f, 4f, -4f })
            {
                for (int press = leave - Before; press <= leave + coyote; press++)
                {
                    bool reached = false, ran = false;
                    yield return TryTheWallRunGap(gap, 0f, steer, press, (r, w) => (reached, ran) = (r, w));
                    Assume.That(ran, Is.False, $"Test setup: a jump steering {steer}° from the lane's middle shouldn't reach the run wall.");
                    if (reached) { crossed.Add($"steering {steer}°, pressed {press - leave} steps after leaving the lip"); }
                }
            }
            Assert.That(crossed, Is.Empty, $"No sprint jump should reach the {gap.landing - gap.lip:0.00} m gap's landing; these did: {string.Join("; ", crossed)}.");
        }

        /// <summary>
        /// The wall-run lesson, as it teaches: a sprint up beside the run wall, a jump onto it just before the lip, steering
        /// in toward it, and the wall run carries the character across onto the landing. Tried from a few points across
        /// the lane and a few presses either side of the best: most of them get across.
        /// </summary>
        [UnityTest]
        public IEnumerator TheWallRunLesson_AWallRunReachesTheLanding()
        {
            yield return Steps(2);
            WallRunGap gap = FindTheWallRunGap();
            int leave = -1;
            yield return StepLeavingTheLip(gap, l => leave = l);
            Assume.That(leave, Is.GreaterThan(0), "Test setup: a sprint from the checkpoint should run off the lip.");
            int tries = 0, made = 0;
            var missed = new List<string>();
            foreach (float lateral in new[] { 2.5f, 3.5f })
            {
                foreach (int before in new[] { 6, 4, 2 })
                {
                    bool reached = false, ran = false;
                    yield return TryTheWallRunGap(gap, lateral, 20f, leave - before, (r, w) => (reached, ran) = (r, w));
                    tries++;
                    if (reached && ran) { made++; } else { missed.Add($"{lateral} m toward the wall, pressed {before} steps before the lip (wall ran: {ran})"); }
                }
            }
            Assert.That(made, Is.GreaterThanOrEqualTo(tries - 2),
                $"A wall run should get across the {gap.landing - gap.lip:0.00} m gap from most lesson-like approaches ({made} of {tries}); missed: {string.Join("; ", missed)}.");
        }

        /// <summary>
        /// Course 2's bounce pad into a wall run, as built: along the stretch's way (forward) from its checkpoint, its pad
        /// (pad, beside the run wall), where its pad deck ends (lip) and its landing starts (landing), the deck's height, and
        /// which way across the lane the run wall is (toWall).
        /// </summary>
        private struct BounceWallRun
        {
            public Checkpoint start;
            public Vector3 forward, toWall, pad;
            public float lip, landing, deck;
            public float Along(Vector3 point) => Vector3.Dot(point - start.Feet, forward);
        }

        private BounceWallRun FindTheBounceWallRun()
        {
            var run = new BounceWallRun { start = Checkpoint.Find("C2-start") };
            Assert.That(run.start, Is.Not.Null, "The level should have Course 2's checkpoint.");
            run.forward = run.start.Facing * Vector3.forward;
            run.deck = run.start.Feet.y;
            LaunchPad pad = Object.FindObjectsByType<LaunchPad>()
                .Where(p => Vector3.Dot(p.transform.position - run.start.Feet, run.forward) is > 0f and < 60f
                            && Vector3.ProjectOnPlane(p.transform.position - run.start.Feet, run.forward).sqrMagnitude < LaneHalf * LaneHalf)
                .OrderBy(p => Vector3.Dot(p.transform.position - run.start.Feet, run.forward)).FirstOrDefault();
            Assert.That(pad, Is.Not.Null, "Course 2 should have a bounce pad ahead of its checkpoint.");
            run.pad = pad.transform.position;
            run.pad.y = run.deck;
            Vector3 across = Vector3.ProjectOnPlane(run.pad - run.start.Feet, run.forward);
            across.y = 0f;
            run.toWall = across.normalized;
            bool DeckAt(float along) => Physics.Raycast(run.pad + run.forward * along + Vector3.up, Vector3.down, 1.5f, ~0, QueryTriggerInteraction.Ignore);
            float a = 1.5f;
            while (a < 40f && DeckAt(a)) { a += 0.02f; }
            run.lip = run.Along(run.pad) + a;
            while (a < 60f && !DeckAt(a)) { a += 0.02f; }
            run.landing = run.Along(run.pad) + a;
            Assert.That(run.landing - run.lip, Is.GreaterThan(10f).And.LessThan(30f), "The pad's deck should end in a gap.");
            // Over the gap, the run wall is marked high up and plain low down.
            Vector3 overGap = run.start.Feet + run.forward * ((run.lip + run.landing) / 2f);
            bool MarkedAt(float height) => Physics.Raycast(overGap + Vector3.up * height, run.toWall, out RaycastHit hit, LaneHalf + 2f, ~0,
                QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<TraversableWall>() != null;
            Assert.That(MarkedAt(8f), Is.True, "The gap's run wall should be marked for wall runs high up.");
            Assert.That(MarkedAt(2f), Is.False, "The gap's run wall should be plain within a jump's reach of the deck.");
            return run;
        }

        /// <summary>
        /// From Course 2's pad deck, a sprint along the pad's line onto it (Jump held as it launches, with held; Dash pressed
        /// just before it, with dashInto), then, counted in steps from the launch, Dash pressed at dashAfter (-1: not) and
        /// steering steer degrees toward the run wall from steerAfter (-1: never). Whether it reached the landing (stood on it,
        /// or hanging from, climbing or vaulting onto its lip) and whether it wall-ran.
        /// </summary>
        private IEnumerator TryTheBounce(BounceWallRun run, bool held, bool dashInto, int dashAfter, int steerAfter, float steer, Action<bool, bool> result)
        {
            yield return RespawnAt("C2-start");
            motor.Teleport(run.pad - run.forward * 10f, run.start.Facing);
            yield return Steps(10);
            int respawns = motor.levelPresence.respawns;
            float radians = steer * Mathf.Deg2Rad;
            Vector3 heading = (run.forward * Mathf.Cos(radians) + run.toWall * Mathf.Sin(radians)).normalized;
            int step = 0, launched = -1;
            driver.Inputs = () =>
            {
                int since = launched < 0 ? -1 : step - launched;
                float toPad = run.Along(run.pad) - run.Along(motor.Feet);
                step++;
                StepInputs inputs = CharacterTestRig.Sprint(steerAfter >= 0 && since >= steerAfter ? heading : run.forward);
                if ((dashAfter >= 0 && since == dashAfter) || (dashInto && launched < 0 && toPad is > 3f and < 3.5f)) { inputs.dash = CharacterTestRig.Held(); }
                if (held && toPad < 0.9f && (launched < 0 || since < 3)) { inputs.jump = CharacterTestRig.Held(); }
                return inputs;
            };
            bool reached = false, ran = false;
            bool Done()
            {
                MovementStep last = motor.lastStep;
                CharacterState state = last != null ? last.state : CharacterState.None;
                if (launched < 0 && last != null && last.events.HasAny(MovementEvents.Bounced)) { launched = step - 1; }
                if (state.HasAny(CharacterState.WallRunning)) { ran = true; }
                float along = run.Along(motor.Feet);
                bool onTheLip = state.HasAny(CharacterState.LedgeHanging | CharacterState.LedgeClimbing | CharacterState.Vaulting | CharacterState.SteppingUp);
                bool standing = state.HasAny(CharacterState.Grounded) && !onTheLip;
                if (along > run.landing - 1f && (onTheLip || (standing && along > run.landing && motor.Feet.y > run.deck - 0.05f))) { reached = true; }
                bool backOnTheDeck = launched >= 0 && step - launched > 5 && standing && along < run.lip;
                return reached || backOnTheDeck || motor.levelPresence.respawns != respawns;
            }
            yield return Until(Done, 8f);
            driver.Inputs = CharacterTestRig.Idle;
            result(reached, ran);
        }

        /// <summary>
        /// Course 2's crossing, as it's meant to be made: a sprint onto the bounce pad, an air dash near the bounce's peak,
        /// steering in to catch the run wall on the way down, and the wall run carries the character across onto the
        /// landing. Tried at a few dash and catch timings round the best (when to dash and when to steer in, in steps from
        /// the launch): some of them get across.
        /// </summary>
        [UnityTest]
        public IEnumerator TheBounceWallRun_ABounceAirDashAndWallRunReachesTheLanding()
        {
            yield return Steps(2);
            BounceWallRun run = FindTheBounceWallRun();
            int tries = 0, made = 0;
            var missed = new List<string>();
            foreach ((int dash, int steer) in new[] { (28, 42), (28, 48), (32, 42), (32, 48), (32, 54), (36, 48), (36, 54), (36, 60) })
            {
                bool reached = false, ran = false;
                yield return TryTheBounce(run, false, false, dash, steer, 30f, (r, w) => (reached, ran) = (r, w));
                tries++;
                if (reached && ran) { made++; } else { missed.Add($"dash {dash}, steer in {steer} steps after the launch (wall ran: {ran})"); }
            }
            Assert.That(made, Is.GreaterThanOrEqualTo(2),
                $"A bounce, an air dash and a wall run should get across the {run.landing - run.lip:0.00} m gap ({made} of {tries}); missed: {string.Join("; ", missed)}.");
        }

        /// <summary>
        /// Course 2's lock off the pad: a plain bounce into the wall run without the dash, and every flight off the pad that
        /// doesn't run the wall (with an air dash or without, Jump held as it launches or not, a dash onto the pad or not),
        /// falls short of the landing, not by vaulting onto it or grabbing its lip either.
        /// </summary>
        [UnityTest]
        public IEnumerator TheBounceWallRun_NoBounceWithoutTheDashAndTheWallRunReachesTheLanding()
        {
            yield return Steps(2);
            BounceWallRun run = FindTheBounceWallRun();
            var crossed = new List<string>();
            foreach (int steer in new[] { 0, 12, 24, 36, 48, 60 })
            {
                bool reached = false, ran = false;
                yield return TryTheBounce(run, false, false, -1, steer, 30f, (r, w) => (reached, ran) = (r, w));
                if (reached) { crossed.Add($"a bounce, steering in {steer} steps after the launch (wall ran: {ran})"); }
            }
            foreach (bool held in new[] { false, true })
            foreach (bool dashInto in new[] { false, true })
            foreach (int dash in new[] { -1, 16, 24, 32, 40 })
            {
                bool reached = false, ran = false;
                yield return TryTheBounce(run, held, dashInto, dash, -1, 0f, (r, w) => (reached, ran) = (r, w));
                Assume.That(ran, Is.False, "Test setup: a flight along the pad's line shouldn't reach the run wall.");
                if (reached) { crossed.Add($"a flight (held: {held}, dash into the pad: {dashInto}, air dash {dash} steps after the launch)"); }
            }
            Assert.That(crossed, Is.Empty, $"Nothing off the pad but a dash and a wall run should reach the landing; these did: {string.Join("; ", crossed)}.");
        }

        /// <summary>
        /// Course 2's lock from its deck: a sprint up past the pad (beside it, not onto it) toward the run wall, jumping at
        /// the lip (and air dashing, or not), never runs the wall (its marked band starts over a jump's reach) and never
        /// gets onto the landing.
        /// </summary>
        [UnityTest]
        public IEnumerator TheBounceWallRun_NothingFromTheDeckRunsTheWallOrCrosses()
        {
            yield return Steps(2);
            BounceWallRun run = FindTheBounceWallRun();
            Vector3 line = run.pad - run.toWall * 2.5f;  // Clear of the pad, on its inner side.
            var wrong = new List<string>();
            foreach (float steer in new[] { 0f, 25f })
            foreach (int dash in new[] { -1, 10, 18 })
            foreach (float early in new[] { 0.6f, 0f })
            {
                yield return RespawnAt("C2-start");
                motor.Teleport(line - run.forward * 10f, run.start.Facing);
                yield return Steps(10);
                int respawns = motor.levelPresence.respawns;
                float radians = steer * Mathf.Deg2Rad;
                Vector3 heading = (run.forward * Mathf.Cos(radians) + run.toWall * Mathf.Sin(radians)).normalized;
                int jumped = -1, step = 0;
                driver.Inputs = () =>
                {
                    step++;
                    bool jump = run.Along(motor.Feet) > run.lip - early;
                    if (jump && jumped < 0) { jumped = step; }
                    StepInputs inputs = CharacterTestRig.Sprint(jump ? heading : run.forward);
                    if (jump) { inputs.jump = CharacterTestRig.Held(); }
                    if (dash >= 0 && jumped >= 0 && step - jumped == dash) { inputs.dash = CharacterTestRig.Held(); }
                    return inputs;
                };
                bool ran = false, reached = false;
                yield return Until(() =>
                {
                    CharacterState state = motor.lastStep != null ? motor.lastStep.state : CharacterState.None;
                    if (state.HasAny(CharacterState.WallRunning)) { ran = true; }
                    if (run.Along(motor.Feet) > run.landing - 1f && motor.Feet.y > run.deck - 1.3f) { reached = true; }
                    return ran || reached || motor.levelPresence.respawns != respawns;
                }, 8f);
                driver.Inputs = CharacterTestRig.Idle;
                if (ran || reached) { wrong.Add($"steering {steer}°, air dash {dash} steps after the jump, jumping {early} m before the lip (wall ran: {ran}, reached: {reached})"); }
            }
            Assert.That(wrong, Is.Empty, $"Nothing from the deck should run the wall or cross; these did: {string.Join("; ", wrong)}.");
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
