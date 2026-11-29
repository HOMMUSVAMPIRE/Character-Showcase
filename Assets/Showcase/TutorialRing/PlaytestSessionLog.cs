using System;
using System.Collections.Generic;
using System.IO;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MeridianMotion.Showcase.TutorialRing
{
    /// <summary>A lesson's part of a play session: when it was first entered, how long it took to do, and the respawns in it.</summary>
    [Serializable]
    public class LessonResult
    {
        public string id;
        /// <summary>Seconds into the session it was first entered.</summary>
        public float firstEntered;
        /// <summary>Seconds from first entering it to doing it (-1: not done).</summary>
        public float completedAfter = -1f;
        /// <summary>How many times the player was respawned while it was the lesson they were last in.</summary>
        public int respawns;
    }

    /// <summary>
    /// A respawn of a play session: when, where the player was (their feet, as the respawn began), what did it, the
    /// checkpoint it went to, and what it counted toward.
    /// </summary>
    [Serializable]
    public class RespawnResult
    {
        /// <summary>Seconds into the session it happened.</summary>
        public float at;
        /// <summary>Where the player's feet were as they were respawned (the world's).</summary>
        public Vector3 position;
        /// <summary>
        /// What did it: the hazard the feet came into, by its label ("Fall" for "Hazard Volume (Fall) | ..."), else its
        /// object's name; "" for a respawn nothing in the level asked for (LevelPresence.RespawnAtCheckpoint called itself).
        /// </summary>
        public string cause = "";
        /// <summary>The id of the checkpoint it went to.</summary>
        public string checkpoint = "";
        /// <summary>The object that checkpoint is in (its parent: in the Tutorial Ring, the lesson's or the course stretch's, "L06-roll", "Stretch 1"), or "".</summary>
        public string section = "";
        /// <summary>Where the feet were in that object's own space (its frame: across, up, along), or the world's with no section.</summary>
        public Vector3 local;
        /// <summary>The lesson it counted toward ("" for none, or the course's).</summary>
        public string lesson = "";
        /// <summary>Whether it happened on the course (a run under way, or started since the last lesson was entered).</summary>
        public bool onCourse;
    }

    /// <summary>A course run of a play session: its time, its splits and the respawns during it.</summary>
    [Serializable]
    public class CourseRunResult
    {
        public string course;
        public float time;
        public float[] splits;
        public int respawns;
        /// <summary>Seconds into the session it finished.</summary>
        public float finishedAt;
    }

    /// <summary>A binding the player changed (an override on the input actions): the action, its binding's own path and the one it's rebound to.</summary>
    [Serializable]
    public class BindingOverrideResult
    {
        /// <summary>The action ("Player/Jump").</summary>
        public string action;
        /// <summary>The control schemes the binding is in ("Gamepad").</summary>
        public string groups;
        /// <summary>The input actions' own path for it ("&lt;Gamepad&gt;/buttonSouth").</summary>
        public string path;
        /// <summary>What it's rebound to.</summary>
        public string overridePath;
    }

    /// <summary>Whether Sprint was held or toggled in a control scheme, and whether that was the player's choice or the default.</summary>
    [Serializable]
    public class SprintModeResult
    {
        public string scheme;
        /// <summary>"Hold" or "Toggle".</summary>
        public string mode;
        /// <summary>Whether the player chose it (false: the scheme's default).</summary>
        public bool chosen;
    }

    /// <summary>The controls as they were: the bindings the player changed, and Sprint's mode in each control scheme.</summary>
    [Serializable]
    public class ControlsResult
    {
        public List<BindingOverrideResult> bindingOverrides = new();
        /// <summary>The overrides as the input actions write them (InputActionAsset.SaveBindingOverridesAsJson: LoadBindingOverridesFromJson puts them back).</summary>
        public string bindingOverridesJson = "";
        public List<SprintModeResult> sprintModes = new();
    }

    /// <summary>How long a control scheme was in use during a play session.</summary>
    [Serializable]
    public class SchemeUseResult
    {
        public string scheme;
        /// <summary>Seconds of the session it was the scheme in use.</summary>
        public float seconds;
    }

    /// <summary>What a play session of the Tutorial Ring leaves behind, beside its replay: written as JSON.</summary>
    [Serializable]
    public class SessionResults
    {
        /// <summary>The replay it goes with (its file name).</summary>
        public string replay;
        /// <summary>The scene played.</summary>
        public string scene;
        /// <summary>How long the session had run (s) when it was written.</summary>
        public float seconds;
        /// <summary>Every respawn, in any lesson or none.</summary>
        public int respawns;
        /// <summary>Each respawn, in order: when, where from, what did it and where to.</summary>
        public List<RespawnResult> respawnLog = new();
        public List<LessonResult> lessons = new();
        public List<CourseRunResult> courseRuns = new();
        /// <summary>The control scheme in use as the session started ("Keyboard&amp;Mouse", "Gamepad").</summary>
        public string startScheme = "";
        /// <summary>Every control scheme used, in the order first used, with how long it was in use.</summary>
        public List<SchemeUseResult> schemes = new();
        /// <summary>The devices the player's input was on during the session ("Wireless Controller (DualSenseGamepadHID)").</summary>
        public List<string> devices = new();
        /// <summary>The controls as the session started (a tester's rebinding from before shows here).</summary>
        public ControlsResult controlsAtStart = new();
        /// <summary>The controls when the results were written.</summary>
        public ControlsResult controlsAtEnd = new();
    }

    /// <summary>
    /// Logs a play session of the Tutorial Ring for afterwards, on the player's character (added by TutorialRingSetup):
    /// the time to each lesson and the respawns in it (from its TutorialLessonTracker, and Checkpoint.Respawned), and the
    /// time, splits and respawns of every course run (each CourseTimer's RunFinished), and each respawn's time, place and
    /// cause (LevelPresence.Respawning, as it begins). Times are the level's clock
    /// (LevelClock), in seconds from the session's start. It also says what the player played with (from the player's input
    /// reader, PlayerInputReader): the control scheme in use as it started, every scheme used and for how long, the
    /// devices, and the controls (the bindings rebound, Sprint's mode per scheme) as it started and as the results are
    /// written. Whenever the scene's ReplayRecorder saves the session's replay
    /// (the pause menu's Save Replay, its Quit in a build, End), the results are written beside it:
    /// "[replay without its extension].results.json". A respawn counts toward the lesson the player was last in, unless
    /// they've been on the course since (a run under way, or started after it). What happens while a replay plays isn't
    /// logged.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Meridian Motion/Showcase/Playtest Session Log")]
    public class PlaytestSessionLog : MonoBehaviour
    {
        /// <summary>What's added to a replay's name (less its extension) for its results file.</summary>
        public const string ResultsSuffix = ".results.json";

        private readonly SessionResults results = new();
        private readonly Dictionary<string, LessonResult> byLesson = new();
        private readonly List<(CourseTimer timer, Action<CourseRun> listener)> timers = new();
        private TutorialLessonTracker tracker;
        private ReplayRecorder recorder;
        private IRespawnable character;
        private long startTick;
        private int respawnsAtRunStart;
        // When (session seconds) a lesson zone was last entered, and a course run last started: a respawn after a run
        // started, with no lesson entered since, is the course's.
        private float lessonEnteredAt = float.NegativeInfinity, runStartedAt = float.NegativeInfinity;
        private bool runUnderWay;
        private string endedPath;
        private PlayerInputReader reader;
        private string schemeInUse;
        private float schemeSince;
        private readonly HashSet<int> devicesSeen = new();
        // Where the character's feet were and what asked, as its respawn began (LevelPresence.Respawning): what
        // Checkpoint.Respawned, once it's there, logs.
        private bool respawning;
        private Vector3 respawnFrom;
        private LevelVolume respawnCause;

        /// <summary>The session's results so far.</summary>
        public SessionResults Results => results;
        /// <summary>The results file last written (null before one is).</summary>
        public string LastWrittenPath { get; private set; }
        /// <summary>The player's input reader, whose controls are logged (none set: the scene's, PlayerInputReader.instance, as it begins).</summary>
        public PlayerInputReader Reader { get => reader; set => reader = value; }

        private float Now => (float)LevelClock.SecondsAt(LevelClock.Tick - startTick);

        /// <summary>
        /// Starts logging: the lessons of the tracker, the respawns of its character, the runs of every course timer in the
        /// scene, written whenever the recorder saves (none: only End writes, beside no replay).
        /// </summary>
        public void Begin(TutorialLessonTracker lessons, ReplayRecorder replays)
        {
            Stop();
            startTick = LevelClock.Tick;
            tracker = lessons;
            recorder = replays;
            character = tracker != null ? tracker.Character : null;
            results.scene = gameObject.scene.name;
            if (tracker != null)
            {
                tracker.Entered += OnEntered;
                tracker.Completed += OnCompleted;
            }
            if (recorder != null) { recorder.Saved += OnSaved; }
            Checkpoint.Respawned += OnRespawned;
            LevelPresence.Respawning += OnRespawning;
            foreach (CourseTimer timer in FindObjectsByType<CourseTimer>(FindObjectsInactive.Include)) { Listen(timer); }
            if (reader == null) { reader = PlayerInputReader.instance; }
            results.startScheme = reader != null ? reader.Scheme ?? "" : "";
            results.controlsAtStart = Controls(reader);
            schemeInUse = null;
            NoteInput();
        }

        /// <summary>The controls as the reader has them now: the bindings rebound on its actions, and Sprint's mode per scheme.</summary>
        public static ControlsResult Controls(PlayerInputReader reader)
        {
            var controls = new ControlsResult();
            InputActionAsset actions = reader != null && reader.playerInput != null ? reader.playerInput.actions : null;
            if (actions == null) { return controls; }
            foreach (InputActionMap map in actions.actionMaps)
            {
                foreach (InputAction action in map.actions)
                {
                    foreach (InputBinding binding in action.bindings)
                    {
                        if (string.IsNullOrEmpty(binding.overridePath)) { continue; }
                        controls.bindingOverrides.Add(new BindingOverrideResult
                        {
                            action = $"{map.name}/{action.name}",
                            groups = binding.groups ?? "",
                            path = binding.path ?? "",
                            overridePath = binding.overridePath,
                        });
                    }
                }
            }
            controls.bindingOverridesJson = actions.SaveBindingOverridesAsJson();
            string[] schemes = reader.SchemeNames();
            if (schemes.Length == 0) { schemes = new[] { "" }; }
            foreach (string scheme in schemes)
            {
                controls.sprintModes.Add(new SprintModeResult
                {
                    scheme = scheme,
                    mode = reader.ToggleSprintFor(scheme) ? "Toggle" : "Hold",
                    chosen = reader.HasToggleSprintChoiceFor(scheme),
                });
            }
            return controls;
        }

        // The scheme in use and the devices: a scheme's time counted up to now as it changes (and as the results are
        // written), and each device the player's input is on noted the first time it's seen.
        private void NoteInput()
        {
            if (reader == null) { return; }
            string scheme = reader.Scheme ?? "";
            float now = Now;
            if (schemeInUse != null) { SchemeUse(schemeInUse).seconds += now - schemeSince; }
            if (scheme != schemeInUse) { SchemeUse(scheme); }
            schemeInUse = scheme;
            schemeSince = now;
            if (reader.playerInput == null) { return; }
            foreach (InputDevice device in reader.playerInput.devices)
            {
                if (devicesSeen.Add(device.deviceId)) { results.devices.Add($"{device.displayName} ({device.layout})"); }
            }
        }

        private SchemeUseResult SchemeUse(string scheme)
        {
            SchemeUseResult found = results.schemes.Find(use => use.scheme == scheme);
            if (found != null) { return found; }
            found = new SchemeUseResult { scheme = scheme };
            results.schemes.Add(found);
            return found;
        }

        // Whether the player's input has changed scheme, or is on a device not yet noted (checked each frame without
        // allocating: the devices are compared by id).
        private bool InputChanged()
        {
            if ((reader.Scheme ?? "") != schemeInUse) { return true; }
            if (reader.playerInput == null) { return false; }
            foreach (InputDevice device in reader.playerInput.devices) { if (!devicesSeen.Contains(device.deviceId)) { return true; } }
            return false;
        }

        /// <summary>Logs a course timer's runs too (Begin listens to those in the scene).</summary>
        public void Listen(CourseTimer timer)
        {
            if (timer == null || timers.Exists(t => t.timer == timer)) { return; }
            Action<CourseRun> listener = run => OnRunFinished(timer, run);
            timer.RunFinished += listener;
            timers.Add((timer, listener));
        }

        private void Stop()
        {
            if (tracker != null)
            {
                tracker.Entered -= OnEntered;
                tracker.Completed -= OnCompleted;
            }
            if (recorder != null) { recorder.Saved -= OnSaved; }
            Checkpoint.Respawned -= OnRespawned;
            LevelPresence.Respawning -= OnRespawning;
            foreach ((CourseTimer timer, Action<CourseRun> listener) in timers) { if (timer != null) { timer.RunFinished -= listener; } }
            timers.Clear();
        }

        private bool Replaying => recorder != null && recorder.IsPlaying;

        private void OnDestroy() => Stop();

        private LessonResult ResultFor(TutorialLesson lesson)
        {
            if (byLesson.TryGetValue(lesson.id, out LessonResult found)) { return found; }
            var result = new LessonResult { id = lesson.id, firstEntered = Now };
            byLesson[lesson.id] = result;
            results.lessons.Add(result);
            return result;
        }

        private void OnEntered(TutorialLesson lesson)
        {
            ResultFor(lesson);
            lessonEnteredAt = Now;
        }

        private void OnCompleted(TutorialLesson lesson)
        {
            LessonResult result = ResultFor(lesson);
            if (result.completedAfter < 0f) { result.completedAfter = Now - result.firstEntered; }
        }

        private bool IsTheCharacters(IRespawnable who) => (character == null || ReferenceEquals(who, character)) && !Replaying;

        private void OnRespawning(IRespawnable who, Checkpoint point, LevelVolume cause)
        {
            if (!IsTheCharacters(who)) { return; }
            respawning = true;
            respawnFrom = who.Feet;
            respawnCause = cause;
        }

        private void OnRespawned(IRespawnable who, Checkpoint point)
        {
            if (!IsTheCharacters(who)) { return; }
            results.respawns++;
            bool onTheCourse = runUnderWay || runStartedAt > lessonEnteredAt;
            LessonResult lesson = !onTheCourse && tracker != null && tracker.Last != null ? ResultFor(tracker.Last) : null;
            if (lesson != null) { lesson.respawns++; }
            // Respawning comes first, from the same respawn; without it (a respawn not through LevelPresence), the feet
            // are already at the checkpoint, and nothing's known of the cause.
            Vector3 from = respawning ? respawnFrom : who.Feet;
            Transform section = point != null ? point.transform.parent : null;
            results.respawnLog.Add(new RespawnResult
            {
                at = Now,
                position = from,
                cause = respawning ? CauseName(respawnCause) : "",
                checkpoint = point != null ? point.Id : "",
                section = section != null ? section.name : "",
                local = section != null ? section.InverseTransformPoint(from) : from,
                lesson = lesson != null ? lesson.id : "",
                onCourse = onTheCourse,
            });
            respawning = false;
            respawnCause = null;
        }

        /// <summary>
        /// What a respawn's cause is called in the results: a volume's label, the "(…)" after its fixture name
        /// ("Hazard Volume (Fall) | size=…": "Fall"), else its object's name up to its settings; "" for none.
        /// </summary>
        public static string CauseName(LevelVolume cause)
        {
            if (cause == null) { return ""; }
            string name = cause.gameObject.name;
            int bar = name.IndexOf('|');
            if (bar >= 0) { name = name.Substring(0, bar); }
            name = name.Trim();
            int open = name.IndexOf('('), close = name.LastIndexOf(')');
            return open >= 0 && close > open + 1 ? name.Substring(open + 1, close - open - 1).Trim() : name;
        }

        private void OnRunFinished(CourseTimer timer, CourseRun run)
        {
            if (Replaying) { return; }
            results.courseRuns.Add(new CourseRunResult
            {
                course = timer != null ? timer.CourseName : "",
                time = run.Time,
                splits = run.Splits,
                respawns = results.respawns - respawnsAtRunStart,
                finishedAt = Now,
            });
            respawnsAtRunStart = results.respawns;
        }

        private void Update()
        {
            // Respawns count toward a run from its start: noted while no run's under way.
            bool running = false;
            foreach ((CourseTimer timer, _) in timers) { running |= timer != null && timer.IsRunning; }
            if (running && !runUnderWay) { runStartedAt = Now; }
            runUnderWay = running;
            if (!running) { respawnsAtRunStart = results.respawns; }
            // What the player's playing with (not what a replay plays back with).
            if (reader != null && !Replaying && InputChanged()) { NoteInput(); }
        }

        private void OnSaved(string replayPath) => Write(replayPath);

        /// <summary>
        /// Writes the results beside a replay (path: the replay's file), returning the results file's path. Called when
        /// the recorder saves; call it with any path to write them yourself.
        /// </summary>
        public string Write(string replayPath)
        {
            if (string.IsNullOrEmpty(replayPath)) { return null; }
            results.replay = Path.GetFileName(replayPath);
            results.seconds = Now;
            NoteInput();
            results.controlsAtEnd = Controls(reader);
            string folder = Path.GetDirectoryName(replayPath) ?? "";
            if (folder.Length > 0) { Directory.CreateDirectory(folder); }
            string path = Path.Combine(folder, Path.GetFileNameWithoutExtension(replayPath) + ResultsSuffix);
            File.WriteAllText(path, JsonUtility.ToJson(results, prettyPrint: true));
            LastWrittenPath = path;
            return path;
        }

        /// <summary>
        /// Ends the session: saves its replay (the recorder's Save, which writes the results beside it) and returns the
        /// results' path (with no recorder, they're written where a replay of the scene would go). Called again, it writes nothing more and returns the same path.
        /// </summary>
        public string End()
        {
            if (endedPath != null) { return endedPath; }
            string replay = recorder != null ? recorder.Save() : null;
            // Saved, the recorder's Saved wrote them; with no recorder (or nothing recorded), they're written where a
            // replay of the scene would go.
            endedPath = replay != null && LastWrittenPath != null ? LastWrittenPath : Write(replay ?? Replay.NewPath(gameObject.scene.name));
            return endedPath;
        }
    }
}
