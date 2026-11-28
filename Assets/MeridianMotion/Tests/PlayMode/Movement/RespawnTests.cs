using System.Collections;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeridianMotion.Tests.Movement
{
    /// <summary>
    /// Tests of MMotionMotor.Respawn beyond the ability kit's (every ability lets go when respawned while it's under way,
    /// and the character stands still: AbilityFixture): it gives the air dashes and jumps back, stands a
    /// crouched character up, isn't carried back by
    /// the moving ground it stood on, leaves a crate it held free and where it was, lets go of a rope it held, puts every
    /// rope no one holds back at rest at once (not one someone else holds) when it's the local player's (an NPC's leaves
    /// them swinging), and works right after the character is spawned.
    /// </summary>
    [Category(TestArea.Movement)]
    public class RespawnTests : CharacterRigFixture
    {
        private static readonly Vector3 Point = new(20f, 0f, 20f);

        private IEnumerator RespawnAndSettle(int steps = 2)
        {
            rig.Movement.Respawn(Point, Quaternion.identity);
            yield return rig.Run(steps, _ => CharacterTestRig.Idle());
        }

        private void AssertStandingStillAtThePoint()
        {
            Vector3 off = rig.Position - Point;
            Assert.That(new Vector2(off.x, off.z).magnitude, Is.LessThan(0.01f), $"The character should be where it was respawned (it's at {rig.Position}).");
            Vector3 velocity = rig.Velocity;
            Assert.That(new Vector2(velocity.x, velocity.z).magnitude, Is.LessThan(0.01f), $"The character should keep no momentum (it's moving at {velocity}).");
        }

        [UnityTest]
        public IEnumerator Respawn_AfterUsingTheAirDashAndJumps_HasThemBack()
        {
            rig.Floor();
            rig.SpawnCharacter(new Vector3(0f, 15f, 0f));
            yield return rig.Run(1, _ => CharacterTestRig.Dash(Vector3.forward));
            yield return rig.RunUntil(() => !rig.Dashing, _ => CharacterTestRig.Idle(), timeoutSeconds: 2f);
            Assume.That(rig.Movement.dash.airDashesUsed, Is.GreaterThan(0), "Test setup: the character should have used an air dash.");
            rig.Movement.jump.airJumpsUsed = rig.AirJumpCount;

            yield return RespawnAndSettle();

            Assert.That(rig.Movement.dash.airDashesUsed, Is.EqualTo(0), "Respawned on the ground, the air dashes should be back.");
            Assert.That(rig.AirJumpsLeft, Is.EqualTo(rig.AirJumpCount), "Respawned on the ground, the air jumps should be back.");
            AssertStandingStillAtThePoint();
        }

        [UnityTest]
        public IEnumerator Respawn_StandingOnAMovingPlatform_IsntCarriedBack()
        {
            rig.Floor(-5f);
            rig.Box("Pad", Point + Vector3.down * 0.5f, new Vector3(6f, 1f, 6f));
            TickedPlatform platform = rig.Platform(Vector3.zero, new Vector3(4f, 0.3f, 4f), new Vector3(1.5f, 0f, 0f), 3f, Vector3.zero);
            rig.SpawnCharacter(new Vector3(0f, 0.05f, 0f));
            yield return rig.Run(0.5f, _ => CharacterTestRig.Idle());
            Assume.That(rig.Movement.groundTransform, Is.EqualTo(platform.transform), "Test setup: the character should be standing on the platform.");

            yield return RespawnAndSettle(CharacterTestRig.StepsFor(1f));

            AssertStandingStillAtThePoint();
        }

        [UnityTest]
        public IEnumerator Respawn_HoldingACrate_LetsGo_AndTheCrateStaysWhereItIs()
        {
            rig.Floor();
            rig.Box("Pad", Point + Vector3.down * 0.5f, new Vector3(6f, 1f, 6f));
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, 0f));
            const float size = 1.5f; // As PushPullTests': one the character takes hold of.
            PushableBlock crate = rig.PushableBox(new Vector3(0f, size / 2f, rig.Position.z + rig.FrontExtent + 0.1f + size / 2f), Vector3.one * size);
            yield return rig.Run(0.1f, _ => CharacterTestRig.Idle());
            yield return rig.RunUntil(() => rig.InState(CharacterState.Grabbing), _ => CharacterTestRig.Interact(Vector3.forward), timeoutSeconds: 1f);
            Assume.That(crate.IsHeld, Is.True, "Test setup: the character should be holding the crate.");
            Vector3 where = crate.Position;

            yield return RespawnAndSettle(CharacterTestRig.StepsFor(0.5f));

            Assert.That(crate.IsHeld, Is.False, "The crate should be let go of.");
            Assert.That(Vector3.Distance(crate.Position, where), Is.LessThan(0.01f), "The crate should stay where it was.");
            AssertStandingStillAtThePoint();
        }

        [UnityTest]
        public IEnumerator Respawn_OnARope_LetsGo_AndTheRopeIsFree()
        {
            rig.Floor();
            rig.Box("Pad", Point + Vector3.down * 0.5f, new Vector3(6f, 1f, 6f));
            SwingRope rope = rig.Rope(new Vector3(0f, 10f, 0f), 8f);
            yield return rig.SpawnSettled(Vector3.zero, settleSeconds: 0f);
            float grip = rig.MovementSetting<float>("ropeGripHeight") * rig.StandingHeight;
            rig.Teleport(new Vector3(0f, 6f - grip, -1.5f));
            rig.Movement.OverrideVelocity(new Vector3(0f, 0f, 6f));
            yield return rig.RunUntil(() => rig.InState(CharacterState.RopeSwinging), _ => CharacterTestRig.Idle(), timeoutSeconds: 1f);
            Assume.That(rope.IsHeld, Is.True, "Test setup: the character should be holding the rope.");

            yield return RespawnAndSettle();

            Assert.That(rope.IsHeld, Is.False, "The rope should be let go of.");
            Assert.That(Vector3.Angle(rope.Direction, Vector3.down), Is.LessThan(1e-3f), "The rope let go of should be back at rest, hanging straight down.");
            AssertStandingStillAtThePoint();
        }

        [UnityTest]
        public IEnumerator Respawn_PutsEveryRopeNoOneHoldsBackAtRest_AtOnce_ButNotOneSomeoneElseHolds()
        {
            rig.Floor();
            rig.Box("Pad", Point + Vector3.down * 0.5f, new Vector3(6f, 1f, 6f));
            SwingRope first = rig.Rope(new Vector3(-6f, 10f, 0f), 8f), second = rig.Rope(new Vector3(6f, 10f, 0f), 6f);
            SwingRope held = rig.Rope(new Vector3(0f, 10f, 8f), 8f);
            yield return rig.SpawnSettled(Vector3.zero, settleSeconds: 0f);
            Vector3 swungOut = Quaternion.AngleAxis(30f, Vector3.right) * Vector3.down;
            // Two swinging by themselves, let go of (one still, one moving), and one someone else holds (the rope's own
            // transform standing in for another character: what holds it is only an Object to it).
            first.Hold(first, swungOut);
            first.Release(first, Vector3.zero);
            second.Hold(second, swungOut);
            second.Release(second, Vector3.forward * 3f);
            held.Hold(held.transform, swungOut);
            yield return rig.Run(0.3f, _ => CharacterTestRig.Idle());
            Assume.That(Vector3.Angle(first.Direction, Vector3.down), Is.GreaterThan(1f), "Test setup: the first rope should be swinging.");
            Assume.That(Vector3.Angle(second.Direction, Vector3.down), Is.GreaterThan(1f), "Test setup: the second rope should be swinging.");

            rig.Movement.Respawn(Point, Quaternion.identity);

            foreach (SwingRope rope in new[] { first, second })
            {
                Assert.That(Vector3.Angle(rope.Direction, Vector3.down), Is.LessThan(1e-3f), "Respawning should put a rope no one holds back at rest at once.");
                Assert.That(Vector3.Angle(rope.RenderDirection, Vector3.down), Is.LessThan(1e-3f), "It should be drawn at rest at once, not swung back across the frame.");
            }
            Assert.That(held.IsHeld, Is.True, "A rope someone else holds should stay held.");
            Assert.That(Vector3.Angle(held.Direction, swungOut), Is.LessThan(1e-3f), "A rope someone else holds should be left where it is.");

            yield return rig.Run(1, _ => CharacterTestRig.Idle());
            foreach (SwingRope rope in new[] { first, second })
            {
                Assert.That(Vector3.Angle(rope.Direction, Vector3.down), Is.LessThan(1e-3f), "Put back at rest, a rope shouldn't move on the next step.");
                Assert.That(Vector3.Angle(rope.RenderDirection, Vector3.down), Is.LessThan(1e-3f), "Put back at rest, a rope should be drawn at rest.");
            }
            held.Release(held.transform, Vector3.zero);
        }

        [UnityTest]
        public IEnumerator Respawn_OfAnNpc_LeavesASwingingRopeSwinging_ThePlayersPutsItBack()
        {
            rig.Floor();
            rig.Box("Pad", Point + Vector3.down * 0.5f, new Vector3(6f, 1f, 6f));
            SwingRope rope = rig.Rope(new Vector3(-6f, 10f, 0f), 8f);
            yield return rig.SpawnSettled(Vector3.zero, settleSeconds: 0f);
            Assume.That(rig.Controller.ControlledBy, Is.EqualTo(ControlledBy.LocalPlayer), "Test setup: the rig's character should be the local player's.");
            rope.Hold(rope, Quaternion.AngleAxis(30f, Vector3.right) * Vector3.down);
            rope.Release(rope, Vector3.forward * 3f);
            yield return rig.Run(0.3f, _ => CharacterTestRig.Idle());
            Assume.That(Vector3.Angle(rope.Direction, Vector3.down), Is.GreaterThan(1f), "Test setup: the rope should be swinging.");

            rig.Controller.ControlledBy = ControlledBy.Npc;
            Assert.That(rig.Movement.ResetsRopesOnRespawn, Is.False, "An NPC's respawn shouldn't put the ropes back.");
            Vector3 swinging = rope.Direction;
            rig.Movement.Respawn(Point, Quaternion.identity);
            Assert.That(Vector3.Angle(rope.Direction, swinging), Is.LessThan(1e-3f), "An NPC's respawn should leave a swinging rope as it was.");
            yield return rig.Run(1, _ => CharacterTestRig.Idle());
            Assert.That(Vector3.Angle(rope.Direction, Vector3.down), Is.GreaterThan(1f), "After an NPC's respawn, the rope should swing on.");

            rig.Controller.ControlledBy = ControlledBy.LocalPlayer;
            Assert.That(rig.Movement.ResetsRopesOnRespawn, Is.True, "The local player's respawn should put the ropes back.");
            rig.Movement.Respawn(Point, Quaternion.identity);
            Assert.That(Vector3.Angle(rope.Direction, Vector3.down), Is.LessThan(1e-3f), "The local player's respawn should put the rope back at rest at once.");
        }

        [UnityTest]
        public IEnumerator Respawn_Crouched_StandsUp()
        {
            rig.Floor();
            rig.Box("Pad", Point + Vector3.down * 0.5f, new Vector3(6f, 1f, 6f));
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, 0f));
            yield return rig.Run(3, _ => CharacterTestRig.Crouch());
            Assume.That(rig.InState(CharacterState.Crouching), Is.True, "Test setup: the character should be crouched.");

            yield return RespawnAndSettle(CharacterTestRig.StepsFor(0.3f));

            Assert.That(rig.InState(CharacterState.Crouching), Is.False, "Respawned where there's room, the character should stand.");
            Assert.That(rig.CurrentHeight, Is.EqualTo(rig.StandingHeight).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator Respawn_RightAfterSpawning_PutsItThere()
        {
            rig.Floor();
            rig.Box("Pad", Point + Vector3.down * 0.5f, new Vector3(6f, 1f, 6f));
            rig.SpawnCharacter(new Vector3(0f, 0.05f, 0f));

            yield return RespawnAndSettle();

            AssertStandingStillAtThePoint();
        }
    }
}
