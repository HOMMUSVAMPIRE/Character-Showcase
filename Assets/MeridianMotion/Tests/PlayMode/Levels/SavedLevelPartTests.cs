using System;
using System.Collections;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.TestTools;

namespace MeridianMotion.Tests.Levels
{
    /// <summary>The level-part kit (LevelPartFixture) on ropes.</summary>
    [Category(TestArea.Levels)]
    public class SwingRopePartTests : LevelPartFixture<SwingRope>
    {
        protected override SwingRope Make() => rig.Rope(new Vector3(0f, 6f, 0f), 4f);

        protected override void Change(SwingRope part)
        {
            part.Hold(part, new Vector3(0.6f, -1f, 0.2f));
            part.Release(part, new Vector3(0f, 0f, 2f));
        }

        protected override object Look(SwingRope part) => (part.Direction, part.Tip, part.IsHeld);
        protected override bool GoesByTheClock => false;
    }

    /// <summary>The level-part kit (LevelPartFixture) on pushable crates: falling.</summary>
    [Category(TestArea.Levels)]
    public class PushableBlockPartTests : LevelPartFixture<PushableBlock>
    {
        protected override PushableBlock Make()
        {
            rig.Box("Crate Floor", new Vector3(0f, -0.5f, 0f), new Vector3(10f, 1f, 10f));
            return rig.PushableBox(new Vector3(0f, 0.5f, 0f), Vector3.one);
        }

        protected override void Change(PushableBlock part) => part.Teleport(new Vector3(1f, 4f, 0f));
        protected override object Look(PushableBlock part) => (part.Position, part.IsHeld);
        protected override bool GoesByTheClock => false;
    }

    /// <summary>The level-part kit (LevelPartFixture) on shortcut gates.</summary>
    [Category(TestArea.Levels)]
    public class ShortcutGatePartTests : LevelPartFixture<ShortcutGate>
    {
        protected override ShortcutGate Make() => rig.Gate("kit", new Vector3(0f, 1.5f, 0f), new Vector3(4f, 3f, 0.5f), new Vector3(0f, -3f, 0f));
        protected override void Change(ShortcutGate part) => part.Open();
        protected override object Look(ShortcutGate part) => (part.IsOpen, part.GetComponent<Rigidbody>().position);
    }

    /// <summary>The level-part kit (LevelPartFixture) on switches: a momentary one, which goes off by itself.</summary>
    [Category(TestArea.Levels)]
    public class LevelSwitchPartTests : LevelPartFixture<LevelSwitch>
    {
        protected override LevelSwitch Make() => rig.Switch("kit", Vector3.up, Vector3.back, SwitchKind.Momentary, holdSeconds: 0.4f);
        protected override void Change(LevelSwitch part) => part.Use();
        protected override object Look(LevelSwitch part) => (part.IsOn, part.UsedTick);
    }

    /// <summary>The level-part kit (LevelPartFixture) on switched gates: following a momentary switch open and shut again.</summary>
    [Category(TestArea.Levels)]
    public class SwitchedGatePartTests : LevelPartFixture<SwitchedGate>
    {
        private LevelSwitch button;

        protected override SwitchedGate Make()
        {
            button = rig.Switch("kit", Vector3.up, Vector3.back, SwitchKind.Momentary, holdSeconds: 0.3f);
            return rig.SwitchedGate(new Vector3(0f, 1.5f, 4f), new Vector3(4f, 3f, 0.5f), new Vector3(0f, -3f, 0f), 0.25f, false, button);
        }

        protected override void Change(SwitchedGate part) => button.Use();
        // Where it is by the clock: its body is there as of the last physics step, which an extra one moves on a step early.
        protected override object Look(SwitchedGate part) => (part.IsOpening, part.PositionAt(rig.LevelTick));
    }

    /// <summary>An element of a project's own: how far it's been wound, by the clock, since it was let go.</summary>
    public class OwnElement : MonoBehaviour
    {
        public UnityEvent onLetGo = new();
        public float speed = 2f;

        private sealed class State
        {
            public long letGoTick = long.MinValue / 4;
            public int[] times = new int[1];
        }

        private readonly State state = new();

        public int Times => state.times[0];
        public float Turned => state.times[0] == 0 ? 0f : (float)LevelClock.SecondsAt(LevelClock.Tick - state.letGoTick) * speed;

        public void LetGo()
        {
            state.letGoTick = LevelClock.Tick;
            state.times[0]++;
            onLetGo.Invoke();
        }

        public void KeepAgain(object other) => SavedLevelPart.Keep(this, other);
        public void KeepASecond() => SavedLevelPart.Keep(this, new State());

        private void OnEnable() => SavedLevelPart.Keep(this, state);
        private void OnDisable() => SavedLevelPart.Drop(this, state);
    }

    /// <summary>
    /// SavedLevelPart on an element that isn't the package's (a project's own, as a package user would make): the kit on it;
    /// its UnityEvent's listeners and its settings left as they are when its state's put back; unsaved without a part; and
    /// what can't be kept refused.
    /// </summary>
    [Category(TestArea.Levels)]
    public class SavedLevelPartTests : LevelPartFixture<OwnElement>
    {
        private OwnElement New(bool saved)
        {
            GameObject obj = rig.Track(new GameObject("Own Element"));
            if (saved) { obj.AddComponent<SavedLevelPart>(); }
            return obj.AddComponent<OwnElement>();
        }

        protected override OwnElement Make() => New(saved: true);
        protected override void Change(OwnElement part) => part.LetGo();
        protected override object Look(OwnElement part) => (part.Times, part.Turned);

        [UnityTest]
        public IEnumerator PuttingItBack_LeavesItsEventsAndSettings()
        {
            OwnElement element = New(saved: true);
            yield return null;
            WorldStateSnapshot world = WorldStateSnapshot.Save();
            byte[] bytes = StateSerializer.WriteWorld();
            int heard = 0;
            element.onLetGo.AddListener(() => heard++);
            element.speed = 5f;
            element.LetGo();
            world.Restore();
            StateSerializer.ReadWorld(bytes);
            Assert.That(element.Times, Is.Zero, "Its state should be put back.");
            Assert.That(element.speed, Is.EqualTo(5f), "A setting isn't state: it should be left.");
            element.LetGo();
            Assert.That(heard, Is.EqualTo(2), "A listener added since should still be there.");
        }

        [UnityTest]
        public IEnumerator WithoutAPart_ItWorks_Unsaved()
        {
            OwnElement element = New(saved: false);
            yield return null;
            WorldStateSnapshot world = WorldStateSnapshot.Save();
            element.LetGo();
            world.Restore();
            Assert.That(element.Times, Is.EqualTo(1), "With no SavedLevelPart beside it, its state isn't saved or put back.");
        }

        /// <summary>An element disabled since a state was saved doesn't stop it being read: its own state is put back, for when it's enabled.</summary>
        [UnityTest]
        public IEnumerator AnElementDisabledSince_IsStillPutBack()
        {
            OwnElement element = New(saved: true);
            yield return null;
            element.LetGo();
            byte[] bytes = StateSerializer.WriteWorld();
            element.LetGo();
            element.gameObject.SetActive(false);
            Assert.That(WorldStateSnapshot.SavedParts(), Is.Empty, "Disabled, it isn't saved.");
            Assert.DoesNotThrow(() => StateSerializer.ReadWorld(bytes));
            element.gameObject.SetActive(true);
            Assert.That(element.Times, Is.EqualTo(1));
        }

        /// <summary>
        /// A level's state written in format 1, before SavedLevelPart (an older replay's), is still read: written here as it
        /// was, every field of each component in order. A state's field renamed would be passed over without a word otherwise.
        /// </summary>
        [UnityTest]
        public IEnumerator AStateOfFormat1_IsStillRead()
        {
            SwingRope rope = rig.Rope(new Vector3(0f, 6f, 0f), 4f);
            PushableBlock crate = rig.PushableBox(new Vector3(5f, 0.5f, 0f), Vector3.one);
            ShortcutGate gate = rig.Gate("old", new Vector3(10f, 1.5f, 0f), Vector3.one, Vector3.down);
            yield return null;
            Vector3 down = new Vector3(0.6f, -0.8f, 0f), cratePosition = new(5f, 3f, 1f);
            const byte nothing = 0, kept = 7;
            using var stream = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                void V(Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
                void Q() { w.Write(0f); w.Write(0f); w.Write(0f); w.Write(1f); }
                w.Write(System.Text.Encoding.ASCII.GetBytes("CSWS"));
                w.Write(1);
                w.Write(3);
                w.Write(StableId.Of(crate.transform)); w.Write((byte)0);
                w.Write(nothing); w.Write(nothing); w.Write(true); w.Write(-1); w.Write(2.5f); w.Write(20f); w.Write(kept);
                w.Write(nothing); w.Write(77L); w.Write(30f); V(cratePosition); w.Write(1f);
                V(cratePosition); Q();
                w.Write(StableId.Of(rope.transform)); w.Write((byte)1);
                w.Write(true); V(down); w.Write(false); V(down); Q(); w.Write(nothing); w.Write(4f); w.Write(nothing); w.Write(kept);
                V(Vector3.down); w.Write(5L); w.Write(1f); w.Write(0.07f); V(Vector3.forward);
                V(rope.transform.position); Q();
                w.Write(StableId.Of(gate.transform)); w.Write((byte)2);
                w.Write(nothing); V(gate.transform.position); w.Write((byte)4); w.Write("old"); w.Write(0.5f); w.Write(123L);
                V(gate.transform.position); V(gate.transform.position); Q(); V(Vector3.down);
                V(gate.transform.position); Q();
            }
            StateSerializer.ReadWorld(stream.ToArray());
            Assert.That(crate.Position, Is.EqualTo(cratePosition));
            Assert.That(rope.Direction, Is.EqualTo(down));
            Assert.That(gate.OpenedTick, Is.EqualTo(123L));
            // The rest of each state, by the names format 1 wrote: every one must still be a field of it.
            foreach ((Component part, string[] names) in new (Component, string[])[]
            {
                (crate, new[] { "fallSpeed", "holder", "lastMoveTick", "position" }),
                (rope, new[] { "direction", "holder", "previousDirection", "snapshotTick", "tipVelocity" }),
                (gate, new[] { "currentPosition", "openedTick", "previousPosition" }),
            })
            {
                object state = part.GetComponent<SavedLevelPart>().States[0];
                foreach (string name in names) { Assert.That(state.GetType().GetField(name), Is.Not.Null, $"{part.GetType().Name}'s {name}"); }
            }
        }

        [Test]
        public void WhatCantBeKept_IsRefused()
        {
            OwnElement element = New(saved: true);
            Assert.Throws<ArgumentException>(() => element.KeepAgain(element), "A Unity object isn't a state.");
            Assert.Throws<ArgumentException>(() => element.KeepAgain(null));
            Assert.Throws<ArgumentException>(() => element.KeepAgain("text"));
            Assert.Throws<ArgumentException>(() => element.KeepAgain(3));
            Assert.Throws<ArgumentException>(() => element.KeepASecond(), "Two of a class on one object couldn't be told apart.");
        }
    }
}
