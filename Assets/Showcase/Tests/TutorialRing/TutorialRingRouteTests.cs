using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MeridianMotion.Characters;
using MeridianMotion.Showcase.TutorialRing;
using MeridianMotion.Tests;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace MeridianMotion.Showcase.Tests.TutorialRing
{
    /// <summary>
    /// The Tutorial Ring's played route (S15): its route plan (Tools/LevelSpec/routes/TutorialRing.plan.json, which its
    /// script writes) played through in the built scene by the route player (RoutePlayer), every crossing's timed presses
    /// searched for their windows and every move that mustn't get across tried. Holds each crossing to its lock: its
    /// intended way gets across for every press within the reaction window, and none of its variants gets across at all.
    /// The other ways through (the mastery lines: optional expert tech) are played and reported the same way, without
    /// failing the check.
    /// Saves what it played (SavedRoute: Tools/LevelSpec/routes/TutorialRing.route.json and a replay per section), and
    /// replays a section whose plan and tuning are unchanged rather than searching it again, so only a changed section is
    /// slow. MERIDIAN_MOTION_ROUTE_SECTIONS (section ids, comma-separated) plays only those; MERIDIAN_MOTION_ROUTE_SEARCH=1
    /// searches every section again.
    /// </summary>
    [Category(TestArea.Levels)]
    [TestTiming]
    public class TutorialRingRouteTests
    {
        private const string ScenePath = "Assets/Showcase/Scenes/TutorialRing/TutorialRing.unity";
        private const string SceneName = "TutorialRing";
        /// <summary>How many characters play the route side by side (MERIDIAN_MOTION_ROUTE_LANES to change it): the most a
        /// step's cost allowed for (ParallelPlayDiagnostic: about 3.4 times one character's throughput with eight).</summary>
        private const int Lanes = 8;
        private readonly List<GameObject> extras = new();
        private readonly List<RouteSection> running = new();

        /// <summary>Hosts the lanes' coroutines.</summary>
        private sealed class LaneHost : MonoBehaviour { }
        private Scene scene;
        private FrameTimeLimit fasterThanRealTime;
        private MMotionCharacter player;
        private bool promptsWereHidden;
        // The volume before the scene was loaded (SilentScene): it plays silent.
        private float volumeWas = 1f;

        [UnitySetUp]
        public IEnumerator LoadTheScene()
        {
            volumeWas = SilentScene.Mute();
            promptsWereHidden = TutorialPromptPresenter.Hidden;
            TutorialPromptPresenter.Hidden = true;
#if UNITY_EDITOR
            AsyncOperation loading = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
#else
            AsyncOperation loading = SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive);
#endif
            while (!loading.isDone) { yield return null; }
            scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(scene);
            fasterThanRealTime = FrameTimeLimit.Start(CharacterTestRig.TimeScale, CharacterTestRig.MaxFrameTime);
            CharacterSpawner spawner = Object.FindAnyObjectByType<CharacterSpawner>();
            Assert.That(spawner, Is.Not.Null, "The scene should be set up (Set Up Scene) with a spawner.");
            float giveUp = Time.realtimeSinceStartup + 20f;
            while (spawner.PlayerCharacter == null && Time.realtimeSinceStartup < giveUp) { yield return null; }
            Assert.That(spawner.PlayerCharacter, Is.Not.Null, "The player's character should spawn.");
            player = spawner.PlayerCharacter.GetComponent<MMotionCharacter>();
            // The lessons' ghosts and their recording are the player's, not the route's: the route's falls would show them.
            foreach (LessonGhost ghost in Object.FindObjectsByType<LessonGhost>()) { ghost.enabled = false; }
            foreach (TutorialGhostRecorder recorder in Object.FindObjectsByType<TutorialGhostRecorder>()) { recorder.enabled = false; }
        }

        [UnityTearDown]
        public IEnumerator UnloadTheScene()
        {
            foreach (GameObject extra in extras) { if (extra != null) { Object.Destroy(extra); } }
            extras.Clear();
            running.Clear();
            RoutePlayer.ForgetAll();
            RoutePlayer.ReleaseClock();
            if (fasterThanRealTime != null) { Object.Destroy(fasterThanRealTime.gameObject); }
            if (scene.IsValid() && scene.isLoaded)
            {
                AsyncOperation unloading = SceneManager.UnloadSceneAsync(scene);
                while (unloading != null && !unloading.isDone) { yield return null; }
            }
            TutorialPromptPresenter.Hidden = promptsWereHidden;
            SilentScene.Restore(volumeWas);
        }

        [UnityTest, Timeout(4 * 60 * 60 * 1000)]
        public IEnumerator TheRoute_GetsThroughEveryCrossing_HoldingItsLocks()
        {
            yield return new WaitForFixedUpdate();
            RoutePlan plan = RoutePlan.Load(Path.Combine(RoutePlan.Folder, $"{SceneName}.plan.json"));
            Assert.That(float.IsNaN(plan.sections[0].steps[0].pressAt), Is.True,
                "Test setup: a route step's unset numbers should read as NaN (JsonUtility keeping the class's defaults).");
            string only = Environment.GetEnvironmentVariable("MERIDIAN_MOTION_ROUTE_SECTIONS");
            var sections = new HashSet<string>((only ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()));
            bool searchAll = Environment.GetEnvironmentVariable("MERIDIAN_MOTION_ROUTE_SEARCH") == "1";

            SavedRoute saved = SavedRoute.Load(SceneName);
            string tuning = player.GetComponent<MMotionMotor>().TuningFingerprint().ToString();
            var reports = new Dictionary<string, string>();
            var failures = new List<string>();
            var notes = new List<string>();
            float started = Time.realtimeSinceStartup;

            // The sections to play, the longest first (the course's stretches, then their mastery lines, which start from
            // them, then the lessons), so the lanes finish together; reported in the plan's order.
            // A section that goes by the level's clock (the roll lesson's blockers) plays first and alone: its tries set
            // the clock back, and ropes and crates elsewhere read it.
            var waiting = plan.sections.Where(section => sections.Count == 0 || sections.Contains(section.id))
                .OrderBy(section => section.usesClock ? 0 : section.id.StartsWith("C") ? section.line == "main" ? 1 : 2 : 3).ToList();
            var finished = new HashSet<string>();
            bool clockTaken = false;
            bool Ready(RouteSection section) =>
                (string.IsNullOrEmpty(section.followsSection) || finished.Contains(section.followsSection)
                 || !waiting.Concat(running).Any(other => other.id == section.followsSection))
                && !clockTaken && !(section.usesClock && running.Count > 0);

            // Lanes: the player's character, and more spawned (unannounced, as the lessons' ghosts are), each with its own
            // route player, playing sections side by side (each saves and restores only its own section's level parts).
            int lanes = int.TryParse(Environment.GetEnvironmentVariable("MERIDIAN_MOTION_ROUTE_LANES"), out int asked) && asked > 0 ? asked : Lanes;
            // Every lane's character an NPC, the player's switched off: a player's respawn resets every rope in the level
            // that nobody holds (MMotionMotor.Respawn), which would reach into other lanes' sections.
            var players = new List<RoutePlayer>();
            var characters = new List<MMotionCharacter>();
            player.enabled = false;
            CharacterSpawner spawner = Object.FindAnyObjectByType<CharacterSpawner>();
            for (int i = 0; i < Mathf.Min(lanes, Math.Max(1, waiting.Count)); i++)
            {
                GameObject extra = spawner.SpawnUnannounced(0, ControlledBy.Npc);
                Assert.That(extra, Is.Not.Null, "An extra route character should spawn.");
                extra.name = $"Route Character {i + 1}";
                extras.Add(extra);
                players.Add(new RoutePlayer(extra.GetComponent<MMotionCharacter>()));
                characters.Add(extra.GetComponent<MMotionCharacter>());
            }

            string error = null;
            void Logged(string message, string stack, LogType type) { if (type == LogType.Exception && error == null) { error = $"{message}\n{stack}"; } }
            Application.logMessageReceived += Logged;
            var host = new GameObject("Route Lanes").AddComponent<LaneHost>();
            extras.Add(host.gameObject);
            int busy = 0;

            // A lane with nothing to play switches its character off (a character still costs its share of each step
            // standing idle), and back on for its next section.
            void Playing(MMotionCharacter character, bool on) => character.gameObject.SetActive(on);

            IEnumerator Lane(RoutePlayer route, MMotionCharacter character)
            {
                while (true)
                {
                    RouteSection section = waiting.FirstOrDefault(Ready);
                    if (section == null)
                    {
                        Playing(character, false);
                        if (waiting.Count == 0) { break; }
                        yield return new WaitForFixedUpdate();
                        continue;
                    }
                    Playing(character, true);
                    waiting.Remove(section);
                    running.Add(section);
                    if (section.usesClock) { clockTaken = true; }
                    SavedSection old = saved.Section(section.id);
                    SavedSection played = null;
                    float sectionStarted = Time.realtimeSinceStartup;
                    SavedSection follows = string.IsNullOrEmpty(section.followsSection) ? null : saved.Section(section.followsSection);
                    yield return route.PlaySection(SceneName, section, old, tuning, searchAll, p => played = p, follows);
                    bool replayed = ReferenceEquals(played, old);
                    saved.sections.RemoveAll(s => s.id == section.id);
                    saved.sections.Add(played);
                    saved.sections.Sort((a, b) => Array.FindIndex(plan.sections, s => s.id == a.id).CompareTo(Array.FindIndex(plan.sections, s => s.id == b.id)));
                    saved.Save();
                    if (section.usesClock) { clockTaken = false; }
                    running.Remove(section);
                    finished.Add(section.id);

                    var lines = new StringBuilder();
                    lines.AppendLine($"{section.id} ({section.eighth}): {(replayed ? "replayed" : route.RepairedFrom >= 0 ? $"went off its saved route at frame {route.WentOffAt}, searched from step {route.RepairedFrom} ('{section.steps[route.RepairedFrom].name}')" : "searched")}, " +
                                      $"{played.seconds:0.0} s of play, {Time.realtimeSinceStartup - sectionStarted:0} s to check");
                    // Only the intended way fails the check: another (a mastery line, optional expert tech) is reported.
                    List<string> failing = section.line == "main" ? failures : notes;
                    if (!string.IsNullOrEmpty(played.failed)) { failing.Add($"{section.id}: stopped: {played.failed}"); lines.AppendLine($"  STOPPED: {played.failed}"); }
                    foreach (SavedCrossing c in played.crossings)
                    {
                        string windows = string.Join(", ", c.windows.Select(w => $"{w.step} {w.seconds:0.00} s ({w.first}..{w.last}){(w.wide ? "" : " NARROW")}"));
                        string variants = string.Join(", ", c.variants.Select(v => $"{v.move} {(v.crossed ? $"CROSSES at {v.at}" : "falls short")} ({v.tries} tries)"));
                        lines.AppendLine($"  {(c.passed ? "ok  " : "FAIL")} {c.name}: {windows}{(variants.Length > 0 ? $"; {variants}" : "")}{(c.note.Length > 0 ? $" [{c.note}]" : "")}");
                        if (!c.passed) { failing.Add($"{c.name}: {c.note}"); }
                    }
                    reports[section.id] = lines.ToString();
                }
                busy--;
            }

            for (int i = 0; i < players.Count; i++) { busy++; host.StartCoroutine(Lane(players[i], characters[i])); }
            while (busy > 0 && error == null) { yield return null; }
            Application.logMessageReceived -= Logged;
            host.StopAllCoroutines();
            foreach (RoutePlayer route in players) { route.Stop(); }
            player.enabled = true;
            Assert.That(error, Is.Null, $"A lane of the route stopped on an exception:\n{error}");
            var reportAll = new StringBuilder();
            foreach (RouteSection section in plan.sections) { if (reports.TryGetValue(section.id, out string r)) { reportAll.Append(r); } }
            StringBuilder report = reportAll;
            report.AppendLine($"{players.Count} lanes.");
            report.AppendLine($"{Time.realtimeSinceStartup - started:0} s in all.");
            if (notes.Count > 0) { report.AppendLine($"Not holding on the other ways (reported, not failed):\n  {string.Join("\n  ", notes)}"); }
            RoutePlayer.WriteTrace();
            string logs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "RouteChecks"));
            Directory.CreateDirectory(logs);
            File.WriteAllText(Path.Combine(logs, $"{SceneName}.txt"), report.ToString());
            Debug.Log($"[Route] {SceneName}:\n{report}");
            Assert.That(failures, Is.Empty, $"Every crossing on the route should hold its lock:\n{string.Join("\n", failures)}\n\n{report}");
        }
    }
}
