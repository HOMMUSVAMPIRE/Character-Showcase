using UnityEditor;

namespace MeridianMotion.Levels.EditorTools
{
    /// <summary>
    /// Making an asset folder and every missing folder above it: here, beside the level elements' editor tools, so the
    /// level builders (which reference only these, not MeridianMotion.EditorTools) can use it too. AssetFolders.Ensure
    /// is this.
    /// </summary>
    public static class LevelAssetFolders
    {
        /// <summary>
        /// Makes the folder at path (Assets/MyGame/Models/Generic/Wolf, say) with every missing folder above it, so a tool
        /// works in a fresh project, where even Assets/Models may not be there. Returns path (without a trailing slash).
        /// </summary>
        public static string Ensure(string path)
        {
            if (string.IsNullOrEmpty(path)) { return path; }
            path = path.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(path)) { return path; }
            int slash = path.LastIndexOf('/');
            if (slash <= 0) { return path; }
            string parent = Ensure(path[..slash]);
            AssetDatabase.CreateFolder(parent, path[(slash + 1)..]);
            return path;
        }
    }
}
