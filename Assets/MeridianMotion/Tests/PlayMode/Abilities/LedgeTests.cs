using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MeridianMotion.Characters;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;

namespace MeridianMotion.Tests.Abilities
{
    /// <summary>
    /// Tests of ledges: a character in mid-air heading toward a ledge within reach of its hands catches hold and hangs
    /// below it; Jump climbs up onto it (crouched, if there's only room to crouch on top), and Crouch or steering away
    /// lets go; ledges out of reach, or passed while rising fast, aren't grabbed; a moving ledge carries the character
    /// hanging from it; and a jump up to a ledge grabs it. Expected values are read from the movement mode's settings.
    /// The checks every ability gets (turned off, letting go, its events, saved and put back, at another size) come from
    /// AbilityFixture, on hanging (LedgeHanging, its first state): falling in front of a ledge a standing height above the
    /// feet, steering into it.
    /// </summary>
    [Category(TestArea.Abilities)]
    public class LedgeTests : AbilityFixture<Ledges>
    {
        // The ledge's top (y) and its wall's face (z), which faces -Z, toward the character.
        private float top, face;

        private float HangHeight => rig.MovementSetting<float>("ledgeHangHeight") * rig.StandingHeight;
        private float ClimbDuration => rig.Component<Ledges>().LedgeClimbDuration * rig.Movement.DurationScale;
        private bool Hanging => rig.InState(CharacterState.LedgeHanging);
        private bool Climbing => rig.InState(CharacterState.LedgeClimbing);

        protected override IEnumerator SetUpToStart()
        {
            rig.Floor();
            yield return SpawnCharacter(new Vector3(0f, 3f * Scale, 0f), settleSeconds: 0f);
            BuildLedge(1f);
        }

        // Idle: the character falls facing the ledge's wall and grabs it, then hangs (steering into it would climb at once).
        protected override StepInputs InputsFor(int step) => CharacterTestRig.Idle();

        protected override string OffSetting => "ledgeClimbDuration";

        /// <summary>
        /// A floor, the character in mid-air facing +Z (its model loaded), and in front of it a block whose top is
        /// ledgeAbove standing heights above the character's feet, its face just within reach.
        /// </summary>
        private IEnumerator SetUpLedge(float ledgeAbove = 1f)
        {
            yield return SpawnInMidAir();
            BuildLedge(ledgeAbove);
        }

        private IEnumerator SpawnInMidAir()
        {
            rig.Floor();
            yield return rig.SpawnSettled(new Vector3(0f, 3f, 0f), settleSeconds: 0f);
        }

        /// <summary>The block in front of the character, its top ledgeAbove standing heights above the character's feet.</summary>
        private void BuildLedge(float ledgeAbove)
        {
            top = rig.Position.y + ledgeAbove * rig.StandingHeight;
            face = rig.Position.z + rig.FrontExtent + 0.15f * Scale;
            rig.Box("Ledge Block", new Vector3(0f, top / 2f, face + 2f), new Vector3(10f, top, 4f));
        }

        /// <summary>
        /// Lets the character fall, facing the ledge's wall without steering (steering into it would climb straight over),
        /// until it has settled into hanging.
        /// </summary>
        private IEnumerator GrabAndHang()
        {
            yield return rig.RunUntilStill(_ => CharacterTestRig.Idle(), timeoutSeconds: 3f);
            Assert.That(Hanging, Is.True, "Test setup: the character should be hanging from the ledge.");
        }

        [UnityTest]
        public IEnumerator FallingInFrontOfALedge_GrabsIt_AndHangsBelowIt()
        {
            yield return SetUpLedge();
            yield return GrabAndHang();
            Vector3 hanging = rig.Position;
            yield return rig.Run(1f, _ => CharacterTestRig.Idle());

            Assert.That(Hanging, Is.True, "The character should keep hanging.");
            Assert.That(rig.Position.y, Is.EqualTo(top - HangHeight).Within(0.02f), "The character should hang its hang height below the ledge.");
            Assert.That(rig.Position.z + rig.FrontExtent, Is.EqualTo(face).Within(0.06f), "The character should hang against the ledge's wall.");
            Assert.That(Vector3.Distance(rig.Position, hanging), Is.LessThan(0.01f), "Hanging should hold still, without falling.");
            Assert.That(Vector3.Angle(rig.Body.rotation * Vector3.forward, Vector3.forward), Is.LessThan(1f), "The character should face the wall.");
        }

        [UnityTest]
        public IEnumerator JumpingWhileHanging_ClimbsUpOntoTheLedge()
        {
            yield return SetUpLedge();
            yield return GrabAndHang();

            int climbingSteps = 0;
            yield return rig.Run(ClimbDuration + 0.5f, step => step == 0 ? CharacterTestRig.Jump() : CharacterTestRig.Idle(),
                _ => { if (Climbing) { climbingSteps++; } });

            Assert.That(climbingSteps, Is.EqualTo(CharacterTestRig.StepsFor(ClimbDuration)).Within(1), "A climb should take its duration.");
            Assert.That(rig.Grounded, Is.True, "The character should stand on top of the ledge.");
            Assert.That(rig.Position.y, Is.EqualTo(top).Within(0.03f), "The character should stand on the ledge's top.");
            Assert.That(rig.Position.z - rig.BackExtent, Is.GreaterThan(face), "The character should be fully on top of the ledge.");
            Assert.That(rig.InState(CharacterState.Crouching), Is.False, "With room on top, the character should stand.");
        }

        [UnityTest]
        public IEnumerator PressingCrouchWhileHanging_LetsGo_AndFalls()
        {
            yield return SetUpLedge();
            yield return GrabAndHang();
            float hangY = rig.Position.y;
            yield return rig.Run(0.3f, step => step == 0 ? CharacterTestRig.Crouch() : CharacterTestRig.Idle());
            Assert.That(Hanging, Is.False, "Pressing Crouch should let go of the ledge.");
            Assert.That(rig.Position.y, Is.LessThan(hangY - 0.2f), "Letting go should fall.");
        }

        [UnityTest]
        public IEnumerator SteeringAwayWhileHanging_LetsGo()
        {
            yield return SetUpLedge();
            yield return GrabAndHang();
            yield return rig.Run(0.2f, _ => CharacterTestRig.Move(Vector3.back));
            Assert.That(Hanging, Is.False, "Steering away from the wall should let go of the ledge.");
        }

        [UnityTest]
        public IEnumerator ALedgeAboveReach_IsNotGrabbed()
        {
            yield return SpawnInMidAir();
            BuildLedge(1.15f * rig.MovementSetting<float>("ledgeGrabMaxHeight"));
            bool hung = false;
            yield return rig.Run(0.8f, _ => CharacterTestRig.Move(Vector3.forward), _ => hung |= Hanging);
            Assert.That(hung, Is.False, "A ledge above the character's reach shouldn't be grabbed.");
        }

        [UnityTest]
        public IEnumerator RisingFastPastALedge_DoesNotGrabIt()
        {
            yield return SetUpLedge();
            float maxRise = rig.MovementSetting<float>("ledgeMaxGrabRiseSpeed") * rig.Movement.SpeedScale;
            yield return rig.Launch(Vector3.up * (maxRise + 10f), CharacterTestRig.Move(Vector3.forward));
            bool hungWhileRisingFast = false;
            yield return rig.Run(0.15f, _ => CharacterTestRig.Move(Vector3.forward), _ =>
            {
                if (Hanging && rig.Movement.lastStep.initialVelocity.y > maxRise) { hungWhileRisingFast = true; }
            });
            Assert.That(hungWhileRisingFast, Is.False, "A ledge shouldn't be grabbed while rising fast.");
        }

        [UnityTest]
        public IEnumerator WithRoomOnlyToCrouchOnTop_ClimbsUpCrouched()
        {
            yield return SetUpLedge();
            float crouchHeight = rig.Component<Crouching>().CrouchHeight;
            float clearance = rig.StandingHeight * Mathf.Lerp(crouchHeight, 1f, 0.5f);
            // A ceiling over the ledge's top (not over the air in front of its wall).
            rig.Box("Low Ceiling", new Vector3(0f, top + clearance + 0.5f, face + 2f), new Vector3(10f, 1f, 4f));
            yield return GrabAndHang();

            yield return rig.Run(ClimbDuration + 0.5f, step => step == 0 ? CharacterTestRig.Jump() : CharacterTestRig.Idle());
            Assert.That(rig.Grounded, Is.True, "The character should be on top of the ledge.");
            Assert.That(rig.Position.y, Is.EqualTo(top).Within(0.03f));
            Assert.That(rig.Position.z - rig.BackExtent, Is.GreaterThan(face));
            Assert.That(rig.InState(CharacterState.Crouching), Is.True, "With only room to crouch, the climb should end crouched.");
            Assert.That(rig.CurrentHeight, Is.LessThan(clearance));
        }

        [UnityTest]
        public IEnumerator HangingFromAMovingLedge_MovesWithIt()
        {
            rig.Floor();
            yield return rig.SpawnSettled(new Vector3(0f, 3f, 0f), settleSeconds: 0f);
            top = 3f + rig.StandingHeight;
            face = rig.FrontExtent + 0.15f;
            // A platform sliding along X, its -Z side the ledge.
            var platform = rig.Platform(new Vector3(0f, top, face + 2f), new Vector3(6f, 1f, 4f), new Vector3(3f, 0f, 0f), 4f, Vector3.zero);
            yield return GrabAndHang();

            Rigidbody body = platform.GetComponent<Rigidbody>();
            float offset = rig.Position.x - body.position.x;
            float travelled = 0f, startX = body.position.x;
            yield return rig.Run(1f, _ => CharacterTestRig.Idle(), _ => travelled = Mathf.Max(travelled, Mathf.Abs(body.position.x - startX)));

            Assert.That(travelled, Is.GreaterThan(0.5f), "Test setup: the platform should have moved.");
            Assert.That(Hanging, Is.True, "The character should keep hanging from the moving ledge.");
            Assert.That(rig.Position.x - body.position.x, Is.EqualTo(offset).Within(0.1f), "The character should move with the ledge.");
        }

        [UnityTest]
        public IEnumerator JumpingUpToALedge_GrabsIt_ThenClimbsOntoIt()
        {
            yield return rig.StandOnFloor();
            // How high the character's feet get in a full jump.
            float apex = 0f;
            yield return rig.Run(0.6f, step => CharacterTestRig.Jump(), _ => apex = Mathf.Max(apex, rig.Position.y));
            yield return rig.RunUntilLanded();
            Assert.That(rig.Grounded, Is.True, "Test setup: the character should have landed.");

            // A wall whose top is a standing height above the top of the jump.
            top = apex + rig.StandingHeight;
            face = rig.Position.z + rig.FrontExtent + 0.15f;
            rig.Box("Tall Wall", new Vector3(0f, top / 2f, face + 2f), new Vector3(10f, top, 4f));

            rig.ClearEvents();
            var events = rig.EventsRaised;
            bool hung = false;
            yield return rig.Run(1f, step => CharacterTestRig.Jump(Vector3.forward), _ => hung |= Hanging);
            Assert.That(hung, Is.True, "Jumping at a wall whose top is within reach at the top of the jump should grab it.");

            // Let go of Jump (held since the jump), and press it again to climb.
            yield return rig.Run(ClimbDuration + 0.5f, step => step == 1 ? CharacterTestRig.Jump() : CharacterTestRig.Idle());
            Assert.That(rig.Grounded, Is.True);
            Assert.That(rig.Position.y, Is.EqualTo(top).Within(0.03f), "The character should have climbed onto the wall.");
            foreach (MovementEvents expected in new[] { MovementEvents.LedgeGrabbed, MovementEvents.LedgeReleased, MovementEvents.LedgeClimbStarted, MovementEvents.LedgeClimbEnded })
            {
                Assert.That(events.Count(e => e == expected), Is.EqualTo(1), $"{expected} should be raised once.");
            }
        }

        [UnityTest]
        public IEnumerator ALedgeAtTheFootOfRisingStairs_ClimbsUpOntoTheStairs()
        {
            yield return SetUpLedge();
            // Steps rising away from the ledge's edge, nearly the step height each and shallower than the character is
            // wide: there's no room to stand at the edge's own height, but there is on the stairs.
            float rise = 0.85f * rig.StepHeight, run = 0.9f * rig.FrontExtent;
            for (int i = 1; i <= 6; i++)
            {
                rig.Box($"Step {i}", new Vector3(0f, top + i * rise / 2f, face + i * run + 2f), new Vector3(10f, i * rise, 4f));
            }
            yield return GrabAndHang();

            yield return rig.Run(ClimbDuration + 0.6f, step => step == 0 ? CharacterTestRig.Jump() : CharacterTestRig.Idle());
            Assert.That(Hanging || Climbing, Is.False, "The character should have climbed up off the ledge.");
            Assert.That(rig.Grounded, Is.True, "The character should stand on the stairs.");
            Assert.That(rig.Position.y, Is.GreaterThanOrEqualTo(top - 0.01f), "The character should be up on the stairs.");
            Assert.That(rig.Position.z, Is.GreaterThan(face), "The character should be past the ledge's edge.");
        }

        [UnityTest]
        public IEnumerator WhenTheLedgesObjectIsDeactivated_TheCharacterLetsGo()
        {
            yield return SpawnInMidAir();
            BuildLedge(1f);
            yield return GrabAndHang();
            GameObject.Find("Ledge Block").SetActive(false);
            yield return rig.Run(0.2f, _ => CharacterTestRig.Idle());
            Assert.That(Hanging, Is.False, "With its ledge gone, the character shouldn't keep hanging in mid-air.");
        }

        [UnityTest]
        public IEnumerator GrabbingALedge_GivesBackAirDashesAndJumps_AsLandingDoes()
        {
            yield return SetUpLedge();
            int maxAirDashes = rig.MovementSetting<int>("maxAirDashes");
            // Never on the ground yet, and as if its air jumps and air dashes had been used.
            rig.Movement.dash.airDashesUsed = maxAirDashes;
            rig.Movement.jump.airJumpsUsed = rig.AirJumpCount;
            yield return GrabAndHang();
            Assert.That(rig.Movement.dash.airDashesUsed, Is.EqualTo(0), "Grabbing a ledge should give back the character's air dashes.");
            Assert.That(rig.AirJumpsLeft, Is.EqualTo(rig.AirJumpCount), "Grabbing a ledge should give back the character's air jumps.");
        }

        /// <summary>
        /// Grabbing a ledge with the move input toward its wall climbs straight over, from the step after the grab, in the
        /// quick climb's time, without hanging (playtests: the hang waited for Jump and lost the run's speed).
        /// </summary>
        [UnityTest]
        public IEnumerator GrabbingWithInputTowardTheWall_ClimbsAtOnce()
        {
            yield return SetUpLedge();
            rig.ClearEvents();
            int hangingSteps = 0, climbingSteps = 0;
            bool up = false;
            // Steering in until the climb's over, then standing.
            yield return rig.Run(2f, _ => up ? CharacterTestRig.Idle() : CharacterTestRig.Move(Vector3.forward), _ =>
            {
                if (Hanging && !Climbing) { hangingSteps++; }
                if (Climbing) { climbingSteps++; }
                if (climbingSteps > 0 && !Climbing) { up = true; }
            });
            Assert.That(rig.EventsRaised, Has.Member(MovementEvents.LedgeGrabbed), "The ledge should be grabbed.");
            Assert.That(hangingSteps, Is.LessThanOrEqualTo(1), "Steering into the wall, it shouldn't hang (but for the grab's own step).");
            float quick = rig.MovementSetting<float>("ledgeQuickClimbDuration") * rig.Movement.DurationScale;
            Assert.That(climbingSteps, Is.EqualTo(CharacterTestRig.StepsFor(quick)).Within(1), "It should climb in the quick climb's time.");
            Assert.That(rig.Position.y, Is.EqualTo(top).Within(0.03f), "It should be on the ledge's top.");
        }

        /// <summary>A quick climb soon after the grab carries a share of the speed into the grab on over the top.</summary>
        [UnityTest]
        public IEnumerator AQuickClimb_KeepsAShareOfTheSpeedIntoTheGrab()
        {
            yield return SetUpLedge();
            const float intoGrab = 5f;  // As if it had come in at a run (the grab's speed is set as it grabs).
            bool set = false;
            float overTop = -1f;
            int climbing = 0;
            yield return rig.Run(2f, _ => CharacterTestRig.Move(Vector3.forward), _ =>
            {
                if (!set && Hanging) { rig.Movement.ledge.grabSpeed = intoGrab; set = true; }
                if (Climbing) { climbing++; }
                else if (climbing > 0 && overTop < 0f) { overTop = new Vector3(rig.Velocity.x, 0f, rig.Velocity.z).magnitude; }
            });
            Assume.That(set && climbing > 0, Is.True, "Test setup: the character should grab and climb.");
            float kept = rig.MovementSetting<float>("ledgeClimbSpeedKept");
            Assert.That(overTop, Is.GreaterThanOrEqualTo(0.8f * kept * intoGrab), "Over the top it should keep a share of its speed into the grab.");
        }

        /// <summary>With Ledge Climb On Input off, steering into the wall hangs, as before.</summary>
        [UnityTest]
        public IEnumerator WithClimbOnInputOff_SteeringIntoTheWallHangs()
        {
            yield return SetUpLedge();
            rig.SetMovementSetting("ledgeClimbOnInput", false);
            yield return rig.RunUntilStill(_ => CharacterTestRig.Move(Vector3.forward), timeoutSeconds: 3f);
            Assert.That(Hanging, Is.True, "With climbing on input off, it should hang.");
        }
    }
}
