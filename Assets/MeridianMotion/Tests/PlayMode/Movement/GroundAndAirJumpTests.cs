using System.Collections;
using System.Collections.Generic;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;

namespace MeridianMotion.Tests.Movement
{
    /// <summary>
    /// Tests of the ground jump and the air jumps (Jumping's Ground Jump and Air Jumps): the ground jump is there on the
    /// ground, or within Coyote Time of walking or dashing off an edge, and not after that (and a tapped jump stays used
    /// through it: coyote time gives nothing back); the air jumps come after it,
    /// in order, each with its own heights, and one of no height ends them; a jump off something (a wall, a rope) is the
    /// ground jump, leaving every air jump, and records the jump even when it gives nothing back; letting go of something
    /// without jumping leaves only the air jumps; and landing gives them back, crouched or not. Jumps are set with the
    /// rig (SetJumps, SetAirJumpCount), and heights read from its ground jump.
    /// </summary>
    [Category(TestArea.Movement)]
    public class GroundAndAirJumpTests : CharacterRigFixture
    {
        private float CoyoteTime => rig.MovementSetting<float>("coyoteTime");
        private int CoyoteSteps => CharacterTestRig.StepsFor(CoyoteTime);
        private int JumpsMade => rig.Count(MovementEvents.Jumped) + rig.Count(MovementEvents.AirJumped);

        /// <summary>
        /// A ledge (its top at y 0, ending at z 0) high over a floor, the character standing near its edge facing +Z, its
        /// jumps set by setUp (after it's spawned); then walked (or, with dash, dashed) off, until it's left the ground.
        /// The events are cleared there, so a test counts only what comes after.
        /// </summary>
        private IEnumerator OffTheLedge(System.Action setUp, bool dash = false)
        {
            rig.Box("Ledge", new Vector3(0f, -0.5f, -10f), new Vector3(10f, 1f, 20f));
            rig.Floor(-30f);
            rig.SpawnCharacter(new Vector3(0f, 0.05f, -0.8f));
            yield return rig.Settle();
            setUp();
            yield return rig.RunUntil(() => !rig.Grounded,
                step => dash && step == 0 ? CharacterTestRig.Dash(Vector3.forward) : CharacterTestRig.Move(Vector3.forward), timeoutSeconds: 3f);
            Assert.That(rig.Grounded, Is.False, "Test setup: the character should have left the ledge.");
            rig.ClearEvents();
        }

        /// <summary>Steps on in mid-air for the given steps, moving forward, with Jump pressed on the steps given (counted from 1, the step after leaving the ground).</summary>
        private IEnumerator PressingAt(int steps, params int[] stepsAfterLeaving)
        {
            var presses = new HashSet<int>(stepsAfterLeaving);
            yield return rig.Run(steps, i => presses.Contains(i + 1) ? CharacterTestRig.Jump(Vector3.forward) : CharacterTestRig.Move(Vector3.forward));
        }

        // ---- Off an edge: the ground jump for coyote time, then only the air jumps ----

        [UnityTest]
        public IEnumerator TapJump_DoesNotGetItsJumpRefundedByCoyoteTime()
        {
            rig.Floor();
            rig.SpawnCharacter(new Vector3(0f, 0.05f, 0f));
            yield return rig.Settle();

            // A one-step tap, released while still inside the coyote window, and checked a step before its end (StepsFor
            // rounds up), so the window hasn't simply run out.
            float coyoteTime = rig.MovementSetting<float>("coyoteTime");
            Assume.That(CharacterTestRig.StepsFor(coyoteTime), Is.GreaterThan(1), "Test setup: the character should have coyote time.");
            yield return rig.Run(1, _ => CharacterTestRig.Jump());
            yield return rig.Run(CharacterTestRig.StepsFor(coyoteTime) - 1, _ => CharacterTestRig.Idle());

            Assert.That(rig.Grounded, Is.False, "Test setup: the character should be in the air.");
            Assert.That(rig.Movement.lastStep.timeSinceGrounded, Is.LessThan(coyoteTime), "Test setup: the character should still be within coyote time.");
            Assert.That(rig.Movement.HasJumpedSinceGrounded, Is.True, "The tap jump should be recorded as the jump since leaving the ground.");
            Assert.That(MovementRules.GroundJumpAvailable(rig.Movement.lastStep, rig.Movement), Is.False, "The ground jump just used should stay used.");
            Assert.That(rig.AirJumpsLeft, Is.EqualTo(rig.AirJumpCount), "The air jumps should all be left.");
        }

        [UnityTest]
        public IEnumerator WalkingOffLedge_KeepsTheGroundJumpForCoyoteTime()
        {
            rig.Box("Ledge", new Vector3(0f, -0.5f, -10f), new Vector3(10f, 1f, 20f));
            rig.Floor(-5f);
            rig.SpawnCharacter(new Vector3(0f, 0.05f, -0.8f));
            yield return rig.Settle();
            Assume.That(rig.MovementSetting<float>("coyoteTime"), Is.GreaterThan(2f * Time.fixedDeltaTime), "Test setup: the character should have coyote time.");

            // Walk off, then check the jumps just after leaving the ground.
            int airborneSteps = 0;
            bool groundJumpShortlyAfterLeaving = false;
            int airJumpsShortlyAfterLeaving = -1;
            yield return rig.Run(rig.SecondsToWalk(0.8f, 0.3f), _ => CharacterTestRig.Move(Vector3.forward), _ =>
            {
                if (rig.Grounded) { return; }
                if (++airborneSteps != 2) { return; }
                groundJumpShortlyAfterLeaving = MovementRules.GroundJumpAvailable(rig.Movement.lastStep, rig.Movement);
                airJumpsShortlyAfterLeaving = rig.AirJumpsLeft;
            });

            Assert.That(groundJumpShortlyAfterLeaving, Is.True, "Just after walking off a ledge, the ground jump should still be there (coyote time).");
            Assert.That(airJumpsShortlyAfterLeaving, Is.EqualTo(rig.AirJumpCount), "Walking off a ledge should keep every air jump.");
        }

        [UnityTest]
        public IEnumerator OneJump_WalkOffAnEdge_JumpAfterCoyoteTime_DoesNothing()
        {
            yield return OffTheLedge(() => rig.SetAirJumpCount(0));
            int press = CoyoteSteps + 3;
            yield return PressingAt(press + 10, press);
            Assert.That(rig.Grounded, Is.False, "Test setup: the character should still be in the air.");
            Assert.That(rig.Count(MovementEvents.Jumped), Is.Zero, "Past coyote time, a one-jump character shouldn't jump from the ground.");
            Assert.That(rig.Count(MovementEvents.AirJumped), Is.Zero, "A one-jump character has no jump in mid-air.");
            Assert.That(rig.Velocity.y, Is.LessThan(0f), "The character should keep falling.");
        }

        [UnityTest]
        public IEnumerator OneJump_WalkOffAnEdge_JumpWithinCoyoteTime_Jumps()
        {
            yield return OffTheLedge(() => rig.SetAirJumpCount(0));
            Assume.That(CoyoteTime, Is.GreaterThan(2f * Time.fixedDeltaTime), "Test setup: the character should have coyote time.");
            yield return PressingAt(5, 1);
            Assert.That(rig.Count(MovementEvents.Jumped), Is.EqualTo(1), "Within coyote time, Jump should make the ground jump.");
            Assert.That(rig.Count(MovementEvents.AirJumped), Is.Zero, "The jump within coyote time is the ground jump, not an air jump.");
        }

        [UnityTest]
        public IEnumerator DoubleJump_WalkOffAnEdge_GetsExactlyOneAirJump()
        {
            yield return OffTheLedge(() => rig.SetAirJumpCount(1));
            int first = CoyoteSteps + 3;
            yield return PressingAt(first + 40, first, first + 15, first + 30);
            Assert.That(rig.Grounded, Is.False, "Test setup: the character should still be in the air.");
            Assert.That(rig.Count(MovementEvents.AirJumped), Is.EqualTo(1), "Walked off an edge, a double-jump character should get one jump in mid-air, not two.");
            Assert.That(rig.Count(MovementEvents.Jumped), Is.Zero, "Past coyote time, there's no ground jump.");
        }

        [UnityTest]
        public IEnumerator OneJump_DashOffAnEdge_JumpAfterCoyoteTime_KeepsDashing()
        {
            yield return OffTheLedge(() =>
            {
                rig.SetAirJumpCount(0);
                // A slow, long dash, so it carries the character off the edge and on past coyote time.
                rig.SetMovementSetting("dashSpeed", 6f);
                rig.SetMovementSetting("dashDuration", 1f);
            }, dash: true);
            Assert.That(rig.Dashing, Is.True, "Test setup: the character should dash off the edge.");
            int press = CoyoteSteps + 3;
            yield return PressingAt(press, press);
            Assert.That(rig.Count(MovementEvents.Jumped) + rig.Count(MovementEvents.AirJumped), Is.Zero,
                "Past coyote time, a one-jump character that dashed off an edge has no jump to make.");
            yield return rig.Run(1, _ => CharacterTestRig.Move(Vector3.forward));
            Assert.That(rig.Dashing, Is.True, "With no jump to make, Jump shouldn't cancel the dash.");
        }

        // ---- The air jumps: in order, each its own heights ----

        [UnityTest]
        public IEnumerator AirJumps_UseTheirOwnHeights_InOrder()
        {
            rig.Floor();
            rig.SpawnCharacter(new Vector3(0f, 0.05f, 0f));
            yield return rig.Settle();
            var heights = new[] { new JumpHeights(0.5f, 2f), new JumpHeights(0.4f, 1.2f), new JumpHeights(0.3f, 0.6f) };
            rig.SetJumps(heights[0], heights[1], heights[2]);

            // Each jump held to its top, let go of for a step there (so the next press is a new one), then the next. The
            // last is held on down to the floor, so it's neither cut short nor followed by a jump from the ground.
            var starts = new List<float>();
            var tops = new List<float>();
            bool letGo = false;
            yield return rig.Run(4f, _ => letGo ? CharacterTestRig.Idle() : CharacterTestRig.Jump(), _ =>
            {
                if (JumpsMade > starts.Count)
                {
                    // Risen from where the step it started on started (see JumpState.startHeight).
                    starts.Add(rig.Movement.lastStep.initialPosition.y);
                    tops.Add(rig.Position.y);
                    letGo = false;
                    return;
                }
                if (tops.Count > 0) { tops[tops.Count - 1] = Mathf.Max(tops[tops.Count - 1], rig.Position.y); }
                letGo = !letGo && tops.Count > 0 && tops.Count < heights.Length && rig.Velocity.y <= 0f;
            });

            Assert.That(rig.Count(MovementEvents.Jumped), Is.EqualTo(1), "Test setup: the first jump should be from the ground.");
            Assert.That(rig.Count(MovementEvents.AirJumped), Is.EqualTo(2), "Test setup: then both air jumps.");
            for (int i = 0; i < heights.Length; i++)
            {
                Assert.That(tops[i] - starts[i], Is.EqualTo(heights[i].maxJumpHeight * rig.Movement.HeightScale).Within(0.02f),
                    $"Jump {i + 1}, held, should rise its own max jump height.");
            }
        }

        [UnityTest]
        public IEnumerator ATappedAirJump_RisesItsOwnMinJumpHeight()
        {
            rig.Floor();
            rig.SpawnCharacter(new Vector3(0f, 0.05f, 0f));
            yield return rig.Settle();
            // The air jump's min height differs from the ground jump's, so the cut must use the jump it's in.
            var air = new JumpHeights(0.35f, 1.2f);
            rig.SetJumps(new JumpHeights(0.6f, 2f), air);
            yield return rig.Run(1, _ => CharacterTestRig.Jump());
            yield return rig.Run(2, _ => CharacterTestRig.Idle());
            Assume.That(rig.Grounded, Is.False, "Test setup: the character should be in the air.");
            yield return rig.RunUntil(() => rig.Velocity.y <= 0f, _ => CharacterTestRig.Idle(), timeoutSeconds: 2f);

            // A one-step tap of the air jump.
            float start = rig.Position.y, top = start;
            yield return rig.Run(1, _ => CharacterTestRig.Jump(), _ => top = Mathf.Max(top, rig.Position.y));
            Assert.That(rig.Count(MovementEvents.AirJumped), Is.EqualTo(1), "Test setup: the tap should air jump.");
            yield return rig.RunUntil(() => rig.Velocity.y <= 0f, _ => CharacterTestRig.Idle(), _ => top = Mathf.Max(top, rig.Position.y), timeoutSeconds: 2f);
            Assert.That(top - start, Is.EqualTo(air.minJumpHeight * rig.Movement.HeightScale).Within(0.02f),
                "Tapped, an air jump should rise its own min jump height, not the ground jump's.");
        }

        [UnityTest]
        public IEnumerator AnAirJumpOfZeroHeight_EndsTheAirJumps()
        {
            rig.Floor();
            rig.SpawnCharacter(new Vector3(0f, 0.05f, 0f));
            yield return rig.Settle();
            rig.SetJumps(rig.GroundJump, new JumpHeights(0.3f, 0f), new JumpHeights(0.5f, 2f));
            yield return rig.Run(1, _ => CharacterTestRig.Jump());
            yield return rig.Run(2, _ => CharacterTestRig.Idle());
            Assume.That(rig.Grounded, Is.False, "Test setup: the character should be in the air.");
            int left = rig.AirJumpsLeft;
            yield return rig.Run(1, _ => CharacterTestRig.Jump());
            Assert.That(rig.Count(MovementEvents.AirJumped), Is.Zero, "An air jump of no height shouldn't jump, nor let the next one.");
            Assert.That(rig.AirJumpsLeft, Is.EqualTo(left), "A press with no air jump to make shouldn't use one.");
            Assert.That(rig.Movement.jump.airJumpsUsed, Is.Zero, "The air jump of no height shouldn't be counted as used.");
        }

        // ---- Off walls and ropes: the ground jump, with their own launches ----

        [UnityTest]
        public IEnumerator OneJump_JumpAgainJustAfterAWallRunJump_DoesNothing()
        {
            rig.Floor();
            yield return rig.SpawnSettled(new Vector3(0f, 12f, -25f), settleSeconds: 0f);
            rig.WallBeside(marked: TraversableWall.WallMove.WallRun);
            rig.SetAirJumpCount(0);
            float speed = rig.Component<WallRunning>().WallRunSpeed * rig.Movement.SpeedScale;
            yield return rig.Launch(Vector3.forward * speed, CharacterTestRig.Move(Vector3.forward));
            yield return rig.RunUntil(() => rig.InState(CharacterState.WallRunning), _ => CharacterTestRig.Move(Vector3.forward), timeoutSeconds: 3f);
            Assert.That(rig.InState(CharacterState.WallRunning), Is.True, "Test setup: the character should be wall-running.");

            rig.ClearEvents();
            // A wall jump, then Jump again two steps later (within coyote time of the wall jump, which restarts the time
            // since grounded: see MovementRules.StartWallJumpSteeringRecovery).
            yield return rig.Run(10, step => step is 0 or 2 ? CharacterTestRig.Jump(Vector3.forward) : CharacterTestRig.Move(Vector3.forward));
            Assert.That(rig.Count(MovementEvents.WallJumped), Is.EqualTo(1), "Test setup: the character should have jumped off the wall.");
            Assert.That(JumpsMade, Is.Zero, "The wall jump was the ground jump: a one-jump character has no other.");
        }

        /// <summary>
        /// A floor, a rope, and the character (one air jump) leaping at the rope in mid-air, never on the ground, until it
        /// catches hold; the events cleared there.
        /// </summary>
        private IEnumerator OnARope()
        {
            rig.Floor();
            rig.Rope(new Vector3(0f, 10f, 0f), 8f);
            yield return rig.SpawnSettled(Vector3.zero, settleSeconds: 0f);
            rig.SetAirJumpCount(1);
            float gripHeight = rig.MovementSetting<float>("ropeGripHeight") * rig.StandingHeight;
            rig.Teleport(new Vector3(0f, 6f - gripHeight, -1.5f));
            yield return rig.Launch(new Vector3(0f, 0f, 6f), CharacterTestRig.Idle());
            yield return rig.RunUntil(() => rig.InState(CharacterState.RopeSwinging), _ => CharacterTestRig.Idle(), timeoutSeconds: 1f);
            Assert.That(rig.InState(CharacterState.RopeSwinging), Is.True, "Test setup: the character should have caught hold of the rope.");
            rig.ClearEvents();
        }

        [UnityTest]
        public IEnumerator LettingGoOfARope_WithoutJumping_LeavesOnlyTheAirJumps()
        {
            yield return OnARope();
            // Let go without Jump, as the ability kit does: turned off, the rope swing lets go.
            rig.Component<RopeSwinging>().Enabled = false;
            yield return rig.Run(1, _ => CharacterTestRig.Idle());
            Assert.That(rig.InState(CharacterState.RopeSwinging), Is.False, "Test setup: the character should have let go of the rope.");

            bool groundedAtSecondPress = true;
            yield return rig.Run(14, step => step is 1 or 12 ? CharacterTestRig.Jump() : CharacterTestRig.Idle(),
                step => { if (step == 12) { groundedAtSecondPress = rig.Movement.lastStep.initialGrounded; } });
            Assert.That(groundedAtSecondPress, Is.False, "Test setup: the character should still be in the air at the second press.");
            Assert.That(rig.Count(MovementEvents.AirJumped), Is.EqualTo(1), "Let go of, the rope leaves the character its air jump.");
            Assert.That(rig.Count(MovementEvents.Jumped), Is.Zero, "Letting go of a rope without jumping gives no ground jump.");
        }

        [UnityTest]
        public IEnumerator JumpingOffARope_LeavesEveryAirJump()
        {
            yield return OnARope();
            yield return rig.Run(0.3f, _ => CharacterTestRig.Idle());
            yield return rig.Run(1, _ => CharacterTestRig.Jump());
            Assert.That(rig.InState(CharacterState.RopeSwinging), Is.False, "Test setup: the character should have jumped off the rope.");
            Assert.That(rig.AirJumpsLeft, Is.EqualTo(1), "A jump off a rope is the ground jump: it should leave every air jump.");
            Assert.That(rig.Movement.HasJumpedSinceGrounded, Is.True, "A jump off a rope should use up the ground jump.");
        }

        [UnityTest]
        public IEnumerator SameWallKick_RecordsTheJump()
        {
            rig.Floor();
            yield return rig.SpawnSettled(new Vector3(0f, 12f, 0f), settleSeconds: 0f);
            rig.WallAhead(marked: TraversableWall.WallMove.WallSlide);
            // Kicking straight up, so the character comes back to the same wall to slide on again.
            rig.SetMovementSetting("wallSlideJumpAwaySpeed", 0f);
            bool Sliding() => rig.InState(CharacterState.WallSliding);
            yield return rig.RunUntil(Sliding, _ => CharacterTestRig.Move(Vector3.forward), timeoutSeconds: 3f);
            Assert.That(Sliding(), Is.True, "Test setup: the character should be sliding down the wall.");
            yield return rig.Run(1, _ => CharacterTestRig.Jump(Vector3.forward));
            yield return rig.RunUntil(Sliding, _ => CharacterTestRig.Move(Vector3.forward), timeoutSeconds: 3f);
            Assert.That(Sliding(), Is.True, "Test setup: the character should be sliding down the same wall again.");

            rig.ClearEvents();
            long kickedAt = -1;
            yield return rig.Run(1, _ => CharacterTestRig.Jump(Vector3.forward), _ => kickedAt = rig.Movement.StepIndex);
            Assert.That(rig.Count(MovementEvents.WallJumped), Is.EqualTo(1), "Test setup: the character should have kicked off the same wall again.");
            Assert.That(rig.Movement.jump.lastJumpTick, Is.EqualTo(kickedAt),
                "A kick off the same wall gives nothing back, but it should still record the jump (it's the ground jump).");
        }

        // ---- Landing: the air jumps back ----

        [UnityTest]
        public IEnumerator LandingInACrouch_GivesBackTheAirJumps()
        {
            rig.Floor();
            rig.SpawnCharacter(new Vector3(0f, 0.05f, 0f));
            yield return rig.Settle();
            rig.SetAirJumpCount(1);
            yield return rig.Run(1, _ => CharacterTestRig.Jump());
            yield return rig.Run(2, _ => CharacterTestRig.Idle());
            yield return rig.Run(1, _ => CharacterTestRig.Jump());
            Assert.That(rig.Count(MovementEvents.AirJumped), Is.EqualTo(1), "Test setup: the character should have air jumped.");
            Assert.That(rig.AirJumpsLeft, Is.Zero, "Test setup: the air jump should be used.");

            yield return rig.RunUntil(() => rig.Movement.lastStep.initialGrounded, _ => CharacterTestRig.Crouch(), timeoutSeconds: 3f);
            Assert.That(rig.Movement.lastStep.initialGrounded, Is.True, "Test setup: the character should have landed.");
            Assert.That(rig.AirJumpsLeft, Is.EqualTo(1), "Landing, crouched or not, should give back the air jumps on its first step.");
        }
    }
}
