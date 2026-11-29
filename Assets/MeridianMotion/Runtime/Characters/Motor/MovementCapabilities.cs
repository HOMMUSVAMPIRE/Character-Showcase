using System.Collections.Generic;
using System.Linq;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// What a character can do, as it's tuned and sized: the limits of its movement, in metres (and degrees) at its size.
    /// Worked out by MMotionMotor.Capabilities, from the settings where they're exact by construction (the step
    /// height, the jump heights) and otherwise by running a copy of the character's own movement and measuring what it
    /// does (see MovementSimulation), so they can't drift from the movement. A value is NaN where the character can't do
    /// that at all (wall-running turned off, say).
    ///
    /// Levels are held to these (the levelspec tool's movement checks read them from Tools/LevelSpec/envelope.json, which
    /// is written from them: see MovementEnvelopeWriter).
    /// </summary>
    public sealed class MovementCapabilities
    {
        /// <summary>A move and how far it reaches: a gap it crosses, or a height it climbs.</summary>
        public readonly struct Move
        {
            public Move(string name, float reach, float widestGap = float.NaN, float widestGapCatchingLip = float.NaN,
                IReadOnlyList<Window> windows = null)
            {
                Name = name;
                Reach = reach;
                WidestGap = widestGap;
                WidestGapCatchingLip = widestGapCatchingLip;
                Windows = windows ?? System.Array.Empty<Window>();
            }

            /// <summary>What the move is ("sprint jump", "jump to the ledge").</summary>
            public string Name { get; }
            /// <summary>How far (m) it reaches: across a gap at the same height (on a floor, from where it takes off to where it comes back down), or up.</summary>
            public float Reach { get; }
            /// <summary>
            /// For a single jump (a jump, a sprint jump, a sprint jump and air dash): the widest gap (m, lip to lip) it gets
            /// the character across from a deck to another at the same height, Jump pressed at its best (up to the end of
            /// coyote time after running off the lip), landing a step low and stepping up included; NaN where not measured
            /// (see MovementCapabilities.MeasuresGaps).
            /// </summary>
            public float WidestGap { get; }
            /// <summary>
            /// As WidestGap, but also catching the far deck's lip, as a jump that comes down short of it can: vaulting onto
            /// it from mid-air, or grabbing it as a ledge and climbing up; NaN where not measured.
            /// </summary>
            public float WidestGapCatchingLip { get; }
            /// <summary>
            /// For a single jump off a lip, where gaps were measured: the jump timed at the start, middle and end of a
            /// player's reaction window (Window.ReactionTime), the end the last step a jump still counts from the ground
            /// (coyote time after the lip), with each moment's path and the widest gaps it crosses. Empty where not measured.
            /// </summary>
            public IReadOnlyList<Window> Windows { get; }

            /// <summary>Gives a measured jump its widest gaps between decks (see Move.WidestGap); a move not listed is left out.</summary>
        internal static void SetGaps(List<Move> moves, string name, float widestGap, float widestGapCatchingLip)
        {
            int i = moves.FindIndex(m => m.Name == name);
            if (i >= 0) { moves[i] = new Move(name, moves[i].Reach, widestGap, widestGapCatchingLip, moves[i].Windows); }
        }

        public override string ToString() => float.IsNaN(WidestGap) ? $"{Name}: {Reach:0.00} m"
                : $"{Name}: {Reach:0.00} m (gaps to {WidestGap:0.00} m, {WidestGapCatchingLip:0.00} m catching the lip)";
        }

        /// <summary>One sample of a move's path, every Window.SampleEvery: from the lip (z along the way, y up), as the move goes.</summary>
        public readonly struct PathSample
        {
            public PathSample(float time, float along, float up, float alongSpeed, float upSpeed, float low, float high)
            {
                Time = time; Along = along; Up = up; AlongSpeed = alongSpeed; UpSpeed = upSpeed; Low = low; High = high;
            }
            /// <summary>Seconds since Jump was pressed.</summary>
            public float Time { get; }
            /// <summary>How far (m) past the lip the feet are (negative: before it).</summary>
            public float Along { get; }
            /// <summary>How high (m) above the lip's top the feet are.</summary>
            public float Up { get; }
            /// <summary>The speed (m/s) along the way.</summary>
            public float AlongSpeed { get; }
            /// <summary>The speed (m/s) up (negative: falling).</summary>
            public float UpSpeed { get; }
            /// <summary>The body's lowest point (m above the lip's top): its feet.</summary>
            public float Low { get; }
            /// <summary>The body's highest point (m above the lip's top).</summary>
            public float High { get; }
        }

        /// <summary>
        /// A single jump off a lip, timed at one moment of a player's reaction window: when Jump is pressed, relative to the
        /// feet leaving the lip; the path that follows; and the widest gaps (m, lip to lip) it crosses at that timing, to a
        /// far deck LandingOffsets metres above (or below) the lip, landing, stepping up, vaulting or grabbing its lip as
        /// the movement does.
        /// </summary>
        public readonly struct Window
        {
            /// <summary>The player's reaction window (s): an intended move must work for any press within it.</summary>
            public const float ReactionTime = 0.25f;
            /// <summary>How often (s) a window's path is sampled.</summary>
            public const float SampleEvery = 0.1f;
            /// <summary>The far deck's heights (m, from the lip's) a window's widest gaps are measured to.</summary>
            public static readonly float[] LandingOffsets = { -2f, -1f, 0f, 1f };

            public Window(string moment, float pressSeconds, IReadOnlyList<PathSample> path, IReadOnlyList<float> widest)
            {
                Moment = moment; PressSeconds = pressSeconds; Path = path; Widest = widest;
            }
            /// <summary>Which moment of the window: "start", "middle" or "end".</summary>
            public string Moment { get; }
            /// <summary>When Jump is pressed (s) relative to the feet leaving the lip (negative: before; positive: in coyote time).</summary>
            public float PressSeconds { get; }
            /// <summary>The path from the press, every SampleEvery.</summary>
            public IReadOnlyList<PathSample> Path { get; }
            /// <summary>The widest gap crossed (m) to a far deck at each of LandingOffsets (NaN where none is).</summary>
            public IReadOnlyList<float> Widest { get; }
        }

        /// <summary>Gives a measured jump its reaction window's three moments (see Move.Windows).</summary>
        internal static void SetWindows(List<Move> moves, string name, IReadOnlyList<Window> windows)
        {
            int i = moves.FindIndex(m => m.Name == name);
            if (i >= 0) { moves[i] = new Move(name, moves[i].Reach, moves[i].WidestGap, moves[i].WidestGapCatchingLip, windows); }
        }

        /// <summary>
        /// Whether the widest gaps between decks were measured (the single jumps' WidestGap and WidestGapCatchingLip, and
        /// WallRunGap): only when asked for (MMotionMotor.CapabilitiesWithGaps), as they take as long again as the rest.
        /// </summary>
        public bool MeasuresGaps { get; internal set; }

        /// <summary>The tallest step (m) the character steps up by itself (MMotionMotor's Max Step Height, at its size).</summary>
        public float StepHeight { get; internal set; } = float.NaN;
        /// <summary>The steepest slope (degrees) it treats as walkable ground (MMotionMotor's Max Slope Angle).</summary>
        public float WalkableSlopeAngle { get; internal set; } = float.NaN;
        /// <summary>How tall (m) the character stands: what it needs to stand under something.</summary>
        public float StandHeight { get; internal set; } = float.NaN;
        /// <summary>How tall (m) its body is crouched: what it needs to crouch under something (NaN without crouching).</summary>
        public float CrouchHeight { get; internal set; } = float.NaN;
        /// <summary>How far (m) its body reaches to either side: half the width it needs to pass between things.</summary>
        public float HalfWidth { get; internal set; } = float.NaN;
        /// <summary>How high (m) its feet rise on the shortest jump (a tap).</summary>
        public float MinJumpHeight { get; internal set; } = float.NaN;
        /// <summary>How high (m) its feet rise on the highest jump (Jump held).</summary>
        public float MaxJumpHeight { get; internal set; } = float.NaN;
        /// <summary>How far (m) a slide carries it, from a sprint (NaN without sliding).</summary>
        public float SlideLength { get; internal set; } = float.NaN;
        /// <summary>How far (m) a roll carries it (NaN without rolling).</summary>
        public float RollLength { get; internal set; } = float.NaN;
        /// <summary>How far (m) along a wall a full wall run carries it (NaN without wall-running).</summary>
        public float WallRunLength { get; internal set; } = float.NaN;
        /// <summary>How far (m) it falls during a full wall run (NaN without wall-running).</summary>
        public float WallRunDrop { get; internal set; } = float.NaN;
        /// <summary>
        /// The widest gap (m, lip to lip) a wall run gets it across, from a deck to another at the same height beside a
        /// wall marked for wall runs: the jump onto the wall, the run and the fall after it, and a step up, vault or ledge
        /// grab onto the far deck (NaN without wall-running, or when not measured: MeasuresGaps).
        /// </summary>
        public float WallRunGap { get; internal set; } = float.NaN;

        /// <summary>The lists behind Jumps and Climbs, filled by MMotionMotor.Capabilities.</summary>
        internal readonly List<Move> jumps = new(), climbs = new();

        /// <summary>The gaps (at the same height) its moves cross, shortest first: "jump", "sprint jump", "sprint jump and air dash", ...</summary>
        public IReadOnlyList<Move> Jumps => jumps;
        /// <summary>The heights its moves climb, lowest first: "step up", "jump up", "jump to the ledge", ...</summary>
        public IReadOnlyList<Move> Climbs => climbs;

        /// <summary>The widest gap it can cross, any way (m); 0 if it can't jump.</summary>
        public float FarthestJump => jumps.Count > 0 ? jumps.Max(j => j.Reach) : 0f;
        /// <summary>The highest it can climb, any way (m).</summary>
        public float HighestClimb => climbs.Count > 0 ? climbs.Max(c => c.Reach) : 0f;

        /// <summary>The first (least) of its moves that climbs this high, or null if none does.</summary>
        public Move? MoveUp(float height) => FirstReaching(climbs, height);

        /// <summary>The first of moves (kept in order of reach by Add, so the least) reaching distance, or null.</summary>
        private static Move? FirstReaching(List<Move> moves, float distance)
        {
            for (int i = 0; i < moves.Count; i++)
            {
                if (distance <= moves[i].Reach + 1e-4f) { return moves[i]; }
            }
            return null;
        }

        /// <summary>Adds a move, kept in order of reach; a move that couldn't be measured (NaN, or no reach) isn't added.</summary>
        internal static void Add(List<Move> moves, string name, float reach)
        {
            if (float.IsNaN(reach) || reach <= 0f) { return; }
            moves.Add(new Move(name, reach));
            moves.Sort((a, b) => a.Reach.CompareTo(b.Reach));
        }

        /// <summary>Gives a measured jump its widest gaps between decks (see Move.WidestGap); a move not listed is left out.</summary>
        internal static void SetGaps(List<Move> moves, string name, float widestGap, float widestGapCatchingLip)
        {
            int i = moves.FindIndex(m => m.Name == name);
            if (i >= 0) { moves[i] = new Move(name, moves[i].Reach, widestGap, widestGapCatchingLip); }
        }

        public override string ToString() =>
            $"step {StepHeight:0.00} m, slopes to {WalkableSlopeAngle:0}°, stands {StandHeight:0.00} m, crouches {CrouchHeight:0.00} m, " +
            $"jumps {MinJumpHeight:0.00}-{MaxJumpHeight:0.00} m high; jumps: {string.Join(", ", jumps)}; climbs: {string.Join(", ", climbs)}; " +
            $"slide {SlideLength:0.00} m, roll {RollLength:0.00} m, wall run {WallRunLength:0.00} m falling {WallRunDrop:0.00} m, across gaps to {WallRunGap:0.00} m";
    }
}
