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
            public Move(string name, float reach, float widestGap = float.NaN, float widestGapCatchingLip = float.NaN)
            {
                Name = name;
                Reach = reach;
                WidestGap = widestGap;
                WidestGapCatchingLip = widestGapCatchingLip;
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

            /// <summary>Gives a measured jump its widest gaps between decks (see Move.WidestGap); a move not listed is left out.</summary>
        internal static void SetGaps(List<Move> moves, string name, float widestGap, float widestGapCatchingLip)
        {
            int i = moves.FindIndex(m => m.Name == name);
            if (i >= 0) { moves[i] = new Move(name, moves[i].Reach, widestGap, widestGapCatchingLip); }
        }

        public override string ToString() => float.IsNaN(WidestGap) ? $"{Name}: {Reach:0.00} m"
                : $"{Name}: {Reach:0.00} m (gaps to {WidestGap:0.00} m, {WidestGapCatchingLip:0.00} m catching the lip)";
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
