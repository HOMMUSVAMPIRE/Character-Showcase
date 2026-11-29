using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeridianMotion.Characters
{
    // Capabilities: what this movement lets a character do, measured by running it (see MMotionMotor.Capabilities).
    public partial class StandardMovementMode
    {
        // How far (m) each binary search for a height narrows down to.
        private const float MeasureHeightPrecision = 0.01f;

        /// <summary>
        /// Measures the jumps (plain, sprinting, with an air dash, and double jumps if there are air jumps; and, where asked
        /// for, the single jumps' widest gaps between decks: see MovementCapabilities.Move.WidestGap) and the climbs
        /// (stepping up, jumping up, jumping to a ledge, and double-jump versions), which combine several components, by
        /// running each in the simulation (searching for the best timing where a move has a choice of when to dash or jump
        /// again); the jump heights, exact by construction, come from the settings. Then each component measures its own
        /// (see MovementComponent.MeasureCapabilities: Crouching, Rolling and Wall Running), and, where asked for, the widest
        /// gap a wall run crosses (WidestWallRunGap).
        /// </summary>
        public override void MeasureCapabilities(MovementSimulation simulation, MovementCapabilities capabilities)
        {
            MMotionMotor copy = simulation.Motor;
            float heightScale = copy.HeightScale * copy.jumpSpeedMultiplier * copy.jumpSpeedMultiplier;
            Jumping jumping = Get<Jumping>();
            JumpHeights groundJump = jumping != null ? jumping.GroundJump : default;
            float maxJumpHeight = groundJump.maxJumpHeight, minJumpHeight = groundJump.minJumpHeight;
            // The double jumps are simulated with the first air jump (its own heights); one of no height ends the air jumps.
            bool hasAirJump = jumping != null && jumping.AirJumps.Count > 0 && jumping.AirJumps[0].maxJumpHeight > 0f;
            Dashing dashing = Get<Dashing>();
            capabilities.MinJumpHeight = maxJumpHeight > 0f ? Mathf.Min(minJumpHeight, maxJumpHeight) * heightScale : float.NaN;
            capabilities.MaxJumpHeight = maxJumpHeight > 0f ? maxJumpHeight * heightScale : float.NaN;

            bool canJump = maxJumpHeight > 0f;
            bool canDash = dashing is { DashDuration: > 0f, MaxAirDashes: > 0 };
            bool airJumps = canJump && hasAirJump;

            // ---- Jumps: gaps crossed at the same height ----
            if (canJump)
            {
                MovementCapabilities.Add(capabilities.jumps, "jump", JumpAcross(simulation, sprint: false));
                float sprintJump = JumpAcross(simulation, sprint: true, airtime: out int air);
                MovementCapabilities.Add(capabilities.jumps, "sprint jump", sprintJump);
                if (canDash)
                {
                    float sprintJumpAndAirDash = Best(1, air, dash => JumpAcross(simulation, true, dashAt: dash));
                    MovementCapabilities.Add(capabilities.jumps, "sprint jump and air dash", sprintJumpAndAirDash);
                    // The longest gap one jump crosses: only where it beats the sprint jump and air dash.
                    float dashJumpAndAirDash = DashJumpAndAirDash(simulation, jumping);
                    if (!float.IsNaN(dashJumpAndAirDash) && (float.IsNaN(sprintJumpAndAirDash) || dashJumpAndAirDash > sprintJumpAndAirDash))
                    {
                        MovementCapabilities.Add(capabilities.jumps, DashJumpAndAirDashMove, dashJumpAndAirDash);
                    }
                }
                if (airJumps)
                {
                    float doubleJump = Best(2, air, again => JumpAcross(simulation, true, secondJumpAt: again));
                    MovementCapabilities.Add(capabilities.jumps, "double jump", doubleJump);
                    if (canDash)
                    {
                        MovementCapabilities.Add(capabilities.jumps, "double jump and air dash",
                            Best(2, air, again => Best(again + 1, again + air, dash => JumpAcross(simulation, true, dashAt: dash, secondJumpAt: again), 2), 2));
                    }
                }
            }

            // ---- The single jumps' widest gaps between decks: off a lip (in coyote time), stepping up, catching the far lip ----
            // (only when asked for: see MMotionMotor.CapabilitiesWithGaps)
            if (canJump && capabilities.MeasuresGaps)
            {
                bool catches = Get<Vaulting>() is { VaultRiseDuration: > 0f } || Get<Ledges>() is { LedgeClimbDuration: > 0f };
                // Each search starts from what's sure to be crossed: the jump's distance on a floor (off a lip, it takes off
                // past it), then its widest gap stepping up (catching the lip only adds to that).
                void Gaps(string move, bool sprint, bool airDash)
                {
                    float onAFloor = capabilities.jumps.Find(m => m.Name == move).Reach;
                    float widest = WidestGap(simulation, sprint, airDash, catchLip: false, onAFloor);
                    float catching = catches ? WidestGap(simulation, sprint, airDash, catchLip: true, widest) : widest;
                    MovementCapabilities.SetGaps(capabilities.jumps, move, widest, catching);
                    MovementCapabilities.SetWindows(capabilities.jumps, move, Windows(simulation, sprint, airDash));
                }
                Gaps("jump", sprint: false, airDash: false);
                Gaps("sprint jump", sprint: true, airDash: false);
                if (canDash) { Gaps("sprint jump and air dash", sprint: true, airDash: true); }
            }

            // ---- Climbs: heights reached (stood on) ----
            MovementCapabilities.Add(capabilities.climbs, "step up", capabilities.StepHeight);
            if (canJump)
            {
                // Jumping up onto something, without catching its edge as a ledge (or vaulting, sliding down it...).
                StandardMovementMode plain = simulation.Copy(this);
                TurnOff<Ledges>(plain);
                TurnOff<Vaulting>(plain);
                TurnOff<WallSliding>(plain);
                TurnOff<WallRunning>(plain);
                TurnOff<WallClimbing>(plain);
                float top = capabilities.MaxJumpHeight + 2f * capabilities.StepHeight + capabilities.StandHeight;
                MovementCapabilities.Add(capabilities.climbs, "jump up", HighestReached(simulation, plain, top, -1));
                if (airJumps)
                {
                    MovementCapabilities.Add(capabilities.climbs, "double jump up",
                        HighestReached(simulation, plain, 2f * top, Mathf.RoundToInt(DurationOfRise(copy, capabilities) / MovementSimulation.DeltaTime)));
                }
                Ledges ledgeGrabbing = Get<Ledges>();
                if (ledgeGrabbing != null && ledgeGrabbing.LedgeClimbDuration > 0f)
                {
                    // Jumping to a ledge and climbing up onto it (nothing else that could help: no wall slides or runs).
                    StandardMovementMode ledges = simulation.Copy(plain);
                    ledges.Get<Ledges>(includeDisabled: true).Enabled = true;
                    float reach = capabilities.MaxJumpHeight + ledgeGrabbing.LedgeGrabMaxHeight * capabilities.StandHeight + capabilities.StandHeight;
                    MovementCapabilities.Add(capabilities.climbs, "jump to the ledge", HighestReached(simulation, ledges, reach, -1));
                    if (airJumps)
                    {
                        MovementCapabilities.Add(capabilities.climbs, "double jump to the ledge",
                            HighestReached(simulation, ledges, reach + top, Mathf.RoundToInt(DurationOfRise(copy, capabilities) / MovementSimulation.DeltaTime)));
                    }
                }
            }

            // ---- Each ability's own (the crouch height, how far a slide, a roll and a wall run carry the character) ----
            base.MeasureCapabilities(simulation, capabilities);
            // And the widest gap a wall run crosses (the run, with the jump onto the wall and the fall after it).
            if (canJump && capabilities.MeasuresGaps && !float.IsNaN(capabilities.WallRunLength)) { capabilities.WallRunGap = WidestWallRunGap(simulation); }
        }

        /// <summary>The name of the longest one-jump gap's move in the capabilities (and the movement envelope).</summary>
        public const string DashJumpAndAirDashMove = "dash, jump and air dash";

        // The dash, jump and air dash's measurement: the deck it runs off (its top this high over the floor, so nothing is
        // reached by falling), how far back from its lip the run starts, and the timings tried: how far before the lip
        // the dash starts (m, every DashLeadStep), and the air dash's delay after the jump (steps, every AirDashStep, then
        // each step either side of the best).
        private const float LipHeight = 20f, LipRunUp = 40f, DashLeadMax = 5f, DashLeadStep = 1f;
        private const int AirDashFirst = 3, AirDashLast = 45, AirDashStep = 3;

        /// <summary>
        /// How far (m, from the lip) the longest one-jump gap is crossed: sprinting up to a deck's edge, a dash that carries
        /// off it, Jump pressed within coyote time after leaving it, and one air dash after the jump's peak (which resets
        /// the fall speed, so the character stays up longer), searching the three timings for the furthest it comes back
        /// down to the deck's height. On a copy without air jumps, so its one jump is the ground jump, within coyote time.
        /// NaN if it never gets past the lip.
        /// </summary>
        private float DashJumpAndAirDash(MovementSimulation simulation, Jumping jumping)
        {
            try { return SearchDashJumpAndAirDash(simulation, jumping); }
            finally { simulation.ClearObstacles(); }  // The lip, gone before the measurements after this one.
        }

        private float SearchDashJumpAndAirDash(MovementSimulation simulation, Jumping jumping)
        {
            StandardMovementMode single = simulation.Copy(this);
            single.Get<Jumping>(includeDisabled: true).AirJumps = new List<JumpHeights>();
            int coyote = Mathf.Max(0, MovementSimulation.StepsFor(jumping.CoyoteTime));
            float best = float.NaN;
            int bestAir = -1;
            float bestLead = 0f;
            int bestJump = 0;
            for (float lead = 0f; lead <= DashLeadMax + 1e-3f; lead += DashLeadStep)
            {
                for (int jump = 0; jump <= coyote; jump++)
                {
                    for (int air = AirDashFirst; air <= AirDashLast; air += AirDashStep)
                    {
                        float reach = OffTheLip(simulation, single, lead, jump, air);
                        if (!float.IsNaN(reach) && (float.IsNaN(best) || reach > best)) { (best, bestLead, bestJump, bestAir) = (reach, lead, jump, air); }
                    }
                }
            }
            if (bestAir < 0) { return best; }
            for (int air = Mathf.Max(1, bestAir - AirDashStep + 1); air <= bestAir + AirDashStep - 1; air++)
            {
                float reach = OffTheLip(simulation, single, bestLead, bestJump, air);
                if (!float.IsNaN(reach) && reach > best) { best = reach; }
            }
            return best;
        }

        /// <summary>
        /// One try at the dash, jump and air dash (see DashJumpAndAirDash): the dash pressed lead metres before the lip,
        /// Jump jumpDelay steps after leaving the deck, the air dash airDelay steps after the jump. How far past the lip
        /// the feet come back down to the deck's height; NaN if they never get past it.
        /// </summary>
        private float OffTheLip(MovementSimulation simulation, StandardMovementMode mode, float lead, int jumpDelay, int airDelay)
        {
            simulation.ClearObstacles();
            // The deck: its top at LipHeight, its lip at z = 0, the run-up behind it.
            simulation.Box(new Vector3(0f, LipHeight / 2f, -LipRunUp - 10f), new Vector3(20f, LipHeight, 2f * LipRunUp + 20f));
            simulation.Reset(new Vector3(0f, LipHeight, -LipRunUp), mode);
            int dashAt = -1, leftAt = -1, jumpAt = -1, airAt = -1;
            for (int i = 0; i < MovementSimulation.StepsFor(MovementSimulation.MeasureTimeout); i++)
            {
                Vector3 at = simulation.Position;
                if (dashAt < 0 && at.z >= -lead) { dashAt = i; }
                if (leftAt < 0 && at.z > 0f && !simulation.Grounded) { leftAt = i; }
                if (leftAt >= 0 && jumpAt < 0 && i >= leftAt + jumpDelay) { jumpAt = i; airAt = i + airDelay; }
                StepInputs inputs = MovementSimulation.Move(Vector3.forward, sprint: true);
                inputs.jump = MovementSimulation.Held(jumpAt >= 0 ? i - jumpAt : -1);
                // The dash held from its press; let go the step before the air dash, then pressed again.
                inputs.dash = airAt >= 0 && i >= airAt - 1 ? MovementSimulation.Held(i - airAt)
                    : MovementSimulation.Held(dashAt >= 0 ? i - dashAt : -1);
                simulation.Step(inputs);
                Vector3 now = simulation.Position;
                if (leftAt >= 0 && now.y < LipHeight - 0.02f) { return now.z > 0f ? now.z : float.NaN; }
                if (dashAt < 0 && now.z > LipRunUp) { return float.NaN; }
            }
            return float.NaN;
        }

        // ---- Gaps between decks (WidestGap, WidestWallRunGap) ----
        // How far back from the lip the run starts (at full speed well before it), the widest gap tried, how far further
        // below the lip than the highest ledge grab the feet may fall before a try is given up on, and
        // how many steps before the feet would leave the lip the earliest press of Jump is tried (earlier only takes off
        // sooner): for a jump, a jump and air dash, and a wall run (which may jump onto its wall well before the lip).
        private const float GapRunUp = 14f, GapWidest = 30f, GapGiveUpMargin = 0.5f;
        private const int GapEarliestPress = 3, GapEarliestAirDashPress = 1, WallRunEarliestPress = 30, WallRunPressStep = 2;
        // The wall run's run-ups: how far out from its wall (m, from the character's side), and how sharply (degrees) it
        // steers in toward the wall from its press of Jump on.
        private static readonly float[] WallRunOuts = { 0.1f, 1f, 2f }, WallRunSteers = { 10f, 20f, 30f };
        // Each search's run-up is its own (see GapApproach), named by this count.
        private static int gapSearches;

        /// <summary>
        /// A single jump's reaction window off a lip (see MovementCapabilities.Window): Jump pressed at its end, the last step
        /// a jump still counts from the ground (coyote time after the feet leave the lip: off a ledge, never later), at its
        /// start (Window.ReactionTime before), and halfway between; for each, the path and the widest gaps crossed to far
        /// decks at Window.LandingOffsets (catching the far lip as the movement does). With an air dash, its timing is the
        /// one that crosses widest pressed at the middle. Empty if it never gets off the lip. On copies, as WidestGap.
        /// </summary>
        private IReadOnlyList<MovementCapabilities.Window> Windows(MovementSimulation simulation, bool sprint, bool airDash)
        {
            var windows = new List<MovementCapabilities.Window>();
            try
            {
                StandardMovementMode single = SingleJumpCopy(simulation, catchLip: true, wallRun: false, airDash);
                if (single == null) { return windows; }
                // The window is the presses from start to end inclusive, each a step's worth of time: 2 * half + 1 steps, the
                // reaction time to the nearest step (half rounded, so at 50 Hz 13 presses, 12 steps from start to end).
                int half = Mathf.Max(1, Mathf.RoundToInt(MovementCapabilities.Window.ReactionTime / 2f / MovementSimulation.DeltaTime));
                var near = new GapApproach(simulation, single, sprint, float.NaN, 2 * half + 2);
                if (near.leave < 0) { return windows; }
                // The last press that's still a jump from the ground: coyote time's end after the lip.
                int end = near.leave + Mathf.Max(0, MovementSimulation.StepsFor(single.Get<Jumping>().CoyoteTime));
                while (end > near.earliest && !near.JumpsFromTheGround(end)) { end--; }
                int middle = end - half, start = end - 2 * half;
                float Widest(int press, int dash, float offset) =>
                    WidestPassing(gap => near.WithFarDeck(gap, () => near.Crosses(gap, press, Vector3.forward, dash, offset), offset), 1f);
                int dashAfter = -1;
                if (airDash)
                {
                    float best = float.NaN;
                    for (int dash = AirDashFirst; dash <= AirDashLast; dash += 6)
                    {
                        float w = Widest(middle, dash, 0f);
                        if (!float.IsNaN(w) && (float.IsNaN(best) || w > best)) { (best, dashAfter) = (w, dash); }
                    }
                    if (dashAfter < 0) { return windows; }
                }
                foreach ((string moment, int press) in new[] { ("start", start), ("middle", middle), ("end", end) })
                {
                    var widest = new List<float>();
                    foreach (float offset in MovementCapabilities.Window.LandingOffsets) { widest.Add(Widest(press, dashAfter, offset)); }
                    windows.Add(new MovementCapabilities.Window(moment, (press - near.leave) * MovementSimulation.DeltaTime,
                        near.Path(press, dashAfter), widest));
                }
                return windows;
            }
            finally { simulation.ClearObstacles(); }
        }

        /// <summary>
        /// The widest gap (m, lip to lip) one jump gets the character across, from a deck to another at the same height,
        /// ending stood on it: the ground jump only (no air jumps, wall moves, or dashes but the air dash after the jump,
        /// with airDash). Sprinting (or running) up to the lip, Jump pressed at each step from just before the feet leave
        /// it to the end of coyote time after, and held through the peak and the landing; the air dash on each of the steps
        /// after the jump AirDashFirst to AirDashLast tries. A jump that comes down short of the far deck can still land a
        /// step low and step up onto it (the body hovers a step over the feet); with catchLip, it can also catch the far
        /// deck's lip, vaulting onto it from mid-air or grabbing it as a ledge and climbing up (whichever of Vaulting and
        /// Ledges the mode has on), the deck's face a wall from the floor up, as a deck's is with walls under its edges.
        /// The search starts from a gap it's sure to cross (from: its distance on a floor, or its widest gap without
        /// catching the lip), widening from there. NaN if it never gets across. On a copy of this mode, so the mode itself
        /// isn't changed.
        /// </summary>
        private float WidestGap(MovementSimulation simulation, bool sprint, bool airDash, bool catchLip, float from)
        {
            try
            {
                StandardMovementMode single = SingleJumpCopy(simulation, catchLip, wallRun: false, airDash);
                if (single == null) { return float.NaN; }
                var near = new GapApproach(simulation, single, sprint, float.NaN, airDash ? GapEarliestAirDashPress : GapEarliestPress);
                if (near.leave < 0) { return float.NaN; }
                int latest = near.leave + Mathf.Max(0, MovementSimulation.StepsFor(single.Get<Jumping>().CoyoteTime));
                var tries = new List<(int press, int dash)>();
                for (int press = near.earliest; press <= latest; press++)
                {
                    if (!airDash) { tries.Add((press, -1)); continue; }
                    for (int dash = AirDashFirst; dash <= AirDashLast; dash += AirDashStep) { tries.Add((press, dash)); }
                }
                // The timing that crossed the last gap is tried first: the next is likely crossed the same way.
                int best = 0;
                bool Crossed(float gap) => near.WithFarDeck(gap, () =>
                {
                    if (near.Crosses(gap, tries[best].press, Vector3.forward, tries[best].dash)) { return true; }
                    for (int i = 0; i < tries.Count; i++)
                    {
                        if (i != best && near.Crosses(gap, tries[i].press, Vector3.forward, tries[i].dash)) { best = i; return true; }
                    }
                    return false;
                });
                return WidestPassing(Crossed, from);
            }
            finally { simulation.ClearObstacles(); }
        }

        /// <summary>
        /// The widest gap (m, lip to lip) a wall run gets the character across, to a deck at the same height, ending stood
        /// on it: sprinting up beside a wall marked for wall runs (all along the gap, as a level's run walls are), Jump
        /// pressed and held while steering in toward the wall, the wall run, and whatever the movement gives it at the far
        /// deck (a step up, a vault onto it, its lip grabbed and climbed); the one jump (no air jumps or dashes). Searched
        /// over how far out from the wall the run-up is, how sharply it steers in, and when Jump is pressed (from well
        /// before the lip to the end of coyote time after it): for each run-up, the steer and press that carry the feet
        /// furthest past the lip before they drop below its height, then the widest gap that (or a press a step either
        /// side) crosses. NaN if it never gets across, or there's no wall-running.
        /// </summary>
        private float WidestWallRunGap(MovementSimulation simulation)
        {
            try
            {
                StandardMovementMode single = SingleJumpCopy(simulation, catchLip: true, wallRun: true, airDash: false);
                if (single == null) { return float.NaN; }
                int coyote = Mathf.Max(0, MovementSimulation.StepsFor(single.Get<Jumping>().CoyoteTime));
                float best = float.NaN;
                foreach (float outFromWall in WallRunOuts)
                {
                    var near = new GapApproach(simulation, single, sprint: true, outFromWall, WallRunEarliestPress);
                    if (near.leave < 0) { continue; }
                    float furthest = float.NaN;
                    int bestPress = -1;
                    Vector3 bestSteer = Vector3.forward;
                    foreach (float steer in WallRunSteers)
                    {
                        Vector3 input = Quaternion.Euler(0f, steer, 0f) * Vector3.forward;
                        for (int press = near.earliest; press <= near.leave + coyote; press += WallRunPressStep)
                        {
                            float over = near.FurthestAtLipHeight(press, input);
                            if (!float.IsNaN(over) && (float.IsNaN(furthest) || over > furthest)) { (furthest, bestPress, bestSteer) = (over, press, input); }
                        }
                    }
                    if (bestPress < 0) { continue; }
                    bool Crossed(float gap) => near.WithFarDeck(gap, () =>
                    {
                        for (int press = Mathf.Max(near.earliest, bestPress - 1); press <= bestPress + 1; press++)
                        {
                            if (near.Crosses(gap, press, bestSteer)) { return true; }
                        }
                        return false;
                    });
                    float widest = WidestPassing(Crossed, furthest);
                    if (!float.IsNaN(widest) && (float.IsNaN(best) || widest > best)) { best = widest; }
                }
                return best;
            }
            finally { simulation.ClearObstacles(); }
        }

        /// <summary>
        /// A copy of this mode for measuring a gap: one jump (the ground jump: no air jumps), no wall slides or climbs, and
        /// only what's asked for of the rest: wall runs (wallRun), the air dash (airDash), and catching the far lip,
        /// vaulting onto it or grabbing it as a ledge (catchLip). Null if it can't jump.
        /// </summary>
        private StandardMovementMode SingleJumpCopy(MovementSimulation simulation, bool catchLip, bool wallRun, bool airDash)
        {
            StandardMovementMode single = simulation.Copy(this);
            Jumping jumping = single.Get<Jumping>();
            if (jumping is not { GroundJump: { maxJumpHeight: > 0f } }) { return null; }
            jumping.AirJumps = new List<JumpHeights>();
            TurnOff<WallSliding>(single);
            TurnOff<WallClimbing>(single);
            if (!wallRun) { TurnOff<WallRunning>(single); }
            if (!airDash) { TurnOff<Dashing>(single); }
            if (!catchLip)
            {
                TurnOff<Ledges>(single);
                TurnOff<Vaulting>(single);
            }
            return single;
        }

        /// <summary>
        /// The widest gap (to MeasureHeightPrecision, up to GapWidest) crossed says is crossed (a gap is taken to be crossed
        /// if a wider one is): widening from one taken to be crossed (from, or none if it isn't) by a metre, then two, then
        /// four..., until one isn't, then halving between the two. NaN if not even the narrowest is.
        /// </summary>
        private static float WidestPassing(Func<float, bool> crossed, float from)
        {
            float low = float.IsNaN(from) ? MeasureHeightPrecision : Mathf.Clamp(from, MeasureHeightPrecision, GapWidest);
            if (!crossed(low))
            {
                if (low <= MeasureHeightPrecision || !crossed(MeasureHeightPrecision)) { return float.NaN; }
                return Halving(crossed, MeasureHeightPrecision, low);
            }
            float high = low;
            for (float widen = 1f; high < GapWidest; widen *= 2f)
            {
                high = Mathf.Min(GapWidest, low + widen);
                if (!crossed(high)) { break; }
                low = high;
            }
            return low >= GapWidest ? GapWidest : Halving(crossed, low, high);
        }

        /// <summary>Halves between a gap crossed (low) and one not (high) down to MeasureHeightPrecision: the widest crossed.</summary>
        private static float Halving(Func<float, bool> crossed, float low, float high)
        {
            while (high - low > MeasureHeightPrecision)
            {
                float mid = (low + high) / 2f;
                if (crossed(mid)) { low = mid; } else { high = mid; }
            }
            return low;
        }

        /// <summary>
        /// The near side of a gap, for a search's tries (see WidestGap and WidestWallRunGap): a deck whose top is at
        /// LipHeight and lip at z = 0, the run-up along it (sprinting or running, straight ahead, from GapRunUp back), and,
        /// unless outFromWall is NaN, a wall marked for wall runs all along on the right, outFromWall beyond the
        /// character's side. Kept for the whole search, so the run-up to the earliest press of Jump is run once and every
        /// try starts from where it leaves the character (see MovementSimulation.Begin).
        /// </summary>
        private sealed class GapApproach
        {
            private readonly MovementSimulation simulation;
            private readonly StandardMovementMode mode;
            private readonly bool sprint;
            private readonly string key;
            private readonly Vector3 start = new(0f, LipHeight, -GapRunUp);
            /// <summary>The step (from the run-up's start) on which the feet have left the lip, running on; -1 if never.</summary>
            public readonly int leave = -1;
            /// <summary>The earliest step Jump is pressed on (earliestPress steps before leave): the run-up to it is shared.</summary>
            public readonly int earliest;
            // How far below the lip the feet can be and a lip still be caught (the highest ledge grabbed, and a margin).
            private readonly float giveUpBelow;

            public GapApproach(MovementSimulation simulation, StandardMovementMode mode, bool sprint, float outFromWall, int earliestPress)
            {
                (this.simulation, this.mode, this.sprint) = (simulation, mode, sprint);
                Ledges ledges = mode.SettingsOf<Ledges>();
                simulation.ClearObstacles();
                simulation.Box(new Vector3(0f, LipHeight / 2f, -GapRunUp - 10f), new Vector3(20f, LipHeight, 2f * GapRunUp + 20f));
                simulation.Reset(start, mode);
                giveUpBelow = ledges.LedgeGrabMaxHeight * simulation.Motor.Body.StandingHeight + GapGiveUpMargin;
                if (!float.IsNaN(outFromWall))
                {
                    float face = simulation.Motor.Body.SideExtent + outFromWall, height = LipHeight + 15f;
                    simulation.Box(new Vector3(face + 0.5f, height / 2f, 0f), new Vector3(1f, height, 2f * (GapRunUp + GapWidest + 20f)))
                        .AddComponent<Levels.TraversableWall>();
                }
                for (int i = 0; i < MovementSimulation.StepsFor(MovementSimulation.MeasureTimeout); i++)
                {
                    if (simulation.Position.z > 0f && !simulation.Grounded) { leave = i; break; }
                    simulation.Step(MovementSimulation.Move(Vector3.forward, sprint));
                }
                earliest = Mathf.Max(0, leave - earliestPress);
                key = $"gap run-up {++gapSearches}";
            }

            private void Begin() => simulation.Begin(key, () =>
            {
                simulation.Reset(start, mode);
                for (int i = 0; i < earliest; i++) { simulation.Step(MovementSimulation.Move(Vector3.forward, sprint)); }
            });

            /// <summary>
            /// The far deck, its lip gap metres past the near one's and offset metres above its top (below, negative), its face
            /// a wall from the floor up, there while tries runs.
            /// </summary>
            public bool WithFarDeck(float gap, Func<bool> tries, float offset = 0f)
            {
                float top = LipHeight + offset;
                GameObject far = simulation.Box(new Vector3(0f, top / 2f, gap + 15f), new Vector3(20f, top, 30f));
                try { return tries(); }
                finally { simulation.Remove(far); }
            }

            /// <summary>
            /// One try at a gap, its far deck gap metres past the lip (see WithFarDeck): Jump pressed on step press (from the
            /// run-up's start) and held, steering along steer from then on, and (unless dashAfter is negative) Dash pressed
            /// dashAfter steps after Jump. Whether the character ends stood on the far deck.
            /// </summary>
            public bool Crosses(float gap, int press, Vector3 steer, int dashAfter = -1, float offset = 0f)
            {
                float top = LipHeight + offset, lowest = Mathf.Min(LipHeight, top);
                Begin();
                int climbPressAt = -1;
                for (int i = earliest; i < earliest + MovementSimulation.StepsFor(MovementSimulation.MeasureTimeout); i++)
                {
                    StepInputs inputs = MovementSimulation.Move(i >= press ? steer : Vector3.forward, sprint);
                    inputs.jump = MovementSimulation.Held(i - press);
                    if (dashAfter >= 0) { inputs.dash = MovementSimulation.Held(i - press - dashAfter); }
                    // Hanging from the far lip, Jump is let go of for a step and pressed again, to climb up.
                    if (climbPressAt < 0 && simulation.State.HasAny(CharacterState.LedgeHanging)) { climbPressAt = i + 1; }
                    if (climbPressAt >= 0) { inputs.jump = MovementSimulation.Held(i - climbPressAt); }
                    simulation.Step(inputs);
                    Vector3 at = simulation.Position;
                    bool busy = simulation.State.HasAny(CharacterState.LedgeHanging | CharacterState.LedgeClimbing);
                    if (simulation.Grounded && !busy && at.z > gap && at.y > top - 0.05f) { return true; }
                    // Too far down for any lip to be caught, and falling: it won't get back up.
                    if (at.y < lowest - giveUpBelow && simulation.Velocity.y < 0f) { return false; }
                }
                return false;
            }

            /// <summary>
            /// The path of a try with no far deck: Jump pressed on step press and held (and, unless dashAfter is negative,
            /// Dash pressed dashAfter steps after it), straight on: a sample every few steps from the press, from the lip
            /// (along, up), until the feet are well below it or the timeout.
            /// </summary>
            public List<MovementCapabilities.PathSample> Path(int press, int dashAfter)
            {
                Begin();
                var path = new List<MovementCapabilities.PathSample>();
                int every = Mathf.Max(1, Mathf.RoundToInt(MovementCapabilities.Window.SampleEvery / MovementSimulation.DeltaTime));
                for (int i = earliest; i < earliest + MovementSimulation.StepsFor(MovementSimulation.MeasureTimeout); i++)
                {
                    StepInputs inputs = MovementSimulation.Move(Vector3.forward, sprint);
                    inputs.jump = MovementSimulation.Held(i - press);
                    if (dashAfter >= 0) { inputs.dash = MovementSimulation.Held(i - press - dashAfter); }
                    simulation.Step(inputs);
                    if (i < press || (i - press) % every != 0) { continue; }
                    Vector3 at = simulation.Position, v = simulation.Velocity;
                    float up = at.y - LipHeight;
                    path.Add(new MovementCapabilities.PathSample((i - press) * MovementSimulation.DeltaTime, at.z, up, v.z, v.y,
                        up, up + simulation.Motor.Body.StandingHeight));
                    if (up < -giveUpBelow - 1f) { break; }
                }
                return path;
            }

            /// <summary>Whether Jump pressed on step press is a jump from the ground (within coyote time after the lip, or before it).</summary>
            public bool JumpsFromTheGround(int press)
            {
                Begin();
                for (int i = earliest; i <= press + 1 && i < earliest + MovementSimulation.StepsFor(MovementSimulation.MeasureTimeout); i++)
                {
                    StepInputs inputs = MovementSimulation.Move(Vector3.forward, sprint);
                    inputs.jump = MovementSimulation.Held(i - press);
                    simulation.Step(inputs);
                    if (i >= press && simulation.LastEvents.HasAny(MovementEvents.Jumped)) { return true; }
                }
                return false;
            }

            /// <summary>
            /// One try with no far deck: Jump pressed on step press and held, steering along steer from then on. How far
            /// past the lip the feet get, after leaving it, before they drop below its height (NaN if they never get past it).
            /// </summary>
            public float FurthestAtLipHeight(int press, Vector3 steer)
            {
                Begin();
                float furthest = float.NaN;
                bool left = false;
                for (int i = earliest; i < earliest + MovementSimulation.StepsFor(MovementSimulation.MeasureTimeout); i++)
                {
                    StepInputs inputs = MovementSimulation.Move(i >= press ? steer : Vector3.forward, sprint);
                    inputs.jump = MovementSimulation.Held(i - press);
                    simulation.Step(inputs);
                    Vector3 at = simulation.Position;
                    if (!simulation.Grounded && at.z > 0f) { left = true; }
                    if (left && (simulation.Grounded || at.y < LipHeight - 1e-3f)) { break; }
                    if (left) { furthest = at.z; }
                }
                return furthest;
            }
        }

        /// <summary>Turns off a copy's component of type T, if it has one.</summary>
        private static void TurnOff<T>(StandardMovementMode mode) where T : MovementComponent
        {
            T component = mode.Get<T>(includeDisabled: true);
            if (component != null) { component.Enabled = false; }
        }

        /// <summary>About how long (s) a jump takes to rise to its top, for timing a second jump near it.</summary>
        private float DurationOfRise(MMotionMotor motor, MovementCapabilities capabilities)
        {
            float g = GravityAcceleration(motor);
            return g > 0f && capabilities.MaxJumpHeight > 0f ? Mathf.Sqrt(2f * capabilities.MaxJumpHeight / g) : 0.3f;
        }

        /// <summary>The greatest of measure(i) for i from first to last (every step'th), ignoring NaNs; NaN if none.</summary>
        private static float Best(int first, int last, Func<int, float> measure, int step = 1)
        {
            float best = float.NaN;
            for (int i = first; i <= last; i += Mathf.Max(1, step))
            {
                float value = measure(i);
                if (!float.IsNaN(value) && (float.IsNaN(best) || value > best)) { best = value; }
            }
            return best;
        }

        private float JumpAcross(MovementSimulation simulation, bool sprint, int dashAt = -1, int secondJumpAt = -1) =>
            JumpAcross(simulation, sprint, out _, dashAt, secondJumpAt);

        /// <summary>
        /// How far (m, along the way it runs) a jump carries the character, from where it takes off to where it touches
        /// down at the same height: running (or sprinting) up, then Jump held, a dash on step dashAt of the jump and a
        /// second press of Jump on step secondJumpAt (none if negative). NaN if it never lands. Also how many steps it was
        /// in the air.
        /// </summary>
        private float JumpAcross(MovementSimulation simulation, bool sprint, out int airtime, int dashAt = -1, int secondJumpAt = -1)
        {
            airtime = 0;
            // The attempts (a jump with a second jump and an air dash at every time worth trying) share their start: the
            // same run-up, and the same steps until their inputs differ. Before its second jump, an attempt is the one
            // without it (the trunk); after it, it's on that second jump's branch; and before its dash, it's the one
            // without a dash. Each attempt starts from the furthest point of its path an earlier attempt saved (see
            // MovementSimulation.KeepOnPath), and saves the point where it leaves it (its dash; or, its second jump), from
            // which the next attempt of a search (a step or two on) carries on, rather than every attempt running from
            // the start. The steps are the same either way: so the measurement is too, exactly.
            string runUp = sprint ? "sprinting run-up" : "walking run-up";
            string trunk = runUp, branch = secondJumpAt >= 0 ? $"{runUp}, second jump at {secondJumpAt}" : null;
            // The state before step i is on the trunk while the second jump hasn't begun (Jump's let go the step before
            // it), and shared only up to the dash.
            string PathOf(int i) => branch == null || i <= secondJumpAt - 1 ? trunk : branch;
            int steps = MovementSimulation.StepsFor(MovementSimulation.MeasureTimeout);
            int shareUpTo = dashAt >= 0 ? dashAt : steps - 1;

            int first = 0;
            float start = 0f;
            bool left = false;
            object extra = null;
            bool restored = branch != null && shareUpTo >= secondJumpAt && simulation.RestoreFurthestOnPath(branch, shareUpTo, out first, out extra);
            if (!restored)
            {
                restored = simulation.RestoreFurthestOnPath(trunk, branch != null ? Mathf.Min(shareUpTo, secondJumpAt - 1) : shareUpTo, out first, out extra);
            }
            if (restored) { (start, left, airtime) = ((float, bool, int))extra; }
            else
            {
                first = 0;
                // Every attempt runs up the same way: run once, and each attempt after starts from where it left the
                // character (see MovementSimulation.Begin).
                simulation.Begin(runUp, () =>
                {
                    simulation.Reset(Vector3.zero);
                    simulation.Run(MovementSimulation.StepsFor(MovementSimulation.MeasureRunUp), _ => MovementSimulation.Move(Vector3.forward, sprint));
                });
                if (!simulation.Grounded) { return float.NaN; }
                start = simulation.Position.z;
            }
            for (int i = first; i < steps; i++)
            {
                // Where this attempt leaves its path: kept for the next attempt of its search.
                if (i > 0 && (i == dashAt || (branch != null && i == secondJumpAt - 1))) { simulation.KeepOnPath(PathOf(i), i, (start, left, airtime)); }
                StepInputs inputs = MovementSimulation.Move(Vector3.forward, sprint);
                // Jump held from the first step; let go for a step before a second press, then held again.
                inputs.jump = secondJumpAt < 0 || i < secondJumpAt - 1 ? MovementSimulation.Held(i)
                    : i == secondJumpAt - 1 ? MovementSimulation.Held(-1) : MovementSimulation.Held(i - secondJumpAt);
                if (dashAt >= 0 && i >= dashAt) { inputs.dash = MovementSimulation.Held(i - dashAt); }
                simulation.Step(inputs);
                // The second press must be an air jump: pressed on the step the character lands, it's a jump from the
                // ground again (two ground jumps, measured as one double jump the air jumps' heights don't change).
                if (branch != null && i >= secondJumpAt && simulation.LastEvents.HasAny(MovementEvents.Jumped)) { return float.NaN; }
                if (!simulation.Grounded) { left = true; airtime++; }
                else if (left) { return simulation.Position.z - start; }
            }
            return float.NaN;
        }

        private float HighestReached(MovementSimulation simulation, StandardMovementMode mode, float upTo, int secondJumpAt)
        {
            float best = float.NaN;
            foreach (bool sprint in new[] { false, true })
            {
                foreach (float back in new[] { 0.2f, 0.8f, 1.6f })
                {
                    float low = 0f, high = upTo;
                    if (!Reaches(simulation, mode, MeasureHeightPrecision, back, sprint, secondJumpAt)) { continue; }
                    while (high - low > MeasureHeightPrecision)
                    {
                        float mid = (low + high) / 2f;
                        if (Reaches(simulation, mode, mid, back, sprint, secondJumpAt)) { low = mid; } else { high = mid; }
                    }
                    if (float.IsNaN(best) || low > best) { best = low; }
                }
            }
            return best;
        }

        /// <summary>Whether a jump at a block of the given height, from back metres before its face, ends standing on it.</summary>
        private bool Reaches(MovementSimulation simulation, StandardMovementMode mode, float height, float back, bool sprint, int secondJumpAt)
        {
            simulation.ClearObstacles();
            simulation.Reset(Vector3.zero, mode);
            float face = simulation.Motor.Body.FrontExtent + back;
            simulation.Box(new Vector3(0f, height / 2f, face + 10f), new Vector3(20f, height, 20f));
            bool airborne = false;
            // Hanging from the top's edge, Jump is let go of for a step and pressed again, to climb up.
            int climbPressAt = -1;
            for (int i = 0; i < MovementSimulation.StepsFor(MovementSimulation.MeasureTimeout); i++)
            {
                StepInputs inputs = MovementSimulation.Move(Vector3.forward, sprint);
                inputs.jump = secondJumpAt < 0 || i < secondJumpAt - 1 ? MovementSimulation.Held(i)
                    : i == secondJumpAt - 1 ? MovementSimulation.Held(-1) : MovementSimulation.Held(i - secondJumpAt);
                if (climbPressAt < 0 && simulation.State.HasAny(CharacterState.LedgeHanging)) { climbPressAt = i + 1; }
                if (climbPressAt >= 0) { inputs.jump = MovementSimulation.Held(i - climbPressAt); }
                simulation.Step(inputs);
                if (!simulation.Grounded) { airborne = true; }
                bool busy = simulation.State.HasAny((CharacterState.LedgeHanging | CharacterState.LedgeClimbing));
                if (!simulation.Grounded || busy) { continue; }
                // Standing on the top past its face: reached. Back on the floor after leaving it: not.
                if (simulation.Position.y > height - 0.05f && simulation.Position.z > face) { simulation.ClearObstacles(); return true; }
                if (airborne) { simulation.ClearObstacles(); return false; }
            }
            simulation.ClearObstacles();
            return false;
        }

    }
}
