using System;
using System.Collections.Generic;
using System.IO;
using MeridianMotion.Levels;
using UnityEngine;

namespace MeridianMotion.Characters
{
    // Reading a level's state written in format 1 (replays saved before SavedLevelPart): each part a byte for what it is,
    // then every field of its component, its settings too, in the order FieldsOf gave them. Only what's state now is kept.
    public static partial class StateSerializer
    {
        /// <summary>One of format 1's kinds of part: its component then, and that component's fields in the order they were written.</summary>
        private sealed class OldPart
        {
            public readonly Type component;
            public readonly (string name, Type type)[] fields;

            public OldPart(Type component, params (string, Type)[] fields)
            {
                this.component = component;
                this.fields = fields;
            }
        }

        // By the byte written. A level written before gates were one of them wrote a bool, rope or not, which reads as the first two.
        private static readonly OldPart[] OldParts =
        {
            new(typeof(PushableBlock), ("body", typeof(Rigidbody)), ("box", typeof(BoxCollider)), ("canBePulled", typeof(bool)),
                ("collisionMask", typeof(LayerMask)), ("fallSpeed", typeof(float)), ("gravity", typeof(float)), ("hits", typeof(object)),
                ("holder", typeof(Transform)), ("lastMoveTick", typeof(long)), ("maxFallSpeed", typeof(float)),
                ("position", typeof(Vector3)), ("speedMultiplier", typeof(float))),
            new(typeof(SwingRope), ("buildMesh", typeof(bool)), ("direction", typeof(Vector3)), ("dirty", typeof(bool)),
                ("drawnDirection", typeof(Vector3)), ("drawnRotation", typeof(Quaternion)), ("holder", typeof(UnityEngine.Object)),
                ("length", typeof(float)), ("material", typeof(Material)), ("mesh", typeof(Mesh)), ("previousDirection", typeof(Vector3)),
                ("snapshotTick", typeof(long)), ("swingDamping", typeof(float)), ("thickness", typeof(float)), ("tipVelocity", typeof(Vector3))),
            new(typeof(ShortcutGate), ("body", typeof(Rigidbody)), ("currentPosition", typeof(Vector3)), ("id", typeof(string)),
                ("openTime", typeof(float)), ("openedTick", typeof(long)), ("previousPosition", typeof(Vector3)),
                ("startPosition", typeof(Vector3)), ("startRotation", typeof(Quaternion)), ("travel", typeof(Vector3))),
        };

        /// <summary>Reads one part's fields, setting those that are state now, and returns it.</summary>
        private static SavedLevelPart ReadOldPart(BinaryReader reader, GraphReader graph)
        {
            ulong id = reader.ReadUInt64();
            byte kind = reader.ReadByte();
            if (kind >= OldParts.Length) { throw new InvalidDataException($"Unknown kind of level part ({kind}) in a level's state."); }
            OldPart old = OldParts[kind];
            SavedLevelPart part = PartAt(id);
            object state = part.StateOf(old.component.GetNestedType("State", System.Reflection.BindingFlags.NonPublic));
            if (state == null) { throw NoState(id, old.component.Name); }
            graph.ReadOldRoot(state, old.fields);
            return part;
        }
    }
}
