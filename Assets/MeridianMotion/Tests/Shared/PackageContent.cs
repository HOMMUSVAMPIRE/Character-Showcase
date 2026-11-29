using NUnit.Framework;
using UnityEngine;

namespace MeridianMotion.Tests
{
    /// <summary>
    /// The package's own content the tests use, found by GUID (as the editor tools find it: MeridianMotionAssets), and a
    /// test skipped (Assert.Ignore) where it isn't there: a package cut without its UI content, say. One place for the
    /// GUIDs, rather than a copy in each fixture.
    /// </summary>
    public static class PackageContent
    {
        /// <summary>The UI Manager prefab (Content/UI), the HUD's Ability Bar, Minimap and Compass prefabs (Content/UI/HUD).</summary>
        public const string UIManagerGuid = "c7a565a23b671483b87cbdcbf55b7a3b", AbilityBarGuid = "5bdeba5b77e9743ac9669e127175db4b",
            MinimapGuid = "8e8a4fea50b894a4bbf699ea6d95dddc", CompassGuid = "7b96ac7476f6a4cd08e331a28bddc256";

        /// <summary>The asset with that GUID, or null (not there, or outside the editor).</summary>
        public static T Load<T>(string guid) where T : Object
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
#else
            return null;
#endif
        }

        /// <summary>The asset with that GUID; the test skipped, saying what's missing, if it isn't there.</summary>
        public static T LoadOrIgnore<T>(string guid, string what) where T : Object
        {
            T found = Load<T>(guid);
            if (found == null) { Assert.Ignore($"There's no {what} (the package's UI content) here."); }
            return found;
        }

        /// <summary>A copy of the package's UI Manager prefab (the caller destroys it), or the test skipped without one.</summary>
        public static GameObject InstantiateUIManager(Transform parent = null) =>
            Object.Instantiate(LoadOrIgnore<GameObject>(UIManagerGuid, "UI Manager prefab"), parent);
    }
}
