using System.Collections;
using MeridianMotion.Levels;
using MeridianMotion.Showcase.HUD;
using MeridianMotion.Tests;
using MeridianMotion.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeridianMotion.Showcase.Tests.HUD
{
    /// <summary>
    /// Tests of the showcase HUD's course gate markers, with the package's UI Manager: before a run, a marker over each
    /// course's start gate; during one, over the gate it comes to next (its split, then its finish), the other course
    /// unmarked; after it, over the start gates again; and none with Mark Course Gates off. Skipped without the package's
    /// UI content.
    /// </summary>
    [Category(TestArea.UI)]
    [TestTiming]
    public class CourseGateMarkerTests
    {
        private const string ManagerGuid = "c7a565a23b671483b87cbdcbf55b7a3b";
        private GameObject root;
        private ShowcaseHUD hud;

        [SetUp]
        public void SetUp()
        {
            GameObject prefab = null;
#if UNITY_EDITOR
            prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(UnityEditor.AssetDatabase.GUIDToAssetPath(ManagerGuid));
#endif
            if (prefab == null) { Assert.Ignore("There's no UI Manager prefab (the package's UI content) here."); }
            root = new GameObject("Course Gate Marker Tests");
            Object.Instantiate(prefab, root.transform);
            hud = new GameObject("Showcase HUD").AddComponent<ShowcaseHUD>();
            hud.transform.SetParent(root.transform, false);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(root);
            yield return null;
        }

        private CourseTimer Course(string name)
        {
            var timer = new GameObject(name).AddComponent<CourseTimer>();
            timer.transform.SetParent(root.transform, false);
            timer.CourseName = name;
            hud.Listen(timer);
            return timer;
        }

        private TimingGate Gate(CourseTimer timer, TimingGateRole role, Vector3 at, int split = 0)
        {
            var obj = new GameObject($"{timer.CourseName} {role}", typeof(BoxCollider));
            obj.transform.SetParent(root.transform, false);
            obj.transform.position = at;
            var gate = obj.AddComponent<TimingGate>();
            gate.Timer = timer;
            gate.Role = role;
            gate.SplitIndex = split;
            return gate;
        }

        private static IEnumerator Frames()
        {
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheStartGates_AreMarked_ThenARunsNextGate_ThenTheStartsAgain()
        {
            CourseTimer a = Course("A"), b = Course("B");
            TimingGate aStart = Gate(a, TimingGateRole.Start, Vector3.zero);
            TimingGate aSplit = Gate(a, TimingGateRole.Split, new Vector3(0f, 0f, 10f));
            TimingGate aFinish = Gate(a, TimingGateRole.Finish, new Vector3(0f, 0f, 20f));
            TimingGate bLap = Gate(b, TimingGateRole.StartAndFinish, new Vector3(20f, 0f, 0f));
            yield return Frames();
            Assert.That(hud.MarkedGate(a), Is.SameAs(aStart), "Before a run, a course's start gate is marked.");
            Assert.That(hud.MarkedGate(b), Is.SameAs(bLap));

            a.RegisterGatePass(TimingGateRole.Start, null);
            yield return Frames();
            Assert.That(hud.MarkedGate(a), Is.SameAs(aSplit), "During a run, the next split.");
            Assert.That(hud.MarkedGate(b), Is.Null, "The other course is unmarked meanwhile.");

            a.RegisterSplit(0, null);
            yield return Frames();
            Assert.That(hud.MarkedGate(a), Is.SameAs(aFinish), "Then the finish.");

            // A finish counts only a while after the start (the course's Minimum Run Time): waited out, faster than real time.
            float scaleWas = Time.timeScale;
            Time.timeScale = 10f;
            try { yield return new WaitForSeconds(a.MinimumRunTime + 0.2f); }
            finally { Time.timeScale = scaleWas; }
            a.RegisterGatePass(TimingGateRole.Finish, null);
            yield return Frames();
            Assert.That(hud.MarkedGate(a), Is.SameAs(aStart), "After the run, the start again.");
            Assert.That(hud.MarkedGate(b), Is.SameAs(bLap));

            hud.MarkCourseGates = false;
            yield return Frames();
            Assert.That(hud.MarkedGate(a), Is.Null);
            Assert.That(hud.MarkedGate(b), Is.Null);
        }
    }
}
