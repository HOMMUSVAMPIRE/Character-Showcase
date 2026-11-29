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
    /// What the fixtures that play the Tutorial Ring's built scene with the player's character driven from the test share:
    /// the scene (TutorialRingScene: silent, faster than real time), the character and its driver, and the ways the
    /// lessons and Course 2's crossing are tried. TutorialRingSceneTests loads the scene for each test (for what keeps
    /// state: the lessons done, the ghosts, the shortcut); TutorialRingLockTests once for all of its own.
    /// </summary>
    [Category(TestArea.Levels)]
    [TestTiming]
    public abstract class TutorialRingPlay
    {
        protected readonly TutorialRingScene ring = new();
        protected MMotionCharacter player;
        protected MMotionMotor motor;
        protected Driver driver;
        // Run as an attempt starts driving the character, where it stands still (for recording it as a lesson's ghost pass).
        protected Action attemptStarting;

        /// <summary>Drives the character from the test: each step's inputs are Inputs' (idle by default).</summary>
        protected sealed class Driver : CharacterInputSource
        {
            public Func<StepInputs> Inputs = CharacterTestRig.Idle;

            public override CharacterInputFrame FrameFor(uint tick, MMotionMotor character) => CharacterInputFrame.Holding(Inputs(), tick);
        }

        /// <summary>Loads the scene and puts the player's character under the test's driver.</summary>
        protected IEnumerator Begin(bool hidePrompts)
        {
            yield return ring.Load(hidePrompts);
            player = ring.Player;
            motor = ring.Motor;
            driver = player.gameObject.AddComponent<Driver>();
            player.InputSource = driver;
        }

        protected IEnumerator End()
        {
            attemptStarting = null;
            yield return ring.Unload();
        }

        protected static IEnumerator Steps(int steps) => TutorialRingScene.Steps(steps);

        protected static IEnumerator Until(Func<bool> done, float seconds, Action<bool> result = null) => TutorialRingScene.Until(done, seconds, result);

        protected IEnumerator RespawnAt(string checkpointId)
        {
            Checkpoint point = Checkpoint.Find(checkpointId);
            Assert.That(point, Is.Not.Null, $"The level should have the checkpoint '{checkpointId}'.");
            driver.Inputs = CharacterTestRig.Idle;
            motor.Respawn(point.Feet, point.Facing);
            yield return Steps(15);
            Assert.That(motor.levelPresence.active, Is.SameAs(point), $"Put at '{checkpointId}', the character should reach it.");
        }

        /// <summary>
        /// From the roll lesson's start, crouches and walks up to its blocker, waits for it to open, then tries the way
        /// given through: whether the character got past the blocked stretch without being respawned.
        /// </summary>
        protected IEnumerator TryTheRollLesson(Func<StepInputs> through, Action<bool> passed)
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
        /// The wall-run lesson's gap, as built: along the lesson's way (forward) from its checkpoint, where its run-up deck
        /// ends (lip) and its landing starts (landing), the deck's height, and which way across the lane its run wall is
        /// (toWall).
        /// </summary>
        protected struct WallRunGap
        {
            public Checkpoint start;
            public Vector3 forward, toWall;
            public float lip, landing, deck;
        }

        protected WallRunGap FindTheWallRunGap()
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
        protected const float LaneHalf = 6f;

        /// <summary>
        /// From the wall-run lesson's checkpoint, lateral metres toward its run wall (negative: away), sprints along the
        /// way, then from step press on (from the start of the run) holds Jump, steering steer degrees toward the wall
        /// (negative: away). Whether it reached the landing (stood on it, or hanging from, climbing or vaulting onto its lip) and
        /// whether it wall-ran.
        /// </summary>
        protected IEnumerator TryTheWallRunGap(WallRunGap gap, float lateral, float steer, int press, Action<bool, bool> result)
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
        protected IEnumerator StepLeavingTheLip(WallRunGap gap, Action<int> result)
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
        /// Course 2's bounce pad into a wall run, as built: along the stretch's way (forward) from its checkpoint, its pad
        /// (pad, beside the run wall), where its pad deck ends (lip) and its landing starts (landing), the deck's height, and
        /// which way across the lane the run wall is (toWall).
        /// </summary>
        protected struct BounceWallRun
        {
            public Checkpoint start;
            public Vector3 forward, toWall, pad;
            public float lip, landing, deck;
            public float Along(Vector3 point) => Vector3.Dot(point - start.Feet, forward);
        }

        protected BounceWallRun FindTheBounceWallRun()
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
        protected IEnumerator TryTheBounce(BounceWallRun run, bool held, bool dashInto, int dashAfter, int steerAfter, float steer, Action<bool, bool> result)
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

    }
}
