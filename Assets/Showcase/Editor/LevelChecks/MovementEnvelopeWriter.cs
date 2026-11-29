using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MeridianMotion.Characters;
using MeridianMotion.EditorTools;
using UnityEditor;
using UnityEngine;

namespace MeridianMotion.Showcase.LevelChecks
{
    /// <summary>
    /// Writes Tools/LevelSpec/envelope.json, the limits the levelspec tool's movement checks hold levels to, from what the
    /// showcase's character can do: the Character prefab, with the body the showcase's model gives it
    /// (ShowcaseCharacterModel, through CharacterModelSlot.BodyFor; the prefab's own model if that isn't in the project),
    /// measured by running its movement (MMotionMotor.Capabilities, through
    /// MovementSimulation). The levelspec tool is Python with nothing else to install, so it can't run the movement
    /// itself: this file is how it knows. Never edit it by hand. Saving the tuning in the editor writes it again
    /// (see MovementEnvelopeAutoWriter); MovementEnvelopeTests fails while it's out of date otherwise. The ramp gradient is the levels' own rule (LevelBuilderSettings'
    /// Max Ramp Gradient), not the character's.
    /// </summary>
    public static class MovementEnvelopeWriter
    {
        /// <summary>Where the envelope is written.</summary>
        public const string EnvelopePath = "Tools/LevelSpec/envelope.json";
        /// <summary>The character prefab whose movement the envelope is measured from (with the showcase's model: ShowcaseCharacterModel).</summary>
        public static string CharacterPrefabPath => CharacterSceneSetup.CharacterPrefabPath;
        // The level generation settings (the level editor assembly's LevelBuilderSettings, read by name: this assembly can't
        // reference it).
        private const string GrayboxSettingsPath = "Assets/Showcase/Levels/LevelBuilderSettings.asset";
        private const float DefaultRampGradient = 0.25f;

        [MenuItem("Tools/Meridian Motion/Showcase/Levels/Specs/Write Movement Envelope", priority = 120)]
        private static void WriteFromMenu()
        {
            string json = Write();
            EditorUtility.DisplayDialog("Write Movement Envelope", $"Wrote '{EnvelopePath}' from the showcase character's movement (the Character prefab with '{ModelSource()?.name}'):\n\n{json}", "OK");
        }

        /// <summary>For -executeMethod.</summary>
        public static void WriteFromCommandLine()
        {
            Write();
            CommandLine.Finish(true);
        }

        /// <summary>Measures the showcase's character and writes the envelope, returning what it wrote.</summary>
        public static string Write()
        {
            string json = Envelope();
            File.WriteAllText(EnvelopePath, json);
            Debug.Log($"[Movement envelope] Wrote '{EnvelopePath}' from '{CharacterPrefabPath}' with '{ModelSource()?.name}': {Capabilities()}");
            return json;
        }

        /// <summary>What the showcase's character (the Character prefab, with the body the showcase's model gives it) can do.</summary>
        public static MovementCapabilities Capabilities()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPrefabPath);
            var movement = prefab.GetComponent<MMotionMotor>();
            BodyShape? body = prefab.TryGetComponent(out CharacterModelSlot host) ? host.BodyFor(ModelSource(), movement) : null;
            return MovementSimulation.Measure(movement, body, gaps: true);
        }

        /// <summary>
        /// The model whose body the character is measured with: the showcase's (ShowcaseCharacterModel), or, if that isn't
        /// in the project, the Character prefab's own (warned of: the levels are sized for the showcase's).
        /// </summary>
        public static CharacterModelSource ModelSource()
        {
            CharacterModelSource source = ShowcaseCharacterModel.Source;
            if (source != null) { return source; }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPrefabPath);
            Debug.LogWarning($"[Movement envelope] The showcase's character model (GUID {ShowcaseCharacterModel.SourceGuid}) isn't in the project: measuring with the Character prefab's own.");
            return prefab != null && prefab.TryGetComponent(out CharacterModelSlot host) ? host.ModelSource : null;
        }

        /// <summary>The envelope's JSON for the showcase's character now.</summary>
        public static string Envelope()
        {
            MovementCapabilities c = Capabilities();
            float ramp = DefaultRampGradient;
            var settings = AssetDatabase.LoadAssetAtPath<ScriptableObject>(GrayboxSettingsPath);
            if (settings != null)
            {
                SerializedProperty gradient = new SerializedObject(settings).FindProperty("stairs.maxRampGradient");
                if (gradient != null) { ramp = gradient.floatValue; }
            }
            string N(float v) => float.IsNaN(v) ? "null" : v.ToString("0.##", CultureInfo.InvariantCulture);
            // A single jump's widest gaps between decks (stepping up; and catching the far lip), where they're measured.
            string Gaps(MovementCapabilities.Move m) => float.IsNaN(m.WidestGap) ? ""
                : $", \"widestGap\": {N(m.WidestGap)}, \"widestGapCatchingLip\": {N(m.WidestGapCatchingLip)}";
            string P(float v) => float.IsNaN(v) ? "null" : v.ToString("0.###", CultureInfo.InvariantCulture);
            // A single jump's reaction window: its three moments, each with when Jump is pressed (s from leaving the lip),
            // the widest gap crossed to a far deck at each landing offset, and its path ([s, along, up, along speed, up
            // speed, body's low, body's high] every sample).
            string Window(MovementCapabilities.Window w)
            {
                var widest = new StringBuilder();
                for (int i = 0; i < w.Widest.Count; i++)
                {
                    if (i > 0) { widest.Append(", "); }
                    widest.Append($"\"{P(MovementCapabilities.Window.LandingOffsets[i])}\": {N(w.Widest[i])}");
                }
                string path = string.Join(", ", w.Path.Select(s => $"[{P(s.Time)}, {P(s.Along)}, {P(s.Up)}, {P(s.AlongSpeed)}, {P(s.UpSpeed)}, {P(s.Low)}, {P(s.High)}]"));
                return $"{{\"moment\": \"{w.Moment}\", \"pressSeconds\": {P(w.PressSeconds)}, \"widest\": {{{widest}}}, \"path\": [{path}]}}";
            }
            string Windows(MovementCapabilities.Move m) => m.Windows.Count == 0 ? ""
                : $", \"windows\": [\n      {string.Join(",\n      ", m.Windows.Select(Window))}\n    ]";
            string Moves(IEnumerable<MovementCapabilities.Move> moves, string key) =>
                string.Join(",\n", moves.Select(m => $"    {{\"{key}\": {N(m.Reach)}{Gaps(m)}, \"move\": \"{m.Name}\"{Windows(m)}}}"));
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"about\": \"What the showcase's character can do (the Character prefab, with the body the showcase's model gives it: ShowcaseCharacterModel), measured by running its movement " +
                      "(MMotionMotor.Capabilities): the limits the movement checks hold a level's gaps, climbs, stairs, ramps and clearances to. " +
                      "A jump's distance is on a floor; a single jump's widestGap is the widest gap it crosses between decks (off the lip in coyote time, landing a step low and stepping up), " +
                      "and widestGapCatchingLip that or catching the far deck's lip (a vault onto it, or a ledge grab); wallRunGap is the widest gap a wall run crosses. " +
                      "A single jump's windows are a player's reaction window (" + MovementCapabilities.Window.ReactionTime + " s) off a lip: Jump at its start, middle and end (the last step a jump still counts from the ground, in coyote time), " +
                      "each with pressSeconds (from the feet leaving the lip), widest (the widest gap crossed to a far deck that many metres above the lip) and path (every " + MovementCapabilities.Window.SampleEvery + " s from the press: " +
                      "[s, along, up, along speed, up speed, body's low, body's high], from the lip). " +
                      "Written by Tools > Meridian Motion > Showcase > Levels > Specs > Write Movement Envelope: don't edit it. The ramp gradient is the levels' rule " +
                      "(LevelBuilderSettings' Max Ramp Gradient), not the character's limit.\",\n");
            sb.Append($"  \"stepHeight\": {N(c.StepHeight)},\n");
            sb.Append($"  \"walkableSlope\": {N(c.WalkableSlopeAngle)},\n");
            sb.Append($"  \"maxRampGradient\": {N(ramp)},\n");
            sb.Append($"  \"crouchHeight\": {N(c.CrouchHeight)},\n");
            sb.Append($"  \"standHeight\": {N(c.StandHeight)},\n");
            sb.Append($"  \"minJumpHeight\": {N(c.MinJumpHeight)},\n");
            sb.Append($"  \"maxJumpHeight\": {N(c.MaxJumpHeight)},\n");
            sb.Append($"  \"jumps\": [\n{Moves(c.Jumps, "distance")}\n  ],\n");
            sb.Append($"  \"climbs\": [\n{Moves(c.Climbs, "height")}\n  ],\n");
            sb.Append($"  \"slideLength\": {N(c.SlideLength)},\n");
            sb.Append($"  \"rollLength\": {N(c.RollLength)},\n");
            sb.Append($"  \"wallRunLength\": {N(c.WallRunLength)},\n");
            sb.Append($"  \"wallRunDrop\": {N(c.WallRunDrop)},\n");
            sb.Append($"  \"wallRunGap\": {N(c.WallRunGap)}\n");
            sb.Append("}\n");
            return sb.ToString();
        }
    }
}
