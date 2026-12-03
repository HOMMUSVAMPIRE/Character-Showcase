using System.Collections;
using System.Collections.Generic;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeridianMotion.Tests.Levels
{
    /// <summary>
    /// Tests of switches (LevelSwitch, LevelSwitchEvents) and the gates they open (SwitchedGate), used from code (the
    /// character's use of them is UsingTests'): a Toggle goes on and off, a Once only on, a Momentary on for its Hold
    /// Seconds by the level's clock, then off by itself, raising AnyChanged once each way; a Toggle that starts on starts
    /// its gate open; a switched gate opens while its switch is on and closes again, turning around from where it had got
    /// to; with Needs Every Switch it waits for all of them; a switch's events are raised for it alone; and a switch's and
    /// its gate's state are saved and put back with the level's moving parts (WorldStateSnapshot, StateSerializer.WriteWorld).
    /// </summary>
    [Category(TestArea.Levels)]
    public class LevelSwitchTests : CharacterRigFixture
    {
        private static readonly Vector3 GateCenter = new(0f, 1.5f, 5f), GateSize = new(4f, 3f, 0.5f), Down = new(0f, -3f, 0f);
        private const float OpenTime = 0.5f;

        private LevelSwitch MakeSwitch(SwitchKind kind = SwitchKind.Toggle, string id = "switch", float hold = 1f) =>
            rig.Switch(id, new Vector3(0f, 1f, 0f), Vector3.back, kind, hold);

        private SwitchedGate MakeGate(bool needsEvery, params LevelSwitch[] switches) =>
            rig.SwitchedGate(GateCenter, GateSize, Down, OpenTime, needsEvery, switches);

        private float GateDrop(SwitchedGate gate) => GateCenter.y - gate.GetComponent<Rigidbody>().position.y;

        private IEnumerator Idle(float seconds) => rig.Run(seconds, _ => CharacterTestRig.Idle());

        [Test]
        public void AToggle_GoesOnAndOff_AndAOnceSwitch_OnlyOn()
        {
            LevelSwitch toggle = MakeSwitch();
            Assert.That(toggle.Use() && toggle.IsOn, Is.True);
            Assert.That(toggle.Use() && !toggle.IsOn, Is.True, "A second use should turn a Toggle off.");
            LevelSwitch once = MakeSwitch(SwitchKind.Once, "once");
            Assert.That(once.Use() && once.IsOn, Is.True);
            Assert.That(once.CanUse || once.Use(), Is.False, "A Once switch that's on can't be used again.");
            Assert.That(once.IsOn, Is.True);
        }

        [UnityTest]
        public IEnumerator AMomentarySwitch_IsOnForItsHold_ThenGoesOffByItself_RaisingAnyChangedOnceEachWay()
        {
            rig.Floor();
            const float hold = 0.5f;
            LevelSwitch button = MakeSwitch(SwitchKind.Momentary, hold: hold);
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, -1f));
            var changes = new List<bool>();
            void Changed(LevelSwitch s) { if (s == button) { changes.Add(s.IsOn); } }
            LevelSwitch.AnyChanged += Changed;
            try
            {
                button.Use();
                long used = button.UsedTick;
                yield return rig.RunUntil(() => !button.IsOn, _ => CharacterTestRig.Idle(), timeoutSeconds: hold + 1f);
                long held = rig.LevelTick - used;
                Assert.That(held, Is.EqualTo(CharacterTestRig.StepsFor(hold)).Within(1), "A Momentary switch should stay on for its Hold Seconds.");
                yield return Idle(0.1f);
                Assert.That(changes, Is.EqualTo(new[] { true, false }), "AnyChanged should be raised as it goes on and as it goes off, once each.");
            }
            finally { LevelSwitch.AnyChanged -= Changed; }
        }

        [UnityTest]
        public IEnumerator ASwitchedGate_OpensWhileItsSwitchIsOn_AndClosesAgain()
        {
            rig.Floor();
            LevelSwitch lever = MakeSwitch();
            SwitchedGate gate = MakeGate(false, lever);
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, -1f));
            Assert.That(GateDrop(gate), Is.EqualTo(0f).Within(1e-4f), "Its switch off, the gate should be shut.");
            lever.Use();
            yield return Idle(OpenTime + 0.2f);
            Assert.That(GateDrop(gate), Is.EqualTo(-Down.y).Within(1e-3f), "Its switch on, the gate should open all the way.");
            lever.Use();
            yield return Idle(OpenTime + 0.2f);
            Assert.That(GateDrop(gate), Is.EqualTo(0f).Within(1e-3f), "Its switch off again, the gate should close.");
        }

        [UnityTest]
        public IEnumerator ASwitchedGate_TurnedAroundPartway_GoesBackFromWhereItGotTo()
        {
            rig.Floor();
            LevelSwitch lever = MakeSwitch();
            SwitchedGate gate = MakeGate(false, lever);
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, -1f));
            lever.Use();
            yield return Idle(OpenTime / 2f);
            float partway = gate.Openness;
            Assume.That(partway, Is.InRange(0.2f, 0.8f), "Test setup: partway open.");
            float before = GateDrop(gate);
            lever.Use();
            yield return rig.Run(1, _ => CharacterTestRig.Idle());
            // At most a step's travel at its fastest (the easing's middle, half as fast again as its average).
            float step = 1.5f * -Down.y / OpenTime * Time.fixedDeltaTime;
            Assert.That(Mathf.Abs(GateDrop(gate) - before), Is.LessThanOrEqualTo(step + 1e-4f), "Turned around, the gate shouldn't jump.");
            Assert.That(gate.IsOpening, Is.False);
            // Back from where it got to: shut in about as long as it had been opening.
            yield return Idle(partway * OpenTime + 0.1f);
            Assert.That(gate.Openness, Is.EqualTo(0f), "It should be shut again in as long as it had opened for.");
        }

        [UnityTest]
        public IEnumerator NeedingEverySwitch_TheGateWaitsForAllOfThem()
        {
            rig.Floor();
            LevelSwitch a = MakeSwitch(id: "a"), b = MakeSwitch(id: "b");
            SwitchedGate gate = MakeGate(true, a, b);
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, -1f));
            a.Use();
            yield return Idle(OpenTime + 0.1f);
            Assert.That(gate.Openness, Is.EqualTo(0f), "One switch of two on, the gate should stay shut.");
            b.Use();
            yield return Idle(OpenTime + 0.1f);
            Assert.That(gate.Openness, Is.EqualTo(1f), "Both on, the gate should open.");
        }

        [UnityTest]
        public IEnumerator AToggleThatStartsOn_StartsItsGateOpen()
        {
            rig.Floor();
            LevelSwitch lever = MakeSwitch();
            lever.StartsOn = true;
            SwitchedGate gate = MakeGate(false, lever);
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, -1f), settleSeconds: 0.05f);
            Assert.That(lever.IsOn, Is.True);
            Assert.That(gate.Openness, Is.EqualTo(1f), "A gate whose switch starts on should start open, not open as the level starts.");
        }

        [UnityTest]
        public IEnumerator ASwitchsEvents_AreRaisedForItAlone()
        {
            rig.Floor();
            LevelSwitch lever = MakeSwitch(), other = MakeSwitch(id: "other");
            var events = lever.gameObject.AddComponent<LevelSwitchEvents>();
            int used = 0, on = 0, off = 0;
            events.OnUsed.AddListener(() => used++);
            events.OnTurnedOn.AddListener(() => on++);
            events.OnTurnedOff.AddListener(() => off++);
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, -1f));
            lever.Use();
            other.Use();
            lever.Use();
            Assert.That((used, on, off), Is.EqualTo((2, 1, 1)), "A switch's events should be raised for its own uses, not another's.");
        }

        [UnityTest]
        public IEnumerator ASwitchAndItsGate_AreSavedAndPutBack_WithTheLevel()
        {
            rig.Floor();
            LevelSwitch lever = MakeSwitch();
            SwitchedGate gate = MakeGate(false, lever);
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, -1f));
            WorldStateSnapshot shut = WorldStateSnapshot.Save();
            byte[] shutBytes = StateSerializer.WriteWorld();
            lever.Use();
            yield return Idle(OpenTime / 2f);
            float partway = gate.Openness;
            byte[] partwayBytes = StateSerializer.WriteWorld();

            shut.Restore();
            Assert.That((lever.IsOn, gate.Openness), Is.EqualTo((false, 0f)), "Put back, the switch should be off and the gate shut.");
            StateSerializer.ReadWorld(partwayBytes);
            Assert.That((lever.IsOn, gate.IsOpening), Is.EqualTo((true, true)), "Read back, the switch should be on and the gate opening.");
            Assert.That(gate.Openness, Is.EqualTo(partway), "Read back, the gate should be as far open as it was.");
            StateSerializer.ReadWorld(shutBytes);
            Assert.That((lever.IsOn, gate.Openness), Is.EqualTo((false, 0f)), "Read back, the switch should be off and the gate shut.");
        }
    }
}
