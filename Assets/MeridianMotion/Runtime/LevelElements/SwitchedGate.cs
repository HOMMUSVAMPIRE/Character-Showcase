using System.Collections.Generic;
using UnityEngine;

namespace MeridianMotion.Levels
{
    /// <summary>
    /// A gate opened by switches (LevelSwitch): while its switches are on (any of them, or with Needs Every Switch all of
    /// them) it moves out of the way by Travel over Open Time, eased, and when they go off it moves back, from wherever
    /// it had got to. Unlike a ShortcutGate it closes again. A kinematic Rigidbody moved as a TickedPlatform is: its pose
    /// a function of the level's clock (LevelClock), from the tick it last turned around and how far open it was then,
    /// set at once before the characters step, and drawn between its last two physics poses. It reads its switches at
    /// the start of each step, so a switch used during a character's step moves it from the next. Its state is
    /// saved with the level (its SavedLevelPart), so rolling back or a replay's keyframes put it back.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(SavedLevelPart))]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(TickedPlatform.MoveOrder)]
    [AddComponentMenu("Meridian Motion/Levels/Switched Gate")]
    public class SwitchedGate : MonoBehaviour
    {
        [Tooltip("The switches that open the gate")]
        [SerializeField] private List<LevelSwitch> switches = new();
        [Tooltip("Whether every switch has to be on to open it; off, any one of them does")]
        [SerializeField] private bool needsEverySwitch;
        [Tooltip("How far the gate moves to open: meters along its own axes (its rotation applies, its scale doesn't)")]
        [SerializeField] private Vector3 travel = new(0f, -4f, 0f);
        [Tooltip("Seconds the gate takes to open all the way, or to close, eased in and out")]
        [Min(0.05f)] [SerializeField] private float openTime = 1f;

        /// <summary>The tick a gate that hasn't moved turned around at: never.</summary>
        public const long NeverChanged = long.MinValue / 4;

        private static readonly List<SwitchedGate> active = new();

        private Rigidbody body;
        private Vector3 startPosition;
        private Quaternion startRotation;

        /// <summary>What changes as it opens and closes: saved with the level (see SavedLevelPart).</summary>
        private sealed class State
        {
            public Vector3 previousPosition, currentPosition;
            // Whether it's opening (else closing), the tick it turned around at, and how far open (0 to 1, before easing)
            // it was then.
            public bool opening;
            public long changedTick = NeverChanged;
            public float openAtChange;
        }

        private readonly State state = new();

        /// <summary>Every enabled gate.</summary>
        public static IReadOnlyList<SwitchedGate> All => active;
        /// <summary>The switches that open it.</summary>
        public List<LevelSwitch> Switches => switches;
        /// <summary>Whether every switch has to be on to open it (else any one does).</summary>
        public bool NeedsEverySwitch { get => needsEverySwitch; set => needsEverySwitch = value; }
        /// <summary>How far it moves to open, along its own axes.</summary>
        public Vector3 Travel { get => travel; set => travel = value; }
        /// <summary>Seconds it takes to open or close.</summary>
        public float OpenTime { get => openTime; set => openTime = Mathf.Max(0.05f, value); }
        /// <summary>Whether it's opening (or open), rather than closing (or shut).</summary>
        public bool IsOpening => state.opening;
        /// <summary>How far open it is now, 0 (shut) to 1 (open), before easing.</summary>
        public float Openness => OpennessAt(LevelClock.Tick);

        /// <summary>Whether its switches say it should be open: any of them on, or with Needs Every Switch all of them.</summary>
        public bool SwitchesOn()
        {
            bool any = false;
            for (int i = 0; i < switches.Count; i++)
            {
                LevelSwitch s = switches[i];
                if (s == null) { continue; }
                bool on = s.IsOn;
                if (on) { any = true; }
                else if (needsEverySwitch) { return false; }
            }
            return any;
        }

        /// <summary>The latest tick, by tick, that one of its switches went on or off (tick itself if none says), and no earlier than it last turned around.</summary>
        private long LatestChange(long tick)
        {
            long latest = LevelSwitch.NeverUsed;
            for (int i = 0; i < switches.Count; i++)
            {
                if (switches[i] == null) { continue; }
                long changed = switches[i].ChangedTickAt(tick);
                if (changed <= tick && changed > latest) { latest = changed; }
            }
            if (latest == LevelSwitch.NeverUsed) { return tick; }
            return state.changedTick != NeverChanged && latest < state.changedTick ? state.changedTick : latest;
        }

        /// <summary>How far open it is at a tick of the level's clock, 0 to 1 (before easing).</summary>
        public float OpennessAt(long tick)
        {
            if (state.changedTick == NeverChanged) { return state.openAtChange; }
            float moved = (float)(LevelClock.SecondsAt(tick - state.changedTick) / openTime);
            return Mathf.Clamp01(state.openAtChange + (state.opening ? moved : -moved));
        }

        /// <summary>Where the gate is at a tick of the level's clock.</summary>
        public Vector3 PositionAt(long tick) => startPosition + startRotation * travel * Mathf.SmoothStep(0f, 1f, OpennessAt(tick));

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            // Drawn between its physics poses here (see Update), as a TickedPlatform is.
            body.interpolation = RigidbodyInterpolation.None;
            startPosition = state.previousPosition = state.currentPosition = body.position;
            startRotation = body.rotation;
        }

        // Open from the start if its switches start on (a lever that starts on), rather than opening as the level starts.
        private void Start()
        {
            if (state.changedTick != NeverChanged) { return; }
            state.opening = SwitchesOn();
            state.openAtChange = state.opening ? 1f : 0f;
        }

        private void OnEnable()
        {
            if (!active.Contains(this)) { active.Add(this); }
            SavedLevelPart.Keep(this, state);
        }

        private void OnDisable()
        {
            active.Remove(this);
            SavedLevelPart.Drop(this, state);
            if (body != null) { transform.position = state.currentPosition; }
        }

        // Turned around if its switches say so, then moved to where it is at this step at once, before the characters
        // step (see TickedPlatform.FixedUpdate for why).
        private void FixedUpdate()
        {
            long tick = LevelClock.Tick;
            bool shouldOpen = SwitchesOn();
            if (shouldOpen != state.opening)
            {
                // Turned around from the tick its switches changed, not this one: however many steps it took to notice
                // (none in the game, where each physics step is a tick of the clock; more where steps don't tick it).
                long at = LatestChange(tick);
                state.openAtChange = OpennessAt(at);
                state.changedTick = at;
                state.opening = shouldOpen;
            }
            state.previousPosition = state.currentPosition;
            state.currentPosition = PositionAt(tick);
            // Still only if its transform is where it is too: a render frame's drawing between its last two poses (Update)
            // leaves it partway, and the physics step would take the body there from it, a step short, for as many steps
            // as frames fell between them (so a stopped gate's pose went by the frame rate).
            if (state.currentPosition == state.previousPosition && body.position == state.currentPosition && transform.position == state.currentPosition) { return; }
            body.position = state.currentPosition;
            transform.position = state.currentPosition;
        }

        private void Update()
        {
            if (state.previousPosition == state.currentPosition) { return; }
            float t = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            transform.position = Vector3.Lerp(state.previousPosition, state.currentPosition, t);
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 start = Application.isPlaying ? startPosition : transform.position;
            Quaternion rotation = Application.isPlaying ? startRotation : transform.rotation;
            Gizmos.color = new Color(0.3f, 0.8f, 1f);
            Gizmos.DrawLine(start, start + rotation * travel);
            foreach (LevelSwitch s in switches) { if (s != null) { Gizmos.DrawLine(start, s.transform.position); } }
        }
    }
}
