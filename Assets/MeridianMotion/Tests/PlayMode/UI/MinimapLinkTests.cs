using System.Collections;
using MeridianMotion.CharacterUI;
using MeridianMotion.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeridianMotion.Tests.UI
{
    /// <summary>
    /// Tests of the minimap's bridge (MinimapLink), with the package's UI Manager and Minimap: the minimap is centred on
    /// the character's feet as it moves, and its arrow turned to the way the character faces. Skipped without the
    /// package's UI content.
    /// </summary>
    [Category(TestArea.UI)]
    public class MinimapLinkTests : CharacterRigFixture
    {
        private const string ManagerGuid = "c7a565a23b671483b87cbdcbf55b7a3b", MinimapGuid = "8e8a4fea50b894a4bbf699ea6d95dddc";
        private GameObject managerObject;

        private static T Load<T>(string guid) where T : Object
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
#else
            return null;
#endif
        }

        [UnityTearDown]
        public IEnumerator RemoveTheUI()
        {
            if (managerObject != null) { Object.Destroy(managerObject); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheMinimap_FollowsTheCharacter_AndFacesItsWay()
        {
            var manager = Load<GameObject>(ManagerGuid);
            var prefab = Load<MinimapView>(MinimapGuid);
            if (manager == null || prefab == null) { Assert.Ignore("There's no UI Manager or Minimap prefab (the package's UI content) here."); }
            managerObject = Object.Instantiate(manager);
            rig.Floor();
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, 0f));
            MinimapView minimap = Object.Instantiate(prefab, UIManager.instance.defaultCanvas, false);
            minimap.Source = new TextureMinimapSource { texture = new Texture2D(4, 4), worldBounds = new Rect(-50f, -50f, 100f, 100f) };
            var link = rig.Track(new GameObject("Minimap Link")).AddComponent<MinimapLink>();
            link.Character = rig.Controller;
            link.Minimap = minimap;

            yield return rig.Run(CharacterTestRig.StepsFor(1f), _ => CharacterTestRig.Move(Vector3.right));
            yield return null;
            Assert.That(rig.Position.x, Is.GreaterThan(0.5f), "Test setup: the character should have walked.");
            Assert.That(minimap.MapPosition(rig.Position).magnitude, Is.LessThan(1f), "The character is at the minimap's centre.");
            Assert.That(minimap.MapPosition(rig.Position + Vector3.forward * 10f).y, Is.GreaterThan(1f), "North is up.");
            Assume.That(minimap.PlayerArrow, Is.Not.Null, "Test setup: the Minimap prefab should have its player's arrow.");
            MeridianMotion.Characters.MMotionMotor.GetPhysicsPose(rig.Movement.transform, out _, out Quaternion facing);
            Assert.That(Mathf.DeltaAngle(-minimap.PlayerArrow.localEulerAngles.z, facing.eulerAngles.y), Is.EqualTo(0f).Within(1f),
                "Its arrow points the way the character faces.");
        }
    }
}
