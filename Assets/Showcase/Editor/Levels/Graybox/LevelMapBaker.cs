using System.IO;
using MeridianMotion.Levels;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MeridianMotion.Showcase.Levels
{
    /// <summary>
    /// Pictures a level from above for its minimap: a square, orthographic render straight down over what the level's
    /// colliders cover (leaving out any wider than MostFootprint: a ground reaching off into the haze), north (world +z)
    /// up, without fog, saved as [scene]_Map.png in the level's Environment folder, and a LevelMap on a "Level Map" object
    /// at the scene's root holding it and the ground it covers. A step of every level build (LevelDefinition), before
    /// saving; Bake Level Map does it to an open scene as it is.
    /// </summary>
    public static class LevelMapBaker
    {
        /// <summary>The picture's size (pixels, square).</summary>
        public const int Resolution = 1024;
        /// <summary>A collider wider than this (m, across the floor) isn't the level's to map: a ground reaching to the horizon.</summary>
        public const float MostFootprint = 1000f;
        /// <summary>How much (m) round what the colliders cover the picture shows.</summary>
        public const float Margin = 4f;
        /// <summary>How far (m) above the level's top the camera looks down from.</summary>
        private const float CameraHeadroom = 20f;

        /// <summary>The picture's path for a scene: [its folder]/Environment/[its name]_Map.png.</summary>
        public static string PicturePath(string scenePath) =>
            Path.GetDirectoryName(scenePath).Replace('\\', '/') + "/Environment/" + Path.GetFileNameWithoutExtension(scenePath) + "_Map.png";

        /// <summary>
        /// The ground a level's map covers: a square (x: world x, y: world z) round the colliders in the scene, those
        /// wider than MostFootprint left out, Margin round them; and the top of them. False if there are none.
        /// </summary>
        public static bool GroundOf(Scene scene, out Rect ground, out float top) => GroundOf(scene.GetRootGameObjects(), out ground, out top);

        /// <summary>The ground the map of what's under roots covers (see the scene's).</summary>
        public static bool GroundOf(System.Collections.Generic.IEnumerable<GameObject> roots, out Rect ground, out float top)
        {
            ground = default;
            top = 0f;
            // A collider's bounds follow its object only once the physics has its transform: a level just built hasn't.
            Physics.SyncTransforms();
            Bounds? all = null;
            foreach (GameObject root in roots)
            {
                foreach (Collider collider in root.GetComponentsInChildren<Collider>())
                {
                    if (!collider.enabled || collider.isTrigger) { continue; }
                    Bounds b = collider.bounds;
                    if (Mathf.Max(b.size.x, b.size.z) > MostFootprint) { continue; }
                    if (all is Bounds sofar) { sofar.Encapsulate(b); all = sofar; } else { all = b; }
                }
            }
            if (all is not Bounds level) { return false; }
            float side = Mathf.Max(level.size.x, level.size.z) + 2f * Margin;
            ground = new Rect(level.center.x - side / 2f, level.center.z - side / 2f, side, side);
            top = level.max.y;
            return true;
        }

        /// <summary>Pictures the scene (saved at scenePath, or to be) and puts its LevelMap at the root; false if it has nothing to map.</summary>
        public static bool Bake(Scene scene, string scenePath)
        {
            if (!GroundOf(scene, out Rect ground, out float top)) { return false; }
            string path = PicturePath(scenePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Render(ground, top));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.mipmapEnabled = false;
                importer.maxTextureSize = Resolution;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            LevelMap map = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                map = root.GetComponentInChildren<LevelMap>(true);
                if (map != null) { break; }
            }
            if (map == null)
            {
                var holder = new GameObject("Level Map");
                SceneManager.MoveGameObjectToScene(holder, scene);
                map = holder.AddComponent<LevelMap>();
            }
            map.Picture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            map.Ground = ground;
            EditorUtility.SetDirty(map);
            EditorSceneManager.MarkSceneDirty(scene);
            return true;
        }

        // Straight down over ground, from above top, as a PNG.
        private static byte[] Render(Rect ground, float top)
        {
            var holder = new GameObject("Level Map Camera") { hideFlags = HideFlags.HideAndDontSave };
            var target = new RenderTexture(Resolution, Resolution, 24, RenderTextureFormat.ARGB32);
            bool fog = RenderSettings.fog;
            try
            {
                var camera = holder.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = ground.height / 2f;
                camera.aspect = 1f;
                camera.transform.SetPositionAndRotation(new Vector3(ground.center.x, top + CameraHeadroom, ground.center.y), Quaternion.Euler(90f, 0f, 0f));
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = top + CameraHeadroom + 1000f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.targetTexture = target;
                RenderSettings.fog = false;
                camera.Render();
                RenderTexture was = RenderTexture.active;
                RenderTexture.active = target;
                var picture = new Texture2D(Resolution, Resolution, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0, 0, Resolution, Resolution), 0, 0);
                picture.Apply();
                RenderTexture.active = was;
                byte[] png = picture.EncodeToPNG();
                Object.DestroyImmediate(picture);
                return png;
            }
            finally
            {
                RenderSettings.fog = fog;
                Object.DestroyImmediate(holder);
                target.Release();
                Object.DestroyImmediate(target);
            }
        }

        [MenuItem("Tools/Meridian Motion/Showcase/Bake Level Map")]
        private static void BakeOpenScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(scene.path)) { Debug.LogError("[Level Map] Save the scene first: its map goes beside it."); return; }
            Debug.Log(Bake(scene, scene.path) ? $"[Level Map] Pictured '{scene.name}' ({PicturePath(scene.path)})." : $"[Level Map] '{scene.name}' has nothing to map.");
        }

        /// <summary>For -executeMethod: pictures each scene given by -scene [path] (several allowed) as it is, saves it, and exits.</summary>
        public static void BakeFromCommandLine()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            bool ok = true;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] != "-scene") { continue; }
                Scene scene = EditorSceneManager.OpenScene(args[i + 1], OpenSceneMode.Single);
                bool baked = Bake(scene, scene.path);
                if (baked) { EditorSceneManager.SaveScene(scene); }
                Debug.Log($"[Level Map] {(baked ? "Pictured" : "Nothing to map in")} '{args[i + 1]}'.");
                ok &= baked;
            }
            AssetDatabase.SaveAssets();
            CommandLine.Finish(ok);
        }
    }
}
