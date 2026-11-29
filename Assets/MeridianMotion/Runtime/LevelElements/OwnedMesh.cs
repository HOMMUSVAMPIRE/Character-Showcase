using UnityEngine;

namespace MeridianMotion.Levels
{
    /// <summary>
    /// A level element's own mesh (a ladder's, a cable's, a rope's, a water surface's): made from its settings whenever
    /// it loads, so not saved with the scene (DontSave), drawn by the object's MeshFilter and MeshRenderer (added where
    /// missing) in its material (if it has one), and destroyed with it.
    /// </summary>
    internal static class OwnedMesh
    {
        /// <summary>
        /// The owner's mesh (made, named name, if it has none; marked dynamic for one rebuilt as it moves), on its MeshFilter,
        /// its MeshRenderer in material: ready to fill.
        /// </summary>
        public static Mesh Prepare(Component owner, ref Mesh mesh, string name, Material material, out MeshRenderer renderer, bool dynamic = false)
        {
            GameObject go = owner.gameObject;
            if (!go.TryGetComponent(out MeshFilter filter)) { filter = go.AddComponent<MeshFilter>(); }
            if (!go.TryGetComponent(out renderer)) { renderer = go.AddComponent<MeshRenderer>(); }
            if (mesh == null)
            {
                mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                if (dynamic) { mesh.MarkDynamic(); }
            }
            filter.sharedMesh = mesh;
            if (material != null) { renderer.sharedMaterial = material; }
            return mesh;
        }

        /// <summary>Destroys the mesh (at once outside Play mode, where Destroy can't), if there is one.</summary>
        public static void Release(ref Mesh mesh)
        {
            if (mesh == null) { return; }
            if (Application.isPlaying) { Object.Destroy(mesh); } else { Object.DestroyImmediate(mesh); }
            mesh = null;
        }
    }
}
