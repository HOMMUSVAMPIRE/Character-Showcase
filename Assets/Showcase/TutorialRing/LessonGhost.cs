using System.Collections.Generic;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using UnityEngine;

namespace MeridianMotion.Showcase.TutorialRing
{
    /// <summary>
    /// A ghost showing the way through a lesson the player keeps failing (playtests: the roll lesson, and a tester's idea):
    /// once the player's character has been respawned Respawns Before Ghost times in a lesson it hasn't done, a see-through
    /// character runs the lesson's recorded clean pass (TutorialGhostCatalog), from where the pass started, over and over,
    /// until the lesson's done or the player leaves its zone. A lesson with moving parts (the roll lesson's blockers) is run
    /// in step with them: each run starts on the beat of the level's clock (LevelClock) the pass started on, modulo their
    /// trip. The ghost is an NPC from the scene's spawner, unannounced (CharacterSpawner.SpawnUnannounced: with the
    /// tutorial's tuning and model, but nothing that listens for spawned characters takes it for the player), given the Ghost
    /// Material and kept quiet; characters don't collide, so it's never in the player's way. Not for lessons whose pass
    /// changes the level (a rope swung, a crate pushed: Lessons Without A Ghost), which would change the player's world.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Meridian Motion/Showcase/Lesson Ghost")]
    public class LessonGhost : MonoBehaviour
    {
        [Tooltip("How many times the player's character is respawned in a lesson it hasn't done before its ghost shows")]
        [Min(1)] [SerializeField] private int respawnsBeforeGhost = 2;
        [Tooltip("The recorded passes the ghosts run")]
        [SerializeField] private TutorialGhostCatalog passes;
        [Tooltip("The material the ghost is drawn in (see-through)")]
        [SerializeField] private Material ghostMaterial;
        [Tooltip("The spawner the ghost comes from (the scene's, if none is set)")]
        [SerializeField] private CharacterSpawner spawner;
        [Tooltip("Seconds the ghost waits at the end of a run before it starts again")]
        [Min(0f)] [SerializeField] private float pauseBetweenRuns = 1f;
        [Tooltip("Lessons that never show a ghost: those whose pass changes the level (swinging a rope, pushing a crate), which " +
                 "would change the player's world under it")]
        [SerializeField] private List<string> lessonsWithoutAGhost = new() { "L13-crate", "L15-rope" };

        // Steps the ghost stands before its run, after it's put at the pass's start: it settles as the recorded character had.
        private const int SettleSteps = 15;
        // Behaviours a ghost is kept quiet by turning off (by type name: the showcase's character sounds, which this assembly
        // doesn't know; a ghost's footsteps would sound like a second player).
        private static readonly string[] Silenced = { "CharacterSounds" };

        private TutorialLessonTracker lessons;
        private ReplayRecorder replays;
        private bool restarting;
        private MMotionMotor player;
        private readonly Dictionary<string, int> respawns = new();
        private GameObject ghost;
        private MMotionMotor ghostMotor;
        private GhostInput ghostInput;
        private TutorialGhostPass showing;
        private float runEndedAt = -1f;
        private readonly List<Renderer> dressed = new(), renderers = new();

        /// <summary>How many respawns in a lesson show its ghost.</summary>
        public int RespawnsBeforeGhost { get => respawnsBeforeGhost; set => respawnsBeforeGhost = Mathf.Max(1, value); }
        /// <summary>The recorded passes.</summary>
        public TutorialGhostCatalog Passes { get => passes; set => passes = value; }
        /// <summary>The ghost's material.</summary>
        public Material GhostMaterial { get => ghostMaterial; set => ghostMaterial = value; }
        /// <summary>The spawner the ghost comes from.</summary>
        public CharacterSpawner Spawner { get => spawner; set => spawner = value; }
        /// <summary>The ghost, while one shows (null otherwise).</summary>
        public GameObject Ghost => ghost;
        /// <summary>The lesson whose ghost shows (null if none).</summary>
        public string Showing => showing?.LessonId;

        /// <summary>Follows the player's character and its lessons: its respawns in a lesson show the lesson's ghost.</summary>
        public void Follow(TutorialLessonTracker tracker, MMotionMotor character)
        {
            Unfollow();
            lessons = tracker;
            player = character;
            if (lessons == null || player == null) { return; }
            Checkpoint.Respawned += OnRespawned;
            Checkpoint.Respawned += OnGhostRespawned;
            lessons.Completed += OnLessonEnded;
            lessons.Entered += OnLessonEntered;
            lessons.Left += OnLessonLeft;
            replays = FindAnyObjectByType<ReplayRecorder>();
        }

        private void Unfollow()
        {
            Checkpoint.Respawned -= OnRespawned;
            Checkpoint.Respawned -= OnGhostRespawned;
            if (lessons != null)
            {
                lessons.Completed -= OnLessonEnded;
                lessons.Entered -= OnLessonEntered;
                lessons.Left -= OnLessonLeft;
            }
            lessons = null;
            player = null;
            Hide();
        }

        private void OnDestroy() => Unfollow();

        private void OnRespawned(IRespawnable who, Checkpoint point)
        {
            if (!ReferenceEquals(who, player) || lessons == null || Replaying) { return; }
            // The lesson it was last in: a fall leaves the lesson's zone (through its bottom) before the hazard under it
            // respawns the character, so it's no longer in any zone when it's counted (as PlaytestSessionLog counts).
            TutorialLesson lesson = lessons.Current ?? lessons.Last;
            if (lesson == null || lessons.IsCompleted(lesson.id) || lessonsWithoutAGhost.Contains(lesson.id)) { return; }
            respawns.TryGetValue(lesson.id, out int count);
            respawns[lesson.id] = ++count;
            if (count < respawnsBeforeGhost || Showing == lesson.id) { return; }
            TutorialGhostPass pass = passes != null ? passes.Find(lesson.id) : null;
            if (pass != null && !ChangesTheLevel(lesson.id)) { Show(pass); }
        }

        private void OnLessonEnded(TutorialLesson lesson)
        {
            if (lesson != null && lesson.id == Showing) { Hide(); }
        }

        // Into another lesson: the one shown is over (by a shortcut, or done some other way).
        private void OnLessonEntered(TutorialLesson lesson)
        {
            if (lesson != null && Showing != null && lesson.id != Showing) { Hide(); }
        }

        // Out of the lesson shown through its far end: past it. Out any other way (a fall, which respawns it back in it,
        // or walking back) the ghost stays.
        private void OnLessonLeft(TutorialLesson lesson)
        {
            if (lesson == null || lesson.id != Showing || player == null) { return; }
            LessonZone zone = TutorialGhostRecorder.ZoneOf(lesson.id);
            if (zone == null || TutorialLessonTracker.IsPastFarEnd(zone, player.Feet)) { Hide(); }
        }

        // The ghost's own fall (its run gone wrong): it's put back at the pass's start and runs it again from there.
        private void OnGhostRespawned(IRespawnable who, Checkpoint point)
        {
            if (ghostMotor != null && ReferenceEquals(who, ghostMotor) && !restarting) { StartRun(); }
        }

        // Whether the scene's replay recorder is playing a replay (its respawns and zones aren't the player's).
        private bool Replaying => replays != null && replays.IsPlaying;

        /// <summary>Shows a ghost running this pass (another's ghost goes). False if there's no spawner to make it from.</summary>
        public bool Show(TutorialGhostPass pass)
        {
            Hide();
            if (pass == null) { return false; }
            if (spawner == null) { spawner = FindAnyObjectByType<CharacterSpawner>(); }
            if (spawner == null) { return false; }
            // Unannounced: the spawner's On Character Spawned would hand it to the course timer and the audio as the player.
            ghost = spawner.SpawnUnannounced(0, ControlledBy.Npc);
            if (ghost == null) { return false; }
            ghost.name = $"Ghost ({pass.LessonId})";
            ghostMotor = ghost.GetComponent<MMotionMotor>();
            ghostInput = ghost.AddComponent<GhostInput>();
            ghostInput.Cycle = CycleSteps(pass.LessonId);
            if (ghost.TryGetComponent(out MMotionCharacter controller)) { controller.InputSource = ghostInput; }
            foreach (MonoBehaviour behaviour in ghost.GetComponents<MonoBehaviour>())
            {
                if (System.Array.IndexOf(Silenced, behaviour.GetType().Name) >= 0) { behaviour.enabled = false; }
            }
            showing = pass;
            StartRun();
            return true;
        }

        /// <summary>Takes the ghost away, if one shows.</summary>
        public void Hide()
        {
            if (ghost != null) { Destroy(ghost); }
            ghost = null;
            ghostMotor = null;
            ghostInput = null;
            showing = null;
            runEndedAt = -1f;
            dressed.Clear();
        }

        private void StartRun()
        {
            Checkpoint start = Checkpoint.Find(showing.LessonId);
            if (start != null) { ghostMotor.levelPresence.active = start; }  // A fall respawns it at the lesson.
            restarting = true;
            try { ghostMotor.Respawn(showing.StartFeet, showing.StartFacing); }
            finally { restarting = false; }
            ghostInput.Run(showing, SettleSteps);
            runEndedAt = -1f;
        }

        /// <summary>
        /// Whether a ghost running through a lesson's zone would change the player's level: a shortcut's trigger in it
        /// (any character's feet open its gate). Lessons Without A Ghost names the ones whose pass moves things.
        /// </summary>
        private static bool ChangesTheLevel(string lessonId)
        {
            LessonZone zone = TutorialGhostRecorder.ZoneOf(lessonId);
            if (zone == null) { return false; }
            foreach (ShortcutTrigger trigger in FindObjectsByType<ShortcutTrigger>(FindObjectsSortMode.None))
            {
                if (zone.Contains(trigger.transform.position)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The trip (in steps) of the moving parts in a lesson's zone, which its ghost's runs are kept in step with: the
        /// longest of their trips (0: none, any step will do).
        /// </summary>
        private static long CycleSteps(string lessonId)
        {
            LessonZone zone = TutorialGhostRecorder.ZoneOf(lessonId);
            if (zone == null) { return 0; }
            long cycle = 0;
            foreach (TickedPlatform platform in FindObjectsByType<TickedPlatform>(FindObjectsSortMode.None))
            {
                // Anywhere on its trip: one that comes into the zone (the roll lesson's blocker, beside the lane when open).
                float steps = platform.roundTripTime / Time.fixedDeltaTime;
                long trip = (long)Mathf.Round(steps);
                if (Mathf.Abs(steps - trip) > 1e-3f)
                {
                    Debug.LogWarning($"[LessonGhost] '{platform.name}''s trip ({platform.roundTripTime} s) isn't a whole number of physics steps: " +
                                     "its lesson's ghost drifts off its beat.", platform);
                }
                bool inZone = false;
                for (int quarter = 0; quarter < 4 && !inZone; quarter++)
                {
                    platform.PoseAt(trip * quarter / 4, out Vector3 at, out _);
                    inZone = zone.Contains(at);
                }
                if (inZone) { cycle = System.Math.Max(cycle, trip); }
            }
            return cycle;
        }

        private void Update()
        {
            if (ghost == null) { return; }
            DressInGhostMaterial();
        }

        private void FixedUpdate()
        {
            if (ghost == null || ghostInput == null) { return; }
            if (Replaying)
            {
                Hide();  // The replay's clock isn't the beat its run keeps to, and the replay isn't the player's play.
                return;
            }
            if (!ghostInput.Finished) { return; }
            if (runEndedAt < 0f) { runEndedAt = Time.time; }
            if (Time.time - runEndedAt >= pauseBetweenRuns) { StartRun(); }
        }

        // The model arrives after the ghost spawns (its source loads it), and a new one could replace it: any renderer not
        // dressed yet is given the ghost material.
        private void DressInGhostMaterial()
        {
            if (ghostMaterial == null) { return; }
            ghost.GetComponentsInChildren(renderers);
            if (renderers.Count == dressed.Count) { return; }  // Nothing new: the model's in and dressed.
            foreach (Renderer renderer in renderers)
            {
                if (dressed.Contains(renderer)) { continue; }
                var materials = new Material[renderer.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++) { materials[i] = ghostMaterial; }
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                dressed.Add(renderer);
            }
        }

        /// <summary>
        /// A ghost's input: idle while it settles and waits for its beat (a step whose level tick is the pass's start tick,
        /// modulo Cycle), then the pass's frames, one a step, then idle again (Finished).
        /// </summary>
        public sealed class GhostInput : CharacterInputSource
        {
            private TutorialGhostPass pass;
            private int settle, index;
            private bool running;

            /// <summary>The trip (steps) of the lesson's moving parts its runs keep in step with (0: none).</summary>
            public long Cycle { get; set; }
            /// <summary>Whether its run is over (or none was given).</summary>
            public bool Finished { get; private set; } = true;

            /// <summary>Runs a pass: settles steps standing first, then waits for its beat, then plays it.</summary>
            public void Run(TutorialGhostPass toRun, int settleSteps)
            {
                pass = toRun;
                settle = settleSteps;
                index = 0;
                running = false;
                Finished = pass == null;
            }

            public override CharacterInputFrame FrameFor(uint tick, MMotionMotor character)
            {
                // Standing before its run, it holds what the recorded character held just before its pass (a button held
                // through the respawn the pass started at, Jump say), so the pass's first frame presses only what it did.
                var idle = new CharacterInputFrame { tick = tick, held = pass != null ? pass.HeldBefore : InputButtons.None };
                if (pass == null) { return idle; }
                if (Finished) { return new CharacterInputFrame { tick = tick }; }
                if (!running)
                {
                    if (settle > 0) { settle--; return idle; }
                    if (Cycle > 0 && Modulo(LevelClock.Tick - pass.StartTick, Cycle) != 0) { return idle; }
                    running = true;
                }
                if (index >= pass.Frames.Count)
                {
                    Finished = true;
                    return new CharacterInputFrame { tick = tick };
                }
                CharacterInputFrame frame = pass.Frames[index++];
                frame.tick = tick;
                return frame;
            }

            private static long Modulo(long a, long b) => ((a % b) + b) % b;
        }
    }
}
