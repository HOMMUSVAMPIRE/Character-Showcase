using System.Collections;
using System.Collections.Generic;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeridianMotion.Tests
{
    /// <summary>
    /// A fixture of tests on one level element with state of its own (T), which gets the checks every such element should
    /// pass from deriving this, as its own tests (see docs/adding-an-ability.md, Level side). The checks:
    /// - it hands its state to the SavedLevelPart on its object, and takes it back when it's disabled;
    /// - saved before it changes, or partway through, and put back, it goes on exactly as it did;
    /// - the same through bytes (what a replay's keyframe or a network would carry);
    /// - with extra physics steps that don't tick the level's clock between the others, it goes on exactly as it did: what
    ///   it does goes by the clock, and by when a thing happened, not by when it noticed (GoesByTheClock).
    /// A fixture supplies how to make the element (Make), what starts it changing (Change) and what it's like now (Look).
    /// It still needs its area's [Category(TestArea.…)]. [TestTiming] comes with CharacterRigFixture.
    /// </summary>
    public abstract class LevelPartFixture<T> : CharacterRigFixture where T : Component
    {
        /// <summary>Makes the element, in the world it needs. The character's spawned out of its way after it.</summary>
        protected abstract T Make();

        /// <summary>Starts it changing, as the game would (a switch used, a gate opened, a rope let go of).</summary>
        protected abstract void Change(T part);

        /// <summary>What it's like now, all of it that should come back: compared step by step, exactly.</summary>
        protected abstract object Look(T part);

        /// <summary>
        /// Whether it goes by the level's clock alone. False for one simulated a physics step at a time (a swinging rope, a
        /// falling crate), which the check of steps that don't tick the clock then leaves out.
        /// </summary>
        protected virtual bool GoesByTheClock => true;

        /// <summary>How many steps after Change the partway checks save it.</summary>
        protected virtual int StepsBeforeSaving => 5;

        /// <summary>How many steps the checks compare, from where they saved.</summary>
        protected virtual int StepsCompared => 40;

        // The level's elements move in Unity's physics steps, which the rig's own stepping leaves out (and its clock with them).
        protected override bool MovementOnly => false;

        private T part;

        private IEnumerator SetUp()
        {
            part = Make();
            rig.Box("Part Kit Floor", new Vector3(0f, -0.5f, -50f), new Vector3(10f, 1f, 10f));
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, -50f), settleSeconds: 0.1f);
        }

        private IEnumerator Run(int steps, List<object> looks, bool unticked = false)
        {
            for (int i = 0; i < steps; i++)
            {
                // Physics steps the rig doesn't step its character in, which don't tick the level's clock.
                if (unticked) { for (int k = 0; k <= i % 2; k++) { yield return new WaitForFixedUpdate(); } }
                yield return rig.Run(1, _ => CharacterTestRig.Idle());
                looks.Add(Look(part));
            }
        }

        private static void ExpectAlike(List<object> first, List<object> again, string what)
        {
            for (int i = 0; i < first.Count; i++) { Assert.That(again[i], Is.EqualTo(first[i]), $"{what}, step {i} should be exactly as it was."); }
        }

        [UnityTest]
        public IEnumerator Kit_ItKeepsItsStateWithItsPart_WhileItsEnabled()
        {
            yield return SetUp();
            Assert.That(part.TryGetComponent(out SavedLevelPart saved), Is.True,
                $"{typeof(T).Name} needs a SavedLevelPart beside it ([RequireComponent(typeof(SavedLevelPart))]) for its state to be saved.");
            Assert.That(saved.States, Is.Not.Empty, $"{typeof(T).Name} should hand its state over in OnEnable (SavedLevelPart.Keep).");
            Assert.That(WorldStateSnapshot.SavedParts(), Does.Contain(saved), "It should be among the level's saved parts.");
            if (part is Behaviour behaviour)
            {
                behaviour.enabled = false;
                Assert.That(saved.States, Is.Empty, $"Disabled, {typeof(T).Name} should take its state back (SavedLevelPart.Drop).");
                behaviour.enabled = true;
                Assert.That(saved.States, Is.Not.Empty, "Enabled again, it should hand it over again.");
            }
        }

        [UnityTest]
        public IEnumerator Kit_SavedAndPutBack_ItGoesOnExactlyAsItDid([Values(false, true)] bool partway, [Values(false, true)] bool throughBytes)
        {
            yield return SetUp();
            object start = Look(part);
            var looks = new List<object>();
            if (partway)
            {
                Change(part);
                yield return Run(StepsBeforeSaving, looks);
            }
            object before = Look(part);
            WorldStateSnapshot world = throughBytes ? null : WorldStateSnapshot.Save();
            byte[] bytes = throughBytes ? StateSerializer.WriteWorld() : null;
            long tick = rig.LevelTick;

            var first = new List<object>();
            if (!partway) { Change(part); }
            yield return Run(StepsCompared, first);
            Assert.That(first, Has.Some.Not.EqualTo(start), "Test setup: changing it should show in what it's like (Look).");

            rig.LevelTick = tick;
            if (throughBytes) { StateSerializer.ReadWorld(bytes); } else { world.Restore(); }
            Assert.That(Look(part), Is.EqualTo(before), "Put back, it should be as it was.");
            var again = new List<object>();
            if (!partway) { Change(part); }
            yield return Run(StepsCompared, again);
            ExpectAlike(first, again, "Put back");
        }

        [UnityTest]
        public IEnumerator Kit_WithStepsThatDontTickTheClock_ItGoesOnExactlyAsItDid()
        {
            if (!GoesByTheClock) { Assert.Ignore($"{typeof(T).Name} is simulated a physics step at a time (GoesByTheClock)."); }
            yield return SetUp();
            WorldStateSnapshot world = WorldStateSnapshot.Save();
            long tick = rig.LevelTick;
            var first = new List<object>();
            object start = Look(part);
            Change(part);
            yield return Run(StepsCompared, first);
            Assert.That(first, Has.Some.Not.EqualTo(start), "Test setup: changing it should show in what it's like (Look).");
            rig.LevelTick = tick;
            world.Restore();
            var again = new List<object>();
            Change(part);
            yield return Run(StepsCompared, again, unticked: true);
            ExpectAlike(first, again, "With extra steps between");
        }
    }
}
