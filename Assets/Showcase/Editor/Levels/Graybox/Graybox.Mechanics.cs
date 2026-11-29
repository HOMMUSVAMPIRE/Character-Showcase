using System.Globalization;
using MeridianMotion.Levels;
using MeridianMotion.Levels.EditorTools;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace MeridianMotion.Showcase.Levels
{
    // Mechanics: the level's fixtures that move or count (moving platforms, pushable crates, timing gates, ladders, ropes,
    // ziplines, bounce pads, water), and low beams to slide under. The level can't reference runtime code, so a fixture is its geometry, named for what it is
    // with its settings after the name ("Moving Platform (Lift) | travel=0,8,0 | period=5"); the scene's game setup
    // (LevelFixtureSetup, in the level elements' editor assembly: each build runs it) turns it into the real thing. The
    // names' starts are LevelFixtureSetup's.
    // Fixtures that move are never static.
    public static partial class Graybox
    {
        /// <summary>How a moving platform's name starts.</summary>
        public const string MovingPlatformPrefix = LevelFixtureSetup.MovingPlatformPrefix;
        /// <summary>How a pushable crate's name starts.</summary>
        public const string PushablePrefix = LevelFixtureSetup.PushablePrefix;
        /// <summary>How a timing gate's name starts: the gates at a timed course's start and finish.</summary>
        public const string TimingGatePrefix = LevelFixtureSetup.TimingGatePrefix;
        /// <summary>How a timing gate's sign's name starts: the lettering that shows the course's times.</summary>
        public const string TimingDisplayPrefix = LevelFixtureSetup.TimingDisplayPrefix;
        /// <summary>
        /// How a ladder's name starts. A ladder's name starts "Ladder |": "Ladder (future): …" markers aren't ladders.
        /// The same goes for ropes ("Rope Anchor" placeholders and "Rope Swing (future)" markers aren't ropes), ziplines
        /// and bounce pads.
        /// </summary>
        public const string LadderPrefix = LevelFixtureSetup.LadderPrefix;
        /// <summary>How a rope's name starts (as "Rope |", like a ladder's).</summary>
        public const string RopePrefix = LevelFixtureSetup.RopePrefix;
        /// <summary>How a zipline's name starts (as "Zipline |", like a ladder's).</summary>
        public const string ZiplinePrefix = LevelFixtureSetup.ZiplinePrefix;
        /// <summary>How a bounce pad's name starts (as "Bounce Pad |", like a ladder's).</summary>
        public const string BouncePadPrefix = LevelFixtureSetup.BouncePadPrefix;
        /// <summary>How a body of water's name starts (as "Water |", like a ladder's).</summary>
        public const string WaterPrefix = LevelFixtureSetup.WaterPrefix;
        /// <summary>How a climbable panel's name starts.</summary>
        public const string ClimbablePrefix = LevelFixtureSetup.ClimbablePrefix;
        /// <summary>How a wall for wall runs is named.</summary>
        public const string WallRunWallPrefix = LevelFixtureSetup.WallRunWallPrefix;
        /// <summary>How a wall for wall slides is named.</summary>
        public const string WallSlideWallPrefix = LevelFixtureSetup.WallSlideWallPrefix;
        /// <summary>The name of a bounce pad's springy top, the child its LaunchPad squashes as it launches someone.</summary>
        public const string BouncePadSpringName = LevelFixtureSetup.BouncePadSpringName;

        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private static string F(Vector3 v) => $"{F(v.x)},{F(v.y)},{F(v.z)}";

        /// <summary>
        /// A moving platform: a steel deck (top centre at top, size across, deep and along) with an orange band round its
        /// edge, which the game setup moves back and forth along travel (in its own axes) over period seconds, pausing
        /// pause seconds at each end, spinning spin degrees a second, phase into its cycle. A box collider; not static.
        /// hazard: it carries a hazard volume a little bigger than itself, so whoever it sweeps through is respawned (a
        /// moving blocker: it moves through a character rather than pushing it).
        /// </summary>
        [Piece]
        public static GameObject MovingPlatform(Transform parent, string label, Vector3 top, Vector3 size, Vector3 travel, float period,
            float pause = 0.75f, Vector3 spin = default, float phase = 0f, bool smooth = true, bool hazard = false)
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(MovingPlatform), parent, label, top, size, travel, period, pause, spin, phase, smooth, hazard);
            var platform = new GameObject($"{MovingPlatformPrefix} ({label}) | travel={F(travel)} | period={F(period)} | pause={F(pause)}" +
                                          $" | spin={F(spin)} | phase={F(phase)} | smooth={(smooth ? 1 : 0)}");
            platform.transform.SetParent(parent, false);
            platform.transform.localPosition = top - Vector3.up * (size.y / 2f);
            Vector3 h = size / 2f;
            float band = Settings.mechanics.edgeBand;
            var mesh = new GrayboxMesh();
            mesh.Box(GrayboxMaterial.Steel, -h, new Vector3(h.x, h.y - band, h.z), top: false);
            mesh.Box(GrayboxMaterial.Accent, new Vector3(-h.x, h.y - band, -h.z), new Vector3(h.x, h.y, h.z), bottom: false, top: false);
            mesh.Box(GrayboxMaterial.Steel, new Vector3(-h.x, h.y - 0.001f, -h.z), h, sides: false, ends: false, bottom: false);
            // Its noise moves with it (in its own space), not sliding over it as it goes.
            mesh.AddTo(platform, platform.name, moving: true);
            platform.AddComponent<BoxCollider>().size = size;
            if (hazard)
            {
                // A hazard moving with it, a little bigger: whoever it sweeps through (it moves through a character, which
                // it doesn't push) is respawned.
                var volume = new GameObject($"{HazardPrefix} ({label}) | size={F(size + new Vector3(0.2f, 0.2f, 0.4f))}");
                volume.transform.SetParent(platform.transform, false);
            }
            return platform;
        }

        /// <summary>
        /// A crate the character can push (and, if canPull, pull), size each way, standing on a floor at floor at "at":
        /// steel with orange corner bands. A box collider; not static. speed scales how fast it moves. reset: the
        /// checkpoints (ids, comma-separated) a respawn at which puts it back where it started (it's put back when it falls
        /// into a hazard too); empty, none.
        /// </summary>
        [Piece]
        public static GameObject PushableCrate(Transform parent, Vector2 at, float floor, float size, bool canPull = true, float speed = 1f, string reset = "")
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(PushableCrate), parent, at, floor, size, canPull, speed, reset);
            var crate = new GameObject($"{PushablePrefix} | pull={(canPull ? 1 : 0)} | speed={F(speed)}{(string.IsNullOrEmpty(reset) ? "" : $" | reset={reset}")}");
            crate.transform.SetParent(parent, false);
            crate.transform.localPosition = new Vector3(at.x, floor + size / 2f, at.y);
            float h = size / 2f, b = Settings.mechanics.edgeBand;
            var mesh = new GrayboxMesh();
            mesh.Box(GrayboxMaterial.Steel, new Vector3(-h, -h, -h), new Vector3(h, h, h), bottom: false);
            // Orange bands round its middle, standing proud.
            mesh.Box(GrayboxMaterial.Accent, new Vector3(-h - 0.01f, -b, -h - 0.01f), new Vector3(h + 0.01f, b, h + 0.01f), top: false, bottom: false);
            mesh.AddTo(crate, crate.name, moving: true);
            crate.AddComponent<BoxCollider>().size = Vector3.one * size;
            return crate;
        }

        /// <summary>
        /// A ladder height tall standing on a floor at floor, its back against whatever is at "at" (a wall's face, say),
        /// climbed from the side facing points to: two orange rails width apart with steel rungs between them, every rung
        /// spacing from a spacing up (ClimbableLadder.RungCountFor's layout, so the game's ClimbableLadder finds them where they are). A box
        /// collider round the whole ladder. The game setup makes it climbable (see LevelFixtureSetup). Its top should be
        /// level with the floor it's climbed onto: a ladder is only climbed off its top onto a floor there.
        /// </summary>
        [Piece]
        public static GameObject Ladder(Transform parent, Vector2 at, float floor, float height, Vector2 facing, float width = 0.6f)
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(Ladder), parent, at, floor, height, facing, width);
            LevelBuilderSettings.MechanicsSettings m = Settings.mechanics;
            float spacing = m.ladderRungSpacing, rail = m.ladderRail, rung = m.ladderRung;
            var ladder = new GameObject($"{LadderPrefix} | height={F(height)} | width={F(width)} | spacing={F(spacing)} | rail={F(rail)} | rung={F(rung)}");
            ladder.transform.SetParent(parent, false);
            Vector2 forward = facing.sqrMagnitude > 1e-8f ? facing.normalized : Vector2.up;
            Vector2 middle = at + forward * (rail / 2f);
            ladder.transform.SetLocalPositionAndRotation(new Vector3(middle.x, floor, middle.y),
                Quaternion.LookRotation(new Vector3(forward.x, 0f, forward.y), Vector3.up));

            // In its own space: up +Y, climbed from +Z, rails at the sides, rungs between them.
            float h = width / 2f, r = rail / 2f, s = rung / 2f;
            var mesh = new GrayboxMesh();
            mesh.Box(GrayboxMaterial.Accent, new Vector3(-h, 0f, -r), new Vector3(-h + rail, height, r), bottom: false);
            mesh.Box(GrayboxMaterial.Accent, new Vector3(h - rail, 0f, -r), new Vector3(h, height, r), bottom: false);
            int rungs = Mathf.Max(0, Mathf.FloorToInt((height - 0.5f * spacing) / spacing + 1e-4f));
            for (int k = 0; k < rungs; k++)
            {
                float y = (k + 1) * spacing;
                mesh.Box(GrayboxMaterial.Steel, new Vector3(-h + rail, y - s, -s), new Vector3(h - rail, y + s, s), ends: false);
            }
            mesh.AddTo(ladder, ladder.name);
            var collider = ladder.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, height / 2f, 0f);
            collider.size = new Vector3(width, height, rail);
            MakeStatic(ladder, occluder: false);
            return ladder;
        }

        /// <summary>
        /// A rope to swing on, hanging length metres from anchor (where it's tied), from a small graphite bracket above
        /// it, which has to hang from something (a gantry's beam, say: the builder's). The rope is orange, hanging
        /// straight down; the game setup makes it swing (see LevelFixtureSetup), drawing it as it swings. No colliders:
        /// nothing collides with a rope. Not static: it moves.
        /// </summary>
        [Piece]
        public static GameObject Rope(Transform parent, Vector3 anchor, float length)
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(Rope), parent, anchor, length);
            LevelBuilderSettings.MechanicsSettings m = Settings.mechanics;
            float b = m.ropeBracket / 2f, t = m.ropeThickness / 2f;
            var bracket = new GameObject("Rope Bracket");
            bracket.transform.SetParent(parent, false);
            bracket.transform.localPosition = anchor;
            var bracketMesh = new GrayboxMesh();
            bracketMesh.Box(GrayboxMaterial.Graphite, new Vector3(-b, 0f, -b), new Vector3(b, 2f * b, b));
            bracketMesh.AddTo(bracket, bracket.name);
            MakeStatic(bracket, occluder: false);

            var rope = new GameObject($"{RopePrefix} | length={F(length)} | thickness={F(m.ropeThickness)}");
            rope.transform.SetParent(parent, false);
            rope.transform.localPosition = anchor;
            var mesh = new GrayboxMesh();
            mesh.Box(GrayboxMaterial.Accent, new Vector3(-t, -length, -t), new Vector3(t, 0f, t), top: false);
            mesh.AddTo(rope, rope.name, uv2: false);
            return rope;
        }

        /// <summary>
        /// A zipline: a steel cable from start to end (start the higher, for a ride down it), on a graphite post at each
        /// end standing on the floor below it there (startFloor, endFloor), just beyond the cable's end. Characters ride it
        /// at up to speed (m/s). The game setup makes it rideable (see LevelFixtureSetup). The posts have box colliders;
        /// the cable none (characters hang from it).
        /// </summary>
        [Piece]
        public static GameObject Zipline(Transform parent, Vector3 start, Vector3 end, float startFloor, float endFloor, float speed = 16f)
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(Zipline), parent, start, end, startFloor, endFloor, speed);
            LevelBuilderSettings.MechanicsSettings m = Settings.mechanics;
            Vector3 along = end - start;
            float length = along.magnitude;
            Vector3 direction = length > 1e-4f ? along / length : Vector3.forward;
            Vector2 flat = new Vector2(direction.x, direction.z);
            flat = flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector2.up;

            // Laid out in its own space: from its origin (the start) along +Z to the end.
            var line = new GameObject($"{ZiplinePrefix} | length={F(length)} | speed={F(speed)}");
            line.transform.SetParent(parent, false);
            line.transform.SetLocalPositionAndRotation(start, Quaternion.LookRotation(direction, Vector3.up));
            float c = m.cableThickness / 2f;
            var mesh = new GrayboxMesh();
            mesh.Box(GrayboxMaterial.Steel, new Vector3(-c, -c, 0f), new Vector3(c, c, length));
            mesh.AddTo(line, line.name, uv2: false);
            MakeStatic(line, occluder: false);

            // A post just beyond each end, up to just above the cable.
            float p = m.ziplinePost, reachOver = 0.2f;
            Transform posts = Group(parent, "Zipline Posts");
            foreach ((Vector3 at, Vector2 outward, float floor) in new[] { (start, -flat, startFloor), (end, flat, endFloor) })
            {
                Vector2 centre = new Vector2(at.x, at.z) + outward * (p / 2f + 0.05f);
                BoxXZ(posts, "Zipline Post", centre, new Vector2(p, p), floor, at.y + reachOver, Mathf.Atan2(flat.x, flat.y) * Mathf.Rad2Deg, GrayboxMaterial.Graphite);
            }
            return line;
        }

        /// <summary>
        /// A bounce pad, size each way, standing on a floor at floor at "at": a steel base with a cyan springy top, which
        /// launches characters height metres up (see LevelFixtureSetup), keeping keep of their horizontal speed (its
        /// Momentum Kept: under 1, a dash onto it launches no faster than a run does). A box collider round the whole pad;
        /// the top isn't static (it squashes when the pad launches someone).
        /// </summary>
        [Piece]
        public static GameObject BouncePad(Transform parent, Vector2 at, float floor, float size, float height, float keep = 1f)
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(BouncePad), parent, at, floor, size, height, keep);
            LevelBuilderSettings.MechanicsSettings m = Settings.mechanics;
            float h = size / 2f, tall = m.bouncePad.x, top = Mathf.Min(m.bouncePad.y, tall * 0.8f), inset = 0.1f;
            var pad = new GameObject($"{BouncePadPrefix} | height={F(height)}" + (keep < 1f ? $" | keep={F(keep)}" : ""));
            pad.transform.SetParent(parent, false);
            pad.transform.localPosition = new Vector3(at.x, floor, at.y);
            var mesh = new GrayboxMesh();
            mesh.Box(GrayboxMaterial.Steel, new Vector3(-h, 0f, -h), new Vector3(h, tall - top, h), bottom: false);
            mesh.Box(GrayboxMaterial.Accent, new Vector3(-h - 0.01f, 0f, -h - 0.01f), new Vector3(h + 0.01f, Settings.mechanics.edgeBand, h + 0.01f), top: false, bottom: false);
            mesh.AddTo(pad, pad.name);
            var collider = pad.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, tall / 2f, 0f);
            collider.size = new Vector3(size, tall, size);
            MakeStatic(pad);

            // Its springy top, its origin at its bottom, so it squashes down onto the base.
            var spring = new GameObject(BouncePadSpringName);
            spring.transform.SetParent(pad.transform, false);
            spring.transform.localPosition = new Vector3(0f, tall - top, 0f);
            var springMesh = new GrayboxMesh();
            springMesh.Box(GrayboxMaterial.Cyan, new Vector3(-h + inset, 0f, -h + inset), new Vector3(h - inset, top, h - inset), bottom: false);
            springMesh.AddTo(spring, spring.name);
            GameObjectUtility.SetStaticEditorFlags(spring, 0);
            return pad;
        }

        /// <summary>How a conveyor belt's name starts: "Conveyor Belt (label) | speed=…".</summary>
        public const string ConveyorBeltPrefix = LevelFixtureSetup.ConveyorBeltPrefix;

        /// <summary>
        /// A conveyor belt (labelled label) over x0..x1 and z0..z1, its top at top: a graphite belt on a steel frame
        /// thickness deep, carrying what stands on it along its z at speed m/s (negative: toward -z; see ConveyorBelt,
        /// which the game setup adds), with orange stripes across it every spacing metres that slide along with it, for
        /// show. A box collider; the belt is static (it never moves), its stripes aren't (they're slid along).
        /// </summary>
        [Piece]
        public static GameObject ConveyorBelt(Transform parent, string label, float x0, float x1, float z0, float z1, float top, float speed,
            float thickness = 0.5f, float spacing = 2f)
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(ConveyorBelt), parent, label, x0, x1, z0, z1, top, speed, thickness, spacing);
            float hx = Mathf.Abs(x1 - x0) / 2f, hz = Mathf.Abs(z1 - z0) / 2f, band = 0.05f;
            spacing = Mathf.Max(0.5f, spacing);
            var belt = new GameObject($"{ConveyorBeltPrefix} ({label}) | speed={F(speed)} | spacing={F(spacing)}");
            belt.transform.SetParent(parent, false);
            belt.transform.localPosition = new Vector3((x0 + x1) / 2f, top, (z0 + z1) / 2f);
            var mesh = new GrayboxMesh();
            mesh.Box(GrayboxMaterial.Steel, new Vector3(-hx, -thickness, -hz), new Vector3(hx, -band, hz), top: false);
            mesh.Box(GrayboxMaterial.Graphite, new Vector3(-hx, -band, -hz), new Vector3(hx, 0f, hz), bottom: false);
            mesh.AddTo(belt, belt.name);
            var collider = belt.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, -thickness / 2f, 0f);
            collider.size = new Vector3(2f * hx, thickness, 2f * hz);
            MakeStatic(belt);

            // The stripes: chevrons pointing the way it runs, across it every spacing, from its start up to a spacing short
            // of its end, so slid on by up to a spacing (and wrapped back) they never pass its end. No colliders.
            var stripes = new GameObject(LevelFixtureSetup.ConveyorStripesName);
            stripes.transform.SetParent(belt.transform, false);
            var stripeMesh = new GrayboxMesh();
            float way = speed >= 0f ? 1f : -1f, arm = 0.35f, bar = 0.18f, inset = 0.25f;
            for (float z = -hz + inset; z <= hz - spacing - inset + 1e-3f; z += spacing)
            {
                // A chevron of two bars, its point toward the way it runs: each arm from the side in to the middle.
                for (int side = -1; side <= 1; side += 2)
                {
                    float xa = side * (hx - inset), xb = 0f;
                    float za = z, zb = z + way * arm;
                    stripeMesh.Box(GrayboxMaterial.Accent, new Vector3(Mathf.Min(xa, xb), 0f, Mathf.Min(za, zb)),
                        new Vector3(Mathf.Max(xa, xb), 0.01f, Mathf.Min(za, zb) + bar), bottom: false);
                }
            }
            stripeMesh.AddTo(stripes, stripes.name);
            GameObjectUtility.SetStaticEditorFlags(stripes, 0);
            return belt;
        }

        /// <summary>
        /// A body of water (named name): its surface at surface, over a footprint on the ground plane (centre and size,
        /// turned yaw), down to bottom. Only its surface is drawn, in the Water surface (its own see-through, rippling
        /// shader), in cells for its waves to bend; it has no collider, so what holds it (a pool's floor and sides) is
        /// built round it, and characters stand on what's under it. The game setup makes it swimmable (see
        /// LevelFixtureSetup). Not static: it's see-through, and moving water ripples, which batching would freeze.
        /// </summary>
        [Piece]
        public static GameObject Water(Transform parent, string name, Vector2 centre, Vector2 size, float bottom, float surface, float yaw = 0f)
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(Water), parent, name, centre, size, bottom, surface, yaw);
            float depth = Mathf.Max(0f, surface - bottom);
            // At its surface's centre, as the runtime water is (its surface at its position, reaching down its depth).
            var water = new GameObject($"{WaterPrefix} | size={F(new Vector3(size.x, depth, size.y))} | label={name}");
            water.transform.SetParent(parent, false);
            water.transform.SetLocalPositionAndRotation(new Vector3(centre.x, surface, centre.y), Quaternion.Euler(0f, yaw, 0f));

            float cell = Mathf.Max(0.1f, Settings.mechanics.waterCell);
            int columns = Mathf.Max(1, Mathf.CeilToInt(size.x / cell)), rows = Mathf.Max(1, Mathf.CeilToInt(size.y / cell));
            var mesh = new GrayboxMesh();
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    float x0 = (c / (float)columns - 0.5f) * size.x, x1 = ((c + 1) / (float)columns - 0.5f) * size.x;
                    float z0 = (r / (float)rows - 0.5f) * size.y, z1 = ((r + 1) / (float)rows - 0.5f) * size.y;
                    mesh.Quad(GrayboxMaterial.Water, Vector3.up, new Vector3(x0, 0f, z0), new Vector3(x0, 0f, z1), new Vector3(x1, 0f, z1), new Vector3(x1, 0f, z0));
                }
            }
            mesh.AddTo(water, water.name, uv2: false);
            water.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(water, 0);
            return water;
        }

        // How tall (m) a marked wall's cyan line is.
        private const float MarkedWallLine = 0.06f;

        /// <summary>
        /// A wall marked for a move (wall runs or wall slides, never both), along the line from a to b (centred on it), from
        /// y0 to y1, thickness thick: painted plate (Plate), not the plain walls' concrete, with dark grooves on both faces that say
        /// which, horizontal for a wall run (the way it's run along), vertical for a wall slide (the way it's slid down),
        /// and a thin cyan line along the top of each face, the only cyan on it (cyan is an accent, used sparingly). Named for
        /// what it's for (WallRunWallPrefix or WallSlideWallPrefix, then name in brackets, if any), which the game setup
        /// marks it by (a TraversableWall: see LevelFixtureSetup). Only walls marked so can be run along or slid down. A box
        /// collider over the wall (the pattern has none).
        /// </summary>
        [Piece]
        public static GameObject MarkedWall(Transform parent, string name, Vector2 a, Vector2 b, float y0, float y1, float thickness, TraversableWall.WallMove move)
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(MarkedWall), parent, name, a, b, y0, y1, thickness, move);
            string prefix = LevelFixtureSetup.MarkedWallPrefix(move);
            bool run = move == TraversableWall.WallMove.WallRun;
            LevelBuilderSettings.MechanicsSettings m = Settings.mechanics;
            float length = Vector2.Distance(a, b), half = length / 2f, height = y1 - y0, t = thickness / 2f;
            Vector2 along = length > 1e-4f ? (b - a) / length : Vector2.right;
            Vector2 middle = (a + b) / 2f;
            // Laid out in its own space: along x, up y, across z (its two faces at z = ±thickness/2).
            var wall = new GameObject(string.IsNullOrEmpty(name) ? prefix : $"{prefix} ({name})");
            wall.transform.SetParent(parent, false);
            wall.transform.SetLocalPositionAndRotation(new Vector3(middle.x, y0, middle.y),
                Quaternion.LookRotation(new Vector3(-along.y, 0f, along.x), Vector3.up));
            var mesh = new GrayboxMesh();
            mesh.Box(GrayboxMaterial.Plate, new Vector3(-half, 0f, -t), new Vector3(half, height, t));
            float inset = m.markedWallInset, spacing = m.markedWallStripSpacing;
            float x0 = -half + inset, x1 = half - inset, w = m.markedWallStripWidth / 2f;
            // The cyan line just below the inset from the top (under a coping, if the wall has one), and the grooves stop
            // a groove's spacing below it.
            float line = height - inset - MarkedWallLine * 2f, top = line - spacing / 2f;
            foreach (float side in new[] { -1f, 1f })
            {
                float face = side * t, proud = side * (t + m.markedWallStripDepth);
                float zMin = Mathf.Min(face, proud), zMax = Mathf.Max(face, proud);
                if (run)
                {
                    for (float y = inset + spacing / 2f; y + w <= top; y += spacing)
                    {
                        mesh.Box(GrayboxMaterial.Graphite, new Vector3(x0, y - w, zMin), new Vector3(x1, y + w, zMax));
                    }
                }
                else
                {
                    for (float x = x0 + spacing / 2f; x + w <= x1; x += spacing)
                    {
                        mesh.Box(GrayboxMaterial.Graphite, new Vector3(x - w, inset, zMin), new Vector3(x + w, top, zMax));
                    }
                }
                mesh.Box(GrayboxMaterial.Cyan, new Vector3(x0, line - MarkedWallLine / 2f, zMin), new Vector3(x1, line + MarkedWallLine / 2f, zMax));
            }
            mesh.AddTo(wall, wall.name);
            var collider = wall.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, height / 2f, 0f);
            collider.size = new Vector3(length, height, thickness);
            MakeStatic(wall);
            return wall;
        }

        /// <summary>
        /// A climbable panel on a wall: a steel panel along the wall's face from a to b, from y0 to y1, standing a little
        /// proud of it toward facing (the side it's climbed from), with orange holds over it, which the game setup makes
        /// climbable (see LevelFixtureSetup) at speed times the climbing speed. Only the panel is climbable: the wall
        /// round it isn't, so the climb stops at its edges. Its top should be level with a floor, to climb off onto. A box
        /// collider (the holds have none).
        /// </summary>
        [Piece]
        public static GameObject ClimbablePanel(Transform parent, Vector2 a, Vector2 b, float y0, float y1, Vector2 facing, float speed = 1f)
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(ClimbablePanel), parent, a, b, y0, y1, facing, speed);
            LevelBuilderSettings.MechanicsSettings m = Settings.mechanics;
            float width = Vector2.Distance(a, b), half = width / 2f, depth = m.climbablePanelDepth, height = y1 - y0;
            Vector2 along = width > 1e-4f ? (b - a) / width : Vector2.right;
            Vector2 outward = facing.sqrMagnitude > 1e-8f ? facing.normalized : new Vector2(-along.y, along.x);
            Vector2 middle = (a + b) / 2f + outward * (depth / 2f);
            // Laid out in its own space: across along x, up y, its face toward +z (outward).
            var panel = new GameObject($"{ClimbablePrefix} | speed={F(speed)}");
            panel.transform.SetParent(parent, false);
            panel.transform.SetLocalPositionAndRotation(new Vector3(middle.x, y0, middle.y),
                Quaternion.LookRotation(new Vector3(outward.x, 0f, outward.y), Vector3.up));
            float d = depth / 2f;
            var mesh = new GrayboxMesh();
            mesh.Box(GrayboxMaterial.Steel, new Vector3(-half, 0f, -d), new Vector3(half, height, d));
            // Holds on a grid, every other row shifted half a spacing across, kept a hold's size in from the edges.
            Vector2 spacing = m.climbableHoldSpacing;
            Vector3 hold = m.climbableHold;
            int row = 0;
            for (float y = spacing.y / 2f; y + hold.y / 2f <= height; y += spacing.y, row++)
            {
                float shift = (row % 2) * spacing.x / 2f;
                for (float x = -half + hold.x + shift; x + hold.x / 2f <= half - hold.x / 2f; x += spacing.x)
                {
                    mesh.Box(GrayboxMaterial.Accent, new Vector3(x - hold.x / 2f, y - hold.y / 2f, d), new Vector3(x + hold.x / 2f, y + hold.y / 2f, d + hold.z), ends: false);
                }
            }
            mesh.AddTo(panel, panel.name);
            var collider = panel.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, height / 2f, 0f);
            collider.size = new Vector3(width, height, depth);
            MakeStatic(panel);
            return panel;
        }

        /// <summary>
        /// A timing gate across a course from a to b (on a floor at floor): graphite posts with cyan strips under an orange
        /// beam, a trigger between them that the game setup makes time course (role: "start-finish", "start", "finish", or
        /// "split", its course's split index, counted from 0; distance, for a course timed start to finish, its length), and, if display, a sign on the beam showing
        /// the course's times to those coming through it along approach. The posts and beam have colliders.
        /// </summary>
        [Piece]
        public static void TimingGate(Transform parent, string course, string role, Vector2 a, Vector2 b, float floor, Vector2 approach,
            float distance = 0f, bool display = false, int index = 0)
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(TimingGate), parent, course, role, a, b, floor, approach, distance, display, index);
            LevelBuilderSettings.MechanicsSettings m = Settings.mechanics;
            float width = Vector2.Distance(a, b), half = width / 2f, p = m.gatePost / 2f, top = m.gateHeight;
            Vector2 middle = (a + b) / 2f, across = (b - a) / width;
            // Laid out with +z along approach (the way through it), x across it.
            Vector2 forward = approach.normalized;
            float yaw = Mathf.Atan2(forward.x, forward.y) * Mathf.Rad2Deg;
            var gate = new GameObject($"Gate ({course}, {role})");
            gate.transform.SetParent(parent, false);
            gate.transform.SetLocalPositionAndRotation(new Vector3(middle.x, floor, middle.y), Quaternion.Euler(0f, yaw, 0f));

            var mesh = new GrayboxMesh();
            foreach (float x in new[] { -half - p, half + p })
            {
                mesh.Box(GrayboxMaterial.Graphite, new Vector3(x - p, 0f, -p), new Vector3(x + p, top, p), bottom: false, top: false);
                mesh.Box(GrayboxMaterial.Cyan, new Vector3(x - 0.05f, 0.4f, -p - 0.02f), new Vector3(x + 0.05f, top - 0.6f, -p), top: false, bottom: false);
            }
            mesh.Box(GrayboxMaterial.Accent, new Vector3(-half - 2f * p, top, -p), new Vector3(half + 2f * p, top + 0.4f, p));
            Vector2 panel = m.gatePanel;
            if (display)
            {
                mesh.Box(GrayboxMaterial.Graphite, new Vector3(-panel.x / 2f, top + 0.4f, -0.06f), new Vector3(panel.x / 2f, top + 0.4f + panel.y, 0.06f));
            }
            mesh.AddTo(gate, gate.name);
            foreach (float x in new[] { -half - p, half + p }) { AddBox(gate, new Vector3(x, top / 2f, 0f), new Vector3(2f * p, top, 2f * p)); }
            AddBox(gate, new Vector3(0f, top + (display ? (0.4f + panel.y) / 2f : 0.2f), 0f), new Vector3(width + 4f * p, display ? 0.4f + panel.y : 0.4f, 2f * p));
            MakeStatic(gate, occluder: false);

            var trigger = new GameObject($"{TimingGatePrefix} | course={course} | role={role}{(role == "split" ? $" | index={index}" : "")}" +
                                         $"{(distance > 0f ? $" | distance={F(distance)}" : "")}");
            trigger.transform.SetParent(gate.transform, false);
            var volume = trigger.AddComponent<BoxCollider>();
            volume.isTrigger = true;
            volume.center = new Vector3(0f, top / 2f, 0f);
            volume.size = new Vector3(width, top, 0.6f);

            if (display)
            {
                // Read by whoever's coming through: facing back along approach.
                TextMeshPro text = Text(gate.transform, $"{TimingDisplayPrefix} | course={course}", $"{course.ToUpperInvariant()}  --:--.--",
                    new Vector3(0f, top + 0.4f + panel.y / 2f, -0.075f), Quaternion.identity, m.gateTextHeight, panel.x - 0.3f, Settings.signs.textColour);
                text.enableAutoSizing = true;
                text.rectTransform.sizeDelta = new Vector2(panel.x - 0.3f, panel.y - 0.15f);
                // One line per line of the readout, shrunk to fit rather than wrapped (a wrapped course name left a lone "-").
                text.textWrappingMode = TextWrappingModes.NoWrap;
            }
        }

        /// <summary>
        /// A low beam across from a to b on a floor at floor, clear high underneath (too low to stand under, enough to
        /// crouch, slide or roll under): an orange beam on graphite posts. Box colliders.
        /// </summary>
        [Piece]
        public static void LowBeam(Transform parent, string name, Vector2 a, Vector2 b, float floor, float clear)
        {
            using LevelSpecRecorder.Scope recording = LevelSpecRecorder.Call(nameof(LowBeam), parent, name, a, b, floor, clear);
            float depth = Settings.mechanics.lowBeamDepth, post = 0.3f;
            float length = Vector2.Distance(a, b);
            Vector2 dir = (b - a) / length, middle = (a + b) / 2f;
            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            Transform beam = Group(parent, name);
            BoxXZ(beam, "Beam", middle, new Vector2(depth, length), floor + clear, floor + clear + 0.5f, yaw, GrayboxMaterial.Accent);
            foreach (Vector2 end in new[] { a + dir * (post / 2f), b - dir * (post / 2f) })
            {
                BoxXZ(beam, "Post", end, new Vector2(post, post), floor, floor + clear, yaw, GrayboxMaterial.Graphite);
            }
        }
    }
}
