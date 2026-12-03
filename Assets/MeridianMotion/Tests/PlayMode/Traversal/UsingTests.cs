using System.Collections;
using System.Collections.Generic;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace MeridianMotion.Tests.Traversal
{
    /// <summary>
    /// Tests of Using (using a switch, a LevelSwitch). The checks every ability gets come from AbilityFixture: as set up
    /// here, a press of Interact standing on a floor in front of a switch. Then: it lasts its duration and uses the switch
    /// at its Use Moment, raising Switch Used; a second use toggles it back; out of reach, behind the switch or in the air
    /// it doesn't start, nor for a Once switch that's on; of two in reach the nearer is used; the character turns to face
    /// the switch; it offers a press of Interact; saved before the use and put back, the switch and its gate go back and
    /// step on alike; and a replayed run uses the switch on the same tick, the gate moving exactly as it did.
    /// </summary>
    [Category(TestArea.Traversal)]
    public class UsingTests : AbilityFixture<Using>
    {
        // Where the switch is put: in front of the character (which stands at the origin facing +Z), facing it.
        private static readonly Vector3 SwitchAhead = new(0f, 0.8f, 0.5f);
        private LevelSwitch ahead;

        protected override IEnumerator SetUpToStart()
        {
            rig.Floor();
            ahead = rig.Switch("ahead", SwitchAhead, Vector3.back);
            yield return SpawnCharacter(new Vector3(0f, 0.05f, 0f));
        }

        protected override StepInputs InputsFor(int step) => step == 0 ? CharacterTestRig.Interact() : CharacterTestRig.Idle();

        protected override string OffSetting => "usingDuration";

        private float Duration => rig.MovementSetting<float>("usingDuration") * rig.Movement.DurationScale;
        private float UseMoment => rig.MovementSetting<float>("useMoment") * rig.Movement.DurationScale;

        /// <summary>Presses Interact at each of the given steps (held for one step, so each is a press of its own).</summary>
        private static System.Func<int, StepInputs> PressAt(params int[] steps) =>
            step => System.Array.IndexOf(steps, step) >= 0 ? CharacterTestRig.Interact() : CharacterTestRig.Idle();

        // How many ticks ago the switch was used (-1 if it hasn't been), by the level's clock (which a replay runs offset
        // to the run's ticks, ReplayClock: so not by the rig's).
        private long SinceUse() => ahead.UsedTick == LevelSwitch.NeverUsed ? -1 : LevelClock.Tick - ahead.UsedTick;

        private IEnumerator Stand()
        {
            rig.Floor();
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, 0f));
        }

        [UnityTest]
        public IEnumerator Using_LastsItsDuration_AndUsesTheSwitchAtItsUseMoment()
        {
            yield return SetUpToStart();
            int steps = 0, usedAt = -1, step = 0;
            yield return rig.Run(CharacterTestRig.StepsFor(Duration) + 5, InputsFor, _ =>
            {
                if (rig.InState(CharacterState.Using)) { steps++; }
                if (usedAt < 0 && rig.Movement.lastStep.events.HasAny(MovementEvents.SwitchUsed)) { usedAt = step; }
                step++;
            });
            Assert.That(steps, Is.EqualTo(CharacterTestRig.StepsFor(Duration)).Within(1), "Using should last its duration.");
            Assert.That(usedAt, Is.EqualTo(CharacterTestRig.StepsFor(UseMoment)).Within(1), "The switch should be used at Use Moment.");
            Assert.That(rig.Count(MovementEvents.SwitchUsed), Is.EqualTo(1));
            Assert.That(ahead.IsOn, Is.True, "Used once, a Toggle switch should be on.");
        }

        [UnityTest]
        public IEnumerator ASecondUse_TurnsAToggleBackOff()
        {
            yield return SetUpToStart();
            int second = CharacterTestRig.StepsFor(Duration) + 5;
            yield return rig.Run(second * 2, PressAt(0, second));
            Assert.That(rig.Count(MovementEvents.SwitchUsed), Is.EqualTo(2));
            Assert.That(ahead.IsOn, Is.False, "Used twice, a Toggle switch should be off again.");
        }

        [UnityTest]
        public IEnumerator OutOfReach_ItDoesntStart()
        {
            yield return Stand();
            float reach = rig.MovementSetting<float>("usingReach") * rig.Movement.HeightScale;
            LevelSwitch far = rig.Switch("far", new Vector3(0f, 0.8f, reach + 0.3f), Vector3.back);
            yield return rig.Run(0.5f, PressAt(0));
            Assert.That(rig.Count(MovementEvents.UsingStarted), Is.Zero, "A switch out of Using Reach shouldn't be used.");
            Assert.That(far.IsOn, Is.False);
        }

        [UnityTest]
        public IEnumerator BehindTheSwitch_ItDoesntStart()
        {
            yield return Stand();
            // Facing away from the character: it's behind the switch.
            LevelSwitch back = rig.Switch("back", SwitchAhead, Vector3.forward);
            yield return rig.Run(0.5f, PressAt(0));
            Assert.That(rig.Count(MovementEvents.UsingStarted), Is.Zero, "A switch can only be used from its front.");
            Assert.That(back.IsOn, Is.False);
        }

        [UnityTest]
        public IEnumerator InTheAir_ItDoesntStart()
        {
            yield return SetUpToStart();
            yield return rig.Launch(new Vector3(0f, 4f, 0f), CharacterTestRig.Idle());
            // Pressed once well clear of the floor (a step after the launch it may still be in reach of it), and run only
            // until before it lands, when the press would be buffered no longer anyway.
            yield return rig.Run(0.3f, PressAt(5));
            Assert.That(rig.Count(MovementEvents.UsingStarted), Is.Zero, "A switch is only used from the ground.");
        }

        [UnityTest]
        public IEnumerator AOnceSwitch_IsUsedOnlyOnce()
        {
            yield return SetUpToStart();
            ahead.Kind = SwitchKind.Once;
            int second = CharacterTestRig.StepsFor(Duration) + 5;
            yield return rig.Run(second * 2, PressAt(0, second));
            Assert.That(rig.Count(MovementEvents.UsingStarted), Is.EqualTo(1), "A Once switch that's on can't be used again.");
            Assert.That(ahead.IsOn, Is.True);
        }

        [UnityTest]
        public IEnumerator OfTwoInReach_TheNearerIsUsed()
        {
            yield return Stand();
            LevelSwitch nearer = rig.Switch("nearer", new Vector3(0.3f, 0.8f, 0.4f), Vector3.back);
            LevelSwitch further = rig.Switch("further", new Vector3(-0.4f, 0.8f, 0.7f), Vector3.back);
            yield return rig.Run(0.5f, PressAt(0));
            Assert.That((nearer.IsOn, further.IsOn), Is.EqualTo((true, false)), "The nearer switch should be the one used.");
        }

        /// <summary>A switch on a moving platform is found by where physics has it, not where it's drawn between steps.</summary>
        [UnityTest]
        public IEnumerator ASwitchOnAPlatform_IsFoundWherePhysicsHasIt_NotWhereItsDrawn()
        {
            yield return Stand();
            TickedPlatform platform = rig.Platform(new Vector3(0f, 0.2f, 4f), new Vector3(2f, 0.2f, 2f), new Vector3(0f, 0f, 1f), 4f, Vector3.zero);
            LevelSwitch carried = rig.Switch("carried", new Vector3(0f, 0.8f, 3.2f), Vector3.back);
            carried.transform.SetParent(platform.transform, worldPositionStays: true);
            yield return rig.Run(5, _ => CharacterTestRig.Idle());
            MMotionMotor.GetPhysicsPoseOn(carried.transform, out Vector3 at, out Quaternion facing);
            Vector3 drawn = platform.transform.position;
            platform.transform.position = drawn + new Vector3(0.1f, 0f, 0.07f);
            MMotionMotor.GetPhysicsPoseOn(carried.transform, out Vector3 drawnAt, out Quaternion drawnFacing);
            platform.transform.position = drawn;
            Assert.That((drawnAt, drawnFacing), Is.EqualTo((at, facing)), "Drawn elsewhere, it should still be where physics has it.");
            Assert.That(Vector3.Distance(at, carried.transform.position), Is.LessThan(0.1f), "And that's about where it's drawn.");
            rig.Teleport(new Vector3(at.x, 0f, at.z - 0.5f));
            Assert.That(rig.Component<Using>().FindSwitch(rig.Position, rig.Movement, out LevelSwitch found, out _) && found == carried, Is.True);
        }

        [UnityTest]
        public IEnumerator UsingASwitch_TurnsTheCharacterToFaceIt()
        {
            yield return Stand();
            // To the character's right, facing it.
            rig.Switch("right", new Vector3(0.6f, 0.8f, 0f), Vector3.left);
            yield return rig.Run(CharacterTestRig.StepsFor(Duration), PressAt(0));
            Vector3 facing = rig.Body.rotation * Vector3.forward;
            Assert.That(Vector3.Angle(facing, Vector3.right), Is.LessThan(5f), "The character should turn to face the switch it uses.");
        }

        [UnityTest]
        public IEnumerator ASwitchInReach_IsOfferedAsAPressOfInteract()
        {
            yield return SetUpToStart();
            var offers = new List<InteractionOffer>();
            InteractionOffers.Gather(rig.Movement, 0f, offers);
            InteractionOffer offer = offers.Find(o => o.target == ahead);
            Assert.That(offer.target, Is.SameAs(ahead), "A switch in reach should be offered.");
            Assert.That((offer.kind, offer.action, offer.label), Is.EqualTo((OfferKind.Press, Using.PressAction, Using.UseLabel)));
            ahead.Kind = SwitchKind.Once;
            ahead.Use();
            offers.Clear();
            InteractionOffers.Gather(rig.Movement, 0f, offers);
            Assert.That(offers.Exists(o => o.target == ahead), Is.False, "A switch that can't be used shouldn't be offered.");
        }

        [UnityTest]
        public IEnumerator SavedBeforeTheUse_AndPutBack_TheSwitchAndItsGateStepOnAlike()
        {
            yield return SetUpToStart();
            SwitchedGate gate = rig.SwitchedGate(new Vector3(0f, 1.5f, 6f), new Vector3(4f, 3f, 0.5f), new Vector3(0f, -3f, 0f), 0.5f, false, ahead);
            yield return rig.Run(2, InputsFor);
            Assume.That(rig.InState(CharacterState.Using) && !ahead.IsOn, Is.True, "Test setup: under way, before the use.");
            MovementStateSnapshot saved = rig.Movement.SaveState();
            WorldStateSnapshot world = WorldStateSnapshot.Save();
            long tick = rig.LevelTick;

            int steps = CharacterTestRig.StepsFor(Duration + 0.6f);
            var first = new List<(long, Vector3)>();
            yield return rig.Run(steps, _ => CharacterTestRig.Idle(), _ => first.Add((ahead.UsedTick, gate.GetComponent<Rigidbody>().position)));
            Assume.That(ahead.IsOn, Is.True, "Test setup: the switch should have been used.");

            rig.Movement.RestoreState(saved);
            world.Restore();
            rig.LevelTick = tick;
            Assert.That(ahead.IsOn, Is.False, "Put back, the switch should be off again.");
            var again = new List<(long, Vector3)>();
            yield return rig.Run(steps, _ => CharacterTestRig.Idle(), _ => again.Add((ahead.UsedTick, gate.GetComponent<Rigidbody>().position)));
            Assert.That(again, Is.EqualTo(first), "Put back, the switch should be used on the same tick, and the gate move exactly as it did.");
        }

        [UnityTest]
        public IEnumerator AReplayedRun_UsesTheSwitchOnTheSameTick_AndTheGateMovesAlike()
        {
            yield return SetUpToStart();
            SwitchedGate gate = rig.SwitchedGate(new Vector3(0f, 1.5f, 6f), new Vector3(4f, 3f, 0.5f), new Vector3(0f, -3f, 0f), 0.5f, false, ahead);
            var recorder = new GameObject("Replay Recorder").AddComponent<ReplayRecorder>();
            try
            {
                recorder.Attach(rig.Controller);
                int second = CharacterTestRig.StepsFor(Duration) + 20;
                int steps = second + CharacterTestRig.StepsFor(Duration + 0.8f);
                // Uses the switch, walks a little, comes back and uses it again.
                StepInputs Script(int step)
                {
                    if (step == 0 || step == second) { return CharacterTestRig.Interact(); }
                    if (step > CharacterTestRig.StepsFor(Duration) && step < second - 10) { return CharacterTestRig.Move(Vector3.left); }
                    return CharacterTestRig.Idle();
                }
                var first = new List<(Vector3, long, Vector3)>();
                yield return rig.Run(steps, Script, _ => first.Add((rig.Position, SinceUse(), gate.GetComponent<Rigidbody>().position)));
                Assume.That(rig.Count(MovementEvents.SwitchUsed), Is.GreaterThanOrEqualTo(1), "Test setup: the switch should be used.");

                Assert.That(recorder.Play(recorder.CurrentRun()), Is.True);
                Assert.That(ahead.IsOn, Is.False, "Played, the switch should be put back as the run began.");
                var again = new List<(Vector3, long, Vector3)>();
                yield return rig.RunWithSource(steps, recorder.PlaybackSource, _ => again.Add((rig.Position, SinceUse(), gate.GetComponent<Rigidbody>().position)));
                for (int i = 0; i < first.Count; i++)
                {
                    Assert.That(again[i], Is.EqualTo(first[i]), $"The replay should use the switch and move the gate exactly as the run did (step {i}).");
                }
            }
            finally { Object.Destroy(recorder.gameObject); }
        }
    }
}
