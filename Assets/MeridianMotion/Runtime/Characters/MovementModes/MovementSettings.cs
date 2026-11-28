using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// The settings of a movement component, as Unity saves them: its serialized fields (public, or [SerializeField], and
    /// not [NonSerialized]), its on/off switch ("enabled") included, each named by its field name. Field names are how
    /// settings are found everywhere outside the asset (presets, the tests, spreadsheets), so they're kept stable (see
    /// AGENTS.md). Settings are numbers, toggles, enums, curves, structs of those and lists of such structs; copying one copies a
    /// curve's keys and a list's elements, so nothing shares a curve or a list.
    /// </summary>
    public static class MovementSettings
    {
        /// <summary>The name of a component's on/off switch, as a setting.</summary>
        public const string EnabledSetting = "enabled";

        private static readonly Dictionary<Type, FieldInfo[]> cache = new();

        /// <summary>A component type's settings, its on/off switch first, then in the order they're declared (its base's first).</summary>
        public static IReadOnlyList<FieldInfo> Of(Type componentType)
        {
            if (cache.TryGetValue(componentType, out FieldInfo[] fields)) { return fields; }
            var found = new List<FieldInfo>();
            var hierarchy = new List<Type>();
            for (Type t = componentType; t != null && typeof(MovementComponent).IsAssignableFrom(t); t = t.BaseType) { hierarchy.Insert(0, t); }
            foreach (Type t in hierarchy)
            {
                foreach (FieldInfo field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.IsNotSerialized || field.IsInitOnly || !(field.IsPublic || field.IsDefined(typeof(SerializeField), false))) { continue; }
                    found.Add(field);
                }
            }
            fields = found.ToArray();
            cache[componentType] = fields;
            return fields;
        }

        /// <summary>The setting of a component type with this field name, or null if it has none.</summary>
        public static FieldInfo Find(Type componentType, string setting)
        {
            foreach (FieldInfo field in Of(componentType)) { if (field.Name == setting) { return field; } }
            return null;
        }

        /// <summary>Whether a setting has the same value on both components (curves compared key by key).</summary>
        public static bool Same(FieldInfo setting, MovementComponent a, MovementComponent b)
        {
            object x = setting.GetValue(a), y = setting.GetValue(b);
            if (x is AnimationCurve curveX && y is AnimationCurve curveY) { return SameCurve(curveX, curveY); }
            if (x is IList listX && y is IList listY) { return listX.Cast<object>().SequenceEqual(listY.Cast<object>()); }
            return Equals(x, y);
        }

        /// <summary>
        /// Whether Copy can copy a setting of this type without sharing anything between the two components: a primitive,
        /// an enum, an AnimationCurve, a struct whose fields are all primitives or enums (copied by value), or a List of
        /// such a struct. A list of anything else, an array, a string or a class would be shared, so isn't one.
        /// </summary>
        public static bool IsCopyableKind(Type type)
        {
            if (type.IsPrimitive || type.IsEnum || type == typeof(AnimationCurve)) { return true; }
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)) { return IsPlainStruct(type.GetGenericArguments()[0]); }
            return IsPlainStruct(type);
        }

        private static bool IsPlainStruct(Type type)
        {
            if (!type.IsValueType || type.IsPrimitive || type.IsEnum) { return false; }
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (!(field.FieldType.IsPrimitive || field.FieldType.IsEnum)) { return false; }
            }
            return true;
        }

        /// <summary>
        /// Sets a setting on one component to its value on another, returning whether it changed. A curve is copied, not
        /// shared, nor a list.
        /// </summary>
        public static bool Copy(FieldInfo setting, MovementComponent from, MovementComponent to)
        {
            if (Same(setting, from, to)) { return false; }
            object value = setting.GetValue(from);
            if (value is AnimationCurve curve) { value = CopyOf(curve); }
            else if (value is IList list)
            {
                // A new list of the same type, so a preset and a mode never share one (its elements are values).
                var copy = (IList)Activator.CreateInstance(setting.FieldType);
                foreach (object element in list) { copy.Add(element); }
                value = copy;
            }
            setting.SetValue(to, value);
            return true;
        }

        /// <summary>A copy of a component, every setting copied (its curves too), belonging to no mode.</summary>
        public static MovementComponent Clone(MovementComponent component)
        {
            var copy = (MovementComponent)Activator.CreateInstance(component.GetType());
            foreach (FieldInfo setting in Of(component.GetType())) { Copy(setting, component, copy); }
            return copy;
        }

        /// <summary>A curve's copy: its keys and how it carries on past them.</summary>
        public static AnimationCurve CopyOf(AnimationCurve curve) =>
            curve == null ? null : new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };

        private static bool SameCurve(AnimationCurve a, AnimationCurve b)
        {
            if (a.length != b.length || a.preWrapMode != b.preWrapMode || a.postWrapMode != b.postWrapMode) { return false; }
            for (int i = 0; i < a.length; i++)
            {
                Keyframe p = a[i], q = b[i];
                if (p.time != q.time || p.value != q.value || p.inTangent != q.inTangent || p.outTangent != q.outTangent
                    || p.inWeight != q.inWeight || p.outWeight != q.outWeight || p.weightedMode != q.weightedMode) { return false; }
            }
            return true;
        }
    }
}
