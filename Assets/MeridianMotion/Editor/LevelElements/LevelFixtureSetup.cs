using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MeridianMotion.Levels;
using UnityEditor.Events;
using UnityEditor;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine;

namespace MeridianMotion.Levels.EditorTools
{
    /// <summary>
    /// Turns a level's fixtures into the level elements they stand for (this assembly's mechanics: moving platforms,
    /// ropes, water and the rest). A level is built as geometry named for what each part is, with its settings after the
    /// name as "key=value" pairs, and this adds the components. The level builders run it on every level they build,
    /// and Set Up Scene runs it again (it leaves what's set up as it is), for a scene built some other way:
    /// <list type="bullet">
    /// <item>"Moving Platform (…) | travel=x,y,z | period=s | pause=s | spin=x,y,z | phase=f | smooth=0/1" gets a
    /// kinematic Rigidbody and a TickedPlatform.</item>
    /// <item>"Pushable Crate | pull=0/1 | speed=f" gets a Rigidbody and a PushableBlock.</item>
    /// <item>"Timing Gate | course=name | role=start-finish/start/finish/split | index=n | distance=m" (a trigger) gets a TimingGate, timed
    /// by a CourseTimer for its course, found or made in the scene's "Course Timers" group (CoursesName). Who's racing is
    /// the game's to say (Set Up Scene connects the spawner).</item>
    /// <item>"Timing Display | course=name" (a TextMeshPro) shows that course's times.</item>
    /// <item>"Ladder | height=m | width=m | spacing=m | rail=m | rung=m" gets a Ladder that keeps the level's mesh (its
    /// rungs where the level put them). Only names starting "Ladder |": "Ladder (future): …" markers aren't ladders.</item>
    /// <item>"Rope | length=m | thickness=m" (at its anchor) gets a Rope, which draws itself as it swings, in the level's
    /// material. Only names starting "Rope |": "Rope Anchor" placeholders and "Rope Swing (future)" markers aren't ropes.</item>
    /// <item>"Zipline | length=m | speed=m/s" (at the cable's start, its +Z along the cable) gets a Zipline that keeps
    /// the level's cable.</item>
    /// <item>"Bounce Pad | height=m | keep=f" gets a LaunchPad, squashing its "Spring" child when it launches someone.</item>
    /// <item>"Climbable Panel | speed=f" gets a ClimbableSurface (all of it climbable) with that speed multiplier.</item>
    /// <item>"Wall-Run Wall" and "Wall-Slide Wall" (each alone, or followed by a space and anything: "Wall-Run Wall
    /// (+8)") get a TraversableWall marking them for wall runs or for wall slides (never both): a wall without one is
    /// neither (unless the character's movement says any wall will do).</item>
    /// <item>"Water | size=x,y,z | label=name" (at its surface's centre) gets a Water of that width, depth and length that
    /// keeps the level's surface. Only names starting "Water |".</item>
    /// <item>"Checkpoint | id=name | start=0/1 | size=x,y,z" (at its respawn point, facing the way a character respawned
    /// there faces) gets a Checkpoint whose box stands on that point.</item>
    /// <item>"Hazard Volume (label) | size=x,y,z" (at its middle; the label optional) gets a HazardVolume.</item>
    /// <item>"Lesson Zone | lesson=id | size=x,y,z" (at its middle) gets a LessonZone.</item>
    /// <item>"Shortcut Gate | id=name | travel=x,y,z | time=s" (the gate's geometry) gets a kinematic Rigidbody and a
    /// ShortcutGate; "Shortcut Trigger | gate=name | size=x,y,z" (at its middle) gets a ShortcutTrigger that opens the gate
    /// of that id.</item>
    /// <item>"Switch | id=name | kind=toggle/momentary/once | hold=s | on=0/1 | label=text" (at the point a hand uses,
    /// facing out toward where a character stands) gets a LevelSwitch, its "Handle" child (SwitchHandleName) as its handle,
    /// thrown (a lever's) or pressed in (a momentary switch's button); a label gets an InteractionLabel saying it.
    /// "Switched Gate | switches=name,name | all=0/1 | travel=x,y,z | time=s" (the gate's geometry) gets a kinematic
    /// Rigidbody and a SwitchedGate opened by the switches of those ids (all of them, with all=1).</item>
    /// <item>A timing gate's "role=split | index=n" makes it its course's split n; a pushable crate's "reset=id,id" adds a
    /// ResetOnRespawn putting it back on a respawn at those checkpoints.</item>
    /// </list>
    /// The names' starts are the constants here, which the level builders name their fixtures by. Spawn markers
    /// (SpawnMarkerPrefix) aren't level elements: Set Up Scene turns them into the spawner's spawn points.
    /// </summary>
    public static class LevelFixtureSetup
    {
        /// <summary>How a moving platform's name starts (Graybox.MovingPlatformPrefix).</summary>
        public const string MovingPlatformPrefix = "Moving Platform";
        /// <summary>How a pushable crate's name starts (Graybox.PushablePrefix).</summary>
        public const string PushablePrefix = "Pushable Crate";
        /// <summary>How a timing gate's name starts (Graybox.TimingGatePrefix).</summary>
        public const string TimingGatePrefix = "Timing Gate";
        /// <summary>How a timing gate's sign's name starts (Graybox.TimingDisplayPrefix).</summary>
        public const string TimingDisplayPrefix = "Timing Display";
        /// <summary>
        /// How a ladder's name starts (Graybox.LadderPrefix): a ladder's is "Ladder |", not "Ladder (future)".
        /// </summary>
        public const string LadderPrefix = "Ladder";
        /// <summary>How a rope's name starts (Graybox.RopePrefix).</summary>
        public const string RopePrefix = "Rope";
        /// <summary>How a zipline's name starts (Graybox.ZiplinePrefix).</summary>
        public const string ZiplinePrefix = "Zipline";
        /// <summary>How a bounce pad's name starts (Graybox.BouncePadPrefix).</summary>
        public const string BouncePadPrefix = "Bounce Pad";
        /// <summary>How a body of water's name starts (Graybox.WaterPrefix).</summary>
        public const string WaterPrefix = "Water";
        /// <summary>How a conveyor belt's name starts (Graybox.ConveyorBeltPrefix): "Conveyor Belt (label) | speed=…".</summary>
        public const string ConveyorBeltPrefix = "Conveyor Belt";
        /// <summary>The name of a conveyor belt's child holding the stripes slid along it, for show.</summary>
        public const string ConveyorStripesName = "Stripes";
        /// <summary>The name of a bounce pad's child that squashes when it launches someone.</summary>
        public const string BouncePadSpringName = "Spring";
        /// <summary>How a climbable panel's name starts (Graybox.ClimbablePrefix).</summary>
        public const string ClimbablePrefix = "Climbable Panel";
        /// <summary>How a wall marked for wall runs is named (Graybox.MarkedWall).</summary>
        public const string WallRunWallPrefix = "Wall-Run Wall";
        /// <summary>How a wall marked for wall slides is named (Graybox.MarkedWall).</summary>
        public const string WallSlideWallPrefix = "Wall-Slide Wall";
        /// <summary>The group at the scene's root that the courses' timers are made in.</summary>
        public const string CoursesName = "Course Timers";
        /// <summary>How a spawn marker's name starts: where a character can spawn (Set Up Scene makes them spawn points).</summary>
        public const string SpawnMarkerPrefix = "Spawn Point";
        /// <summary>How a checkpoint's name starts (Graybox.CheckpointPrefix): "Checkpoint | id=… | start=0/1 | size=x,y,z", at its respawn point.</summary>
        public const string CheckpointPrefix = "Checkpoint";
        /// <summary>How a hazard volume's name starts (Graybox.HazardPrefix): "Hazard Volume | size=x,y,z", at its middle.</summary>
        public const string HazardPrefix = "Hazard Volume";
        /// <summary>How a lesson zone's name starts (Graybox.LessonZonePrefix): "Lesson Zone | lesson=… | size=x,y,z", at its middle.</summary>
        public const string LessonZonePrefix = "Lesson Zone";
        /// <summary>How a shortcut gate's name starts (Graybox.ShortcutGatePrefix): "Shortcut Gate | id=… | travel=x,y,z | time=s".</summary>
        public const string ShortcutGatePrefix = "Shortcut Gate";
        /// <summary>How a shortcut trigger's name starts (Graybox.ShortcutTriggerPrefix): "Shortcut Trigger | gate=… | size=x,y,z", at its middle.</summary>
        public const string ShortcutTriggerPrefix = "Shortcut Trigger";
        /// <summary>How a switch's name starts (Graybox.SwitchPrefix): "Switch | id=… | kind=toggle/momentary/once | hold=s | on=0/1 | label=…".</summary>
        public const string SwitchPrefix = "Switch";
        /// <summary>The child of a switch that's its handle (moved while it's on).</summary>
        public const string SwitchHandleName = "Handle";
        /// <summary>How a switched gate's name starts (Graybox.SwitchedGatePrefix): "Switched Gate | switches=…,… | all=0/1 | travel=x,y,z | time=s".</summary>
        public const string SwitchedGatePrefix = "Switched Gate";
        /// <summary>How far (degrees, about its own x) a lever's handle is thrown while it's on: from leaning back to leaning out.</summary>
        public const float LeverThrow = 70f;
        /// <summary>How far (m) a momentary switch's button is pressed in while it's on.</summary>
        public const float ButtonTravel = 0.04f;

        /// <summary>Whether name is a fixture's: the prefix alone, or followed by a space ("Moving Platform (Lift) | …").</summary>
        public static bool IsNamed(string name, string prefix) =>
            name == prefix || name.StartsWith(prefix + " ", StringComparison.Ordinal);

        /// <summary>The settings after a fixture's name: its "key=value" pairs, between " | ".</summary>
        public static Dictionary<string, string> Parameters(string name)
        {
            var parameters = new Dictionary<string, string>();
            foreach (string part in name.Split('|').Skip(1))
            {
                int equals = part.IndexOf('=');
                if (equals > 0) { parameters[part[..equals].Trim()] = part[(equals + 1)..].Trim(); }
            }
            return parameters;
        }

        private static float Float(Dictionary<string, string> p, string key, float fallback) =>
            p.TryGetValue(key, out string v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : fallback;

        private static bool Bool(Dictionary<string, string> p, string key, bool fallback) =>
            p.TryGetValue(key, out string v) ? v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) : fallback;

        private static Vector3 Vector(Dictionary<string, string> p, string key, Vector3 fallback)
        {
            if (!p.TryGetValue(key, out string v)) { return fallback; }
            string[] xyz = v.Split(',');
            if (xyz.Length != 3) { return fallback; }
            var r = new float[3];
            for (int i = 0; i < 3; i++)
            {
                if (!float.TryParse(xyz[i], NumberStyles.Float, CultureInfo.InvariantCulture, out r[i])) { return fallback; }
            }
            return new Vector3(r[0], r[1], r[2]);
        }

        /// <summary>Sets a moving platform up from its name's settings (adding what it needs).</summary>
        public static TickedPlatform SetUpMovingPlatform(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            GameObjectUtility.SetStaticEditorFlags(obj, 0);
            Need<Rigidbody>(obj, withUndo);
            TickedPlatform platform = Need<TickedPlatform>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(platform, "Set Up Scene"); }
            platform.travel = Vector(p, "travel", Vector3.zero);
            platform.roundTripTime = Mathf.Max(0.1f, Float(p, "period", 6f));
            platform.pauseAtEnds = Mathf.Max(0f, Float(p, "pause", 0.75f));
            platform.spinDegreesPerSecond = Vector(p, "spin", Vector3.zero);
            platform.phaseOffset = Mathf.Clamp01(Float(p, "phase", 0f));
            platform.easeAtEnds = Bool(p, "smooth", true);
            return platform;
        }

        /// <summary>Sets a pushable crate up from its name's settings (adding what it needs).</summary>
        public static PushableBlock SetUpPushable(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            GameObjectUtility.SetStaticEditorFlags(obj, 0);
            Need<Rigidbody>(obj, withUndo);
            PushableBlock pushable = Need<PushableBlock>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(pushable, "Set Up Scene"); }
            pushable.CanBePulled = Bool(p, "pull", true);
            pushable.SpeedMultiplier = Float(p, "speed", 1f);
            if (p.TryGetValue("reset", out string reset) && reset.Length > 0)
            {
                ResetOnRespawn resets = Need<ResetOnRespawn>(obj, withUndo);
                if (withUndo) { Undo.RecordObject(resets, "Set Up Scene"); }
                resets.CheckpointIds.Clear();
                resets.CheckpointIds.AddRange(reset.Split(',').Select(id => id.Trim()).Where(id => id.Length > 0));
            }
            return pushable;
        }

        /// <summary>Whether name is a ladder's: "Ladder | …" (not a "Ladder (future)" marker).</summary>
        public static bool IsLadder(string name) => name.StartsWith(LadderPrefix + " |", StringComparison.Ordinal);

        /// <summary>Sets a ladder up from its name's settings (adding what it needs), keeping the level's mesh.</summary>
        public static ClimbableLadder SetUpLadder(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            ClimbableLadder ladder = Need<ClimbableLadder>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(ladder, "Set Up Scene"); }
            ladder.BuildsMesh = false;
            ladder.Height = Float(p, "height", 4f);
            ladder.Width = Float(p, "width", 0.6f);
            ladder.RungSpacing = Float(p, "spacing", 0.3f);
            ladder.RailDepth = Float(p, "rail", 0.06f);
            ladder.RungSize = Float(p, "rung", 0.035f);
            return ladder;
        }

        /// <summary>
        /// Whether name is a fixture's with settings that may have a label: "Prefix | …" or "Prefix (label) | …" (a hazard's,
        /// "Hazard Volume (Pit) | size=…").
        /// </summary>
        public static bool IsLabelledFixture(string name, string prefix) =>
            IsFixture(name, prefix) || (name.StartsWith(prefix + " (", StringComparison.Ordinal) && name.Contains(") |"));

        /// <summary>Whether name is a fixture's with settings: the prefix followed by " |" (not a placeholder or marker named for it).</summary>
        public static bool IsFixture(string name, string prefix) => name.StartsWith(prefix + " |", StringComparison.Ordinal);

        /// <summary>Sets a rope up from its name's settings (adding what it needs): it draws itself, in the level's material, as it swings.</summary>
        public static SwingRope SetUpRope(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            GameObjectUtility.SetStaticEditorFlags(obj, 0);
            SwingRope rope = Need<SwingRope>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(rope, "Set Up Scene"); }
            rope.Length = Float(p, "length", 8f);
            rope.Thickness = Float(p, "thickness", 0.07f);
            if (obj.TryGetComponent(out MeshRenderer renderer) && renderer.sharedMaterial != null) { rope.Material = renderer.sharedMaterial; }
            rope.BuildsMesh = true;
            return rope;
        }

        /// <summary>Sets a zipline up from its name's settings (adding what it needs), keeping the level's cable.</summary>
        public static ZiplineCable SetUpZipline(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            ZiplineCable line = Need<ZiplineCable>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(line, "Set Up Scene"); }
            line.BuildsMesh = false;
            line.LocalEnd = Vector3.forward * Mathf.Max(0.1f, Float(p, "length", 10f));
            line.MaxSpeed = Float(p, "speed", 16f);
            return line;
        }

        /// <summary>Sets a bounce pad up from its name's settings (adding what it needs), its "Spring" child squashing on launches.</summary>
        public static LaunchPad SetUpBouncePad(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            LaunchPad pad = Need<LaunchPad>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(pad, "Set Up Scene"); }
            pad.LaunchHeight = Float(p, "height", 6f);
            pad.MomentumKept = Float(p, "keep", 1f);
            Transform spring = obj.transform.Find(BouncePadSpringName);
            if (spring != null)
            {
                GameObjectUtility.SetStaticEditorFlags(spring.gameObject, 0);
                pad.Spring = spring;
            }
            return pad;
        }

        /// <summary>Sets a conveyor belt up from its name's settings (adding what it needs), its "Stripes" child slid along it.</summary>
        public static ConveyorBelt SetUpConveyorBelt(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            ConveyorBelt belt = Need<ConveyorBelt>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(belt, "Set Up Scene"); }
            belt.Speed = Float(p, "speed", 12f);
            belt.StripeSpacing = Float(p, "spacing", 2f);
            Transform stripes = obj.transform.Find(ConveyorStripesName);
            if (stripes != null)
            {
                GameObjectUtility.SetStaticEditorFlags(stripes.gameObject, 0);  // They move.
                belt.Stripes = stripes;
            }
            return belt;
        }

        /// <summary>
        /// Makes a body of water swimmable, from its name's settings (adding what it needs), keeping the level's surface
        /// (its mesh and material).
        /// </summary>
        public static SwimmableWater SetUpWater(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            SwimmableWater water = Need<SwimmableWater>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(water, "Set Up Scene"); }
            water.BuildsMesh = false;
            water.Size = Vector(p, "size", new Vector3(10f, 3f, 10f));
            return water;
        }

        /// <summary>Makes a climbable panel climbable, from its name's settings (adding what it needs).</summary>
        public static ClimbableSurface SetUpClimbable(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            ClimbableSurface surface = Need<ClimbableSurface>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(surface, "Set Up Scene"); }
            surface.SpeedMultiplier = Float(p, "speed", 1f);
            return surface;
        }

        /// <summary>The name a wall marked for a move is given: WallRunWallPrefix or WallSlideWallPrefix.</summary>
        public static string MarkedWallPrefix(TraversableWall.WallMove move) =>
            move == TraversableWall.WallMove.WallSlide ? WallSlideWallPrefix : WallRunWallPrefix;

        /// <summary>
        /// Marks a wall for wall runs or wall slides (adding a TraversableWall), as its name says. Its mark is set from the
        /// name each time, so renaming it and setting up again changes it.
        /// </summary>
        public static TraversableWall SetUpTraversableWall(GameObject obj, TraversableWall.WallMove move, bool withUndo)
        {
            TraversableWall wall = Need<TraversableWall>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(wall, "Set Up Scene"); }
            wall.Move = move;
            return wall;
        }

        /// <summary>The role a timing gate's settings give it.</summary>
        public static TimingGateRole Role(Dictionary<string, string> p) =>
            p.TryGetValue("role", out string role) ? role switch
                {
                    "start" => TimingGateRole.Start, "finish" => TimingGateRole.Finish, "split" => TimingGateRole.Split,
                    _ => TimingGateRole.StartAndFinish,
                }
                : TimingGateRole.StartAndFinish;

        /// <summary>Sets a level volume's box from its name's size (its box around the object's position, or standing on it).</summary>
        private static T SetUpVolume<T>(GameObject obj, bool withUndo, bool standing) where T : LevelVolume
        {
            Dictionary<string, string> p = Parameters(obj.name);
            T volume = Need<T>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(volume, "Set Up Scene"); }
            Vector3 size = Vector(p, "size", new Vector3(4f, 3f, 4f));
            volume.Size = size;
            volume.Center = standing ? new Vector3(0f, size.y / 2f, 0f) : Vector3.zero;
            return volume;
        }

        /// <summary>Makes a checkpoint from its name's settings: its box standing on the object's position, its respawn point.</summary>
        public static Checkpoint SetUpCheckpoint(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            Checkpoint checkpoint = SetUpVolume<Checkpoint>(obj, withUndo, standing: true);
            checkpoint.Id = p.TryGetValue("id", out string id) ? id : obj.name;
            checkpoint.IsStart = Bool(p, "start", false);
            return checkpoint;
        }

        /// <summary>Makes a hazard volume from its name's size (around the object's position).</summary>
        public static HazardVolume SetUpHazard(GameObject obj, bool withUndo) => SetUpVolume<HazardVolume>(obj, withUndo, standing: false);

        /// <summary>Makes a lesson zone from its name's settings (around the object's position).</summary>
        public static LessonZone SetUpLessonZone(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            LessonZone zone = SetUpVolume<LessonZone>(obj, withUndo, standing: false);
            zone.LessonId = p.TryGetValue("lesson", out string lesson) ? lesson : "";
            return zone;
        }

        /// <summary>Makes a shortcut gate from its name's settings (adding what it needs): its geometry is the gate.</summary>
        public static ShortcutGate SetUpShortcutGate(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            GameObjectUtility.SetStaticEditorFlags(obj, 0);
            foreach (Transform child in obj.GetComponentsInChildren<Transform>(true)) { GameObjectUtility.SetStaticEditorFlags(child.gameObject, 0); }
            Need<Rigidbody>(obj, withUndo);
            ShortcutGate gate = Need<ShortcutGate>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(gate, "Set Up Scene"); }
            gate.Id = p.TryGetValue("id", out string id) ? id : obj.name;
            gate.Travel = Vector(p, "travel", new Vector3(0f, -4f, 0f));
            gate.OpenTime = Float(p, "time", 1.5f);
            return gate;
        }

        /// <summary>
        /// Makes a shortcut trigger from its name's settings, opening the gate of its gate= id among gates (null, with a
        /// warning, if there's none of that id).
        /// </summary>
        public static ShortcutTrigger SetUpShortcutTrigger(GameObject obj, bool withUndo, IEnumerable<ShortcutGate> gates)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            string gateId = p.TryGetValue("gate", out string g) ? g : "";
            ShortcutGate gate = gates.FirstOrDefault(candidate => candidate != null && candidate.Id == gateId);
            if (gate == null)
            {
                Debug.LogWarning($"[{nameof(LevelFixtureSetup)}] '{obj.name}' names no shortcut gate in the scene (gate={gateId}): skipped.");
                return null;
            }
            ShortcutTrigger trigger = SetUpVolume<ShortcutTrigger>(obj, withUndo, standing: false);
            trigger.Gate = gate;
            return trigger;
        }

        /// <summary>
        /// Makes a switch from its name's settings: its "Handle" child is thrown while it's on (a lever's, about its own x)
        /// or pressed in (a momentary switch's button, along -z, into the wall); label= says what its prompt says.
        /// </summary>
        public static LevelSwitch SetUpSwitch(GameObject obj, bool withUndo)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            GameObjectUtility.SetStaticEditorFlags(obj, 0);
            foreach (Transform child in obj.GetComponentsInChildren<Transform>(true)) { GameObjectUtility.SetStaticEditorFlags(child.gameObject, 0); }
            LevelSwitch levelSwitch = Need<LevelSwitch>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(levelSwitch, "Set Up Scene"); }
            levelSwitch.Id = p.TryGetValue("id", out string id) ? id : obj.name;
            levelSwitch.Kind = (p.TryGetValue("kind", out string kind) ? kind : "") switch
            {
                "momentary" => SwitchKind.Momentary, "once" => SwitchKind.Once, _ => SwitchKind.Toggle,
            };
            levelSwitch.HoldSeconds = Float(p, "hold", 3f);
            levelSwitch.StartsOn = p.TryGetValue("on", out string on) && on == "1";
            Transform handle = obj.transform.Find(SwitchHandleName);
            levelSwitch.Handle = handle;
            bool button = levelSwitch.Kind == SwitchKind.Momentary;
            levelSwitch.HandleOnAngles = button ? Vector3.zero : new Vector3(LeverThrow, 0f, 0f);
            levelSwitch.HandleOnOffset = button ? new Vector3(0f, 0f, -ButtonTravel) : Vector3.zero;
            if (p.TryGetValue("label", out string label) && label.Length > 0)
            {
                InteractionLabel said = Need<InteractionLabel>(obj, withUndo);
                if (withUndo) { Undo.RecordObject(said, "Set Up Scene"); }
                said.PressLabel = label;
            }
            return levelSwitch;
        }

        /// <summary>
        /// Makes a switched gate from its name's settings (adding what it needs), opened by the switches of its switches=
        /// ids among switches (one there's none of is left out, with a warning).
        /// </summary>
        public static SwitchedGate SetUpSwitchedGate(GameObject obj, bool withUndo, IEnumerable<LevelSwitch> switches)
        {
            Dictionary<string, string> p = Parameters(obj.name);
            GameObjectUtility.SetStaticEditorFlags(obj, 0);
            foreach (Transform child in obj.GetComponentsInChildren<Transform>(true)) { GameObjectUtility.SetStaticEditorFlags(child.gameObject, 0); }
            Need<Rigidbody>(obj, withUndo);
            SwitchedGate gate = Need<SwitchedGate>(obj, withUndo);
            if (withUndo) { Undo.RecordObject(gate, "Set Up Scene"); }
            gate.Switches.Clear();
            string named = p.TryGetValue("switches", out string s) ? s : "";
            foreach (string id in named.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0))
            {
                LevelSwitch found = switches.FirstOrDefault(candidate => candidate != null && candidate.Id == id);
                if (found == null) { Debug.LogWarning($"[{nameof(LevelFixtureSetup)}] '{obj.name}' names no switch in the scene ({id}): left out."); }
                else { gate.Switches.Add(found); }
            }
            gate.NeedsEverySwitch = p.TryGetValue("all", out string all) && all == "1";
            gate.Travel = Vector(p, "travel", new Vector3(0f, -4f, 0f));
            gate.OpenTime = Float(p, "time", 1f);
            return gate;
        }

        /// <summary>
        /// Sets up the scene's fixtures (what's set up already is left as it is: its components kept, a course's timer
        /// found again), its courses' timers in its Course Timers group. Returns what it set up, for the log ("" if
        /// nothing).
        /// </summary>
        public static string SetUp(Scene scene, bool withUndo)
        {
            List<Transform> all = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(true)).ToList();

            int platforms = 0, pushables = 0;
            foreach (Transform t in all.Where(t => IsNamed(t.name, MovingPlatformPrefix))) { SetUpMovingPlatform(t.gameObject, withUndo); platforms++; }
            foreach (Transform t in all.Where(t => IsNamed(t.name, PushablePrefix))) { SetUpPushable(t.gameObject, withUndo); pushables++; }
            int ladders = 0;
            foreach (Transform t in all.Where(t => IsLadder(t.name))) { SetUpLadder(t.gameObject, withUndo); ladders++; }
            int ropes = 0, ziplines = 0, pads = 0, climbables = 0, waters = 0;
            foreach (Transform t in all.Where(t => IsFixture(t.name, ClimbablePrefix))) { SetUpClimbable(t.gameObject, withUndo); climbables++; }
            foreach (Transform t in all.Where(t => IsFixture(t.name, RopePrefix))) { SetUpRope(t.gameObject, withUndo); ropes++; }
            foreach (Transform t in all.Where(t => IsFixture(t.name, ZiplinePrefix))) { SetUpZipline(t.gameObject, withUndo); ziplines++; }
            foreach (Transform t in all.Where(t => IsFixture(t.name, BouncePadPrefix))) { SetUpBouncePad(t.gameObject, withUndo); pads++; }
            foreach (Transform t in all.Where(t => IsFixture(t.name, WaterPrefix))) { SetUpWater(t.gameObject, withUndo); waters++; }
            int belts = 0;
            foreach (Transform t in all.Where(t => IsLabelledFixture(t.name, ConveyorBeltPrefix))) { SetUpConveyorBelt(t.gameObject, withUndo); belts++; }
            int markedWalls = 0;
            foreach (Transform t in all)
            {
                bool run = IsNamed(t.name, WallRunWallPrefix), slide = IsNamed(t.name, WallSlideWallPrefix);
                if (!run && !slide) { continue; }
                SetUpTraversableWall(t.gameObject, run ? TraversableWall.WallMove.WallRun : TraversableWall.WallMove.WallSlide, withUndo);
                markedWalls++;
            }
            int checkpoints = 0, hazards = 0, zones = 0, shortcuts = 0;
            foreach (Transform t in all.Where(t => IsFixture(t.name, CheckpointPrefix))) { SetUpCheckpoint(t.gameObject, withUndo); checkpoints++; }
            foreach (Transform t in all.Where(t => IsLabelledFixture(t.name, HazardPrefix))) { SetUpHazard(t.gameObject, withUndo); hazards++; }
            foreach (Transform t in all.Where(t => IsFixture(t.name, LessonZonePrefix))) { SetUpLessonZone(t.gameObject, withUndo); zones++; }
            var shortcutGates = new List<ShortcutGate>();
            foreach (Transform t in all.Where(t => IsFixture(t.name, ShortcutGatePrefix))) { shortcutGates.Add(SetUpShortcutGate(t.gameObject, withUndo)); }
            foreach (Transform t in all.Where(t => IsFixture(t.name, ShortcutTriggerPrefix)))
            {
                if (SetUpShortcutTrigger(t.gameObject, withUndo, shortcutGates) != null) { shortcuts++; }
            }
            var levelSwitches = new List<LevelSwitch>();
            foreach (Transform t in all.Where(t => IsFixture(t.name, SwitchPrefix))) { levelSwitches.Add(SetUpSwitch(t.gameObject, withUndo)); }
            int switchedGates = 0;
            foreach (Transform t in all.Where(t => IsFixture(t.name, SwitchedGatePrefix))) { SetUpSwitchedGate(t.gameObject, withUndo, levelSwitches); switchedGates++; }

            // A timer for each course its gates name: the scene's own, if it has one for the course already, or one made in
            // its Course Timers group.
            var timers = new Dictionary<string, CourseTimer>();
            foreach (CourseTimer found in all.Select(t => t.GetComponent<CourseTimer>()).Where(c => c != null))
            {
                if (!timers.ContainsKey(found.CourseName)) { timers[found.CourseName] = found; }
            }
            CourseTimer TimerFor(string course)
            {
                if (timers.TryGetValue(course, out CourseTimer existing)) { return existing; }
                GameObject group = scene.GetRootGameObjects().FirstOrDefault(root => root.name == CoursesName);
                if (group == null)
                {
                    group = new GameObject(CoursesName);
                    SceneManager.MoveGameObjectToScene(group, scene);
                    if (withUndo) { Undo.RegisterCreatedObjectUndo(group, "Set Up Fixtures"); }
                }
                var timerObject = new GameObject($"Course Timer ({course})");
                timerObject.transform.SetParent(group.transform, false);
                if (withUndo) { Undo.RegisterCreatedObjectUndo(timerObject, "Set Up Fixtures"); }
                var timer = timerObject.AddComponent<CourseTimer>();
                timer.CourseName = course;
                return timers[course] = timer;
            }
            int gates = 0;
            foreach (Transform t in all.Where(t => IsNamed(t.name, TimingGatePrefix)))
            {
                Dictionary<string, string> p = Parameters(t.name);
                CourseTimer timer = TimerFor(p.TryGetValue("course", out string course) ? course : "Lap");
                timer.Distance = Mathf.Max(timer.Distance, Float(p, "distance", 0f));
                if (t.GetComponent<Collider>() == null) { Debug.LogWarning($"[{nameof(LevelFixtureSetup)}] '{t.name}' has no collider to be a gate: skipped."); continue; }
                TimingGate gate = Need<TimingGate>(t.gameObject, withUndo);
                if (withUndo) { Undo.RecordObject(gate, "Set Up Scene"); }
                gate.Timer = timer;
                gate.Role = Role(p);
                gate.SplitIndex = Mathf.RoundToInt(Float(p, "index", 0f));
                t.GetComponent<Collider>().isTrigger = true;
                gates++;
            }
            int displays = 0;
            foreach (Transform t in all.Where(t => IsNamed(t.name, TimingDisplayPrefix)))
            {
                Dictionary<string, string> p = Parameters(t.name);
                if (!timers.TryGetValue(p.TryGetValue("course", out string course) ? course : "Lap", out CourseTimer timer)) { continue; }
                // The display's text: a component with a text property (TextMeshPro), set through its setter, so this
                // needn't reference TextMeshPro.
                foreach (Component c in t.GetComponents<Component>())
                {
                    var setter = c.GetType().GetProperty("text")?.GetSetMethod();
                    if (setter == null || setter.GetParameters()[0].ParameterType != typeof(string)) { continue; }
                    // Wired already (the level set up before): left as it is, not wired twice.
                    if (!ShowsOn(timer.OnTextChanged, c, setter.Name))
                    {
                        var show = (UnityAction<string>)Delegate.CreateDelegate(typeof(UnityAction<string>), c, setter);
                        UnityEventTools.AddPersistentListener(timer.OnTextChanged, show);
                    }
                    displays++;
                    break;
                }
            }
            var parts = new List<string>();
            if (platforms > 0) { parts.Add($"{platforms} moving platform{(platforms == 1 ? "" : "s")}"); }
            if (pushables > 0) { parts.Add($"{pushables} pushable crate{(pushables == 1 ? "" : "s")}"); }
            if (ladders > 0) { parts.Add($"{ladders} ladder{(ladders == 1 ? "" : "s")}"); }
            if (ropes > 0) { parts.Add($"{ropes} rope{(ropes == 1 ? "" : "s")}"); }
            if (ziplines > 0) { parts.Add($"{ziplines} zipline{(ziplines == 1 ? "" : "s")}"); }
            if (pads > 0) { parts.Add($"{pads} bounce pad{(pads == 1 ? "" : "s")}"); }
            if (belts > 0) { parts.Add($"{belts} conveyor belt{(belts == 1 ? "" : "s")}"); }
            if (climbables > 0) { parts.Add($"{climbables} climbable panel{(climbables == 1 ? "" : "s")}"); }
            if (waters > 0) { parts.Add($"{waters} bod{(waters == 1 ? "y" : "ies")} of water"); }
            if (markedWalls > 0) { parts.Add($"{markedWalls} wall{(markedWalls == 1 ? "" : "s")} for wall runs or slides"); }
            if (checkpoints > 0) { parts.Add($"{checkpoints} checkpoint{(checkpoints == 1 ? "" : "s")}"); }
            if (hazards > 0) { parts.Add($"{hazards} hazard volume{(hazards == 1 ? "" : "s")}"); }
            if (zones > 0) { parts.Add($"{zones} lesson zone{(zones == 1 ? "" : "s")}"); }
            if (shortcutGates.Count > 0) { parts.Add($"{shortcutGates.Count} shortcut gate{(shortcutGates.Count == 1 ? "" : "s")} with {shortcuts} trigger{(shortcuts == 1 ? "" : "s")}"); }
            if (levelSwitches.Count > 0) { parts.Add($"{levelSwitches.Count} switch{(levelSwitches.Count == 1 ? "" : "es")} with {switchedGates} gate{(switchedGates == 1 ? "" : "s")}"); }
            if (gates > 0) { parts.Add($"{gates} timing gate{(gates == 1 ? "" : "s")} on {timers.Count} course{(timers.Count == 1 ? "" : "s")} with {displays} display{(displays == 1 ? "" : "s")}"); }
            return string.Join(", ", parts);
        }

        /// <summary>Whether an event already calls the method on the target, as a persistent listener.</summary>
        private static bool ShowsOn(UnityEventBase onEvent, UnityEngine.Object target, string method)
        {
            for (int i = 0; i < onEvent.GetPersistentEventCount(); i++)
            {
                if (onEvent.GetPersistentTarget(i) == target && onEvent.GetPersistentMethodName(i) == method) { return true; }
            }
            return false;
        }

        private static T Need<T>(GameObject obj, bool withUndo) where T : Component
        {
            T existing = obj.GetComponent<T>();
            if (existing != null) { return existing; }
            return withUndo ? Undo.AddComponent<T>(obj) : obj.AddComponent<T>();
        }
    }
}
