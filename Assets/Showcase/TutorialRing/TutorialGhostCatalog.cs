using System.Collections.Generic;
using UnityEngine;

namespace MeridianMotion.Showcase.TutorialRing
{
    /// <summary>
    /// The Tutorial Ring's recorded lesson passes, for the lessons' ghosts (LessonGhost): .bytes files (TutorialGhostPass,
    /// named by lesson), which Create Tutorial Ring Assets lists from the Ghosts folder beside it.
    /// </summary>
    [CreateAssetMenu(fileName = "Tutorial Ghosts", menuName = "Meridian Motion/Showcase/Tutorial Ghost Catalog")]
    public class TutorialGhostCatalog : ScriptableObject
    {
        [Tooltip("The recorded passes, one a lesson at most (each a TutorialGhostPass file: [lesson id].ghost.bytes)")]
        [SerializeField] private List<TextAsset> passes = new();

        [System.NonSerialized] private Dictionary<string, TutorialGhostPass> read;

        /// <summary>The recorded passes' files.</summary>
        public List<TextAsset> Passes => passes;

        /// <summary>The pass through the lesson with this id, or null if there's none (or its file can't be read: warned).</summary>
        public TutorialGhostPass Find(string lessonId)
        {
            if (read == null)
            {
                read = new Dictionary<string, TutorialGhostPass>();
                foreach (TextAsset file in passes)
                {
                    if (file == null) { continue; }
                    try
                    {
                        TutorialGhostPass pass = TutorialGhostPass.FromBytes(file.bytes);
                        read[pass.LessonId] = pass;
                    }
                    catch (System.Exception e) { Debug.LogWarning($"[TutorialGhostCatalog] Couldn't read the ghost pass '{file.name}': {e.Message}", this); }
                }
            }
            return lessonId != null && read.TryGetValue(lessonId, out TutorialGhostPass found) ? found : null;
        }

        /// <summary>Forgets what it read, so a changed list is read again.</summary>
        public void Forget() => read = null;
    }
}
