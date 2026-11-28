using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MeridianMotion.Characters;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeridianMotion.Tests.EditMode.Movement
{
    /// <summary>
    /// Tests of movement tuning presets (MovementTuningPreset) and the settings they're made of (MovementSettings): a
    /// preset saved from a mode gives it back exactly the same tuning, curves and on/off switches included; one holding
    /// only some settings changes only those; a preset never adds, removes or reorders a mode's components, and reports
    /// what it couldn't set; and a component's settings are the fields Unity saves, all of kinds a preset can copy.
    /// </summary>
    [Category(TestArea.Movement)]
    [TestTiming]
    public class MovementTuningPresetTests
    {
        /// <summary>A stand-in for a struct of settings (a jump's heights): plain floats, which a preset copies by value.</summary>
        [Serializable]
        private struct JumpHeightsLike { public float a, b; }

        /// <summary>A struct with a string in it: not a kind a preset can copy by value.</summary>
        [Serializable]
        private struct StructWithString { public string name; }

        /// <summary>A component with a list of structs for a setting, which no real component has yet.</summary>
        private class ListSettingsComponent : MovementComponent
        {
            [SerializeField] private List<JumpHeightsLike> items = new();
            public List<JumpHeightsLike> Items => items;
        }

        private enum SomeEnum { One, Two }

        private readonly List<Object> created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object obj in created) { Object.DestroyImmediate(obj); }
            created.Clear();
        }

        private T New<T>() where T : ScriptableObject
        {
            var obj = ScriptableObject.CreateInstance<T>();
            created.Add(obj);
            return obj;
        }

        /// <summary>Each component's settings as Unity saves them, in the mode's order.</summary>
        private static string[] Tuning(AbilityMovementMode mode) =>
            mode.Components.Select(c => $"{c.GetType().Name} {JsonUtility.ToJson(c)}").ToArray();

        /// <summary>Changes every setting of every component of the mode, so each differs from a new mode's.</summary>
        private static void ChangeEverything(AbilityMovementMode mode)
        {
            foreach (MovementComponent component in mode.Components)
            {
                foreach (FieldInfo setting in MovementSettings.Of(component.GetType()))
                {
                    object value = setting.GetValue(component);
                    setting.SetValue(component, value switch
                    {
                        float f => f + 1.5f,
                        int n => n + 2,
                        bool b => !b,
                        IList list when list.GetType().IsGenericType => ChangedList(list),
                        ValueType v when !v.GetType().IsPrimitive && !v.GetType().IsEnum => ChangedStruct(v),
                        AnimationCurve _ => new AnimationCurve(new Keyframe(0f, 0.25f, 1f, -1f), new Keyframe(0.7f, 3f)) { postWrapMode = WrapMode.Loop },
                        _ => value,
                    });
                }
            }
        }

        /// <summary>A struct with each of its float fields changed.</summary>
        private static object ChangedStruct(object boxed)
        {
            foreach (FieldInfo f in boxed.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (f.FieldType == typeof(float)) { f.SetValue(boxed, (float)f.GetValue(boxed) + 1.5f); }
            }
            return boxed;
        }

        /// <summary>A list of structs with each element changed and one more appended.</summary>
        private static object ChangedList(IList list)
        {
            var changed = (IList)Activator.CreateInstance(list.GetType());
            foreach (object element in list) { changed.Add(ChangedStruct(element)); }
            changed.Add(Activator.CreateInstance(list.GetType().GetGenericArguments()[0]));
            return changed;
        }

        /// <summary>The keys of a JSON object's own fields, not those of what it holds.</summary>
        private static string[] TopLevelKeys(string json)
        {
            var keys = new List<string>();
            int depth = 0;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '{' || c == '[') { depth++; }
                else if (c == '}' || c == ']') { depth--; }
                else if (c == '"')
                {
                    int start = ++i;
                    while (json[i] != '"') { if (json[i] == '\\') { i++; } i++; }
                    if (depth == 1 && json[i + 1] == ':') { keys.Add(json.Substring(start, i - start)); }
                }
            }
            return keys.ToArray();
        }

        [Test]
        public void ASettingsFields_AreTheFieldsUnitySaves_OfKindsAPresetCopies()
        {
            foreach (MovementComponent component in New<StandardMovementMode>().Components)
            {
                string[] saved = TopLevelKeys(JsonUtility.ToJson(component));
                string[] settings = MovementSettings.Of(component.GetType()).Select(f => f.Name).ToArray();
                Assert.That(settings, Is.EquivalentTo(saved), $"{component.GetType().Name}'s settings should be the fields Unity saves.");
                Assert.That(settings[0], Is.EqualTo(MovementSettings.EnabledSetting), "The on/off switch comes first.");
                foreach (FieldInfo setting in MovementSettings.Of(component.GetType()))
                {
                    Assert.That(MovementSettings.IsCopyableKind(setting.FieldType), Is.True,
                        $"{component.GetType().Name}.{setting.Name} is a {setting.FieldType.Name}: MovementSettings.Copy would share it between a preset and a mode. Teach it to copy one.");
                }
            }
        }

        [Test]
        public void APresetSavedFromAMode_GivesItBackTheSameTuning()
        {
            var tuned = New<StandardMovementMode>();
            ChangeEverything(tuned);
            var preset = New<MovementTuningPreset>();
            preset.Capture(tuned);

            var other = New<StandardMovementMode>();
            Assume.That(Tuning(other), Is.Not.EqualTo(Tuning(tuned)));
            int changed = preset.ApplyTo(other);
            Assert.That(Tuning(other), Is.EqualTo(Tuning(tuned)), "Every setting, curves and on/off switches included, should come back.");
            Assert.That(changed, Is.GreaterThan(0));
            Assert.That(preset.ApplyTo(other), Is.EqualTo(0), "Applying it again changes nothing.");
        }

        [Test]
        public void APresetOfSomeSettings_ChangesOnlyThose()
        {
            var preset = New<MovementTuningPreset>();
            preset.Include(typeof(Jumping), "airJumps", true);
            preset.PartFor(typeof(Jumping)).values.GetType().GetField("airJumps", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(preset.PartFor(typeof(Jumping)).values, Enumerable.Repeat(new JumpHeights(0.5f, 2f), 5).ToList());
            preset.Include(typeof(Ziplines), MovementSettings.EnabledSetting, true);
            preset.PartFor(typeof(Ziplines)).values.Enabled = false;

            var mode = New<StandardMovementMode>();
            ChangeEverything(mode);
            mode.Get<Ziplines>(includeDisabled: true).Enabled = true;
            string[] before = Tuning(mode);
            Assert.That(preset.ApplyTo(mode), Is.EqualTo(2));
            Assert.That(mode.Get<Jumping>(includeDisabled: true).AirJumps.Count, Is.EqualTo(5));
            Assert.That(mode.Get<Ziplines>(includeDisabled: true).Enabled, Is.False);
            string[] after = Tuning(mode);
            for (int i = 0; i < before.Length; i++)
            {
                if (mode.Components[i] is Jumping or Ziplines) { continue; }
                Assert.That(after[i], Is.EqualTo(before[i]), $"{mode.Components[i].GetType().Name} wasn't in the preset, so it shouldn't change.");
            }
        }

        [Test]
        public void APreset_NeverAddsRemovesOrReordersComponents_AndReportsWhatItCantSet()
        {
            var source = New<StandardMovementMode>();
            var preset = New<MovementTuningPreset>();
            preset.Capture(source);
            preset.PartFor(typeof(Dashing)).settings.Add("noSuchSetting");

            var mode = New<StandardMovementMode>();
            mode.Remove<Ziplines>();
            mode.Remove<BouncePads>();
            mode.Add<BouncePads>(); // Now last.
            var order = mode.Components.Select(c => c.GetType()).ToArray();
            var problems = new List<string>();
            preset.ApplyTo(mode, problems);
            Assert.That(mode.Components.Select(c => c.GetType()), Is.EqualTo(order), "Applying a preset shouldn't change the mode's components or their order.");
            Assert.That(problems, Has.Some.Contains("Ziplines"), "A component the mode doesn't have is reported.");
            Assert.That(problems, Has.Some.Contains("noSuchSetting"), "A setting its component doesn't have is reported.");
        }

        [Test]
        public void APresetsCurves_AreCopied_NotShared()
        {
            var source = New<StandardMovementMode>();
            var preset = New<MovementTuningPreset>();
            preset.Capture(source);
            var mode = New<StandardMovementMode>();
            ChangeEverything(mode);
            preset.ApplyTo(mode);
            FieldInfo curve = MovementSettings.Find(typeof(Dashing), "dashSpeedCurve");
            Assume.That(curve, Is.Not.Null, "Test setup: Dashing should have a speed curve.");
            var inPreset = (AnimationCurve)curve.GetValue(preset.PartFor(typeof(Dashing)).values);
            var inMode = (AnimationCurve)curve.GetValue(mode.Get<Dashing>(includeDisabled: true));
            Assert.That(inMode, Is.Not.SameAs(inPreset));
            Assert.That(curve.GetValue(preset.PartFor(typeof(Dashing)).values), Is.Not.SameAs(curve.GetValue(source.Get<Dashing>())),
                "Saving a preset copies the mode's curves too.");
        }

        [Test]
        public void APresetsLists_AreCopied_NotShared()
        {
            var from = new ListSettingsComponent();
            from.Items.Add(new JumpHeightsLike { a = 1f, b = 2f });
            from.Items.Add(new JumpHeightsLike { a = 3f, b = 4f });
            var to = new ListSettingsComponent();
            FieldInfo items = MovementSettings.Find(typeof(ListSettingsComponent), "items");
            Assert.That(items, Is.Not.Null);
            Assert.That(MovementSettings.Same(items, from, to), Is.False);

            Assert.That(MovementSettings.Copy(items, from, to), Is.True);
            Assert.That(to.Items, Is.Not.SameAs(from.Items));
            CollectionAssert.AreEqual(from.Items, to.Items);
            Assert.That(MovementSettings.Same(items, from, to), Is.True);
            Assert.That(MovementSettings.Copy(items, from, to), Is.False, "Copying again changes nothing.");

            to.Items.Add(default);
            Assert.That(from.Items.Count, Is.EqualTo(2), "Adding to the copy leaves the original's list as it was.");
            to.Items.RemoveAt(2);
            Assert.That(MovementSettings.Same(items, from, to), Is.True);
            to.Items[1] = new JumpHeightsLike { a = 9f, b = 4f };
            Assert.That(MovementSettings.Same(items, from, to), Is.False, "Changing one element's field makes them differ.");
        }

        [Test]
        public void IsCopyableKind_AcceptsPrimitiveStructsAndListsOfThem()
        {
            Assert.That(MovementSettings.IsCopyableKind(typeof(float)), Is.True);
            Assert.That(MovementSettings.IsCopyableKind(typeof(SomeEnum)), Is.True);
            Assert.That(MovementSettings.IsCopyableKind(typeof(AnimationCurve)), Is.True);
            Assert.That(MovementSettings.IsCopyableKind(typeof(JumpHeightsLike)), Is.True);
            Assert.That(MovementSettings.IsCopyableKind(typeof(List<JumpHeightsLike>)), Is.True);
            Assert.That(MovementSettings.IsCopyableKind(typeof(Vector3[])), Is.False);
            Assert.That(MovementSettings.IsCopyableKind(typeof(string)), Is.False);
            Assert.That(MovementSettings.IsCopyableKind(typeof(List<string>)), Is.False);
            Assert.That(MovementSettings.IsCopyableKind(typeof(StructWithString)), Is.False);
        }
    }
}
