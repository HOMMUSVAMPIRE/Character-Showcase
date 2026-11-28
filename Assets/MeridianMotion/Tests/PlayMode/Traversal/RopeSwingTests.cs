using System;
using System.Collections;
using System.Collections.Generic;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;

namespace MeridianMotion.Tests.Traversal
{
    /// <summary>
    /// Tests of rope swinging: reaching a rope in mid-air catches hold of it, and the character swings on it as a
    /// pendulum about its anchor, its hands staying where they caught hold, carried on by its speed; with no input the
    /// swing never rises higher, pumping it with movement input swings it higher, and never past the largest swing angle;
    /// a wall stops the swing; Jump lets go with the swing's speed and a jump up, leaving the rope swinging by itself;
    /// and Crouch lets go, and the same rope isn't caught again straight away. A leap passing just beside a rope is pulled
    /// onto it (Rope Catch Radius, Rope Catch Pull); one passing well away, one moving away from it, or one past the rope
    /// just let go of within the regrab delay isn't, and with no catch radius nothing pulls. Caught near its top, the
    /// character slides down the rope, smoothly, till its feet are a knee's height above its end (Rope Slide Down Speed,
    /// Rope Hang Knee Height); caught lower, or with no slide speed, it stays where it caught hold, and it can jump off part
    /// way down. Let go of, a rope settles back within its Swing Damping's time, sooner than it used to. The test camera looks down +Z. Expected
    /// values are read from the movement mode's settings. The checks every ability gets (turned off, letting go, its
    /// events, saved and put back, at another size) come from AbilityFixture: leaping at a hanging rope in mid-air.
    /// </summary>
    [Category(TestArea.Traversal)]
    public class RopeSwingTests : AbilityFixture<RopeSwinging>
    {
        private SwingRope rope;

        private static readonly Vector3 Anchor = new Vector3(0f, 10f, 0f);
        private const float RopeLength = 8f;

        protected override IEnumerator SetUpToStart()
        {
            rig.Floor();
            rope = rig.Rope(Anchor, RopeLength);
            // Its grip height depends on its size, known once it's spawned. Behind the rope, its hands 6 m up (on the rope
            // at any size), leaping at it (the leap's speed applied on the kit's first step, so the catch is the kit's).
            yield return SpawnCharacter(Vector3.zero, settleSeconds: 0f);
            rig.Teleport(new Vector3(0f, 6f - GripHeight, -1.5f * Scale));
            rig.Movement.OverrideVelocity(new Vector3(0f, 0f, 6f * rig.Movement.SpeedScale));
        }

        protected override StepInputs InputsFor(int step) => CharacterTestRig.Idle();

        protected override string OffSetting => "ropeGrabReach";

        private bool Swinging => rig.InState(CharacterState.RopeSwinging);
        private float GripHeight => rig.MovementSetting<float>("ropeGripHeight") * rig.StandingHeight;
        private Vector3 Grip => rig.Position + Vector3.up * GripHeight;
        /// <summary>How far (degrees) the character's grip is swung out from straight below the anchor.</summary>
        private float SwingAngle => Vector3.Angle(Grip - Anchor, Vector3.down);

        /// <summary>
        /// A floor, the rope, and the character in mid-air behind it (-Z, from metres away), its hands at the given height,
        /// leaping at it along +Z at the given speed; run until it catches hold. (Under the character's gravity, a slow
        /// leap has to start close to reach the rope before it reaches the floor.)
        /// </summary>
        private IEnumerator SetUpSwing(float gripHeight = 6f, float speed = 6f, float from = 1.5f, Func<float> gripHeightFor = null)
        {
            rig.Floor();
            rope = rig.Rope(Anchor, RopeLength);
            // Its grip height depends on its size, known once it's spawned.
            yield return rig.SpawnSettled(Vector3.zero, settleSeconds: 0f);
            if (gripHeightFor != null) { gripHeight = gripHeightFor(); }
            rig.Teleport(new Vector3(0f, gripHeight - GripHeight, -from));
            rig.ClearEvents();
            yield return rig.Launch(new Vector3(0f, 0f, speed), CharacterTestRig.Idle());
            yield return rig.RunUntil(() => Swinging, _ => CharacterTestRig.Idle(), timeoutSeconds: 1f);
            Assert.That(Swinging, Is.True, $"Test setup: the character should have caught hold of the rope (it's at {rig.Position}).");
        }

        /// <summary>Movement input pushing the way the swing is going (along Z), which pumps it.</summary>
        private StepInputs Pump(int _) => CharacterTestRig.Move(Vector3.forward * Mathf.Sign(rig.Movement.ropeSwing.velocity.z));

        [UnityTest]
        public IEnumerator ReachingARope_CatchesHold_AndSwingsOnItAboutItsAnchor()
        {
            yield return SetUpSwing();
            // Held where it caught hold (the slide down the rope moves the grip: see the sliding tests below).
            rig.SetMovementSetting("ropeSlideDownSpeed", 0f);
            Assert.That(rope.IsHeld, Is.True);
            Assert.That(rig.EventsRaised, Does.Contain(MovementEvents.RopeGrabbed));
            float radius = rig.Movement.ropeSwing.gripDistance;
            float furthestOff = 0f, furthestForward = float.NegativeInfinity, after = float.PositiveInfinity;
            yield return rig.Run(3f, _ => CharacterTestRig.Idle(), _ =>
            {
                furthestOff = Mathf.Max(furthestOff, Mathf.Abs(Vector3.Distance(Grip, Anchor) - radius));
                if (rig.Position.z > furthestForward) { furthestForward = rig.Position.z; after = float.PositiveInfinity; }
                else { after = Mathf.Min(after, rig.Position.z); }
            });
            Assert.That(Swinging, Is.True);
            Assert.That(furthestOff, Is.LessThan(0.03f), "The hands should stay the grip distance from the anchor.");
            Assert.That(furthestForward, Is.GreaterThan(0.5f), "The character's speed should carry it on, swinging forward past the anchor.");
            Assert.That(after, Is.LessThan(furthestForward - 0.5f), "The swing should come back.");
        }

        [UnityTest]
        public IEnumerator WithNoInput_TheSwingNeverRisesHigher()
        {
            yield return SetUpSwing();
            float firstHighest = float.NegativeInfinity, laterHighest = float.NegativeInfinity;
            yield return rig.Run(1.2f, _ => CharacterTestRig.Idle(), _ => firstHighest = Mathf.Max(firstHighest, Grip.y));
            yield return rig.Run(4f, _ => CharacterTestRig.Idle(), _ => laterHighest = Mathf.Max(laterHighest, Grip.y));
            Assert.That(laterHighest, Is.LessThanOrEqualTo(firstHighest + 0.02f), "With no input, the swing shouldn't gain height.");
        }

        [UnityTest]
        public IEnumerator PumpingWithMovementInput_SwingsHigher()
        {
            yield return SetUpSwing(speed: 3f, from: 0.6f);
            float before = 0f, after = 0f;
            yield return rig.Run(1.5f, _ => CharacterTestRig.Idle(), _ => before = Mathf.Max(before, SwingAngle));
            yield return rig.Run(4f, Pump);
            yield return rig.Run(2f, Pump, _ => after = Mathf.Max(after, SwingAngle));
            Assert.That(after, Is.GreaterThan(before + 5f), "Pumping the swing should swing it out further.");
        }

        [UnityTest]
        public IEnumerator TheSwing_GoesNoFurtherThanTheLargestSwingAngle()
        {
            yield return SetUpSwing();
            rig.SetMovementSetting("ropeSwingAcceleration", 40f);
            float widest = 0f;
            yield return rig.Run(6f, Pump, _ => widest = Mathf.Max(widest, SwingAngle));
            float largest = rig.MovementSetting<float>("ropeMaxSwingAngle");
            Assert.That(Swinging, Is.True);
            Assert.That(widest, Is.LessThanOrEqualTo(largest + 0.5f), "The swing shouldn't go past the largest swing angle.");
            Assert.That(widest, Is.GreaterThan(largest - 5f), "Test setup: hard pumping should reach the largest swing angle.");
        }

        [UnityTest]
        public IEnumerator AWall_StopsTheSwing()
        {
            rig.Box("Wall", new Vector3(0f, 6f, 2.5f), new Vector3(6f, 12f, 1f));
            yield return SetUpSwing(speed: 8f);
            float furthest = float.NegativeInfinity;
            yield return rig.Run(2f, _ => CharacterTestRig.Idle(), _ => furthest = Mathf.Max(furthest, rig.Position.z));
            Assert.That(furthest + rig.FrontExtent, Is.LessThanOrEqualTo(2f + 0.05f), "The wall should stop the character.");
            Assert.That(Swinging, Is.True, "The character should still be on the rope.");
        }

        [UnityTest]
        public IEnumerator JumpingOffARope_KeepsTheSwingsSpeed_JumpsUp_AndLeavesTheRopeSwinging()
        {
            yield return SetUpSwing();
            yield return rig.Run(0.3f, _ => CharacterTestRig.Idle());
            Vector3 swing = rig.Movement.ropeSwing.velocity;
            rig.ClearEvents();
            yield return rig.Run(1, _ => CharacterTestRig.Jump());
            Assert.That(Swinging, Is.False, "Jump should let go of the rope.");
            float jumpUp = rig.MovementSetting<float>("ropeJumpUpSpeed") * rig.Movement.SpeedScale;
            Assert.That(rig.Velocity.z, Is.EqualTo(swing.z).Within(0.6f), "Jumping off should keep the swing's speed.");
            Assert.That(rig.Velocity.y, Is.GreaterThan(swing.y + jumpUp - 0.6f), "Jumping off should jump up, on top of the swing.");
            Assert.That(rig.EventsRaised, Does.Contain(MovementEvents.Jumped));
            Assert.That(rig.EventsRaised, Does.Contain(MovementEvents.RopeReleased));
            Assert.That(rope.IsHeld, Is.False);
            Vector3 released = rope.Direction;
            yield return rig.Run(0.3f, _ => CharacterTestRig.Idle());
            Assert.That(Vector3.Angle(rope.Direction, released), Is.GreaterThan(1f), "Let go of, the rope should swing on by itself.");
        }

        private float GrabReach => rig.MovementSetting<float>("ropeGrabReach");
        private float CatchRadius => rig.MovementSetting<float>("ropeCatchRadius");

        /// <summary>
        /// A leap past the rope along +Z, from outside the catch radius (from behind it), its hands 8 m up (high enough
        /// to reach the rope before falling below it) and the given distance to its side (+X): run until it catches hold,
        /// or passes the rope and goes on. Returns, through the callbacks, whether it caught hold and how far it drifted
        /// sideways before catching hold (or passing). The rope must be there (SpawnInTheAir, or SetUpSwing).
        /// </summary>
        private IEnumerator LeapPast(float sideways, Action<bool, float> result, float speed = 8f)
        {
            float from = CatchRadius + 1f;
            rig.Teleport(new Vector3(sideways, 8f - GripHeight, -from));
            yield return rig.Launch(new Vector3(0f, 0f, speed), CharacterTestRig.Idle());
            float drift = 0f;
            yield return rig.RunUntil(() => Swinging || rig.Position.z > from, _ => CharacterTestRig.Idle(),
                _ => { if (!Swinging) { drift = Mathf.Max(drift, Mathf.Abs(rig.Position.x - sideways)); } }, timeoutSeconds: 1.5f);
            result(Swinging, drift);
        }

        /// <summary>A floor and the rope, and the character spawned (to be put in the air by LeapPast).</summary>
        private IEnumerator SpawnInTheAir()
        {
            rig.Floor();
            rope = rig.Rope(Anchor, RopeLength);
            yield return rig.SpawnSettled(Vector3.zero, settleSeconds: 0f);
        }

        [UnityTest]
        public IEnumerator AJumpAimedJustWideOfTheRope_IsPulledOntoIt_AndCatchesHold()
        {
            yield return SpawnInTheAir();
            Assert.That(CatchRadius, Is.GreaterThan(GrabReach + 0.2f), "Test setup: the catch radius should reach past the grab reach.");
            // Just wide: outside the grab reach, a quarter of the way out to the catch radius.
            float wide = GrabReach + 0.25f * (CatchRadius - GrabReach);
            float pull = rig.MovementSetting<float>("ropeCatchPull");
            rig.SetMovementSetting("ropeCatchPull", 0f);
            bool caught = true;
            yield return LeapPast(wide, (c, _) => caught = c);
            Assert.That(caught, Is.False, "Test setup: without the pull, the leap should pass beside the rope.");

            rig.SetMovementSetting("ropeCatchPull", pull);
            yield return LeapPast(wide, (c, _) => caught = c);
            Assert.That(caught, Is.True, "The pull should draw a leap passing just beside the rope onto it.");
        }

        [UnityTest]
        public IEnumerator AJumpAimedWellAwayFromTheRope_IsntPulled()
        {
            yield return SpawnInTheAir();
            bool caught = true;
            float drift = 1f;
            yield return LeapPast(CatchRadius + 0.3f, (c, d) => { caught = c; drift = d; });
            Assert.That(caught, Is.False, "A leap passing outside the catch radius shouldn't catch the rope.");
            Assert.That(drift, Is.LessThan(1e-4f), "A leap passing outside the catch radius shouldn't be pulled.");
        }

        [UnityTest]
        public IEnumerator WithNoCatchRadius_NothingPulls()
        {
            yield return SpawnInTheAir();
            rig.SetMovementSetting("ropeCatchRadius", 0f);
            bool caught = true;
            float drift = 1f;
            yield return LeapPast(GrabReach + 0.3f, (c, d) => { caught = c; drift = d; });
            Assert.That(caught, Is.False, "With no catch radius, a leap passing beside the rope shouldn't catch it.");
            Assert.That(drift, Is.LessThan(1e-4f), "With no catch radius, nothing should pull the character.");
        }

        [UnityTest]
        public IEnumerator MovingAwayFromARope_IsntPulledBack()
        {
            yield return SpawnInTheAir();
            // Beside the rope, within the catch radius but out of reach, and moving away from it (along +X).
            float beside = GrabReach + 0.25f * (CatchRadius - GrabReach);
            rig.Teleport(new Vector3(beside, 7f - GripHeight, 0.3f));
            yield return rig.Launch(new Vector3(4f, 0f, 2f), CharacterTestRig.Idle());
            bool caught = false;
            float towardRope = float.NegativeInfinity;
            Vector3 last = rig.Position;
            yield return rig.Run(0.5f, _ => CharacterTestRig.Idle(), _ =>
            {
                caught |= Swinging;
                towardRope = Mathf.Max(towardRope, last.x - rig.Position.x);
                last = rig.Position;
            });
            Assert.That(caught, Is.False, "A character moving away from the rope shouldn't catch it.");
            Assert.That(towardRope, Is.LessThan(1e-4f), "A character moving away from the rope shouldn't be pulled back toward it.");
        }

        [UnityTest]
        public IEnumerator LetGoOf_TheSameRopeDoesntPullWithinTheRegrabDelay()
        {
            yield return SetUpSwing(speed: 1f, from: 0.3f);
            yield return rig.Run(0.2f, _ => CharacterTestRig.Idle());
            yield return rig.Run(1, _ => CharacterTestRig.Crouch());
            Assert.That(Swinging, Is.False, "Test setup: Crouch should let go.");
            // Straight away, a leap passing just beside it, which it would pull onto it once the delay is over.
            float wide = GrabReach + 0.25f * (CatchRadius - GrabReach);
            float delay = rig.MovementSetting<float>("ropeRegrabDelay");
            float drift = 1f;
            bool caught = true;
            yield return LeapPast(wide, (c, d) => { caught = c; drift = d; }, speed: Mathf.Max(8f, 1.5f * (CatchRadius + 1f) / (0.8f * delay)));
            Assert.That(caught, Is.False, "The rope just let go of shouldn't be caught again within the regrab delay.");
            Assert.That(drift, Is.LessThan(1e-4f), "The rope just let go of shouldn't pull within the regrab delay.");
        }

        private float SlideSpeed => rig.MovementSetting<float>("ropeSlideDownSpeed") * rig.Movement.SpeedScale;
        private float GripDistance => rig.Movement.ropeSwing.gripDistance;

        /// <summary>
        /// Where the hands hold the rope once slid down it (Rope Hang Knee Height above its end, along it, for the feet;
        /// the grip Rope Grip Height above them), but no nearer the anchor than Rope Min Grip Distance.
        /// </summary>
        private float HangGripDistance => Mathf.Max(
            RopeLength - (rig.MovementSetting<float>("ropeHangKneeHeight") + rig.MovementSetting<float>("ropeGripHeight")) * rig.StandingHeight,
            Mathf.Min(rig.MovementSetting<float>("ropeMinGripDistance"), RopeLength));

        /// <summary>The rope caught near its top: the hands 8.5 m up (the anchor's 10 m), well above where it slides to.</summary>
        private IEnumerator CatchNearTheTop()
        {
            yield return SetUpSwing(gripHeight: 8.5f);
            Assume.That(SlideSpeed, Is.GreaterThan(0f), "Test setup: the slide down the rope should be on.");
            Assume.That(GripDistance, Is.LessThan(HangGripDistance - 0.5f), "Test setup: the rope should be caught well above where the character slides to.");
        }

        [UnityTest]
        public IEnumerator CatchingHoldNearTheTop_SlidesDownTheRope_TillTheFeetAreAKneesHeightAboveItsEnd()
        {
            yield return CatchNearTheTop();
            float hang = HangGripDistance, last = GripDistance, largestSlide = 0f;
            int slidingSteps = 0;
            float seconds = (hang - last) / SlideSpeed + 0.5f;
            yield return rig.Run(seconds, _ => CharacterTestRig.Idle(), _ =>
            {
                if (GripDistance > last + 1e-5f) { slidingSteps++; }
                largestSlide = Mathf.Max(largestSlide, GripDistance - last);
                last = GripDistance;
            });
            Assert.That(Swinging, Is.True, "The character should still be on the rope.");
            Assert.That(GripDistance, Is.EqualTo(hang).Within(1e-3f), "The grip should have slid down to a knee's height (and the grip height) above the rope's end.");
            Assert.That(Vector3.Distance(Grip, Anchor), Is.EqualTo(hang).Within(0.05f), "The character's hands should have slid down with it.");
            Assert.That(slidingSteps, Is.GreaterThan(1), "The slide should take more than one step (not a snap).");
            Assert.That(largestSlide, Is.LessThanOrEqualTo(SlideSpeed * Time.fixedDeltaTime + 1e-4f), "The slide shouldn't go faster than Rope Slide Down Speed.");
        }

        [UnityTest]
        public IEnumerator CatchingHoldLowerThanAKneesHeightAboveTheEnd_StaysWhereItCaughtHold()
        {
            // Just below where the slide would take it, and close, so it barely falls before catching hold.
            yield return SetUpSwing(from: 0.3f, gripHeightFor: () => Anchor.y - HangGripDistance - 0.5f);
            float caught = GripDistance;
            Assume.That(caught, Is.GreaterThan(HangGripDistance), "Test setup: the rope should be caught below where the slide goes to.");
            yield return rig.Run(1f, _ => CharacterTestRig.Idle());
            Assert.That(Swinging, Is.True);
            Assert.That(GripDistance, Is.EqualTo(caught).Within(1e-5f), "Caught lower than the slide goes, the character shouldn't move up or down the rope.");
        }

        [UnityTest]
        public IEnumerator WithNoSlideDownSpeed_TheCharacterStaysWhereItCaughtHold()
        {
            yield return CatchNearTheTop();
            rig.SetMovementSetting("ropeSlideDownSpeed", 0f);
            float caught = GripDistance;
            yield return rig.Run(1f, _ => CharacterTestRig.Idle());
            Assert.That(Swinging, Is.True);
            Assert.That(GripDistance, Is.EqualTo(caught).Within(1e-5f), "With no Rope Slide Down Speed, the grip should stay where it caught hold.");
        }

        [UnityTest]
        public IEnumerator JumpingOffPartWayThroughTheSlide_LetsGo_AndJumpsUp()
        {
            yield return CatchNearTheTop();
            float caught = GripDistance;
            yield return rig.Run(3, _ => CharacterTestRig.Idle());
            Assume.That(GripDistance, Is.GreaterThan(caught + 1e-3f).And.LessThan(HangGripDistance - 0.1f), "Test setup: the character should be part way through sliding down.");
            Vector3 swing = rig.Movement.ropeSwing.velocity;
            yield return rig.Run(1, _ => CharacterTestRig.Jump());
            float jumpUp = rig.MovementSetting<float>("ropeJumpUpSpeed") * rig.Movement.SpeedScale;
            Assert.That(Swinging, Is.False, "Jump should let go of the rope part way down it.");
            Assert.That(rope.IsHeld, Is.False);
            Assert.That(rig.Velocity.y, Is.GreaterThan(swing.y + jumpUp - 0.6f), "Jumping off should jump up, on top of the swing.");
        }

        /// <summary>
        /// Swings the rope out by Angle degrees and lets it go, unheld and still, then runs for seconds; returns, through
        /// the callback, the last time (s) it was swung out further than Settled degrees.
        /// </summary>
        private IEnumerator LetASwungRopeSettle(float seconds, Action<float> lastSwungOut)
        {
            rope.Hold(rope, Quaternion.AngleAxis(SwungOut, Vector3.right) * Vector3.down);
            rope.Release(rope, Vector3.zero);
            float last = 0f;
            int steps = 0;
            yield return rig.Run(seconds, _ => CharacterTestRig.Idle(), _ =>
            {
                steps++;
                if (Vector3.Angle(rope.Direction, Vector3.down) > Settled) { last = steps * Time.fixedDeltaTime; }
            });
            lastSwungOut(last);
        }

        private const float SwungOut = 30f, Settled = 1f;
        // The rope's Swing Damping before ropes were made to settle faster.
        private const float OldSwingDamping = 0.35f;

        [UnityTest]
        public IEnumerator LetGoOf_ARopeSettlesBackWithinItsSwingDampingsTime_SoonerThanItUsedTo()
        {
            yield return SpawnInTheAir();
            float damping = rope.SwingDamping;
            Assume.That(damping, Is.GreaterThan(OldSwingDamping), "Test setup: the rope's default Swing Damping should be above the old one.");
            // Losing that share of its speed each second, its swing's height (its energy) dies away at that rate, and how
            // far it swings out at half that: from SwungOut to Settled in 2 ln(SwungOut / Settled) / damping seconds.
            float within = 2f * Mathf.Log(SwungOut / Settled) / damping + 0.5f;
            float settledBy = float.PositiveInfinity;
            yield return LetASwungRopeSettle(within, t => settledBy = t);
            Assert.That(settledBy, Is.LessThan(within), "Let go of, the rope should settle back to hanging straight down within its Swing Damping's time.");
            Assert.That(Vector3.Angle(rope.Direction, Vector3.down), Is.LessThan(Settled), "The rope should be hanging (almost) straight down.");

            // With the old damping, it's still swinging then: swung out past Settled within the last half swing.
            rope.SwingDamping = OldSwingDamping;
            float halfSwing = Mathf.PI * Mathf.Sqrt(RopeLength / Physics.gravity.magnitude);
            float oldLast = 0f;
            yield return LetASwungRopeSettle(within, t => oldLast = t);
            Assert.That(oldLast, Is.GreaterThan(within - halfSwing - 0.1f), "With the old Swing Damping, the rope should still have been swinging (so it now settles sooner).");
        }

        [UnityTest]
        public IEnumerator CrouchingOnARope_LetsGo_AndTheSameRopeIsntCaughtAgainStraightAway()
        {
            yield return SetUpSwing(speed: 1f, from: 0.3f);
            yield return rig.Run(0.2f, _ => CharacterTestRig.Idle());
            yield return rig.Run(1, _ => CharacterTestRig.Crouch());
            bool caughtAgain = false;
            float delay = rig.MovementSetting<float>("ropeRegrabDelay");
            yield return rig.Run(delay * 0.8f, _ => CharacterTestRig.Idle(), _ => caughtAgain |= Swinging);
            Assert.That(caughtAgain, Is.False, "Crouch should let go, and the rope shouldn't be caught again until the regrab delay is over.");
        }
    }
}
