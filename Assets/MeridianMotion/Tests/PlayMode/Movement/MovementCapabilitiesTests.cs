using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MeridianMotion.Characters;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeridianMotion.Tests.Movement
{
    /// <summary>
    /// Tests of the character's capabilities (MMotionMotor.Capabilities, measured by simulating its movement): they
    /// match what the character itself does in the world (a jump, a sprint jump, the widest gap one crosses between decks,
    /// a slide, a roll), follow its settings and
    /// its size, leave out what's turned off, and add double jumps when it has air jumps. The test camera looks down +Z.
    /// </summary>
    [Category(TestArea.Movement)]
    public class MovementCapabilitiesTests : CharacterRigFixture
    {

        private MovementCapabilities Capabilities => rig.Movement.Capabilities;
        private float Reach(string move) => Capabilities.Jumps.Concat(Capabilities.Climbs).First(m => m.Name == move).Reach;

        private IEnumerator OnALongFloor()
        {
            rig.Floor(width: 400f);
            yield return rig.SpawnSettled(Vector3.zero);
        }

        /// <summary>How far the character's jump carries it, running (or sprinting) up then Jump held, as the capabilities measure it.</summary>
        private IEnumerator JumpAcross(bool sprint, System.Action<float> distance)
        {
            StepInputs Forward(int i) => sprint ? CharacterTestRig.Sprint(Vector3.forward) : CharacterTestRig.Move(Vector3.forward);
            yield return rig.Run(0.8f, Forward);
            float start = rig.Position.z;
            bool left = false, landed = false;
            yield return rig.RunUntil(() => landed, step =>
            {
                StepInputs inputs = Forward(step);
                inputs.jump = CharacterTestRig.Held();
                return inputs;
            }, _ => { if (!rig.Grounded) { left = true; } else if (left) { landed = true; } }, 4f);
            distance(landed ? rig.Position.z - start : float.NaN);
        }

        [UnityTest]
        public IEnumerator TheCapabilities_MatchWhatTheCharacterDoes([Values(false, true)] bool sprint)
        {
            yield return OnALongFloor();
            float measured = 0f;
            yield return JumpAcross(sprint, d => measured = d);
            Assert.That(measured, Is.EqualTo(Reach(sprint ? "sprint jump" : "jump")).Within(0.05f),
                "The character's jump should carry it as far as its capabilities say.");
            Assert.That(Capabilities.StepHeight, Is.EqualTo(rig.StepHeight).Within(1e-4f));
            Assert.That(Capabilities.StandHeight, Is.EqualTo(rig.StandingHeight).Within(1e-4f));
            Assert.That(Capabilities.MaxJumpHeight, Is.EqualTo(rig.GroundJump.maxJumpHeight * rig.Movement.HeightScale).Within(1e-4f));
        }

        private MovementCapabilities WithGaps => rig.Movement.CapabilitiesWithGaps;
        private MovementCapabilities.Move Jump(string move) => WithGaps.Jumps.First(m => m.Name == move);

        // The single jumps' widest gaps between decks (StandardMovementMode.Capabilities, WidestGap), measured only when
        // asked for (CapabilitiesWithGaps): off a deck's lip, Jump pressed as late as coyote time allows, a step up onto
        // the far deck, and its lip caught (a vault onto it, or a ledge grab). Each reaches past the jump on a floor, and
        // the wall run's past its run along the wall; the rest is what Capabilities measures.
        [UnityTest]
        public IEnumerator TheWidestGaps_ReachPastTheJumpsOnAFloor()
        {
            yield return OnALongFloor();
            Assert.That(Capabilities.MeasuresGaps, Is.False, "The capabilities shouldn't measure the gaps unless asked.");
            Assert.That(float.IsNaN(Capabilities.Jumps.First(m => m.Name == "sprint jump").WidestGap), Is.True);
            Assert.That(WithGaps.MeasuresGaps, Is.True);
            Assert.That(Jump("sprint jump").Reach, Is.EqualTo(Reach("sprint jump")), "Measured with the gaps, the rest should be the same.");
            Assert.That(WithGaps.WallRunLength, Is.EqualTo(Capabilities.WallRunLength));
            foreach (string move in new[] { "jump", "sprint jump", "sprint jump and air dash" })
            {
                MovementCapabilities.Move jump = Jump(move);
                Assert.That(jump.WidestGap, Is.GreaterThan(jump.Reach), $"Off a lip, in coyote time, a {move} should cross more than it travels on a floor.");
                Assert.That(jump.WidestGapCatchingLip, Is.GreaterThanOrEqualTo(jump.WidestGap), $"Catching the far lip, a {move} should cross at least as much.");
            }
            Assert.That(float.IsNaN(Jump("double jump").WidestGap), Is.True, "Only the single jumps have widest gaps.");
            Assert.That(WithGaps.WallRunGap, Is.GreaterThan(WithGaps.WallRunLength),
                "With the jump onto the wall and the fall after it, a wall run should cross more than its run along the wall.");
        }

        // The single jumps' reaction windows (Move.Windows, what the level spec's lock check sizes gaps by): three presses
        // of Jump a Reaction Time apart from start to end, the end no later than coyote time allows. A later press takes
        // off nearer the far deck, so it crosses at least as wide a gap; even the earliest crosses more than the jump on a
        // floor travels, since it falls past the lip.
        [UnityTest]
        public IEnumerator TheReactionWindows_SpanTheReactionTimeAndEndInCoyoteTime()
        {
            yield return OnALongFloor();
            Assert.That(Capabilities.Jumps.First(m => m.Name == "sprint jump").Windows, Is.Empty, "Only measured with the gaps.");
            float step = Time.fixedDeltaTime;
            float coyote = rig.MovementSetting<float>("coyoteTime");
            int level = System.Array.IndexOf(MovementCapabilities.Window.LandingOffsets, 0f);
            foreach (string move in new[] { "jump", "sprint jump", "sprint jump and air dash" })
            {
                var windows = Jump(move).Windows;
                Assert.That(windows.Select(w => w.Moment), Is.EqualTo(new[] { "start", "middle", "end" }), move);
                MovementCapabilities.Window start = windows[0], middle = windows[1], end = windows[2];
                Assert.That(end.PressSeconds - start.PressSeconds,
                    Is.EqualTo(MovementCapabilities.Window.ReactionTime).Within(step * 1.01f), $"A {move}'s window should span the reaction time.");
                Assert.That(end.PressSeconds, Is.LessThanOrEqualTo(coyote + step * 0.01f), $"A {move}'s window should end in coyote time.");
                Assert.That(start.Widest[level], Is.LessThanOrEqualTo(middle.Widest[level] + 0.01f), move);
                Assert.That(middle.Widest[level], Is.LessThanOrEqualTo(end.Widest[level] + 0.01f), move);
                Assert.That(start.Widest[level], Is.GreaterThan(Reach(move)), $"Off a lip, even a {move} pressed early should cross more than it travels on a floor.");
                Assert.That(middle.Path, Is.Not.Empty, $"A {move}'s window should keep its path.");
                Assert.That(middle.Path[1].Time - middle.Path[0].Time,
                    Is.EqualTo(MovementCapabilities.Window.SampleEvery).Within(step * 1.01f), move);
            }
        }

        /// <summary>
        /// The sprint jump's widest gap catching the lip is what the character itself gets across between two decks: at
        /// every press of Jump from just before the lip to the end of coyote time after it, held, a gap a little wider is
        /// never crossed, and one a little narrower is, at some press. With one jump, as the measurement has (a press after
        /// coyote time would otherwise be an air jump).
        /// </summary>
        [UnityTest]
        public IEnumerator TheWidestGap_MatchesWhatTheCharacterDoesBetweenDecks()
        {
            const float Top = 10f, Margin = 0.3f;
            rig.Box("Near Deck", new Vector3(0f, Top / 2f, -30f), new Vector3(20f, Top, 60f));
            var start = new Vector3(0f, Top, -14f);
            yield return rig.SpawnSettled(start);
            rig.SetAirJumpCount(0);
            float widest = Jump("sprint jump").WidestGapCatchingLip;
            Assume.That(widest, Is.GreaterThan(Reach("sprint jump")), "Test setup: the widest gap should be measured.");

            // Where the feet leave the lip, sprinting on: the presses are counted from there.
            int leave = -1;
            yield return rig.RunUntil(() => leave >= 0, _ => CharacterTestRig.Sprint(Vector3.forward),
                step => { if (rig.Position.z > 0f && !rig.Grounded) { leave = step + 1; } }, 4f);
            Assume.That(leave, Is.GreaterThan(0), "Test setup: the character should run off the lip.");
            int coyote = CharacterTestRig.StepsFor(rig.MovementSetting<float>("coyoteTime"));

            IEnumerator Crosses(float gap, Action<bool> crossed)
            {
                GameObject far = rig.Box("Far Deck", new Vector3(0f, Top / 2f, gap + 15f), new Vector3(20f, Top, 30f));
                bool any = false;
                for (int press = leave - 3; press <= leave + coyote && !any; press++)
                {
                    rig.Teleport(start);
                    yield return rig.Settle();
                    bool done = false;
                    int climbAt = -1;
                    yield return rig.RunUntil(() => done, step =>
                    {
                        StepInputs inputs = CharacterTestRig.Sprint(Vector3.forward);
                        if (step >= press) { inputs.jump = CharacterTestRig.Held(); }
                        // Hanging from the far lip: Jump let go of for a step, then pressed again to climb up.
                        if (climbAt < 0 && rig.InState(CharacterState.LedgeHanging)) { climbAt = step + 1; }
                        if (climbAt >= 0) { inputs.jump = step >= climbAt ? CharacterTestRig.Held() : new InputButton(); }
                        return inputs;
                    }, _ =>
                    {
                        bool busy = rig.InState(CharacterState.LedgeHanging) || rig.InState(CharacterState.LedgeClimbing);
                        if (rig.Grounded && !busy && rig.Position.z > gap && rig.Position.y > Top - 0.05f) { any = done = true; }
                        if (rig.Position.y < Top - 5f) { done = true; }
                    }, 6f);
                }
                Object.Destroy(far);
                yield return null;
                crossed(any);
            }

            bool wider = true, narrower = false;
            yield return Crosses(widest + Margin, c => wider = c);
            yield return Crosses(widest - Margin, c => narrower = c);
            Assert.That(wider, Is.False, $"A gap {Margin} m wider than the widest the capabilities measure ({widest:0.00} m) shouldn't be crossed at any timing.");
            Assert.That(narrower, Is.True, $"A gap {Margin} m narrower than the widest the capabilities measure ({widest:0.00} m) should be crossed at some timing.");
        }

        // Without vaulting or ledge grabs, there's no catching the far lip: its widest gap is the one stepping up.
        [UnityTest]
        public IEnumerator WithoutVaultingOrLedges_CatchingTheLipAddsNothing()
        {
            yield return OnALongFloor();
            rig.SetAirJumpCount(0);
            rig.SetMovementSetting("maxAirDashes", 0);
            rig.SetMovementSetting("slideMaxDuration", 0f);
            rig.SetMovementSetting("wallRunMaxDuration", 0f);
            MovementCapabilities.Move with = Jump("sprint jump");
            Assume.That(with.WidestGapCatchingLip, Is.GreaterThan(with.WidestGap + 0.2f), "Test setup: catching the lip should help, as tuned.");
            rig.SetMovementSetting("vaultRiseDuration", 0f);
            rig.SetMovementSetting("ledgeClimbDuration", 0f);
            MovementCapabilities.Move without = Jump("sprint jump");
            Assert.That(without.WidestGapCatchingLip, Is.EqualTo(without.WidestGap).Within(1e-4f));
            Assert.That(without.WidestGap, Is.EqualTo(with.WidestGap).Within(1e-4f), "Stepping up, the widest gap shouldn't change.");
        }

        [UnityTest]
        public IEnumerator AMeasurement_IsShared_ByTheSameTuning_AndRemadeForAnyChange()
        {
            yield return OnALongFloor();
            MovementCapabilities first = Capabilities;
            Assert.That(Capabilities, Is.SameAs(first), "Asked again with nothing changed, it shouldn't measure again.");

            // No jumps: the same tuning WhatsTurnedOff_IsLeftOut measures, so the two share one measurement.
            JumpHeights ground = rig.GroundJump;
            JumpHeights[] air = rig.Component<Jumping>().AirJumps.ToArray();
            rig.SetJumps(new JumpHeights(ground.minJumpHeight, 0f));
            MovementCapabilities withoutJumps = Capabilities;
            Assert.That(withoutJumps, Is.Not.SameAs(first), "A change of tuning should be measured.");
            rig.SetJumps(ground, air);
            Assert.That(Capabilities, Is.SameAs(first), "Tuned back as it was, it should share the measurement made then.");

            // Even a tiny change of size counts. Made without jumps, which a measurement then skips (see
            // StandardMovementMode.MeasureCapabilities: the jumps and climbs are most of its cost), so the size's new
            // measurement is a quick one; the change is still only of size, from the measurement without jumps.
            rig.SetJumps(new JumpHeights(ground.minJumpHeight, 0f));
            Assume.That(Capabilities, Is.SameAs(withoutJumps), "Test setup: tuned without jumps again, it should share that measurement.");
            rig.Controller.SetScale(new Vector3(1.002f, 1.002f, 1.002f), immediately: true);
            Assert.That(Capabilities, Is.Not.SameAs(withoutJumps), "A change of size should be measured.");
        }

        [UnityTest]
        public IEnumerator TheCapabilities_FollowTheSettings()
        {
            yield return OnALongFloor();
            // Measured twice: only what it compares (a sprint jump, a jump to a ledge), so without the air jumps and air
            // dashes, whose timings are searched for, or sliding and wall-running, which are measured on their own.
            // None of those changes a sprint jump across a floor or a jump to a ledge.
            rig.SetAirJumpCount(0);
            rig.SetMovementSetting("maxAirDashes", 0);
            rig.SetMovementSetting("slideMaxDuration", 0f);
            rig.SetMovementSetting("wallRunMaxDuration", 0f);
            float jump = Reach("sprint jump"), ledge = Reach("jump to the ledge");
            // Only the height changes: the jump keeps its hang at the peak (whose air time would otherwise be lost).
            JumpHeights ground = rig.GroundJump;
            rig.SetJumps(new JumpHeights(ground.minJumpHeight, ground.maxJumpHeight + 1f, ground.apexHangTime, ground.apexHangGravity));
            Assert.That(Reach("sprint jump"), Is.GreaterThan(jump + 0.2f), "A higher jump should carry the character further.");
            Assert.That(Reach("jump to the ledge"), Is.EqualTo(ledge + 1f).Within(0.05f), "A jump 1 m higher should reach a ledge 1 m higher.");
        }

        [UnityTest]
        public IEnumerator TheCapabilities_FollowTheCharactersSize()
        {
            yield return OnALongFloor();
            MovementCapabilities authored = Capabilities;
            float jump = Reach("sprint jump"), slide = authored.SlideLength, stand = authored.StandHeight;
            rig.Controller.SetScale(new Vector3(2f, 2f, 2f), immediately: true);
            yield return rig.Settle();
            Assume.That(rig.Movement.SizeScaling, Is.EqualTo(MovementSizeScaling.Proportional), "Tests the default, proportional size scaling.");
            Assert.That(Capabilities.StandHeight, Is.EqualTo(2f * stand).Within(1e-3f));
            Assert.That(Reach("sprint jump"), Is.EqualTo(2f * jump).Within(0.02f * jump), "A character twice the size should jump twice as far.");
            Assert.That(Capabilities.SlideLength, Is.EqualTo(2f * slide).Within(0.02f * slide), "A character twice the size should slide twice as far.");
        }

        /// <summary>
        /// Tunes the character with an air jump, and without sliding or wall-running: one tuning, so WhatsTurnedOff_IsLeftOut
        /// and AirJumps_AddDoubleJumps_ReachingFurther share one measurement (a measurement with jumps is the costly kind,
        /// and measurements are shared by everything with the same tuning: see MMotionMotor.Capabilities). Neither
        /// sliding nor wall-running changes a jump across a floor or onto a block (which the measurement makes with
        /// wall-running off anyway), so the double jumps measure as they would with them on.
        /// </summary>
        private void WithAnAirJump_WithoutSlidingOrWallRunning()
        {
            rig.SetAirJumpCount(1);
            rig.SetMovementSetting("slideMaxDuration", 0f);
            rig.SetMovementSetting("wallRunMaxDuration", 0f);
        }

        [UnityTest]
        public IEnumerator WhatsTurnedOff_IsLeftOut()
        {
            yield return OnALongFloor();
            // Without jumps first (the tuning AMeasurement_IsShared… measures too, so they share it).
            JumpHeights ground = rig.GroundJump;
            rig.SetJumps(new JumpHeights(ground.minJumpHeight, 0f));
            Assert.That(Capabilities.Jumps, Is.Empty, "Without jumps, nothing is jumped across.");
            Assert.That(Capabilities.Climbs.Select(c => c.Name), Is.EqualTo(new[] { "step up" }), "Without jumps, only steps are climbed.");
            // Then with jumps back, so it's wall-running off, not the jumps, that leaves out the wall run.
            rig.SetJumps(ground);
            WithAnAirJump_WithoutSlidingOrWallRunning();
            Assume.That(Capabilities.Jumps, Is.Not.Empty, "Test setup: the character should jump again.");
            Assert.That(float.IsNaN(Capabilities.SlideLength), Is.True, "With sliding off, there's no slide length.");
            Assert.That(float.IsNaN(Capabilities.WallRunLength), Is.True, "With wall-running off, there's no wall-run length.");
        }

        [UnityTest]
        public IEnumerator AirJumps_AddDoubleJumps_ReachingFurther()
        {
            yield return OnALongFloor();
            WithAnAirJump_WithoutSlidingOrWallRunning();
            Assert.That(Reach("double jump"), Is.GreaterThan(Reach("sprint jump") + 1f), "A double jump should cross more than a single.");
            Assert.That(Reach("double jump up"), Is.GreaterThan(Reach("jump up") + 0.5f), "A double jump should climb higher than a single.");
        }

        /// <summary>
        /// The double jumps are measured with the first air jump's own heights, not the ground jump's: a lower air jump
        /// crosses and climbs less, and with no air jumps, or a first one of no height (which ends the air jumps there),
        /// there are no double jumps at all.
        /// </summary>
        [UnityTest]
        public IEnumerator DoubleJumps_AreMeasuredWithTheFirstAirJumpsHeights()
        {
            yield return OnALongFloor();
            WithAnAirJump_WithoutSlidingOrWallRunning();
            rig.SetMovementSetting("maxAirDashes", 0);  // The air dashes' timings, searched for, would only add to its cost.
            JumpHeights ground = rig.GroundJump;
            var lower = new JumpHeights(0.5f, 1f);
            Assume.That(lower.maxJumpHeight, Is.LessThan(ground.maxJumpHeight - 0.5f), "Test setup: the lower air jump should be well below the ground jump.");

            rig.SetJumps(ground, ground);
            float doubleJump = Reach("double jump"), doubleJumpUp = Reach("double jump up");
            rig.SetJumps(ground, lower);
            Assert.That(Reach("double jump"), Is.LessThan(doubleJump - 0.2f), "A lower air jump should carry a double jump less far.");
            Assert.That(Reach("double jump up"), Is.LessThan(doubleJumpUp - 0.5f), "A lower air jump should climb less high.");

            string[] doubleJumps = { "double jump", "double jump up", "double jump to the ledge" };
            bool AnyDoubleJump() => Capabilities.Jumps.Concat(Capabilities.Climbs).Any(m => doubleJumps.Contains(m.Name));
            rig.SetJumps(ground);
            Assume.That(Capabilities.Jumps, Is.Not.Empty, "Test setup: the character should still jump.");
            Assert.That(AnyDoubleJump(), Is.False, "Without air jumps, there are no double jumps.");
            rig.SetJumps(ground, new JumpHeights(0.5f, 0f), ground);
            Assert.That(AnyDoubleJump(), Is.False, "A first air jump of no height ends the air jumps: there are no double jumps.");
        }


        /// <summary>
        /// A simulated character saved partway through (MovementSimulation.Save) and put back (Restore) carries on
        /// exactly as it would have, step by step, even after running some other way in between: what lets a measurement
        /// start its attempts from a shared point (a run-up, the steps before a dash) and still measure exactly what it
        /// would from the start. A snapshot can't be put into a character made afresh since (Reset).
        /// </summary>
        [UnityTest]
        public IEnumerator ASavedSimulation_PutBack_CarriesOnExactlyAsItWouldHave()
        {
            yield return rig.StandOnFloor();
            using var simulation = new MovementSimulation(rig.Movement);
            // A sprint, a jump held from step 10, and a dash at step 50: through the air, a landing, and on.
            StepInputs Planned(int i)
            {
                StepInputs inputs = MovementSimulation.Move(Vector3.forward, sprint: true);
                if (i >= 10) { inputs.jump = MovementSimulation.Held(i - 10); }
                if (i >= 50) { inputs.dash = MovementSimulation.Held(i - 50); }
                return inputs;
            }
            simulation.Run(30, Planned);
            MovementSimulation.Snapshot saved = simulation.Save();
            var expected = new List<(Vector3 position, Vector3 velocity, CharacterState state)>();
            for (int i = 30; i < 150; i++)
            {
                simulation.Step(Planned(i));
                expected.Add((simulation.Position, simulation.Velocity, simulation.State));
            }

            // Somewhere else entirely meanwhile: crouched, turned, rolled.
            Assert.That(simulation.Restore(saved), Is.True, "The snapshot should go back into the character it was saved from.");
            simulation.Run(60, i =>
            {
                StepInputs other = MovementSimulation.Move(Vector3.left, sprint: false);
                other.crouch = MovementSimulation.Held(i);
                if (i == 20) { other.roll = MovementSimulation.Held(0); }
                return other;
            });

            Assert.That(simulation.Restore(saved), Is.True);
            for (int i = 30; i < 150; i++)
            {
                simulation.Step(Planned(i));
                var (position, velocity, state) = expected[i - 30];
                Assert.That(simulation.Position, Is.EqualTo(position), $"Step {i}: put back, the character should be exactly where it was the first time.");
                Assert.That(simulation.Velocity, Is.EqualTo(velocity), $"Step {i}: and moving exactly as it was.");
                Assert.That(simulation.State, Is.EqualTo(state), $"Step {i}: and in the same state.");
            }

            simulation.Reset(Vector3.zero);
            Assert.That(simulation.Restore(saved), Is.False, "A snapshot shouldn't go into a character made afresh since.");
        }
    
        // The dash, coyote jump and air dash (StandardMovementMode.Capabilities): dash off a lip, jump inside coyote time,
        // air dash past the jump's peak. The ground jump only (the measurement turns air jumps off), so it's the same
        // whether the character has air jumps or not.
        [UnityTest]
        public IEnumerator TheDashJumpAndAirDash_IsMeasured_LongerThanASprintJumpAndAirDash()
        {
            yield return OnALongFloor();
            Assert.That(Reach("dash, jump and air dash"), Is.GreaterThan(Reach("sprint jump and air dash")));
        }

        // With no coyote time, the ground jump is gone once the character leaves the lip, and the measurement has no air
        // jumps: the move must find no jump to use.
        [UnityTest]
        public IEnumerator WithoutCoyoteTime_ThereIsNoDashJumpAndAirDash()
        {
            yield return OnALongFloor();
            rig.SetMovementSetting("coyoteTime", 0f);
            Assert.That(Capabilities.Jumps.Any(m => m.Name == "dash, jump and air dash"), Is.False,
                "no jump is left once off the lip, so the move should be left out");
        }

        [UnityTest]
        public IEnumerator TheDashJumpAndAirDash_UsesNoAirJump()
        {
            yield return OnALongFloor();
            Assume.That(rig.AirJumpCount, Is.GreaterThan(0), "the default character has air jumps");
            float withAirJumps = Reach("dash, jump and air dash");
            rig.SetAirJumpCount(0);
            Assert.That(Reach("dash, jump and air dash"), Is.EqualTo(withAirJumps).Within(1e-4f));
        }
}
}
