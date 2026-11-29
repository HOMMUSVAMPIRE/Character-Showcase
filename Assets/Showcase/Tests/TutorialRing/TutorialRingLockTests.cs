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
    /// The Tutorial Ring's locks, tried in its built scene with the player's character driven from the test: what it can
    /// do is the envelope without its air jumps (what the level was sized for); the roll lesson stops crouch-walking and
    /// lets a roll through; and Course 2's gap is crossed by nothing off its pad but a dash and a wall run, and by nothing
    /// from its deck (whose jumps can't reach the run wall's marked band). The played route (TutorialRingRouteTests)
    /// holds the intended ways across, and the wall-run lesson's lock (its variants: sprint jumps from beside the wall and
    /// from the lane's middle, at every timing). The scene is loaded once for them all: each try starts from a respawn at
    /// its checkpoint, what they meet keeps no state (the roll lesson's blockers move by the level's clock, the pads
    /// launch alike every time), and the lessons they do are kept from showing anything (the prompts hidden, the ghosts
    /// off).
    /// </summary>
    [Category(TestArea.Levels)]
    [TestTiming]
    public class TutorialRingLockTests : TutorialRingPlay
    {
        [UnityOneTimeSetUp]
        public IEnumerator LoadTheScene()
        {
            yield return Begin(hidePrompts: true);
            ring.WithoutGhosts();
        }

        [UnityOneTimeTearDown]
        public IEnumerator UnloadTheScene() => End();

        [UnitySetUp]
        public IEnumerator StandStill()
        {
            driver.Inputs = CharacterTestRig.Idle;
            yield return Steps(2);
        }

        [Serializable] private class EnvelopeMove { public float distance, height; public string move; }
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

    }
}
