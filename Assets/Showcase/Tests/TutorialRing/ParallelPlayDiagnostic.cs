using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using MeridianMotion.Characters;
using MeridianMotion.Showcase.TutorialRing;
using MeridianMotion.Tests;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace MeridianMotion.Showcase.Tests.TutorialRing
{
    /// <summary>
    /// A diagnostic, not a test (Explicit: run only by name, -testFilter ParallelPlayDiagnostic): how much faster the
    /// route player could play the Tutorial Ring with several characters at once. It plays the built scene (silent:
    /// SilentScene) as the route test does, with 1, 2, 4 and 8 characters sprinting in circles on the hub, and times a
    /// run of physics steps for each: if most of a step is the scene's own cost, more characters cost little and
    /// playing sections side by side pays. Written to Logs/RouteChecks/parallel.txt.
    /// </summary>
    [Category(TestArea.Levels)]
    [TestTiming]
    public class ParallelPlayDiagnostic
    {
        /// <summary>The steps timed for each count of characters, after a few to settle.</summary>
        private const int Measured = 1500, Settle = 100;
        private static readonly int[] Counts = { 1, 2, 4, 8 };

        private readonly TutorialRingScene ring = new();
        private readonly List<GameObject> extras = new();

        /// <summary>Sprints in a circle, its own phase apart from the others'.</summary>
        private sealed class Circling : CharacterInputSource
        {
            public float phase;

            public override CharacterInputFrame FrameFor(uint tick, MMotionMotor character)
            {
                float a = phase + tick * 0.02f;
                return new CharacterInputFrame { tick = tick, move = new Vector2(Mathf.Sin(a), Mathf.Cos(a)), held = InputButtons.Sprint };
            }
        }

        [UnityTest, Explicit("A diagnostic: run it by name.")]
        public IEnumerator TimesStepsWithMoreCharacters()
        {
#if UNITY_EDITOR
            RunByName.Require("ParallelPlayDiagnostic");
            yield return ring.Load(hidePrompts: true);
            ring.WithoutGhosts();
            CharacterSpawner spawner = ring.Spawner;
            MMotionCharacter player = spawner.PlayerCharacter.GetComponent<MMotionCharacter>();
            player.InputSource = player.gameObject.AddComponent<Circling>();

            var report = new StringBuilder("Characters | Steps a second (real time) | Real time a step (ms) | Character steps a second\n");
            double alone = 0;
            foreach (int count in Counts)
            {
                while (extras.Count + 1 < count)
                {
                    GameObject extra = spawner.SpawnUnannounced(0, ControlledBy.Npc);
                    Assert.That(extra, Is.Not.Null, "An extra character should spawn.");
                    var circling = extra.AddComponent<Circling>();
                    circling.phase = extras.Count * 0.7f;
                    extra.GetComponent<MMotionCharacter>().InputSource = circling;
                    extras.Add(extra);
                }
                for (int i = 0; i < Settle; i++) { yield return new WaitForFixedUpdate(); }
                var clock = Stopwatch.StartNew();
                for (int i = 0; i < Measured; i++) { yield return new WaitForFixedUpdate(); }
                clock.Stop();
                double perSecond = Measured / clock.Elapsed.TotalSeconds;
                if (count == 1) { alone = perSecond; }
                report.AppendLine($"{count} | {perSecond:0} | {1000.0 / perSecond:0.00} | {perSecond * count:0} ({perSecond * count / alone:0.0}x one character's)");
            }
            string logs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "RouteChecks"));
            Directory.CreateDirectory(logs);
            File.WriteAllText(Path.Combine(logs, "parallel.txt"), report.ToString());
            Debug.Log($"[Parallel play] {report}");
#else
            Assert.Ignore("Editor only.");
            yield break;
#endif
        }

        [UnityTearDown]
        public IEnumerator UnloadTheScene()
        {
            foreach (GameObject extra in extras) { if (extra != null) { Object.Destroy(extra); } }
            extras.Clear();
            yield return ring.Unload();
        }
    }
}
