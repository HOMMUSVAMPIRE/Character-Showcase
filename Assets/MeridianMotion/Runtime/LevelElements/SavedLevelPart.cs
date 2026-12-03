using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeridianMotion.Levels
{
    /// <summary>
    /// Saves the state of the level element beside it with the rest of the level's (a rope's swing, a gate's opening, or a
    /// project's own element's), so a rollback, a replay's keyframe or a networked game puts it back. The element keeps
    /// what changes as the game runs in a plain class of its own, and hands it over while it's enabled:
    /// SavedLevelPart.Keep(this, state) in OnEnable, SavedLevelPart.Drop(this, state) in OnDisable. Both do nothing on an
    /// object without this component, so an element works the same either way, only unsaved. Only what's handed over is
    /// saved (all of its fields, and the plain objects they hold), never the element's own fields: its settings, its
    /// cached components and its UnityEvents are left as they are. The object's physics pose is saved with it.
    ///
    /// The object is named by its StableId, so it needs a name and a place that are the same on every machine. State is
    /// put back straight into the same object, so work from it, rather than from a copy made when it last changed.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Meridian Motion/Levels/Saved Level Part")]
    public class SavedLevelPart : MonoBehaviour
    {
        private static readonly List<SavedLevelPart> active = new();
        private readonly List<object> states = new();
        // Taken back, by elements disabled since: not saved, but still there to put back a state saved while they were enabled.
        private readonly List<object> dropped = new();

        /// <summary>Every enabled part, in no particular order (what's saved or written sorts them by StableId).</summary>
        public static IReadOnlyList<SavedLevelPart> All => active;

        /// <summary>The state objects handed over now, in the order they were.</summary>
        public IReadOnlyList<object> States => states;

        /// <summary>
        /// Hands an element's state over to the part on its object, if there's one, to be saved with the level. The same
        /// object, however often it's enabled; a class of its own, one per object (it's found again by its type).
        /// </summary>
        public static void Keep(Component element, object state)
        {
            if (!element.TryGetComponent(out SavedLevelPart part) || part.states.Contains(state)) { return; }
            if (state == null || state is UnityEngine.Object || state is string || state.GetType().IsValueType)
            {
                throw new ArgumentException($"{element.GetType().Name}'s saved state has to be a plain class of its own, not a {(state == null ? "null" : state.GetType().Name)}.");
            }
            foreach (object kept in part.states)
            {
                if (kept.GetType() == state.GetType())
                {
                    throw new ArgumentException($"'{element.name}' keeps two {state.GetType().Name} states: each has to be a class of its own, as they're told apart by it.");
                }
            }
            part.dropped.RemoveAll(old => old.GetType() == state.GetType());
            part.states.Add(state);
        }

        /// <summary>Takes an element's state back (it's no longer saved), if it was handed over.</summary>
        public static void Drop(Component element, object state)
        {
            if (element.TryGetComponent(out SavedLevelPart part) && part.states.Remove(state)) { part.dropped.Add(state); }
        }

        /// <summary>The part's state of the type (one taken back too, its element disabled since), or null if it's had none.</summary>
        public object StateOf(Type type)
        {
            foreach (object state in states) { if (state.GetType() == type) { return state; } }
            foreach (object state in dropped) { if (state.GetType() == type) { return state; } }
            return null;
        }

        private void OnEnable()
        {
            if (!active.Contains(this)) { active.Add(this); }
        }

        private void OnDisable() => active.Remove(this);
    }
}
