using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeridianMotion.Showcase.Levels
{
    /// <summary>
    /// Level specs (LevelSpec), every showcase level's source: builds a level from its spec (the build window, or
    /// -executeMethod), compares two builds object for object (Snapshot, Compare), and writes the specs' JSON Schema for
    /// other tools.
    ///
    /// Menu: Tools > Meridian Motion > Showcase > Levels > Specs. Command line (Unity closed):
    /// <c>-executeMethod MeridianMotion.Showcase.Levels.LevelSpecTools.BuildFromCommandLine -spec Assets/Showcase/Levels/LevelPlayground.level.json</c>
    /// and <c>...LevelSpecTools.WriteSchemaFromCommandLine</c>.
    /// </summary>
    public static class LevelSpecTools
    {
        /// <summary>Where the levels' specs are: "[scene file name].level.json".</summary>
        public const string SpecFolder = "Assets/Showcase/Levels";
        /// <summary>The specs' JSON Schema, for tools outside Unity (relative to the project folder).</summary>
        public const string SchemaPath = "Tools/LevelSpec/level-spec.schema.json";

        // ---- Building ----

        /// <summary>
        /// Builds parts in a new scene (replacing what's open) under a root named name, in the levels' palette, as
        /// LevelDefinition does up to its environment (no environment, saving or bakes). Returns the root.
        /// </summary>
        private static Transform BuildParts(string name, IEnumerable<(string name, Action<Transform, Material> build)> parts)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Material[] palette = LevelDefinition.Palette();
            Material concrete = palette[(int)Graybox.GrayboxMaterial.Concrete];
            Transform root = new GameObject(name).transform;
            Graybox.ClearDeferred();
            foreach ((string _, Action<Transform, Material> build) in parts)
            {
                Graybox.UsePalette(palette);
                // Each part starts from the generation settings' dimensions, as a spec's parts are built.
                Graybox.Begin(concrete);
                build(root, concrete);
            }
            Graybox.UsePalette(palette);
            Graybox.Begin(concrete);
            Graybox.RunDeferred();
            return root;
        }

        /// <summary>The level a spec builds: its parts, in order, each built from its pieces; its flora seed, sky and post-processing.</summary>
        internal static LevelDefinition SceneFor(LevelSpec spec) => new(spec.Name, spec.Scene,
            spec.Parts.Select(part => (part.Name, (Action<Transform, Material>)((root, material) =>
            {
                Graybox.Begin(material);
                // Each part, so a spec's parts built without the level's steps (BuildParts) have it too.
                Graybox.FloraSeed = spec.FloraSeed;
                LevelSpec.Build(part, root);
            }))).ToArray()) { FloraSeed = spec.FloraSeed, SkyPath = spec.Sky, KeepPostProcessing = spec.KeepPostProcessing };

        /// <summary>For tests: builds a spec's parts (as JSON text) in a new scene, without its environment or bakes; returns the root.</summary>
        public static Transform BuildForTest(string json)
        {
            LevelSpec spec = LevelSpec.FromJson(json);
            return BuildParts(spec.Name, SceneFor(spec).Parts);
        }

        // ---- Comparing builds ----

        private static string F(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        private static string F(Vector3 v) => $"({F(v.x)}, {F(v.y)}, {F(v.z)})";

        /// <summary>
        /// A level's objects as lines of text, in hierarchy order: each object's path, transform, static flags and
        /// layer, and what's on it (meshes by size and a checksum of their vertices, materials, colliders, text,
        /// lights, LOD groups), to compare two builds by.
        /// </summary>
        public static List<string> Snapshot(Transform root)
        {
            var lines = new List<string>();
            void Visit(Transform t, string path)
            {
                var sb = new StringBuilder(path);
                GameObject go = t.gameObject;
                // A label's mesh is TextMeshPro's to make, when it next updates: its text is compared, not its mesh.
                bool label = go.GetComponents<Component>().Any(c => c.GetType().Name.StartsWith("TextMeshPro"));
                sb.Append($" | {F(t.localPosition)} {F(t.localEulerAngles)} {F(t.localScale)} | {GameObjectUtility.GetStaticEditorFlags(go)} {go.layer} {go.activeSelf}");
                foreach (Component c in go.GetComponents<Component>())
                {
                    switch (c)
                    {
                        case Transform: break;
                        case MeshFilter when label: break;
                        case MeshFilter mf when mf.sharedMesh != null:
                            Mesh m = mf.sharedMesh;
                            Vector3 sum = Vector3.zero;
                            foreach (Vector3 v in m.vertices) { sum += v; }
                            sb.Append($" | Mesh {m.vertexCount}v {m.subMeshCount}s {F(m.bounds.center)} {F(m.bounds.size)} {F(sum)}");
                            break;
                        case Renderer r:
                            sb.Append($" | {r.GetType().Name} {string.Join(",", r.sharedMaterials.Select(mat => mat != null ? mat.name : "none"))} {r.shadowCastingMode}");
                            break;
                        case BoxCollider b: sb.Append($" | Box {F(b.center)} {F(b.size)} {b.isTrigger} {b.enabled}"); break;
                        case Collider col: sb.Append($" | {col.GetType().Name} {F(col.bounds.center)} {F(col.bounds.size)} {col.isTrigger}"); break;
                        case Light l: sb.Append($" | Light {l.type} {F(l.intensity)} {F(l.range)} {l.color}"); break;
                        case LODGroup g: sb.Append($" | LOD {g.lodCount} {string.Join(",", g.GetLODs().Select(lod => F(lod.screenRelativeTransitionHeight)))}"); break;
                        default:
                            sb.Append($" | {c.GetType().Name}");
                            if (c.GetType().GetProperty("text")?.GetValue(c) is string text) { sb.Append($" \"{text}\""); }
                            break;
                    }
                }
                lines.Add(sb.ToString());
                var seen = new Dictionary<string, int>();
                foreach (Transform child in t)
                {
                    seen[child.name] = seen.TryGetValue(child.name, out int n) ? n + 1 : 1;
                    Visit(child, $"{path}/{child.name}{(seen[child.name] > 1 ? "#" + seen[child.name] : "")}");
                }
            }
            Visit(root, root.name);
            return lines;
        }

        /// <summary>How two snapshots differ: the first few lines that do, and the counts if they differ in length.</summary>
        public static List<string> Compare(List<string> expected, List<string> actual, int most = 12)
        {
            var differences = new List<string>();
            if (expected.Count != actual.Count) { differences.Add($"{expected.Count} objects expected, {actual.Count} built."); }
            for (int i = 0; i < Math.Min(expected.Count, actual.Count) && differences.Count < most; i++)
            {
                if (expected[i] != actual[i]) { differences.Add($"expected: {expected[i]}\n   built: {actual[i]}"); }
            }
            return differences;
        }

        // ---- Exporting ----

        // ---- Building from a spec ----

        [MenuItem("Tools/Meridian Motion/Showcase/Levels/Specs/Build Level from Spec…", priority = 120)]
        private static void BuildFromMenu()
        {
            string path = EditorUtility.OpenFilePanel("Build Level from Spec", SpecFolder, "json");
            if (string.IsNullOrEmpty(path)) { return; }
            LevelSpec spec;
            try { spec = LevelSpec.FromJson(File.ReadAllText(path)); }
            catch (FormatException e)
            {
                EditorUtility.DisplayDialog("Build Level from Spec", $"'{Path.GetFileName(path)}' isn't a level spec that can be built:\n\n{e.Message}", "OK");
                return;
            }
            LevelBuildWindow.BuildFromMenu(SceneFor(spec));
        }

        /// <summary>For -executeMethod: builds the level in the spec at -spec (its scene, environment and bakes), as its builder would, then exits.</summary>
        public static void BuildFromCommandLine()
        {
            string path = CommandLine.Argument("-spec");
            if (path == null)
            {
                Debug.LogError("[Level specs] Give the spec to build with -spec <path>.");
                CommandLine.Finish(false);
                return;
            }
            SceneFor(LevelSpec.FromJson(File.ReadAllText(path))).Build();
            CommandLine.Finish(true);
        }

        // ---- The schema ----

        [MenuItem("Tools/Meridian Motion/Showcase/Levels/Specs/Write Spec Schema", priority = 120)]
        private static void WriteSchemaFromMenu() => WriteSchema();

        /// <summary>For -executeMethod: writes the specs' JSON Schema, then exits.</summary>
        public static void WriteSchemaFromCommandLine()
        {
            WriteSchema();
            CommandLine.Finish(true);
        }

        /// <summary>Writes the specs' JSON Schema (draft 2020-12), from the pieces' parameters, to SchemaPath.</summary>
        public static void WriteSchema()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SchemaPath));
            File.WriteAllText(SchemaPath, LevelSpecJson.WritePretty(Schema()) + "\n");
            Debug.Log($"[Level specs] Wrote the spec schema to '{SchemaPath}' ({LevelSpec.Pieces.Count} pieces).");
        }

        /// <summary>The specs' JSON Schema, as JSON values.</summary>
        public static JsonObject Schema()
        {
            JsonObject Obj(params (string key, object value)[] entries)
            {
                var o = new JsonObject();
                foreach ((string key, object value) in entries) { o[key] = value; }
                return o;
            }
            List<object> L(params object[] items) => items.ToList();
            JsonObject Ref(string name) => Obj(("$ref", "#/$defs/" + name));
            JsonObject Numbers(int n, string description) => Obj(("type", "array"), ("items", Obj(("type", "number"))),
                ("minItems", n), ("maxItems", n), ("description", description));

            JsonObject TypeOf(Type t)
            {
                if (t == typeof(float)) { return Obj(("type", "number")); }
                if (t == typeof(int)) { return Obj(("type", "integer")); }
                if (t == typeof(bool)) { return Obj(("type", "boolean")); }
                if (t == typeof(string)) { return Obj(("type", L("string", "null"))); }
                if (t.IsEnum) { return Ref(t.Name.ToLowerInvariant()); }
                if (t == typeof(Vector2)) { return Ref("point2"); }
                if (t == typeof(Vector3)) { return Ref("point3"); }
                if (t == typeof(UnityEngine.Rect)) { return Ref("area"); }
                if (t == typeof(Graybox.Cell)) { return Ref("cell"); }
                if (t == typeof(System.Random)) { return Ref("random"); }
                if (t == typeof(Transform)) { return Ref("path"); }
                if (t.IsGenericType && t.FullName.StartsWith("System.ValueTuple`"))
                {
                    Type[] items = t.GetGenericArguments();
                    return Obj(("type", "array"), ("prefixItems", items.Select(i => (object)TypeOf(i)).ToList()),
                        ("minItems", items.Length), ("maxItems", items.Length));
                }
                Type element = LevelSpec.ElementOf(t);
                if (element != null) { return Obj(("type", "array"), ("items", TypeOf(element))); }
                throw new NotSupportedException($"No schema for a {t.Name}.");
            }

            var defs = new JsonObject
            {
                ["point2"] = Numbers(2, "A point on the ground plane: [x, z], metres, +z north."),
                ["point3"] = Numbers(3, "A point or size: [x, y, z], metres."),
                ["area"] = Numbers(4, "An area on the ground plane: [xMin, zMin, xMax, zMax], metres."),
                ["path"] = Obj(("type", "string"), ("description",
                    "A parent: its path under the level's root, names separated by '/' ('' is the root), '#n' after the nth (from 2) child with the same name.")),
                ["random"] = Obj(("type", "object"), ("properties", Obj(("seed", Obj(("type", "integer"))))), ("required", L("seed")),
                    ("additionalProperties", false), ("description", "A random number generator, by its seed.")),
                ["cell"] = Obj(("type", "object"), ("description", "A room or passage of an enclosed network (Graybox.Cells): its area, floor and ceiling heights, and whether it's open above."),
                    ("properties", Obj(("name", Obj(("type", "string"))), ("x0", Obj(("type", "number"))), ("z0", Obj(("type", "number"))),
                        ("x1", Obj(("type", "number"))), ("z1", Obj(("type", "number"))), ("floor", Obj(("type", "number"))),
                        ("ceiling", Obj(("type", "number"))), ("open", Obj(("type", "boolean"))))),
                    ("required", L("x0", "z0", "x1", "z1", "floor", "ceiling")), ("additionalProperties", false)),
            };
            foreach (Type e in LevelSpec.Pieces.Values.SelectMany(m => m.GetParameters()).Select(p => p.ParameterType)
                         .Where(t => t.IsEnum).Distinct())
            {
                defs[e.Name.ToLowerInvariant()] = Obj(("enum", Enum.GetNames(e).Cast<object>().ToList()));
            }
            var stateProperties = Obj(("piece", Obj(("const", LevelSpec.StatePiece))));
            foreach ((string key, _, _) in LevelSpec.StateFields) { stateProperties[key] = Obj(("type", "number")); }
            defs["piece." + LevelSpec.StatePiece] = Obj(("type", "object"), ("properties", stateProperties), ("required", L("piece")),
                ("additionalProperties", false), ("description", "Sets the stairs' step size and the decks' and rails' dimensions for the pieces after it in its part."));

            var oneOf = new List<object> { Ref("piece." + LevelSpec.StatePiece) };
            foreach ((string name, MethodInfo method) in LevelSpec.Pieces.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                var properties = Obj(("piece", Obj(("const", name))));
                var required = new List<object> { "piece" };
                foreach (ParameterInfo p in method.GetParameters())
                {
                    JsonObject type = TypeOf(p.ParameterType);
                    if (p.HasDefaultValue)
                    {
                        object d = LevelSpec.DefaultOf(p);
                        var withDefault = new JsonObject();
                        foreach (string k in type.Keys) { withDefault[k] = type[k]; }
                        withDefault["default"] = LevelSpec.Encode(d, null);
                        type = withDefault;
                    }
                    else if (p.GetCustomAttribute<ParamArrayAttribute>() == null) { required.Add(p.Name); }
                    properties[p.Name] = type;
                }
                defs["piece." + name] = Obj(("type", "object"), ("properties", properties), ("required", required), ("additionalProperties", false));
                oneOf.Add(Ref("piece." + name));
            }
            defs["piece"] = Obj(("oneOf", oneOf));
            defs["part"] = Obj(("type", "object"), ("properties", Obj(("name", Obj(("type", "string"))),
                    ("pieces", Obj(("type", "array"), ("items", Ref("piece")))))),
                ("required", L("name")), ("additionalProperties", false));

            return Obj(
                ("$schema", "https://json-schema.org/draft/2020-12/schema"),
                ("title", "Character Showcase level spec"),
                ("description", "A level as the Graybox pieces it's built from, in order (see LevelSpec). Written by LevelSpecTools from the pieces' parameters: regenerate it, don't edit it."),
                ("type", "object"),
                ("properties", Obj(
                    ("format", Obj(("const", LevelSpec.Format))),
                    ("version", Obj(("type", "integer"), ("maximum", LevelSpec.Version))),
                    ("name", Obj(("type", "string"), ("minLength", 1))),
                    ("scene", Obj(("type", "string"), ("pattern", "^Assets/.+\\.unity$"))),
                    ("floraSeed", Obj(("type", "integer"), ("description", "The level's flora seed: which variant of its kind each tree and shrub gets, and how it's mirrored and shaped (LevelDefinition.FloraSeed). Left out: 0."))),
                    ("sky", Obj(("type", "string"), ("pattern", "^Assets/.+\\.mat$"), ("description", "The level's skybox: a material's path, used as it is (LevelDefinition.SkyPath). Left out: the build's procedural sky."))),
                    ("keepPostProcessing", Obj(("type", "boolean"), ("description", "Whether the build keeps the level's post-processing profile, making one only if there's none, so its tuning lasts across rebuilds (LevelDefinition.KeepPostProcessing). Left out: false, made again."))),
                    ("parts", Obj(("type", "array"), ("items", Ref("part")))))),
                ("required", L("format", "name", "scene", "parts")),
                ("additionalProperties", false),
                ("$defs", defs));
        }

    }
}
