using System;
using System.IO;
using MeridianMotion.Levels;
using UnityEngine;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// Records the local player's run in the scene, and plays a recorded run back (a Replay). Put it in a scene (the Replay
    /// Recorder prefab); it records the player's character (its own Character, else the spawner's player) from its first
    /// step: each step's input frame, and a keyframe of its state and the level's (the first at the start). Every Keyframe
    /// Seconds one's kept if the run could have gone its own way since the last: its input changed from the last
    /// keyframe's (the stick, the look, a button), or it got onto or off moving ground; and one at once at a respawn or a
    /// teleport, and at least every Max Keyframe Seconds. None while it stands still or runs straight on: a replay of that
    /// stays on its path by itself. Saved replays are compressed (Replay.Save). Nothing's written to a file until Save, which also starts a new recording. Play puts the character and
    /// the level back as the replay began and drives the character with its frames (the player's input stops reaching
    /// it; the camera's is still the player's), snapping to each keyframe as it comes, then raises PlaybackFinished; the
    /// character stands idle until StopPlayback gives it back to the player (and records from there) or PlayAgain.
    /// </summary>
    [AddComponentMenu("Meridian Motion/Characters/Replay Recorder")]
    public class ReplayRecorder : MonoBehaviour
    {
        [Tooltip("The character recorded and replayed (none: the scene's spawner's player character, when it spawns)")]
        [SerializeField] private MMotionCharacter character;
        [Tooltip("Whether it records from the character's first step (else from StartRecording)")]
        [SerializeField] private bool recordOnStart = true;
        [Tooltip("How often (seconds) a keyframe of the character's and the level's state is kept, which a replay snaps to (so it stays on its path on another build): with Keyframe On Change, how often one's kept if anything changed")]
        [Min(0.1f)] [SerializeField] private float keyframeSeconds = 2f;
        [Tooltip("Whether a keyframe every Keyframe Seconds is kept only if the run could have gone its own way since the last (its input changed from the last keyframe's, or it got onto or off moving ground), and one at once at a respawn or teleport. Off: one every Keyframe Seconds")]
        [SerializeField] private bool keyframeOnChange = true;
        [Tooltip("With Keyframe On Change, the longest (seconds) a run goes without a keyframe while nothing changes")]
        [Min(0.1f)] [SerializeField] private float maxKeyframeSeconds = 10f;
        [Tooltip("With Keyframe On Change, how far the move input (0 to 1) must be from the last keyframe's to count as a change")]
        [Range(0f, 1f)] [SerializeField] private float moveTolerance = 0.15f;
        [Tooltip("With Keyframe On Change, how far (degrees) the look's yaw or pitch must be from the last keyframe's to count as a change")]
        [Range(0f, 90f)] [SerializeField] private float lookTolerance = 10f;
        [Tooltip("With Keyframe On Change, how far (metres) the feet may land from where the last step's velocity takes them before it's a teleport")]
        [Min(0.01f)] [SerializeField] private float teleportDistance = 0.5f;
        [Tooltip("The longest a recording runs (minutes): at it, the recording stops, keeping its start")]
        [Min(1f)] [SerializeField] private float maxMinutes = 60f;

        private Replay recording;
        private bool recordingWanted;
        private bool warnedFull;
        private Replay playing;
        private int playedFrames;
        private bool finishedPending, finished;
        private ScriptedInputSource source;
        // What the last keyframe was taken with (its frame's input), and the character as its last step left it: what a
        // change is measured from.
        private CharacterInputFrame keyframeInput;
        private bool keyframeOnMovingGround;
        private int lastKeyframeAt;
        private int lastRespawns;
        private bool lastOnMovingGround;
        private Vector3 lastFeet, lastVelocity;

        /// <summary>Whether a replay's been saved this run of the game (any scene): reset as the game starts.</summary>
        public static bool SavedThisSession { get; private set; }
        /// <summary>The path of the last replay saved this run, or null.</summary>
        public static string LastSavedPath { get; private set; }

        /// <summary>Raised when a replay's played to its end (the character then stands idle: see StopPlayback).</summary>
        public event Action<ReplayRecorder> PlaybackFinished;
        /// <summary>Raised with the path of a replay it's saved.</summary>
        public event Action<string> Saved;

        /// <summary>The character recorded and replayed (null until there is one).</summary>
        public MMotionCharacter Character => character;
        /// <summary>Whether it's recording (wants to, and isn't playing).</summary>
        public bool IsRecording => recordingWanted && playing == null;
        /// <summary>Whether a replay's playing (or has played to its end and not been stopped).</summary>
        public bool IsPlaying => playing != null;
        /// <summary>Whether the replay playing has reached its end.</summary>
        public bool PlaybackComplete => playing != null && finished;
        /// <summary>The replay playing, or null.</summary>
        public Replay Playing => playing;
        /// <summary>How many steps the recording under way holds.</summary>
        public int RecordedFrames => recording?.Frames?.Count ?? 0;
        /// <summary>How long the recording under way is, in seconds.</summary>
        public float RecordedSeconds => recording?.Seconds ?? 0f;
        /// <summary>The scene's name, as a replay records it.</summary>
        public string SceneName => gameObject.scene.name;
        /// <summary>How many steps the replay playing has stepped.</summary>
        public int PlayedFrames => playedFrames;
        /// <summary>What drives the character while a replay plays (its frames), or null before the first Play.</summary>
        public ICharacterInputSource PlaybackSource => source;
        /// <summary>How often a keyframe's kept (with KeyframeOnChange, if anything changed), in seconds.</summary>
        public float KeyframeSeconds { get => keyframeSeconds; set => keyframeSeconds = Mathf.Max(0.1f, value); }
        /// <summary>Whether a keyframe every KeyframeSeconds is kept only if the run could have gone its own way since the last.</summary>
        public bool KeyframeOnChange { get => keyframeOnChange; set => keyframeOnChange = value; }
        /// <summary>With KeyframeOnChange, the longest a run goes without a keyframe while nothing changes, in seconds.</summary>
        public float MaxKeyframeSeconds { get => maxKeyframeSeconds; set => maxKeyframeSeconds = Mathf.Max(0.1f, value); }

        /// <summary>Forgets that anything's been saved this run (SavedThisSession, LastSavedPath), as when the game starts: for tests.</summary>
        public static void ForgetSessionSaves() => ResetSession();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            SavedThisSession = false;
            LastSavedPath = null;
        }

        // The spawner it listens to for the player's character (found as it starts), to stop listening as it goes.
        private CharacterSpawner spawner;

        private void Awake() => recordingWanted = recordOnStart;

        private void Start()
        {
            if (character != null)
            {
                Attach(character);
                return;
            }
            spawner = FindAnyObjectByType<CharacterSpawner>();
            if (spawner == null) { return; }
            spawner.CharacterSpawned += OnSpawned;
            if (spawner.PlayerCharacter != null) { OnSpawned(spawner.PlayerCharacter); }
        }

        private void OnDestroy()
        {
            if (spawner != null) { spawner.CharacterSpawned -= OnSpawned; }
            Detach();
            ReplayClock.Remove();
        }

        private void Update()
        {
            if (!finishedPending) { return; }
            finishedPending = false;
            PlaybackFinished?.Invoke(this);
        }

        /// <summary>Records (or plays) this character from now: what Start does with its Character, or the spawner's player.</summary>
        public void Attach(MMotionCharacter target)
        {
            if (target == character && target != null && attached) { return; }
            Detach();
            character = target;
            if (character == null) { return; }
            character.BeforeStep += OnBeforeStep;
            attached = true;
        }

        private bool attached;

        private void Detach()
        {
            if (character != null && attached) { character.BeforeStep -= OnBeforeStep; }
            attached = false;
        }

        private void OnSpawned(GameObject spawned)
        {
            var target = spawned != null ? spawned.GetComponent<MMotionCharacter>() : null;
            if (target != null && target.ControlledBy == ControlledBy.LocalPlayer) { Attach(target); }
        }

        // ---- Recording ----

        /// <summary>Starts a new recording, from the character's next step (the one under way is dropped).</summary>
        public void StartRecording()
        {
            recording = null;
            warnedFull = false;
            recordingWanted = true;
        }

        /// <summary>Stops recording (what's recorded is kept, for Save).</summary>
        public void StopRecording() => recordingWanted = false;

        /// <summary>The recording under way, as a replay (null if nothing's recorded).</summary>
        public Replay CurrentRun()
        {
            if (recording == null || recording.Frames == null || recording.Frames.Count == 0) { return null; }
            recording.Recorded = DateTime.UtcNow;
            return recording;
        }

        /// <summary>
        /// Saves the recording under way as a replay (to path; else a new file in Replay.Folder, named for the scene and
        /// the time) and starts a new one. Returns the path, or null if there was nothing to save.
        /// </summary>
        public string Save(string path = null)
        {
            Replay run = CurrentRun();
            if (run == null) { return null; }
            path ??= Replay.NewPath(SceneName);
            run.Save(path);
            SavedThisSession = true;
            LastSavedPath = path;
            Debug.Log($"[{nameof(ReplayRecorder)}] Saved {run.Seconds:0.0} s of '{SceneName}' to {path}", this);
            if (playing == null) { StartRecording(); }
            Saved?.Invoke(path);
            return path;
        }

        // ---- Playback ----

        /// <summary>The newest replay saved for this scene (in Replay.Folder), or null.</summary>
        public string LatestReplayPath() => Replay.LatestFor(SceneName);

        /// <summary>Plays the replay file at path (see Play). False if there's no character, or it can't be read.</summary>
        public bool PlayFile(string path)
        {
            Replay replay;
            try { replay = Replay.Load(path); }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException)
            {
                Debug.LogError($"[{nameof(ReplayRecorder)}] Couldn't read the replay '{path}': {exception.Message}", this);
                return false;
            }
            return Play(replay);
        }

        /// <summary>
        /// Plays a replay: the recording under way stops (and is dropped), the character and the level are put back as at
        /// its first keyframe, the level's clock is set to its tick, and the character's driven by its frames. False if
        /// there's no character, or the replay has no keyframe or no frames.
        /// </summary>
        public bool Play(Replay replay)
        {
            if (character == null || character.Motor == null || replay == null || replay.Keyframes.Count == 0 || replay.Frames == null || replay.Frames.Count == 0)
            {
                Debug.LogWarning($"[{nameof(ReplayRecorder)}] Nothing to play" + (character == null ? ": there's no character to play it on." : ": the replay's empty."), this);
                return false;
            }
            if (replay.Scene != SceneName) { Debug.LogWarning($"[{nameof(ReplayRecorder)}] This replay was recorded in '{replay.Scene}', not '{SceneName}': it may not play true.", this); }
            if (replay.Frames.Tuning != 0 && replay.Frames.Tuning != character.Motor.TuningFingerprint())
            {
                Debug.LogWarning($"[{nameof(ReplayRecorder)}] This replay was recorded with other movement tuning: its keyframes keep it close, but between them it may differ.", this);
            }
            recording = null;
            playing = replay;
            playedFrames = 0;
            finished = finishedPending = false;
            Replay.Keyframe start = replay.Keyframes[0];
            Restore(start);
            ReplayClock.Install(start.LevelTick);
            if (source == null) { source = gameObject.AddComponent<ScriptedInputSource>(); }
            source.Play(replay.Frames);
            character.InputSource = source;
            return true;
        }

        /// <summary>Plays the replay playing (or last played) again from its start.</summary>
        public bool PlayAgain() => playing != null && Play(playing);

        /// <summary>
        /// Stops a replay: the character's the player's again, where it is, and (recordAfter) a new recording starts from
        /// there.
        /// </summary>
        public void StopPlayback(bool recordAfter = true)
        {
            if (playing == null) { return; }
            playing = null;
            finished = finishedPending = false;
            if (character != null && ReferenceEquals(character.InputSource, source)) { character.InputSource = null; }
            if (recordAfter) { StartRecording(); }
            else { recordingWanted = false; }
        }

        // ---- Each step ----

        private void OnBeforeStep(MMotionCharacter stepping, in CharacterInputFrame frame)
        {
            if (playing != null) { StepPlayback(); }
            else if (recordingWanted) { StepRecording(frame); }
        }

        private void StepPlayback()
        {
            if (finished) { return; }
            if (playedFrames >= playing.Frames.Count)
            {
                finished = finishedPending = true;
                return;
            }
            if (playedFrames == 0) { ReplayClock.SyncTo(playing.Keyframes[0].LevelTick); }
            else
            {
                Replay.Keyframe keyframe = KeyframeAt(playing, playedFrames);
                if (keyframe != null)
                {
                    Restore(keyframe);
                    ReplayClock.SyncTo(keyframe.LevelTick);
                    // The keyframe's the recorded character's own state, its input source (the player's: none) with it.
                    character.InputSource = source;
                }
            }
            playedFrames++;
        }

        private void StepRecording(in CharacterInputFrame frame)
        {
            if (recording == null)
            {
                int capacity = Mathf.CeilToInt(maxMinutes * 60f / Time.fixedDeltaTime);
                recording = new Replay
                {
                    Scene = SceneName,
                    Build = Replay.ThisBuild,
                    Frames = new InputRecording(capacity, Time.fixedDeltaTime, character.Motor.TuningFingerprint()),
                };
                recording.Keyframes.Add(Capture(0));
                Kept(0, frame);
            }
            InputRecording frames = recording.Frames;
            if (frames.Count >= frames.Capacity)
            {
                if (!warnedFull) { Debug.LogWarning($"[{nameof(ReplayRecorder)}] The recording reached its Max Minutes and stopped: save it, and a new one starts.", this); }
                warnedFull = true;
                return;
            }
            int at = frames.Count;
            if (at > 0 && KeyframeDue(at, frame))
            {
                recording.Keyframes.Add(Capture(at));
                Kept(at, frame);
            }
            else { Moved(); }
            frames.Add(frame);
        }

        /// <summary>
        /// Whether a keyframe's due before the step frame at is given (frame its input): every KeyframeSeconds; with
        /// KeyframeOnChange, every KeyframeSeconds only if the input's changed from the last keyframe's or the character
        /// got onto or off moving ground since, at once where it jumped (a respawn, a teleport) in the last step, and at
        /// least every MaxKeyframeSeconds. (Measured on playtests' replays: as often as a change keeps one, players change
        /// something nearly every moment, and the files got bigger; every KeyframeSeconds, skipping the unchanged ones,
        /// they got smaller.)
        /// </summary>
        private bool KeyframeDue(int at, in CharacterInputFrame frame)
        {
            int since = at - lastKeyframeAt;
            int every = Mathf.Max(1, Mathf.RoundToInt(keyframeSeconds / Time.fixedDeltaTime));
            if (!keyframeOnChange) { return since >= every; }
            MMotionMotor motor = character.Motor;
            bool respawned = motor.levelPresence.respawns != lastRespawns;
            bool teleported = Vector3.Distance(motor.Feet, lastFeet + lastVelocity * Time.fixedDeltaTime) > teleportDistance;
            if (respawned || teleported) { return true; }
            if (since >= Mathf.Max(1, Mathf.RoundToInt(maxKeyframeSeconds / Time.fixedDeltaTime))) { return true; }
            if (since % every != 0) { return false; }
            return OnMovingGround(lastOnMovingGround) != keyframeOnMovingGround
                || frame.held != keyframeInput.held
                || Vector2.Distance(frame.move, keyframeInput.move) > moveTolerance
                || Mathf.Abs(Mathf.DeltaAngle(frame.lookYaw, keyframeInput.lookYaw)) > lookTolerance
                || Mathf.Abs(Mathf.DeltaAngle(frame.lookPitch, keyframeInput.lookPitch)) > lookTolerance;
        }

        /// <summary>A keyframe's been kept before the step frame at, with frame's input: changes are measured from here.</summary>
        private void Kept(int at, in CharacterInputFrame frame)
        {
            lastKeyframeAt = at;
            keyframeInput = frame;
            Moved();
            keyframeOnMovingGround = lastOnMovingGround;
        }

        /// <summary>
        /// Whether the character stands on moving ground (its GroundVelocity), judged only on the ground: in the air it's
        /// none, which would make every hop off a platform a change, so there it's as it was (was).
        /// </summary>
        private bool OnMovingGround(bool was)
        {
            MMotionMotor motor = character.Motor;
            bool grounded = motor.lastStep != null && motor.lastStep.state.HasAny(CharacterState.Grounded);
            return grounded ? motor.GroundVelocity.sqrMagnitude > 1e-4f : was;
        }

        /// <summary>Notes where the character is after its last step (and how it's moving), to tell a jump in its path by.</summary>
        private void Moved()
        {
            MMotionMotor motor = character.Motor;
            lastRespawns = motor.levelPresence.respawns;
            lastOnMovingGround = OnMovingGround(lastOnMovingGround);
            lastFeet = motor.Feet;
            lastVelocity = motor.lastStep != null ? motor.lastStep.finalVelocity : Vector3.zero;
        }

        private Replay.Keyframe Capture(int frame) => new()
        {
            Frame = frame,
            LevelTick = LevelClock.Tick,
            Character = StateSerializer.WriteCharacter(character.Motor),
            World = StateSerializer.WriteWorld(character: character.Motor),
        };

        private void Restore(Replay.Keyframe keyframe)
        {
            if (keyframe.World != null && keyframe.World.Length > 0) { StateSerializer.ReadWorld(keyframe.World, character.Motor); }
            StateSerializer.ReadCharacter(character.Motor, keyframe.Character);
        }

        private static Replay.Keyframe KeyframeAt(Replay replay, int frame)
        {
            foreach (Replay.Keyframe keyframe in replay.Keyframes)
            {
                if (keyframe.Frame == frame) { return keyframe; }
                if (keyframe.Frame > frame) { break; }
            }
            return null;
        }
    }
}
