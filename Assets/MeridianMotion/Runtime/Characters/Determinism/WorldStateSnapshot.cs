using System.Collections.Generic;
using MeridianMotion.Levels;
using UnityEngine;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// The level's own state, saved (Save) to be put back later (Restore), in this process: what each of its saved parts
    /// (SavedLevelPart: a rope's, a crate's, a gate's, a project's own) was handed to keep, with its pose. With a
    /// character's MovementStateSnapshot and the level's clock (LevelClock, which places the platforms), everything a
    /// character's next steps depend on, for rolling the world back to a step and stepping it forward again. What crosses
    /// a network is StateSerializer.WriteWorld.
    /// </summary>
    public sealed class WorldStateSnapshot
    {
        private readonly List<(SavedLevelPart part, List<ObjectGraphSnapshot> states, Vector3 position, Quaternion rotation)> parts = new();

        /// <summary>The level's parts with state to save, in their StableId order (so every machine lists them alike).</summary>
        public static List<SavedLevelPart> SavedParts()
        {
            var found = new List<SavedLevelPart>();
            foreach (SavedLevelPart part in SavedLevelPart.All) { if (part != null && part.States.Count > 0) { found.Add(part); } }
            found.Sort((a, b) => StableId.Of(a.transform).CompareTo(StableId.Of(b.transform)));
            return found;
        }

        /// <summary>
        /// Saves every saved part's state (SavedParts) now, between steps; with include, only the
        /// parts it takes (Restore then puts back only those, leaving the rest of the level as it is: for a character
        /// rolled back in one part of a level while others play on elsewhere).
        /// </summary>
        public static WorldStateSnapshot Save(System.Predicate<SavedLevelPart> include = null)
        {
            var snapshot = new WorldStateSnapshot();
            foreach (SavedLevelPart part in SavedParts())
            {
                if (include != null && !include(part)) { continue; }
                MMotionMotor.GetPhysicsPose(part.transform, out Vector3 position, out Quaternion rotation);
                var states = new List<ObjectGraphSnapshot>();
                foreach (object state in part.States) { states.Add(ObjectGraphSnapshot.Capture(state, null)); }
                snapshot.parts.Add((part, states, position, rotation));
            }
            return snapshot;
        }

        /// <summary>Puts each moving part back as it was when saved (one destroyed since is skipped).</summary>
        public void Restore()
        {
            foreach ((SavedLevelPart part, List<ObjectGraphSnapshot> states, Vector3 position, Quaternion rotation) in parts)
            {
                if (part == null) { continue; }
                foreach (ObjectGraphSnapshot state in states) { state.Restore(); }
                Rigidbody body = part.GetComponent<Rigidbody>();
                if (body != null)
                {
                    body.position = position;
                    body.rotation = rotation;
                }
                part.transform.SetPositionAndRotation(position, rotation);
            }
            Physics.SyncTransforms();
        }
    }
}
