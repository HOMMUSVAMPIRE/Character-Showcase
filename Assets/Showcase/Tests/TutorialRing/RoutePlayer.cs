using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using UnityEngine;

namespace MeridianMotion.Showcase.Tests.TutorialRing
{
    /// <summary>
    /// Plays a level's route plan (RoutePlan) in the built scene, the level's own loop stepping its character (S15:
    /// docs/superpowers/specs/2026-11-28-played-route-level-checks-design.md, The route player). Each section starts
    /// standing on its checkpoint, the level's clock at 0, so a section plays the same however the route got there. Its
    /// steps are played in turn; a crossing's are played from one saved state (the character's, MMotionMotor.SaveState,
    /// and the level's moving parts', WorldStateSnapshot, at its clock's tick) as many times as its search needs:
    /// - each timed press is tried at every step either way of its nominal moment (its step's search, DefaultSearch if
    ///   unset), and the widest run of steps that got across is its
    ///   window; it's played at the window's middle, and holds if the window spans the reaction window
    ///   (MovementCapabilities.Window.ReactionTime: every press within it gets across);
    /// - each of the crossing's variants (a move that mustn't get across) is tried at every step of its own search, and
    ///   must never get across.
    /// The section as played is recorded (its input frames, the feet every CheckEvery and a keyframe every KeyframeEvery)
    /// for SavedRoute, and a section whose plan, tuning and check (CheckFingerprint) are unchanged is replayed from it,
    /// checked against its feet, instead of searched again.
    /// </summary>
    public sealed class RoutePlayer
    {
        /// <summary>
        /// What a saved section's verdicts hold for besides its plan and the tuning: this check's own version and settings.
        /// A change to how it searches or judges (bump Version) searches every section again.
        /// </summary>
        public static string CheckFingerprint => $"{Version}:{MovementCapabilities.Window.ReactionTime}:{DefaultSearch}:{KickAfter}:{KickReach}:{KickAlongNearTop}:{KickOver}:{NearTarget}";
        private const int Version = 5;

        /// <summary>How far either way (s) a timed press is searched when its step doesn't say.</summary>
        public const float DefaultSearch = 0.5f;
        /// <summary>How often (s) the played route's replay keeps a keyframe (its state), for watching it as a game replay snapping to them.</summary>
        public const float KeyframeEvery = RollBack;
        /// <summary>How often (s) the played route notes the feet, which a replay of it is checked against.</summary>
        public const float CheckEvery = 1f;
        /// <summary>How far back (s) a replay that's gone off its keyframes is rolled back to be played again from its plan.</summary>
        public const float RollBack = 3f;
        /// <summary>How near (m) a replay must stay to its keyframes' feet.</summary>
        public const float ReplayTolerance = 0.005f;
        /// <summary>Within how far (m) of a step's to it no longer steers.</summary>
        private const float NearTarget = 0.05f;
        /// <summary>
        /// How far below the top of the wall a shaft's kicks start heading for it (m, from kickTop): a kick's rise below
        /// where the hands can grab it, so the kick that gets there is already heading for it (in a long chimney too).
        /// </summary>
        private const float KickReach = 2.8f;
        /// <summary>How far along (against across, 1) a kick steers once the top's near (KickReach): still wall to wall, drifting toward the back.</summary>
        private const float KickAlongNearTop = 0.5f;
        /// <summary>How far below the top (m) the feet are when a kick heads straight for the back: the top within a vault's catch.</summary>
        private const float KickOver = 0.9f;
        /// <summary>How long (s) a kick waits on a wall slide before kicking off it: a player's reaction to the catch.</summary>
        private const float KickAfter = 0.12f;
        /// <summary>How long a shaft kick holds Jump (s).</summary>
        private const float KickHold = 0.2f;
        /// <summary>How long (s) the feet must stay put for a step's untilStopped (a crate pushed against a wall, say),</summary>
        private const float StoppedFor = 0.2f;
        /// <summary>and how little (m) they may move in a step and still be put.</summary>
        private const float StillWithin = 0.005f;
        /// <summary>How long (steps) a section's character stands on its checkpoint before the section starts.</summary>
        private const int SettleSteps = 20;

        private readonly MMotionMotor motor;
        private readonly Driver driver;
        private Transform frame;
        private float frameYaw;
        private long clockOffset;
        private static readonly Dictionary<string, CharacterState> States = new();
        private static readonly Dictionary<string, MovementEvents> Events = new();

        // What's played as the route: its frames (and the buttons going down in them), its keyframes, its steps' starts.
        private bool recording;
        private readonly List<CharacterInputFrame> frames = new();
        private readonly List<Replay.Keyframe> keyframes = new();
        private readonly List<SavedPress> presses = new();
        private SavedSection played;
        private InputButtons lastHeld;
        // Buttons still held from a press in a step that's ended (a jump held on through the next step), and for how many steps.
        private Dictionary<InputButtons, int> carried = new();
        private StepRun current;
        private string currentCrossing = "";

        /// <summary>The last section's repair: the frame its replay went off its saved route at, and the step it was played on from (-1 if it wasn't).</summary>
        public int WentOffAt { get; private set; } = -1;
        public int RepairedFrom { get; private set; } = -1;

        public RoutePlayer(MMotionCharacter character)
        {
            motor = character.GetComponent<MMotionMotor>();
            driver = character.gameObject.AddComponent<Driver>();
            Driver.Players[driver] = this;
            character.InputSource = driver;
        }

        /// <summary>
        /// Gives the character's input frames: the step being played's, a replay's, or idle. It holds nothing of its own:
        /// as the input source on the character, it's saved and restored with the character's state (MMotionMotor.SaveState,
        /// StateSerializer), which would roll the route player's own record back with it. So its player is in a static
        /// table (several characters play at once, each with its own).
        /// </summary>
        private sealed class Driver : CharacterInputSource
        {
            public static readonly Dictionary<Driver, RoutePlayer> Players = new();

            public override CharacterInputFrame FrameFor(uint tick, MMotionMotor character)
            {
                if (!Players.TryGetValue(this, out RoutePlayer player)) { return new CharacterInputFrame { tick = tick }; }
                IReadOnlyList<CharacterInputFrame> replaying = player.replaying;
                CharacterInputFrame frame;
                // The scene going (the test over) takes the section's frame with it: idle until the character goes too.
                if (player.frame == null) { return new CharacterInputFrame { tick = tick }; }
                if (replaying != null) { frame = player.replayed < replaying.Count ? replaying[player.replayed++] : new CharacterInputFrame { lookYaw = player.frameYaw }; }
                else { frame = player.current != null ? player.Frame(player.current) : new CharacterInputFrame { lookYaw = player.frameYaw }; }
                frame.tick = tick;
                player.Record(frame);
                return frame;
            }
        }

        /// <summary>A step being played: how far it's got, and its press.</summary>
        private sealed class StepRun
        {
            public StepRun Clone() => (StepRun)MemberwiseClone();
            public RouteStep step;
            public RouteVariant variant;
            // The step (count) its press is made at, when searched; int.MinValue: at its own moment (trigger).
            public int fixedPress = int.MinValue;
            public int count, trigger = -1, onSeen = -1, pressedAt = -1, respawns;
            public bool done, failed;
            public string why = "";
            // Kicks up a shaft.
            public int side = -1, slideSince = -1, lastKick = -1, kicks;
            public bool reaching;
            // How many steps the feet have stayed put (untilStopped), and where they were.
            public int still;
            public Vector3 lastFeet;
            public bool Dropped => variant != null && variant.noPress.Contains(step.press);
        }

        // A replay being played (its frames, and how many have been given).
        private IReadOnlyList<CharacterInputFrame> replaying;
        private int replayed;

        // Whether the section being played goes by the level's clock (its moving platforms: RouteSection.usesClock). Only
        // such a section sets it (and only one plays at a time): the rest leave it be, so they can play side by side.
        private bool ownsClock;

        private long Now => ownsClock ? LevelClock.UnityTick + clockOffset : LevelClock.Tick;

        /// <summary>Whether a level part is the section's own (under its frame): the only parts it saves, restores and keyframes.</summary>
        private bool Mine(MonoBehaviour part) => frame != null && part != null && part.transform.IsChildOf(frame);

        /// <summary>Makes the level's clock read tick now (and one more each step after).</summary>
        private void SetTick(long tick)
        {
            if (!ownsClock) { return; }
            clockOffset = tick - LevelClock.UnityTick;
            LevelClock.TickSource = () => LevelClock.UnityTick + clockOffset;
        }

        /// <summary>Stops driving the character, and puts the level's clock back as it was.</summary>
        public void Stop()
        {
            current = null;
            recording = false;
            replaying = null;
            if (driver != null) { driver.enabled = false; }
            if (driver != null) { Driver.Players.Remove(driver); }
            if (ownsClock) { ReleaseClock(); }
        }

        /// <summary>Forgets every route player's character (a test's teardown: one that failed before Stop leaves its entry).</summary>
        public static void ForgetAll() => Driver.Players.Clear();

        /// <summary>Puts the level's clock back as it was.</summary>
        public static void ReleaseClock() => LevelClock.TickSource = null;

        private Vector3 Local => frame.InverseTransformPoint(motor.Feet);

        private CharacterState State => motor.lastStep != null ? motor.lastStep.state : CharacterState.None;

        private static int Steps(float seconds) => Mathf.RoundToInt(seconds / Time.fixedDeltaTime);

        private static CharacterState StateNamed(string name)
        {
            if (!States.TryGetValue(name, out CharacterState state))
            {
                FieldInfo field = typeof(CharacterState).GetField(name, BindingFlags.Public | BindingFlags.Static)
                    ?? throw new ArgumentException($"There's no character state '{name}' (a route plan's step names it).");
                States[name] = state = (CharacterState)field.GetValue(null);
            }
            return state;
        }

        private static MovementEvents EventNamed(string name)
        {
            if (!Events.TryGetValue(name, out MovementEvents events))
            {
                FieldInfo field = typeof(MovementEvents).GetField(name, BindingFlags.Public | BindingFlags.Static)
                    ?? throw new ArgumentException($"There's no movement event '{name}' (a route plan's step names it).");
                Events[name] = events = (MovementEvents)field.GetValue(null);
            }
            return events;
        }

        private static InputButtons Button(string name) => (InputButtons)Enum.Parse(typeof(InputButtons), name, true);

        // ---- One step's input ----

        private CharacterInputFrame Frame(StepRun r)
        {
            RouteStep step = r.step;
            Vector3 local = Local;
            CharacterState state = State;
            InputButtons held = 0;

            // When its press comes.
            if (step.HasPress && !step.kicks)
            {
                if (r.trigger < 0)
                {
                    if (!float.IsNaN(step.pressAt)) { if (local.z >= step.pressAt) { r.trigger = r.count; } }
                    else if (!string.IsNullOrEmpty(step.pressOn))
                    {
                        if (r.onSeen < 0 && state.HasAny(StateNamed(step.pressOn))) { r.onSeen = r.count; }
                        if (r.onSeen >= 0) { r.trigger = r.onSeen + Steps(float.IsNaN(step.pressAfter) ? 0f : step.pressAfter); }
                    }
                    else { r.trigger = Steps(float.IsNaN(step.pressAfter) ? 0f : step.pressAfter); }
                }
                int at = r.fixedPress != int.MinValue ? Mathf.Max(0, r.fixedPress) : r.trigger;
                if (!r.Dropped && r.pressedAt < 0 && at >= 0 && r.count >= at) { r.pressedAt = r.count; }
                if (r.pressedAt >= 0)
                {
                    int hold = step.pressHold < 0 ? int.MaxValue : Mathf.Max(1, Steps(step.pressHold));
                    if (r.count - r.pressedAt < hold) { held |= Button(step.press); }
                }
            }

            // Where it steers.
            Vector2 stick = Vector2.zero;
            if (step.kicks) { stick = Kick(r, local, state, ref held); }
            else if (!(step.idleUntilPress && r.pressedAt < 0))
            {
                float[] dir = r.variant != null && r.variant.dir.Length == 2 ? r.variant.dir : step.dir;
                if (dir.Length == 2) { stick = Vector2.ClampMagnitude(new Vector2(dir[0], dir[1]), 1f); }
                else if (step.to.Length == 2)
                {
                    var toward = new Vector2(step.to[0] - local.x, step.to[1] - local.z);
                    stick = toward.magnitude > NearTarget ? toward.normalized : Vector2.zero;
                }
            }

            if (step.sprint && !(r.variant != null && r.variant.noSprint)) { held |= InputButtons.Sprint; }
            foreach (string button in step.hold) { held |= Button(button); }
            foreach (InputButtons button in carried.Keys) { held |= button; }
            return new CharacterInputFrame { move = stick, lookYaw = frameYaw, held = held };
        }

        /// <summary>Kicking up a shaft: from the floor toward one wall, then off each wall slide toward the other, until the top's in reach.</summary>
        private Vector2 Kick(StepRun r, Vector3 local, CharacterState state, ref InputButtons held)
        {
            RouteStep step = r.step;
            if (!r.reaching && local.y >= step.kickTop - KickReach && !state.HasAny(CharacterState.Grounded)) { r.reaching = true; }
            int first = Steps(float.IsNaN(step.pressAfter) ? 0f : step.pressAfter);
            bool kick = false;
            if (r.kicks == 0 && r.count >= first) { kick = true; }
            else if (r.kicks > 0)
            {
                if (state.HasAny(CharacterState.WallSliding)) { if (r.slideSince < 0) { r.slideSince = r.count; } }
                else { r.slideSince = -1; }
                if (r.slideSince >= 0 && r.count - r.slideSince == Steps(KickAfter)) { kick = true; }
            }
            if (kick)
            {
                r.kicks++;
                r.lastKick = r.count;
                r.pressedAt = r.count;
                if (r.kicks > 1) { r.side = -r.side; }
            }
            if (r.lastKick >= 0 && r.count - r.lastKick < Steps(KickHold)) { held |= InputButtons.Jump; }
            // Near the top, each kick drifts toward the shaft's back, still from wall to wall so the slides go on; once the
            // feet are within a vault's catch of the top, straight at the back, onto it.
            if (local.y >= step.kickTop - KickOver && step.to.Length == 2)
            {
                return new Vector2(step.to[0] - local.x, step.to[1] - local.z).normalized;
            }
            return r.reaching ? new Vector2(r.side, KickAlongNearTop).normalized : new Vector2(r.side, 0.15f).normalized;
        }

        /// <summary>After a step of the game: whether the step's done or failed.</summary>
        private void Check(StepRun r)
        {
            r.count++;
            // A carried hold runs down a step at a time.
            if (carried.Count > 0)
            {
                foreach (InputButtons button in carried.Keys.ToList())
                {
                    if (--carried[button] <= 0) { carried.Remove(button); }
                }
            }
            RouteStep step = r.step;
            if (motor.levelPresence.respawns != r.respawns) { Fail(r, "respawned"); return; }
            Vector3 feetNow = motor.Feet;
            r.still = r.count > 1 && Vector3.Distance(feetNow, r.lastFeet) < StillWithin ? r.still + 1 : 0;
            r.lastFeet = feetNow;
            CharacterState state = State;
            Vector3 local = Local;
            bool pressMade = !step.HasPress || step.kicks || r.Dropped || r.pressedAt >= 0;
            bool onTheLip = state.HasAny(CharacterState.LedgeHanging | CharacterState.LedgeClimbing | CharacterState.Vaulting | CharacterState.SteppingUp);
            bool until = pressMade
                && (float.IsNaN(step.untilAlong) || local.z >= step.untilAlong)
                && (float.IsNaN(step.untilAbove) || local.y >= step.untilAbove)
                && (float.IsNaN(step.untilAcross) || local.x >= step.untilAcross)
                && (!step.untilStopped || (r.still >= Steps(StoppedFor) && r.count >= Steps(StoppedFor) + 1))
                && (float.IsNaN(step.untilBelow) || local.y <= step.untilBelow)
                && (float.IsNaN(step.untilNear) || step.to.Length != 2 || new Vector2(step.to[0] - local.x, step.to[1] - local.z).magnitude <= step.untilNear)
                && (float.IsNaN(step.untilSeconds) || r.count >= Steps(step.untilSeconds))
                && (float.IsNaN(step.untilAfterPress) || (r.pressedAt >= 0 && r.count - r.pressedAt >= Mathf.Max(1, Steps(step.untilAfterPress))))
                && (string.IsNullOrEmpty(step.untilState) || state.HasAny(StateNamed(step.untilState)))
                && (string.IsNullOrEmpty(step.untilNotState) || !state.HasAny(StateNamed(step.untilNotState)))
                && (string.IsNullOrEmpty(step.untilEvent) || (motor.lastStep != null && motor.lastStep.events.HasAny(EventNamed(step.untilEvent))))
                && (!step.untilGrounded || (state.HasAny(CharacterState.Grounded) && !onTheLip));
            if (until)
            {
                r.done = true;
                // A press held past the step's end carries on into the next.
                if (step.HasPress && !step.kicks && r.pressedAt >= 0 && step.pressHold > 0)
                {
                    int left = Steps(step.pressHold) - (r.count - r.pressedAt);
                    if (left > 0) { carried[Button(step.press)] = left; }
                }
                return;
            }
            if (r.count >= Steps(step.max))
            {
                Fail(r, pressMade ? "timed out" : "its press never came");
            }
        }

        private void Fail(StepRun r, string why)
        {
            Vector3 local = Local;
            r.failed = true;
            r.why = $"'{r.step.name}' {why} after {r.count * Time.fixedDeltaTime:0.00} s, at along {local.z:0.00}, across {local.x:0.00}, up {local.y:0.00} ({State})";
        }

        /// <summary>A trace of every step of the game played (MERIDIAN_MOTION_ROUTE_TRACE=1), to Logs/RouteChecks/trace.txt.</summary>
        private static readonly bool Tracing = Environment.GetEnvironmentVariable("MERIDIAN_MOTION_ROUTE_TRACE") == "1";
        private static System.Text.StringBuilder trace;

        public static void WriteTrace()
        {
            if (trace == null) { return; }
            string logs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "RouteChecks"));
            Directory.CreateDirectory(logs);
            File.WriteAllText(Path.Combine(logs, "trace.txt"), trace.ToString());
        }

        private IEnumerator Run(StepRun r, Func<StepRun, bool> stopAt = null)
        {
            if (Tracing)
            {
                // With the crates near it, in the section's frame: a crate's where the route expects it, or isn't.
                string crates = string.Join(", ", UnityEngine.Object.FindObjectsByType<PushableBlock>()
                    .Select(c => frame.InverseTransformPoint(c.transform.position))
                    .Where(c => Mathf.Abs(c.z - Local.z) < 30f && Mathf.Abs(c.x) < 10f)
                    .Select(c => $"({c.x:0.00}, {c.y:0.00}, {c.z:0.00})"));
                (trace ??= new System.Text.StringBuilder()).AppendLine($"-- {r.step.name} (fixed press {r.fixedPress}, variant {r.variant?.move}) crates {crates}");
            }
            r.respawns = motor.levelPresence.respawns;
            if (recording && played != null) { played.stepStarts.Add(frames.Count); }
            current = r;
            KeepKeyframe();
            if (stopAt != null && stopAt(r)) { current = null; yield break; }
            while (!r.done && !r.failed)
            {
                yield return new WaitForFixedUpdate();
                Check(r);
                KeepKeyframe();
                if (stopAt != null && !r.done && !r.failed && stopAt(r)) { current = null; yield break; }
                if (Tracing)
                {
                    Vector3 l = Local;
                    trace.AppendLine($"{r.count,4} along {l.z,7:0.00} across {l.x,6:0.00} up {l.y,6:0.00} v {(motor.lastStep != null ? motor.lastStep.finalVelocity.magnitude : 0f),5:0.00} " +
                                     $"pressed {r.pressedAt,3} {State}{(r.done ? " DONE" : r.failed ? " FAILED " + r.why : "")}");
                }
            }
            current = null;
        }

        // ---- Recording ----

        // Whether a recorded frame's presses are noted (not while a repair replays what's already noted).
        private bool recordingPresses = true;

        private void Record(CharacterInputFrame frame)
        {
            if (!recording) { return; }
            if (!recordingPresses) { lastHeld = frame.held; frames.Add(frame); return; }
            InputButtons down = frame.held & ~lastHeld & ~InputButtons.Sprint;
            foreach (InputButtons button in new[] { InputButtons.Jump, InputButtons.Dash, InputButtons.Crouch, InputButtons.Roll, InputButtons.Interact })
            {
                if ((down & button) == 0) { continue; }
                presses.Add(new SavedPress
                {
                    button = button.ToString(), step = current != null ? current.step.name : "", crossing = currentCrossing,
                    frame = frames.Count, seconds = frames.Count * Time.fixedDeltaTime, along = Local.z,
                });
            }
            lastHeld = frame.held;
            frames.Add(frame);
        }

        /// <summary>
        /// Between steps, while recording: the feet every CheckEvery, which a replay is checked against, and a keyframe
        /// every KeyframeEvery (the state after frames.Count steps, the level's clock at the last one's tick).
        /// </summary>
        private void KeepKeyframe()
        {
            if (!recording) { return; }
            if (frames.Count % Steps(CheckEvery) == 0 && (checks.Count == 0 || checks[^1] != frames.Count))
            {
                checks.Add(frames.Count);
                Vector3 feet = motor.Feet;
                keyFeet.AddRange(new[] { feet.x, feet.y, feet.z });
            }
            if (frames.Count % Steps(KeyframeEvery) == 0 && (keyframes.Count == 0 || keyframes[^1].Frame != frames.Count))
            {
                var keyframe = new Replay.Keyframe
                {
                    Frame = frames.Count,
                    LevelTick = Now,
                    Character = StateSerializer.WriteCharacter(motor),
                    World = StateSerializer.WriteWorld(Mine, motor),
                };
                keyframes.Add(keyframe);
                if (keyframes.Count == 1 && played != null) { played.worldParts = WorldParts(); }
                if (Tracing)
                {
                    // Read straight back (the same state, so nothing changes if it reads): a keyframe that can't be read is found here.
                    try { StateSerializer.ReadCharacter(motor, keyframe.Character); }
                    catch (Exception e) { (trace ??= new System.Text.StringBuilder()).AppendLine($"!! keyframe at {frames.Count} ({State}) can't be read: {e.Message}"); }
                }
            }
        }

        // ---- Saved states, for the searches ----

        private sealed class Saved
        {
            public MovementStateSnapshot character;
            public WorldStateSnapshot world;
            public long tick;
            public int frames, keyframes, checks, keyFeet, presses, stepStarts;
            public InputButtons lastHeld;
            public Dictionary<InputButtons, int> carried;
        }

        private Saved Save() => new()
        {
            character = motor.SaveState(), world = WorldStateSnapshot.Save(Mine), tick = Now,
            frames = frames.Count, keyframes = keyframes.Count, checks = checks.Count, keyFeet = keyFeet.Count, presses = presses.Count, stepStarts = played != null ? played.stepStarts.Count : 0,
            lastHeld = lastHeld, carried = new Dictionary<InputButtons, int>(carried),
        };

        private void Restore(Saved saved)
        {
            motor.RestoreState(saved.character);
            saved.world.Restore();
            SetTick(saved.tick);
            frames.RemoveRange(saved.frames, frames.Count - saved.frames);
            keyframes.RemoveRange(saved.keyframes, keyframes.Count - saved.keyframes);
            checks.RemoveRange(saved.checks, checks.Count - saved.checks);
            keyFeet.RemoveRange(saved.keyFeet, keyFeet.Count - saved.keyFeet);
            presses.RemoveRange(saved.presses, presses.Count - saved.presses);
            if (played != null) { played.stepStarts.RemoveRange(saved.stepStarts, played.stepStarts.Count - saved.stepStarts); }
            lastHeld = saved.lastHeld;
            carried = new Dictionary<InputButtons, int>(saved.carried);
        }

        // ---- A section ----

        /// <summary>
        /// Plays a section: replaying its saved route (old) if its plan's hash and the tuning are unchanged and it still
        /// plays as it did, else from its plan with its crossings searched (from where a replay went off its keyframes, a
        /// RollBack before it). Gives what was played.
        /// </summary>
        public IEnumerator PlaySection(string scene, RouteSection section, SavedSection old, string tuning, bool searchAll, Action<SavedSection> result,
            SavedSection follows = null)
        {
            frame = FindFrame(section.frame);
            ownsClock = section.usesClock;
            frameYaw = Mathf.Atan2(frame.forward.x, frame.forward.z) * Mathf.Rad2Deg;
            Checkpoint start = Checkpoint.Find(section.checkpoint)
                ?? throw new InvalidDataException($"The scene has no checkpoint '{section.checkpoint}' (the route plan's section starts there).");
            played = new SavedSection { id = section.id, eighth = section.eighth, line = section.line, hash = section.hash, tuning = tuning, check = CheckFingerprint, stepLength = Time.fixedDeltaTime };
            frames.Clear(); keyframes.Clear(); checks.Clear(); keyFeet.Clear(); presses.Clear(); carried.Clear();
            lastHeld = 0;
            currentCrossing = "";

            int from = 0;
            WentOffAt = RepairedFrom = -1;
            bool reuse = !searchAll && old != null && old.hash == section.hash && old.tuning == tuning && old.check == CheckFingerprint && string.IsNullOrEmpty(old.failed)
                && File.Exists(SavedRoute.ReplayPath(scene, section.id));
            if (reuse)
            {
                Replay replay = LoadReplay(SavedRoute.ReplayPath(scene, section.id));
                int wentOff = -1;
                yield return PlayBack(replay, old, f => wentOff = f);
                if (wentOff < 0)
                {
                    old.frames = replay.Frames.Count;
                    result(old);
                    yield break;
                }
                // Gone off: back RollBack before it, to the start of the step under way there (its crossing's first), and from the plan on.
                from = StepAt(section, old, Mathf.Max(0, wentOff - Steps(RollBack)));
                WentOffAt = wentOff;
                RepairedFrom = from;
                played.crossings.AddRange(old.crossings.Where(c => FirstStep(section, c.name) < from));
                yield return ReplayTo(replay, old, old.stepStarts[from]);
                played.stepStarts.AddRange(old.stepStarts.Take(from));
            }
            else if (follows != null && section.follows > 0 && follows.stepStarts.Count > section.follows && string.IsNullOrEmpty(follows.failed)
                     && follows.check == CheckFingerprint && follows.tuning == tuning
                     && File.Exists(SavedRoute.ReplayPath(scene, follows.id)))
            {
                // Starting as another section played (a mastery line, its stretch's main route up to its last ledge):
                // its saved route replayed up to there, then this one's own steps.
                from = section.follows;
                yield return ReplayTo(LoadReplay(SavedRoute.ReplayPath(scene, follows.id)), follows, follows.stepStarts[from]);
                played.stepStarts.AddRange(follows.stepStarts.Take(from));
            }
            else
            {
                replaying = null;
                motor.Respawn(start.Feet, start.Facing);
                for (int i = 0; i < SettleSteps; i++) { yield return new WaitForFixedUpdate(); }
                SetTick(0);
            }

            recording = true;
            for (int i = from; i < section.steps.Length;)
            {
                RouteStep step = section.steps[i];
                if (string.IsNullOrEmpty(step.crossing))
                {
                    var r = new StepRun { step = step };
                    yield return Run(r);
                    if (r.failed) { played.failed = r.why; break; }
                    i++;
                    continue;
                }
                int end = i;
                while (end < section.steps.Length && section.steps[end].crossing == step.crossing) { end++; }
                RouteCrossing crossing = section.Crossing(step.crossing);
                SavedCrossing verdict = null;
                yield return PlayCrossing(section.steps.Skip(i).Take(end - i).ToList(), crossing, v => verdict = v);
                played.crossings.Add(verdict);
                if (!string.IsNullOrEmpty(verdict.note) && !verdict.passed && verdict.note.StartsWith("couldn't")) { played.failed = verdict.note; break; }
                i = end;
            }
            recording = false;
            current = null;
            played.frames = frames.Count;
            played.seconds = frames.Count * Time.fixedDeltaTime;
            Vector3 feet = motor.Feet;
            played.end = new[] { feet.x, feet.y, feet.z };
            played.keyframes.AddRange(checks);
            played.keyFeet.AddRange(keyFeet);
            played.presses.AddRange(presses);
            SaveReplay(scene, section.id, motor.TuningFingerprint());
            result(played);
        }

        // The frames the feet were noted at, and the feet then (x, y, z each), for checking a replay against them.
        private readonly List<int> checks = new();
        private readonly List<float> keyFeet = new();

        private void SaveReplay(string scene, string section, ulong tuning)
        {
            var recordingOut = new InputRecording(Mathf.Max(1, frames.Count), Time.fixedDeltaTime, tuning);
            foreach (CharacterInputFrame f in frames) { recordingOut.Add(f); }
            var replay = new Replay { Scene = scene, Recorded = DateTime.Now, Build = Replay.ThisBuild, Frames = recordingOut };
            replay.Keyframes.AddRange(keyframes);
            string path = SavedRoute.ReplayPath(scene, section);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            replay.Save(path);  // Compressed, as every saved replay is.
        }

        /// <summary>A saved route's replay.</summary>
        public static Replay LoadReplay(string path) => MeridianMotion.Characters.Replay.Load(path);

        private static int FirstStep(RouteSection section, string crossing) => Array.FindIndex(section.steps, s => s.crossing == crossing);

        /// <summary>The step under way at frame (by the saved steps' starts), or its crossing's first if it's one of a crossing's.</summary>
        private static int StepAt(RouteSection section, SavedSection old, int frameAt)
        {
            int step = 0;
            for (int i = 0; i < old.stepStarts.Count && i < section.steps.Length; i++) { if (old.stepStarts[i] <= frameAt) { step = i; } }
            string crossing = section.steps[step].crossing;
            if (!string.IsNullOrEmpty(crossing)) { step = FirstStep(section, crossing); }
            return step;
        }

        /// <summary>The level's moving parts (WorldStateSnapshot.MovingParts), each by its path as StableId hashes it.</summary>
        private static List<string> WorldParts() => WorldStateSnapshot.MovingParts().Select(p => PathOf(p.transform)).ToList();

        private static string PathOf(Transform t)
        {
            int before = 0;
            if (t.parent != null) { for (int i = 0; i < t.GetSiblingIndex(); i++) { if (t.parent.GetChild(i).name == t.name) { before++; } } }
            else { foreach (GameObject root in t.gameObject.scene.GetRootGameObjects()) { if (root.transform == t) { break; } if (root.name == t.name) { before++; } } }
            return (t.parent != null ? PathOf(t.parent) : t.gameObject.scene.name) + $"/{t.name}#{before}";
        }

        private SavedSection replayingSection;

        private void RestoreKeyframe(Replay.Keyframe k)
        {
            try
            {
                if (k.World != null && k.World.Length > 0) { StateSerializer.ReadWorld(k.World, motor); }
            }
            catch (InvalidDataException e) when (replayingSection != null)
            {
                List<string> now = WorldParts();
                throw new InvalidDataException($"{replayingSection.id}: {e.Message} Moving parts saved and not here now: {string.Join(", ", replayingSection.worldParts.Except(now))}; " +
                                               $"here and not saved: {string.Join(", ", now.Except(replayingSection.worldParts))}.", e);
            }
            StateSerializer.ReadCharacter(motor, k.Character);
            SetTick(k.LevelTick);
        }

        /// <summary>Replays a saved section from its first keyframe, checking the feet at each; went off: the first frame it didn't match at (-1 if it never did).</summary>
        private IEnumerator PlayBack(Replay replay, SavedSection old, Action<int> wentOff)
        {
            replayingSection = old;
            RestoreKeyframe(replay.Keyframes[0]);
            var all = new List<CharacterInputFrame>();
            for (int i = 0; i < replay.Frames.Count; i++) { all.Add(replay.Frames[i]); }
            replaying = all;
            replayed = 0;
            int k = 0;
            int off = -1;
            while (replayed < all.Count)
            {
                while (k < old.keyframes.Count && old.keyframes[k] < replayed) { k++; }
                if (k < old.keyframes.Count && old.keyframes[k] == replayed && !MatchesFeet(old, k)) { off = replayed; break; }
                yield return new WaitForFixedUpdate();
            }
            if (off < 0 && old.end.Length == 3 && Vector3.Distance(motor.Feet, new Vector3(old.end[0], old.end[1], old.end[2])) > ReplayTolerance) { off = all.Count; }
            replaying = null;
            wentOff(off);
        }

        /// <summary>Replays a saved section from its last keyframe at or before frameAt up to frameAt, recording it as the route's.</summary>
        private IEnumerator ReplayTo(Replay replay, SavedSection old, int frameAt)
        {
            Replay.Keyframe from = replay.Keyframes.Last(k => k.Frame <= frameAt);
            RestoreKeyframe(from);
            // The route recorded so far: the saved frames and keyframes before it.
            for (int i = 0; i < from.Frame; i++) { frames.Add(replay.Frames[i]); }
            foreach (Replay.Keyframe k in replay.Keyframes.Where(k => k.Frame < from.Frame)) { keyframes.Add(k); }
            for (int i = 0; i < old.keyframes.Count && old.keyframes[i] < from.Frame; i++)
            {
                checks.Add(old.keyframes[i]);
                keyFeet.AddRange(old.keyFeet.Skip(3 * i).Take(3));
            }
            // The saved presses up to there, named by their steps (replayed, there's no step under way to name them by).
            presses.AddRange(old.presses.Where(p => p.frame < frameAt));
            if (played != null && played.worldParts.Count == 0) { played.worldParts = new List<string>(old.worldParts); }
            recordingPresses = false;
            lastHeld = from.Frame > 0 ? replay.Frames[from.Frame - 1].held : 0;
            var rest = new List<CharacterInputFrame>();
            for (int i = from.Frame; i < frameAt; i++) { rest.Add(replay.Frames[i]); }
            recording = true;
            KeepKeyframe();
            replaying = rest;
            replayed = 0;
            while (replayed < rest.Count) { yield return new WaitForFixedUpdate(); KeepKeyframe(); }
            replaying = null;
            recordingPresses = true;
        }

        private bool MatchesFeet(SavedSection old, int k)
        {
            if (old.keyFeet.Count < 3 * (k + 1)) { return true; }
            var feet = new Vector3(old.keyFeet[3 * k], old.keyFeet[3 * k + 1], old.keyFeet[3 * k + 2]);
            return Vector3.Distance(motor.Feet, feet) <= ReplayTolerance;
        }

        private static Transform FindFrame(string path)
        {
            string[] names = path.Split('/');
            foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>())
            {
                if (t.name != names[^1]) { continue; }
                Transform up = t.parent;
                bool matches = true;
                for (int i = names.Length - 2; i >= 0 && matches; i--, up = up != null ? up.parent : null)
                {
                    matches = up != null && up.name == names[i];
                }
                if (matches) { return t; }
            }
            throw new InvalidDataException($"The scene has no '{path}' (the route plan's section is laid out in it): build the level again.");
        }

        // ---- A crossing ----

        /// <summary>Plays a run of steps from a saved state: whether they all got there (and why not), and each step's press moment.</summary>
        /// <summary>A crossing's state partway into one of its steps (step), its run so far (run): where a search's tries start.</summary>
        private sealed class Midway
        {
            public Saved state;
            public StepRun run;
            public int step;
        }

        /// <summary>
        /// Plays a run of steps from a saved state (from: the crossing's start; or resume, partway into one of its
        /// steps): whether they all got there (and why not), and each step's press moment. With capture (a step, and how
        /// far into it), stops there instead, giving the state (captured) for later tries to resume from.
        /// </summary>
        private IEnumerator Try(Saved from, IList<RouteStep> steps, Dictionary<int, int> fixedPresses, RouteVariant variant, bool record,
            Action<bool, string, int[]> result, Midway resume = null, (int step, int count)? capture = null, Action<Midway> captured = null)
        {
            Restore(resume != null ? resume.state : from);
            bool wasRecording = recording;
            recording = record;
            var triggers = Enumerable.Repeat(-1, steps.Count).ToArray();
            for (int i = resume != null ? resume.step : 0; i < steps.Count; i++)
            {
                StepRun r = resume != null && i == resume.step ? resume.run.Clone() : new StepRun { step = steps[i], variant = variant };
                r.fixedPress = fixedPresses != null && fixedPresses.TryGetValue(i, out int at) ? at : int.MinValue;
                Func<StepRun, bool> stop = null;
                bool stopped = false;
                if (capture != null && capture.Value.step == i)
                {
                    int index = i;
                    stop = run =>
                    {
                        if (run.count < capture.Value.count) { return false; }
                        captured(new Midway { state = Save(), run = run.Clone(), step = index });
                        return stopped = true;
                    };
                }
                yield return Run(r, stop);
                triggers[i] = r.trigger;
                if (stopped)
                {
                    recording = wasRecording;
                    result(true, "", triggers);
                    yield break;
                }
                if (r.failed)
                {
                    recording = wasRecording;
                    result(false, r.why, triggers);
                    yield break;
                }
            }
            recording = wasRecording;
            result(true, "", triggers);
        }

        /// <summary>
        /// The state just before a press could first be made in a search (step p, earliest steps into it), the presses
        /// before it at chosen and its own held back, for the search's tries to resume from rather than replaying the
        /// crossing from its start. Null if the run never got there.
        /// </summary>
        private IEnumerator CaptureMidway(Saved from, IList<RouteStep> steps, Dictionary<int, int> chosen, RouteVariant variant, int p, int earliest,
            Action<Midway> result)
        {
            Midway got = null;
            var held = new Dictionary<int, int>(chosen ?? new Dictionary<int, int>()) { [p] = int.MaxValue };
            yield return Try(from, steps, held, variant, false, (_, _, _) => { }, capture: (p, earliest), captured: m => got = m);
            result(got);
        }

        /// <summary>
        /// A crossing: each timed press's window searched in turn (the ones before it at their window's middle, the ones
        /// after at their own moment), each variant tried at every step of its search, then the crossing played at the
        /// windows' middles as the route's.
        /// </summary>
        private IEnumerator PlayCrossing(List<RouteStep> steps, RouteCrossing crossing, Action<SavedCrossing> result)
        {
            var verdict = new SavedCrossing { name = crossing != null ? crossing.name : steps[0].crossing, intended = crossing?.intended ?? "" };
            currentCrossing = verdict.name;
            Saved from = Save();
            var chosen = new Dictionary<int, int>();
            bool passed = true;
            var notes = new List<string>();
            int half = Mathf.RoundToInt(MovementCapabilities.Window.ReactionTime / 2f / Time.fixedDeltaTime);

            // With more than one timed press, a second pass searches each again with the others at their windows' middles.
            int timedPresses = steps.Count(s => s.timed);
            var order = new List<int>();
            for (int pass = 0; pass < (timedPresses > 1 ? 2 : 1); pass++) { for (int i = 0; i < steps.Count; i++) { if (steps[i].timed) { order.Add(i); } } }
            var windows = new Dictionary<int, SavedWindow>();
            var nominals = new Dictionary<int, int>();
            foreach (int p in order)
            {
                // Its moment as played with the presses before it at theirs.
                bool ok = false; string why = ""; int[] triggers = null;
                yield return Try(from, steps, chosen, null, false, (o, w, t) => (ok, why, triggers) = (o, w, t));
                // A press made early can end its step before its own moment comes: then the last pass's moment stands.
                int nominal = triggers[p] >= 0 ? triggers[p] : nominals.TryGetValue(p, out int before) ? before : -1;
                if (nominal >= 0) { nominals[p] = nominal; }
                if (nominal < 0)
                {
                    passed = false;
                    notes.Add($"couldn't make '{steps[p].name}': {why}");
                    break;
                }
                int search = Steps(float.IsNaN(steps[p].search) ? DefaultSearch : steps[p].search);
                // None before the step starts (a press can't come sooner), or each would be the same press at its first
                // step again.
                int lowest = Mathf.Max(-search, -nominal), highest = search;
                // The tries start just before the earliest press searched, not at the crossing's start.
                Midway midway = null;
                yield return CaptureMidway(from, steps, chosen, null, p, nominal + lowest, m => midway = m);
                var got = new SortedDictionary<int, bool>();
                string atMoment = "";
                IEnumerator Test(int k)
                {
                    if (got.ContainsKey(k)) { yield break; }
                    var fixedHere = new Dictionary<int, int>(chosen) { [p] = nominal + k };
                    bool across = false;
                    string whyNot = "";
                    yield return Try(from, steps, fixedHere, null, false, (o, w, _) => (across, whyNot) = (o, w), midway);
                    got[k] = across;
                    if (k == 0) { atMoment = whyNot; }
                }
                IEnumerator FullScan()
                {
                    for (int k = lowest; k <= highest; k++) { yield return Test(k); }
                }
                // A press that gets across: its moment first, then outward a few steps at a time; every step if none does
                // (a window narrower than those steps).
                int? found = null;
                for (int d = 0; found == null && (-d >= lowest || d <= highest); d += 3)
                {
                    foreach (int k in d == 0 ? new[] { 0 } : new[] { -d, d })
                    {
                        if (k < lowest || k > highest || found != null) { continue; }
                        yield return Test(k);
                        if (got[k]) { found = k; }
                    }
                }
                if (found == null) { yield return FullScan(); }
                int bestFirst = 0, bestLast = -1;
                if (found != null)
                {
                    // Its window's edges, by halving (a window is a run of presses that all get across): the earliest
                    // press that does, and the latest.
                    int lo = lowest, hi = found.Value;
                    yield return Test(lo);
                    if (!got[lo])
                    {
                        while (hi - lo > 1) { int mid = (lo + hi) / 2; yield return Test(mid); if (got[mid]) { hi = mid; } else { lo = mid; } }
                        bestFirst = hi;
                    }
                    else { bestFirst = lo; }
                    lo = found.Value; hi = highest;
                    yield return Test(hi);
                    if (!got[hi])
                    {
                        while (hi - lo > 1) { int mid = (lo + hi) / 2; yield return Test(mid); if (got[mid]) { lo = mid; } else { hi = mid; } }
                        bestLast = lo;
                    }
                    else { bestLast = hi; }
                    // Every press of the reaction window round its middle tried too: if one doesn't get across, the
                    // presses aren't one run after all, and every step is tried.
                    int middle = (bestFirst + bestLast) / 2;
                    bool whole = bestLast - bestFirst >= 2 * half;
                    if (whole)
                    {
                        for (int k = Mathf.Max(lowest, middle - half); k <= Mathf.Min(highest, middle + half); k++) { yield return Test(k); }
                        whole = Enumerable.Range(middle - half, 2 * half + 1).All(k => k < lowest || k > highest || got[k]);
                    }
                    if (!whole) { yield return FullScan(); }
                }
                if (got.Count == highest - lowest + 1)
                {
                    // Every step tried: the widest run of steps that got across.
                    bestFirst = 0; bestLast = -1;
                    int runFirst = 0;
                    int? previous = null;
                    foreach ((int k, bool across) in got)
                    {
                        if (!across) { previous = null; continue; }
                        if (previous == null || k != previous + 1) { runFirst = k; }
                        previous = k;
                        if (k - runFirst > bestLast - bestFirst) { (bestFirst, bestLast) = (runFirst, k); }
                    }
                }
                var window = new SavedWindow { step = steps[p].name, button = steps[p].press, tried = got.Count };
                if (bestLast < bestFirst)
                {
                    // None got across with the others where they are: the next pass tries it again, the others searched.
                    window.first = 0;
                    window.last = -1;
                    window.note = $"at any step within {search * Time.fixedDeltaTime:0.00} s of its moment ({why})";
                    windows[p] = window;
                    continue;
                }
                window.first = bestFirst;
                window.last = bestLast;
                window.played = (bestFirst + bestLast) / 2;
                window.seconds = (bestLast - bestFirst + 1) * Time.fixedDeltaTime;
                window.wide = bestLast - bestFirst >= 2 * half;
                // A window running into the search's end is at least that wide (reaching further is no matter).
                if (!window.wide) { window.note = atMoment; }
                // Its moment, from where its window's middle is (the next pass measures from there).
                chosen[p] = nominal + window.played;
                windows[p] = window;
            }
            foreach ((int p, SavedWindow window) in windows.OrderBy(w => w.Key))
            {
                verdict.windows.Add(window);
                if (window.last < window.first)
                {
                    passed = false;
                    notes.Add($"couldn't get across with '{window.step}' {window.note}");
                    continue;
                }
                if (!window.wide)
                {
                    passed = false;
                    notes.Add($"'{window.step}' gets across only {window.seconds:0.00} s of presses (steps {window.first} to {window.last} from its moment): under the reaction window" +
                              (window.note.Length > 0 ? $" (at its moment: {window.note})" : ""));
                }
            }

            // The moves that mustn't get across.
            if (crossing != null)
            {
                foreach (RouteVariant variant in crossing.variants)
                {
                    var v = new SavedVariant { move = variant.Label, at = 0 };
                    // Its own steps, if it has them, from the crossing's start; else the crossing's, changed as it says.
                    List<RouteStep> tried = variant.steps.Length > 0 ? variant.steps.ToList() : steps;
                    int p = tried.FindIndex(s => s.timed && !variant.noPress.Contains(s.press));
                    bool across = false; int[] triggers = null; string why = "";
                    yield return Try(from, tried, null, variant, false, (o, w, t) => (across, why, triggers) = (o, w, t));
                    v.tries = 1;
                    if (!across && p >= 0 && triggers[p] >= 0)
                    {
                        // Every timing (one lucky press is a hole), each from just before the earliest.
                        int search = Steps(float.IsNaN(tried[p].search) ? DefaultSearch : tried[p].search);
                        int lowest = Mathf.Max(-search, -triggers[p]);
                        Midway midway = null;
                        yield return CaptureMidway(from, tried, null, variant, p, triggers[p] + lowest, m => midway = m);
                        for (int k = lowest; k <= search && !across; k++)
                        {
                            yield return Try(from, tried, new Dictionary<int, int> { [p] = triggers[p] + k }, variant, false, (o, _, _) => across = o, midway);
                            v.tries++;
                            if (across) { v.at = k; }
                        }
                    }
                    v.crossed = across;
                    if (across)
                    {
                        passed = false;
                        notes.Add($"a {variant.Label} gets across (pressed {v.at} steps from its moment)");
                    }
                    verdict.variants.Add(v);
                }
            }

            // Played as the route's, at the windows' middles.
            bool made = false; string madeWhy = "";
            yield return Try(from, steps, chosen, null, true, (o, w, _) => (made, madeWhy) = (o, w));
            if (!made)
            {
                passed = false;
                notes.Insert(0, $"couldn't get across as played: {madeWhy}");
            }
            verdict.passed = passed;
            verdict.note = string.Join("; ", notes);
            currentCrossing = "";
            result(verdict);
        }

    }
}
