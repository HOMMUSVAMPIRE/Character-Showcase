using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MeridianMotion.Characters;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;

namespace MeridianMotion.Tests.Movement
{
    /// <summary>
    /// Tests of the hang at a jump's peak (each jump's Apex Hang Time and Apex Hang Gravity, on Jumping's Ground Jump and
    /// Air Jumps): held through its peak, a jump with a hang stays up longer, but rises no higher; let go of at the peak, or
    /// tapped, it doesn't hang; walking off an edge or jumping off a rope never hangs; an air jump hangs by its own
    /// settings; the hang ends after its time, Jump still held, or when something else (a dash) takes the character; and an
    /// Apex Hang Time of 0 changes nothing. The jumps are set with the rig (SetJumps), from its ground jump's heights.
    /// </summary>
    [Category(TestArea.Movement)]
    public class ApexHangTests : CharacterRigFixture
    {
        // The hangs the tests give: long enough to count in steps, a share of gravity kept that still falls.
        private const float HangTime = 0.3f, HangGravity = 0.25f;

        private float Dt => Time.fixedDeltaTime;
        private float ScaledHangTime => HangTime * rig.Movement.DurationScale;
        private JumpHeights Plain => new(rig.GroundJump.minJumpHeight, rig.GroundJump.maxJumpHeight);
        private JumpHeights Hanging(float time = HangTime, float gravity = HangGravity) =>
            new(rig.GroundJump.minJumpHeight, rig.GroundJump.maxJumpHeight, time, gravity);

        /// <summary>What a jump did, step by step from its press to its landing.</summary>
        private sealed class JumpRun
        {
            public readonly List<float> heights = new();
            public readonly List<float> velocities = new();
            public readonly List<bool> hanging = new();
            /// <summary>Whether it has stopped rising (its velocity no longer upward after a step).</summary>
            public bool comingDown;
            public int AirSteps => heights.Count;
            public float Rise => heights.Count > 0 ? heights.Max() : 0f;
            public int HangSteps => hanging.Count(h => h);
        }

        private IEnumerator OnAFloor()
        {
            rig.Floor();
            rig.SpawnCharacter(new Vector3(0f, 0.05f, 0f));
            yield return rig.Settle();
        }

        /// <summary>
        /// Settles, then jumps from standing (Jump pressed on the first step) with Jump held on each later step while hold
        /// says (asked before the step, of the run so far), until it lands; run records it.
        /// </summary>
        private IEnumerator JumpAndLand(JumpHeights heights, Func<JumpRun, bool> hold, JumpRun run)
        {
            yield return rig.Settle();
            rig.SetJumps(heights);
            float start = rig.Position.y;
            yield return rig.RunUntilBackOnTheGround(i => i == 0 || hold(run) ? CharacterTestRig.Jump() : CharacterTestRig.Idle(), _ =>
            {
                run.heights.Add(rig.Position.y - start);
                run.velocities.Add(rig.Velocity.y);
                run.hanging.Add(rig.Movement.jump.IsApexHanging);
                run.comingDown |= rig.Velocity.y <= 0f;
            }, timeoutSeconds: 5f);
            Assert.That(rig.Grounded, Is.True, "Test setup: the jump should have landed.");
        }

        private static bool Always(JumpRun _) => true;
        private static bool Never(JumpRun _) => false;
        private static bool UntilThePeak(JumpRun run) => !run.comingDown;

        [UnityTest]
        public IEnumerator HeldThroughThePeak_StaysUpLonger()
        {
            yield return OnAFloor();
            var plain = new JumpRun();
            var hang = new JumpRun();
            yield return JumpAndLand(Plain, Always, plain);
            yield return JumpAndLand(Hanging(), Always, hang);

            Assert.That(hang.HangSteps, Is.GreaterThan(0), "Held through its peak, a jump with a hang should hang.");
            int extra = hang.AirSteps - plain.AirSteps;
            int expected = CharacterTestRig.StepsFor(ScaledHangTime * (1f - HangGravity));
            Assert.That(extra, Is.GreaterThanOrEqualTo(Mathf.Max(1, expected / 2)),
                $"The hang should add air time, about Apex Hang Time's worth of the gravity it takes away ({expected} steps); it added {extra}.");
            Assert.That(extra, Is.LessThanOrEqualTo(CharacterTestRig.StepsFor(ScaledHangTime) + 1),
                "The hang can't add more air time than it lasts.");
        }

        [UnityTest]
        public IEnumerator TheHang_LeavesTheJumpsHeightAsItIs()
        {
            yield return OnAFloor();
            var plain = new JumpRun();
            var hang = new JumpRun();
            yield return JumpAndLand(Plain, Always, plain);
            yield return JumpAndLand(Hanging(), Always, hang);
            Assert.That(hang.HangSteps, Is.GreaterThan(0), "Test setup: the jump should hang.");
            Assert.That(hang.Rise, Is.EqualTo(plain.Rise).Within(0.02f), "The hang starts at the peak: it shouldn't raise the jump.");
            Assert.That(hang.Rise, Is.EqualTo(rig.GroundJump.maxJumpHeight * rig.Movement.HeightScale).Within(0.02f),
                "Held, a jump with a hang should still rise its max jump height.");
        }

        [UnityTest]
        public IEnumerator LetGoOfAtThePeak_AddsNoAirTime()
        {
            yield return OnAFloor();
            var plain = new JumpRun();
            var hang = new JumpRun();
            yield return JumpAndLand(Plain, UntilThePeak, plain);
            yield return JumpAndLand(Hanging(), UntilThePeak, hang);
            Assert.That(hang.HangSteps, Is.Zero, "Jump let go of at the peak: no hang.");
            Assert.That(hang.AirSteps, Is.EqualTo(plain.AirSteps).Within(1), "Jump let go of at the peak: no more air time than without a hang.");
        }

        [UnityTest]
        public IEnumerator ATappedJump_NeverHangs()
        {
            yield return OnAFloor();
            var tap = new JumpRun();
            yield return JumpAndLand(Hanging(), Never, tap);
            Assert.That(tap.HangSteps, Is.Zero, "A tap is cut short before its peak, and Jump isn't held there: it shouldn't hang.");
        }

        [UnityTest]
        public IEnumerator WithNoGravity_HoversForApexHangTime_ThenFalls()
        {
            yield return OnAFloor();
            var hang = new JumpRun();
            yield return JumpAndLand(Hanging(gravity: 0f), Always, hang);

            int first = hang.hanging.IndexOf(true);
            Assert.That(first, Is.GreaterThanOrEqualTo(0), "Test setup: the jump should hang.");
            int steps = CharacterTestRig.StepsFor(ScaledHangTime);
            Assert.That(hang.HangSteps, Is.EqualTo(steps), "Jump held throughout, the hang should last Apex Hang Time, then end.");
            Assert.That(hang.hanging.Skip(first).Take(steps).All(h => h), Is.True, "The hang should be one stretch of steps.");
            Assume.That(first + steps, Is.LessThan(hang.AirSteps - 1), "Test setup: the hang should end before the character lands.");
            float hover = hang.velocities[first];
            for (int i = first; i < first + steps; i++)
            {
                Assert.That(hang.velocities[i], Is.EqualTo(hover).Within(1e-4f), $"With an Apex Hang Gravity of 0, nothing should pull the character down (step {i}).");
            }
            Assert.That(hang.velocities[first + steps], Is.LessThan(hover - 0.5f * rig.Gravity * Dt),
                "Once the hang has ended, gravity should pull the character down again, Jump still held.");
        }

        [UnityTest]
        public IEnumerator AnApexHangTimeOf0_ChangesNothing()
        {
            yield return OnAFloor();
            var plain = new JumpRun();
            var none = new JumpRun();
            yield return JumpAndLand(Plain, Always, plain);
            yield return JumpAndLand(Hanging(time: 0f, gravity: 0.5f), Always, none);
            Assert.That(none.HangSteps, Is.Zero, "An Apex Hang Time of 0 shouldn't hang.");
            Assert.That(none.AirSteps, Is.EqualTo(plain.AirSteps), "An Apex Hang Time of 0 shouldn't change the jump.");
            for (int i = 0; i < plain.AirSteps; i++)
            {
                Assert.That(none.heights[i], Is.EqualTo(plain.heights[i]).Within(1e-4f), $"An Apex Hang Time of 0 shouldn't change the jump's path (step {i}).");
            }
        }

        [UnityTest]
        public IEnumerator AnAirJump_HangsByItsOwnSettings()
        {
            yield return OnAFloor();
            // The ground jump hangs and the air jump doesn't: then the other way round.
            yield return AirJumpHangSteps(Hanging(), Plain, steps =>
                Assert.That(steps, Is.Zero, "An air jump with no Apex Hang Time shouldn't hang, whatever the ground jump's."));
            yield return AirJumpHangSteps(Plain, Hanging(), steps =>
                Assert.That(steps, Is.GreaterThan(0), "An air jump with its own Apex Hang Time should hang, held through its peak."));
        }

        /// <summary>
        /// A ground jump held to its peak and let go of there, then an air jump pressed and held on down to the floor;
        /// gives how many steps the air jump hung.
        /// </summary>
        private IEnumerator AirJumpHangSteps(JumpHeights ground, JumpHeights air, Action<int> hangSteps)
        {
            yield return rig.Settle();
            rig.SetJumps(ground, air);
            rig.ClearEvents();
            bool comingDown = false, letGo = false;
            int hung = 0;
            yield return rig.RunUntilBackOnTheGround(i =>
            {
                if (i == 0 || !comingDown) { return CharacterTestRig.Jump(); }
                if (!letGo) { letGo = true; return CharacterTestRig.Idle(); }
                return CharacterTestRig.Jump();
            }, _ =>
            {
                comingDown |= rig.Velocity.y <= 0f;
                if (rig.Count(MovementEvents.AirJumped) > 0 && rig.Movement.jump.IsApexHanging) { hung++; }
            }, timeoutSeconds: 5f);
            Assert.That(rig.Count(MovementEvents.AirJumped), Is.EqualTo(1), "Test setup: the character should have air jumped.");
            hangSteps(hung);
        }

        [UnityTest]
        public IEnumerator WalkingOffAnEdge_NeverHangs()
        {
            rig.Box("Ledge", new Vector3(0f, -0.5f, -10f), new Vector3(10f, 1f, 20f));
            rig.Floor(-30f);
            rig.SpawnCharacter(new Vector3(0f, 0.05f, -0.8f));
            yield return rig.Settle();
            rig.SetJumps(Hanging());
            yield return rig.RunUntil(() => !rig.Grounded, _ => CharacterTestRig.Move(Vector3.forward), timeoutSeconds: 3f);
            Assert.That(rig.Grounded, Is.False, "Test setup: the character should have left the ledge.");
            rig.ClearEvents();

            // Past coyote time, so Jump held (a press with no jump to make) only holds it.
            int wait = CharacterTestRig.StepsFor(rig.MovementSetting<float>("coyoteTime")) + 3;
            bool hung = false;
            yield return rig.Run(wait + CharacterTestRig.StepsFor(1f), i => i < wait ? CharacterTestRig.Move(Vector3.forward) : CharacterTestRig.Jump(Vector3.forward),
                _ => hung |= rig.Movement.jump.IsApexHanging);
            Assert.That(rig.Count(MovementEvents.Jumped) + rig.Count(MovementEvents.AirJumped), Is.Zero, "Test setup: the character shouldn't have jumped.");
            Assert.That(hung, Is.False, "Walking off an edge isn't a jump: falling with Jump held shouldn't hang.");
        }

        [UnityTest]
        public IEnumerator JumpingOffARope_NeverHangs()
        {
            rig.Floor();
            rig.Rope(new Vector3(0f, 10f, 0f), 8f);
            yield return rig.SpawnSettled(Vector3.zero, settleSeconds: 0f);
            rig.SetJumps(Hanging(gravity: 0f));
            float gripHeight = rig.MovementSetting<float>("ropeGripHeight") * rig.StandingHeight;
            rig.Teleport(new Vector3(0f, 6f - gripHeight, -1.5f));
            yield return rig.Launch(new Vector3(0f, 0f, 6f), CharacterTestRig.Idle());
            yield return rig.RunUntil(() => rig.InState(CharacterState.RopeSwinging), _ => CharacterTestRig.Idle(), timeoutSeconds: 1f);
            Assert.That(rig.InState(CharacterState.RopeSwinging), Is.True, "Test setup: the character should have caught hold of the rope.");
            yield return rig.Run(0.3f, _ => CharacterTestRig.Idle());
            rig.ClearEvents();

            // Jump off it, and hold Jump on past the jump's peak.
            bool hung = false;
            yield return rig.Run(2f, _ => CharacterTestRig.Jump(), _ => hung |= rig.Movement.jump.IsApexHanging);
            Assert.That(rig.Count(MovementEvents.Jumped), Is.EqualTo(1), "Test setup: the character should have jumped off the rope.");
            Assert.That(hung, Is.False, "A jump off a rope has its own launch, and no hang at its peak.");
        }

        [UnityTest]
        public IEnumerator ADashDuringTheHang_EndsIt()
        {
            yield return OnAFloor();
            rig.SetJumps(Hanging(gravity: 0f));
            Assume.That(rig.Component<Dashing>().MaxAirDashes, Is.GreaterThan(0), "Test setup: the character should have an air dash.");
            bool hangingBefore = false, dashed = false, hungAfter = false;
            yield return rig.RunUntilBackOnTheGround(_ =>
            {
                if (!hangingBefore || dashed) { return CharacterTestRig.Jump(); }
                dashed = true;
                StepInputs inputs = CharacterTestRig.Dash(Vector3.forward);
                inputs.jump = CharacterTestRig.Held();
                return inputs;
            }, _ =>
            {
                // The step the dash starts in still hung (the hang's decided before the step's abilities); from then on, none.
                if (dashed && !rig.Dashing) { hungAfter |= rig.Movement.jump.IsApexHanging; }
                hangingBefore |= rig.Movement.jump.IsApexHanging;
            }, timeoutSeconds: 5f);
            Assert.That(dashed, Is.True, "Test setup: the character should have hung, then dashed.");
            Assert.That(rig.Count(MovementEvents.DashStarted), Is.GreaterThan(0), "Test setup: the dash should have happened.");
            Assert.That(hungAfter, Is.False, "A dash takes the character: the hang shouldn't come back after it, Jump still held.");
        }
    }
}
