using System.Collections;
using MeridianMotion.Characters;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;

namespace MeridianMotion.Tests.Abilities
{
    /// <summary>
    /// Tests of sliding: pressing Crouch while sprinting slides on the sprint's momentum, low enough to pass under things
    /// the character can't stand under, slowing down until it ends in a crouch; walking and crouching doesn't slide,
    /// jumping out of a slide keeps its speed, and a wall stops it. Expected values are read from the movement mode.
    /// The checks every ability gets (turned off, letting go, its events, saved and put back, at another size) come from
    /// AbilityFixture, on sliding (Crouching's second state: crouching itself is a stance, with no setting whose 0 turns it
    /// off, and its tests are CrouchTests'): sprinting on a floor, then pressing Crouch. A crouch at a ground dash's end
    /// slides on the dash's momentum (Dash Slide Window): the DashSlide tests.
    /// </summary>
    [Category(TestArea.Abilities)]
    public class SlideTests : AbilityFixture<Crouching>
    {
        protected override IEnumerator SetUpToStart()
        {
            rig.Floor();
            yield return SpawnCharacter(new Vector3(0f, 0.05f, -20f));
            yield return SprintUpToSpeed();
        }

        protected override StepInputs InputsFor(int step) => SprintCrouching(step);

        protected override string OffSetting => "slideMaxDuration";

        // With no slide length, crouching while sprinting crouches instead. (The kit's toggle is Crouching's, which turns
        // crouching off too: Can Slide, sliding's own toggle, is SlidingTurnedOff_CrouchesInstead.)
        protected override Instead WhatHappensInstead(bool byToggle) => byToggle ? null : new Instead
        {
            Afterwards = () => Assert.That(rig.InState(CharacterState.Crouching), Is.True, "With no slide length, it should crouch instead."),
        };

        protected override CharacterState AbilityState => CharacterState.Sliding;

        private float SlideStartSpeed => rig.Component<Crouching>().SlideStartSpeed * rig.Movement.SpeedScale;
        private float SlideMaxDuration => rig.Component<Crouching>().SlideMaxDuration;
        private bool Sliding => rig.InState(CharacterState.Sliding);

        /// <summary>Stands the character on a floor and gets it sprinting forward, skipping the test if it can't slide from a sprint.</summary>
        private IEnumerator SprintForward()
        {
            rig.Floor();
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, -20f));
            yield return SprintUpToSpeed();
        }

        /// <summary>Gets the character, standing on a floor, sprinting forward, skipping the test if it can't slide from a sprint.</summary>
        private IEnumerator SprintUpToSpeed()
        {
            float minStart = rig.MovementSetting<float>("slideMinStartSpeed") * rig.Movement.SpeedScale;
            if (!(rig.RunSpeed >= minStart)) { Assert.Ignore($"The character's sprint ({rig.RunSpeed:0.0} m/s) is too slow to slide ({minStart:0.0} m/s)."); }
            // Its speeds and their changes scale with its size (the kit's size checks), so the time to reach them does too.
            yield return rig.Run(0.4f * rig.Movement.DurationScale, step => CharacterTestRig.Sprint(Vector3.forward));
        }

        /// <summary>Sprint forward with Crouch pressed on the first step (and held for the given number of steps).</summary>
        private static StepInputs SprintCrouching(int step, int crouchSteps = 1)
        {
            StepInputs inputs = CharacterTestRig.Sprint(Vector3.forward);
            if (step < crouchSteps) { inputs.crouch = CharacterTestRig.Held(); }
            return inputs;
        }

        [UnityTest]
        public IEnumerator CrouchingWhileSprinting_Slides_SlowingDown_ThenEndsCrouched()
        {
            yield return SprintForward();
            float standing = rig.StandingHeight;
            float firstSpeed = -1f, lastSlidingSpeed = 0f, lowest = float.PositiveInfinity;
            int slidingSteps = 0;
            bool slowedDown = true;
            float previous = float.PositiveInfinity;
            yield return rig.Run(SlideMaxDuration + 0.5f, step => SprintCrouching(step), _ =>
            {
                if (!Sliding) { return; }
                slidingSteps++;
                if (firstSpeed < 0f) { firstSpeed = rig.HorizontalSpeed; }
                if (rig.HorizontalSpeed > previous + 1e-3f) { slowedDown = false; }
                previous = lastSlidingSpeed = rig.HorizontalSpeed;
                lowest = Mathf.Min(lowest, rig.CurrentHeight);
            });

            Assert.That(slidingSteps, Is.GreaterThan(5), "Pressing Crouch while sprinting should slide.");
            Assert.That(firstSpeed, Is.GreaterThanOrEqualTo(0.95f * Mathf.Max(SlideStartSpeed, rig.RunSpeed)), "A slide should start at least at its start speed, or the sprint's.");
            Assert.That(slowedDown, Is.True, "A slide should only slow down.");
            Assert.That(lastSlidingSpeed, Is.LessThan(firstSpeed), "A slide should slow down.");
            Assert.That(slidingSteps, Is.LessThanOrEqualTo(CharacterTestRig.StepsFor(SlideMaxDuration) + 1), "A slide should last no longer than its longest time.");
            Assert.That(lowest, Is.EqualTo(standing * rig.CrouchHeight).Within(0.01f), "A slide should be low, at the crouch height.");
            Assert.That(Sliding, Is.False, "The slide should have ended.");
            Assert.That(rig.InState(CharacterState.Crouching), Is.True, "A slide should end in a crouch.");
        }

        [UnityTest]
        public IEnumerator CrouchingWhileWalking_JustCrouches()
        {
            yield return rig.StandOnFloor();
            yield return rig.Run(0.3f, _ => CharacterTestRig.Move(Vector3.forward));
            bool slid = false;
            yield return rig.Run(0.5f, step => step == 0 ? CharacterTestRig.Crouch(Vector3.forward) : CharacterTestRig.Move(Vector3.forward),
                _ => slid |= Sliding);
            Assert.That(slid, Is.False, "Crouching while walking shouldn't slide.");
            Assert.That(rig.InState(CharacterState.Crouching), Is.True, "Crouching while walking should crouch.");
        }

        [UnityTest]
        public IEnumerator Sliding_PassesUnderABarTooLowToStandUnder()
        {
            yield return SprintForward();
            float standing = rig.StandingHeight;
            // A bar between the crouch height and the standing height, a little ahead.
            float underside = standing * Mathf.Lerp(rig.CrouchHeight, 1f, 0.5f);
            float barZ = rig.Position.z + rig.FrontExtent + 1.5f;
            rig.Box("Low Bar", new Vector3(0f, underside + 0.25f, barZ), new Vector3(6f, 0.5f, 0.3f));

            yield return rig.Run(SlideMaxDuration + 1f, step => SprintCrouching(step));
            Assert.That(rig.Position.z - rig.BackExtent, Is.GreaterThan(barZ + 0.15f), "The slide should carry the character under the bar.");
        }

        [UnityTest]
        public IEnumerator JumpingOutOfASlide_KeepsItsSpeed()
        {
            yield return SprintForward();
            const int jumpAt = 5;
            float speedAtJump = 0f, airSpeed = 0f;
            bool slidAtJump = false;
            yield return rig.Run(jumpAt + 10, step =>
            {
                StepInputs inputs = SprintCrouching(step);
                if (step >= jumpAt) { inputs.jump = CharacterTestRig.Held(); }
                return inputs;
            }, step =>
            {
                if (step == jumpAt - 1) { speedAtJump = rig.HorizontalSpeed; slidAtJump = Sliding; }
                if (step == jumpAt + 5) { airSpeed = rig.HorizontalSpeed; }
            });
            Assert.That(slidAtJump, Is.True, "Test setup: the character should be sliding when it jumps.");
            Assert.That(rig.Grounded, Is.False, "Jumping should jump out of the slide.");
            Assert.That(Sliding, Is.False, "Jumping should end the slide.");
            Assert.That(airSpeed, Is.GreaterThan(0.85f * speedAtJump), "The jump should keep the slide's speed.");
            Assert.That(rig.CurrentHeight, Is.EqualTo(rig.StandingHeight).Within(0.01f), "Jumping out of a slide should stand up.");
        }

        [UnityTest]
        public IEnumerator SlidingIntoAWall_Stops()
        {
            yield return SprintForward();
            float face = rig.Position.z + rig.FrontExtent + 1f;
            rig.Box("Wall", new Vector3(0f, 2f, face + 0.5f), new Vector3(10f, 4f, 1f));
            yield return rig.Run(SlideMaxDuration + 0.5f, step => SprintCrouching(step));
            Assert.That(rig.Position.z + rig.FrontExtent, Is.LessThanOrEqualTo(face + 0.01f), "A slide shouldn't pass through a wall.");
            Assert.That(Sliding, Is.False, "Hitting a wall should end the slide.");
        }

        [UnityTest]
        public IEnumerator PressingCrouchAgainDuringASlide_StandsUp()
        {
            yield return SprintForward();
            const int pressAgainAt = 6;
            yield return rig.Run(pressAgainAt + 3, step =>
            {
                StepInputs inputs = SprintCrouching(step);
                if (step == pressAgainAt) { inputs.crouch = CharacterTestRig.Held(); }
                return inputs;
            });
            Assert.That(Sliding, Is.False, "A second press should end the slide.");
            Assert.That(rig.InState(CharacterState.Crouching), Is.False, "A second press should stand up.");
            Assert.That(rig.CurrentHeight, Is.EqualTo(rig.StandingHeight).Within(0.01f));
        }

        /// <summary>
        /// Sliding turned off by Can Slide (Crouching's toggle for it), crouching while sprinting crouches instead. (A Slide
        /// Max Duration of 0 is the kit's turned-off check, with WhatHappensInstead.)
        /// </summary>
        [UnityTest]
        public IEnumerator SlidingTurnedOff_CrouchesInstead()
        {
            yield return SprintForward();
            rig.Component<Crouching>().SlidingEnabled = false;
            bool slid = false;
            yield return rig.Run(0.5f, step => SprintCrouching(step), _ => slid |= Sliding);
            Assert.That(slid, Is.False, "With Can Slide off, crouching while sprinting shouldn't slide.");
            Assert.That(rig.InState(CharacterState.Crouching), Is.True, "It should crouch instead.");
        }

        [UnityTest]
        public IEnumerator SlidingTurnedOffDuringASlide_EndsItCrouched()
        {
            yield return SprintForward();
            yield return rig.Run(3, step => SprintCrouching(step));
            Assume.That(Sliding, Is.True, "Test setup: the character should be sliding.");
            rig.Component<Crouching>().SlidingEnabled = false;
            yield return rig.Run(2, step => CharacterTestRig.Sprint(Vector3.forward));
            Assert.That(Sliding, Is.False, "Turning sliding off should end the slide.");
            Assert.That(rig.Movement.crouch.IsCrouched, Is.True, "It should end crouched, as a slide does.");
        }

        // ---- A slide from a dash's end (Dash Slide Window) ----

        private float DashSlideWindow => rig.MovementSetting<float>("dashSlideWindow") * rig.Movement.DurationScale;
        private int DashSteps => CharacterTestRig.StepsFor(rig.Component<Dashing>().DashDuration * rig.Movement.DurationScale);
        /// <summary>The whole steps the Dash Slide Window covers, before a dash's end and after it.</summary>
        private int DashSlideWindowSteps => Mathf.FloorToInt(DashSlideWindow / Time.fixedDeltaTime + 1e-3f);
        /// <summary>The speed the slide from a dash starts at, at least: the dash's end speed, or the Slide Start Speed.</summary>
        private float DashSlideSpeed => Mathf.Max(rig.Component<Dashing>().EndSpeed(rig.Movement), SlideStartSpeed);

        /// <summary>Stands the character on a floor, skipping the test unless the Dash Slide Window covers a couple of steps.</summary>
        private IEnumerator StandForADash()
        {
            rig.Floor();
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, -20f));
            if (DashSlideWindowSteps < 2) { Assert.Ignore($"The Dash Slide Window ({DashSlideWindow:0.00} s) covers less than two steps."); }
        }

        /// <summary>What a run of a dash with Crouch pressed at a step saw.</summary>
        private class DashCrouchRun
        {
            public int dashingSteps, firstSlidingStep = -1, lastDashingStep = -1;
            public float firstSlideSpeed, slideAngle, lowestWhileDashing = float.PositiveInfinity;
            public bool everSlid, everGrounded;
        }

        /// <summary>
        /// A dash forward on step 0 (no movement input after it), with Crouch pressed (down for one step) on crouchAt, run for
        /// the given number of steps, recording what it saw.
        /// </summary>
        private IEnumerator DashWithCrouchAt(int crouchAt, int steps, DashCrouchRun seen)
        {
            yield return rig.Run(steps, step => step == 0 ? CharacterTestRig.Dash(Vector3.forward)
                                         : step == crouchAt ? CharacterTestRig.Crouch() : CharacterTestRig.Idle(), step =>
            {
                seen.everGrounded |= rig.Grounded;
                if (rig.Dashing)
                {
                    seen.dashingSteps++;
                    seen.lastDashingStep = step;
                    seen.lowestWhileDashing = Mathf.Min(seen.lowestWhileDashing, rig.CurrentHeight);
                }
                if (!Sliding || seen.everSlid) { return; }
                seen.everSlid = true;
                seen.firstSlidingStep = step;
                seen.firstSlideSpeed = rig.HorizontalSpeed;
                Vector3 velocity = rig.Velocity;
                seen.slideAngle = Vector3.Angle(new Vector3(velocity.x, 0f, velocity.z), Vector3.forward);
            });
        }

        [UnityTest]
        public IEnumerator DashSlide_CrouchInADashsLastPart_SlidesAsItEnds_OnItsMomentum()
        {
            yield return StandForADash();
            var seen = new DashCrouchRun();
            int crouchAt = DashSteps - Mathf.Max(1, DashSlideWindowSteps / 2);
            yield return DashWithCrouchAt(crouchAt, DashSteps + 10, seen);

            Assert.That(seen.dashingSteps, Is.EqualTo(DashSteps), "The dash should run its full length first.");
            Assert.That(seen.lowestWhileDashing, Is.EqualTo(rig.StandingHeight).Within(0.01f), "The dash should stay standing, not crouch.");
            Assert.That(seen.everSlid, Is.True, "A crouch in a dash's last part should slide.");
            Assert.That(seen.firstSlidingStep, Is.EqualTo(seen.lastDashingStep + 1), "The slide should start as the dash ends.");
            Assert.That(seen.firstSlideSpeed, Is.GreaterThanOrEqualTo(0.95f * DashSlideSpeed), "The slide should start at least at the dash's end speed, and the Slide Start Speed.");
            Assert.That(seen.slideAngle, Is.LessThan(1f), "The slide should go the way the dash went.");
        }

        [UnityTest]
        public IEnumerator DashSlide_CrouchJustAfterADash_Slides()
        {
            yield return StandForADash();
            var seen = new DashCrouchRun();
            int crouchAt = DashSteps - 1 + Mathf.Max(1, DashSlideWindowSteps / 2);
            yield return DashWithCrouchAt(crouchAt, crouchAt + 10, seen);

            Assert.That(seen.everSlid, Is.True, "A crouch just after a dash ends should slide.");
            Assert.That(seen.firstSlidingStep, Is.EqualTo(crouchAt), "The slide should start at the press.");
            Assert.That(seen.firstSlideSpeed, Is.GreaterThanOrEqualTo(0.95f * DashSlideSpeed), "The slide should start at least at the dash's end speed, and the Slide Start Speed.");
            Assert.That(seen.slideAngle, Is.LessThan(1f), "The slide should go the way the dash went.");
        }

        /// <summary>A dash that hands over more speed than the Slide Start Speed slides at about that speed: the dash's momentum.</summary>
        [UnityTest]
        public IEnumerator DashSlide_FromAFastDash_KeepsTheDashsEndSpeed()
        {
            yield return StandForADash();
            Dashing dashing = rig.Component<Dashing>();
            float retention = 1.5f * SlideStartSpeed / (dashing.DashSpeed * rig.Movement.SpeedScale);
            if (retention > 1f) { Assert.Ignore("The dash is too slow to hand over more speed than the Slide Start Speed."); }
            rig.SetMovementSetting("dashEndSpeedRetention", retention);
            float endSpeed = dashing.EndSpeed(rig.Movement);
            var seen = new DashCrouchRun();
            yield return DashWithCrouchAt(DashSteps - 1, DashSteps + 10, seen);

            Assert.That(seen.everSlid, Is.True, "A crouch at a dash's end should slide.");
            // Its first step slows it by the slide's deceleration.
            Assert.That(seen.firstSlideSpeed, Is.EqualTo(endSpeed).Within(0.05f * endSpeed), "The slide should keep the dash's end speed.");
        }

        [UnityTest]
        public IEnumerator DashSlide_CrouchAfterTheWindow_JustCrouches()
        {
            yield return StandForADash();
            var seen = new DashCrouchRun();
            int crouchAt = DashSteps - 1 + DashSlideWindowSteps + 2;
            yield return DashWithCrouchAt(crouchAt, crouchAt + 10, seen);

            Assert.That(seen.everSlid, Is.False, "A crouch after the window shouldn't slide.");
            Assert.That(rig.InState(CharacterState.Crouching), Is.True, "It should crouch, as at any other time.");
        }

        /// <summary>
        /// With the window 0, a crouch during a dash does what it always did: crouches at once (the dash going on low), and
        /// the dash ends in a crouch, with no slide.
        /// </summary>
        [UnityTest]
        public IEnumerator DashSlide_WindowOff_CrouchDuringADash_CrouchesAtOnce()
        {
            yield return StandForADash();
            rig.SetMovementSetting("dashSlideWindow", 0f);
            var seen = new DashCrouchRun();
            yield return DashWithCrouchAt(DashSteps - 2, DashSteps + 10, seen);

            Assert.That(seen.dashingSteps, Is.EqualTo(DashSteps), "The dash should run its full length.");
            Assert.That(seen.lowestWhileDashing, Is.EqualTo(rig.StandingHeight * rig.CrouchHeight).Within(0.01f), "The crouch should lower the character during the dash.");
            Assert.That(seen.everSlid, Is.False, "With the window off, it shouldn't slide.");
            Assert.That(rig.InState(CharacterState.Crouching), Is.True, "The dash should end in a crouch.");
        }

        /// <summary>In the air a crouch in a dash's last part changes nothing: the same steps as with the window off.</summary>
        [UnityTest]
        public IEnumerator DashSlide_InTheAir_ChangesNothing()
        {
            rig.Floor();
            int steps = 0, crouchAt = 0;
            var paths = new System.Collections.Generic.List<Vector3>[2];
            for (int run = 0; run < 2; run++)
            {
                Vector3 spawn = new Vector3(run * 10f, 20f, 0f);
                rig.SpawnCharacter(spawn);
                if (run == 0)
                {
                    if (DashSlideWindowSteps < 2) { Assert.Ignore($"The Dash Slide Window ({DashSlideWindow:0.00} s) covers less than two steps."); }
                    steps = DashSteps + 15;
                    crouchAt = DashSteps - 1;
                }
                else { rig.SetMovementSetting("dashSlideWindow", 0f); }
                var path = paths[run] = new System.Collections.Generic.List<Vector3>();
                var seen = new DashCrouchRun();
                yield return DashWithCrouchAt(crouchAt, steps, seen);
                Assert.That(seen.everGrounded, Is.False, "Test setup: the character should stay in the air.");
                Assert.That(seen.dashingSteps, Is.EqualTo(DashSteps), "Test setup: the character should air dash.");
                Assert.That(seen.everSlid, Is.False, "In the air, a crouch at a dash's end shouldn't slide.");
                path.Add(rig.Position - spawn);
                path.Add(rig.Velocity);
                path.Add(new Vector3(rig.CurrentHeight, rig.Movement.crouch.IsCrouched ? 1f : 0f, 0f));
            }
            for (int i = 0; i < paths[0].Count; i++)
            {
                Assert.That(Vector3.Distance(paths[0][i], paths[1][i]), Is.LessThan(1e-4f), "In the air, the window should change nothing.");
            }
        }
    }
}
