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
    /// Tests of the showcase HUD's minimap and compass, with the package's UI Manager, Minimap and Compass: with a level
    /// map, it shows the minimap on the default canvas, its source the map's picture and ground; without one, none; and
    /// the compass turns with the main camera. Skipped without the package's UI content.
    /// </summary>
    [Category(TestArea.UI)]
    [TestTiming]
    public class ShowcaseMinimapTests
    {
        private const string ManagerGuid = "c7a565a23b671483b87cbdcbf55b7a3b", MinimapGuid = "8e8a4fea50b894a4bbf699ea6d95dddc",
            CompassGuid = "7b96ac7476f6a4cd08e331a28bddc256";
        private GameObject root;
        private ShowcaseHUD hud;

        private static T Load<T>(string guid) where T : Object
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
#else
            return null;
#endif
        }

        [SetUp]
        public void SetUp()
        {
            var manager = Load<GameObject>(ManagerGuid);
            var minimap = Load<MinimapView>(MinimapGuid);
            if (manager == null || minimap == null) { Assert.Ignore("There's no UI Manager or Minimap prefab (the package's UI content) here."); }
            root = new GameObject("Showcase Minimap Tests");
            Object.Instantiate(manager, root.transform);
            hud = new GameObject("Showcase HUD").AddComponent<ShowcaseHUD>();
            hud.transform.SetParent(root.transform, false);
            hud.MinimapPrefab = minimap;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator WithALevelMap_TheMinimapShowsIt()
        {
            yield return null;
            var map = new GameObject("Level Map").AddComponent<LevelMap>();
            map.transform.SetParent(root.transform, false);
            map.Picture = new Texture2D(4, 4);
            map.Ground = new Rect(-20f, -30f, 60f, 60f);
            hud.ShowMinimap(map);
            Assert.That(hud.Minimap, Is.Not.Null, "The minimap should show.");
            Assert.That(hud.Minimap.transform.parent, Is.SameAs(UIManager.instance.defaultCanvas));
            Assert.That(hud.Minimap.Source.Map, Is.SameAs(map.Picture));
            Assert.That(hud.Minimap.Source.WorldBounds, Is.EqualTo(map.Ground));
        }

        [UnityTest]
        public IEnumerator TheCompass_TurnsWithTheMainCamera()
        {
            var compass = Load<UICompass>(CompassGuid);
            if (compass == null) { Assert.Ignore("There's no Compass prefab (the package's UI content) here."); }
            hud.CompassPrefab = compass;
            var camera = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" };
            camera.transform.SetParent(root.transform, false);
            camera.transform.rotation = Quaternion.LookRotation(Vector3.right);
            yield return null;
            yield return null;
            Assert.That(hud.Compass, Is.Not.Null, "The compass should show.");
            Assert.That(hud.Compass.Heading, Is.EqualTo(90f).Within(0.5f), "Facing east.");
            camera.transform.rotation = Quaternion.LookRotation(Vector3.back);
            yield return null;
            Assert.That(hud.Compass.Heading, Is.EqualTo(180f).Within(0.5f), "Facing south.");
        }

        [UnityTest]
        public IEnumerator WithoutALevelMap_ThereIsNone()
        {
            yield return null;
            hud.ShowMinimap(null);
            Assert.That(hud.Minimap, Is.Null);
        }
    }
}
