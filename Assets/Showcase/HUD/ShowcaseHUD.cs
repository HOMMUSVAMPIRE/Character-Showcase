using System.Collections.Generic;
using MeridianMotion.Levels;
using MeridianMotion.UI;
using UnityEngine;
using UnityEngine.Events;

namespace MeridianMotion.Showcase.HUD
{
    /// <summary>
    /// The showcase levels' HUD, built on the UI framework (its notifications and world labels): each lap or run a course
    /// timer finishes shown as a notification (a new best as a banner across the middle), and each split it records
    /// (with how far ahead of or behind the best run it is); a marker over each course's start gate, and during a run over
    /// the gate it comes to next (CourseTimer.NextGate), the other courses' then unmarked; a minimap of the level (its
    /// LevelMap, the picture its build bakes), in a corner; a compass along the top, turning with the main camera; a hint
    /// on the first spawn that
    /// the pause menu lists the controls; and a name tag over each NPC (NpcLabel). It knows the level elements (the course
    /// timers, found in the scene as it starts) but nothing of the character: Set Up Scene connects the spawner's On
    /// Character Spawned to ShowControlsHint and its On Npc Spawned to AddNpcLabel, in the showcase's own scenes only.
    /// </summary>
    [AddComponentMenu("Meridian Motion/Showcase/Showcase HUD")]
    public class ShowcaseHUD : MonoBehaviour
    {
        [Header("Laps")]
        [Tooltip("Added to a lap's time when it's the best yet (shown as a banner across the middle)")]
        [SerializeField] private string newBestText = "New best!";
        [Tooltip("A split's notification title, after the course's name ({0} is the split's number, from 1)")]
        [SerializeField] private string splitTitle = "Split {0}";
        [Tooltip("How long (s) a split's notification shows")]
        [Min(0f)] [SerializeField] private float splitSeconds = 2.5f;

        [Header("Course gates")]
        [Tooltip("Whether a marker shows over each course's start gate, and during a run over the gate it comes to next")]
        [SerializeField] private bool markCourseGates = true;
        [Tooltip("How far (m) over the top of its gate a marker is")]
        [Min(0f)] [SerializeField] private float gateMarkerHeight = 0.5f;

        [Header("Minimap")]
        [Tooltip("The minimap shown over the level's map (the package's Minimap); none, or a level with no Level Map, shows none")]
        [SerializeField] private MinimapView minimapPrefab;
        [Tooltip("Where the minimap goes on the screen: its anchor and pivot (0 to 1 across, 0 to 1 up)")]
        [SerializeField] private Vector2 minimapAnchor = new(1f, 1f);
        [Tooltip("How far from its anchor the minimap is (in the canvas's units)")]
        [SerializeField] private Vector2 minimapOffset = new(-40f, -40f);

        [Header("Compass")]
        [Tooltip("The compass shown, turning with the main camera (the package's Compass); none shows none")]
        [SerializeField] private UICompass compassPrefab;
        [Tooltip("Where the compass goes on the screen: its anchor and pivot (0 to 1 across, 0 to 1 up)")]
        [SerializeField] private Vector2 compassAnchor = new(0.5f, 1f);
        [Tooltip("How far from its anchor the compass is (in the canvas's units)")]
        [SerializeField] private Vector2 compassOffset = new(0f, -24f);

        [Header("NPCs")]
        [Tooltip("The name tag put over each NPC (with an NpcLabel on its root)")]
        [SerializeField] private GameObject npcLabelPrefab;

        [Header("Controls hint")]
        [Tooltip("The hint's title, shown as the player's character first spawns")]
        [SerializeField] private string controlsHintTitle = "Controls";
        [Tooltip("The hint's message")]
        [TextArea] [SerializeField] private string controlsHintMessage = "Escape pauses the game: the pause menu's Controls tab lists every control.";
        [Tooltip("How long (s) the hint shows")]
        [Min(0f)] [SerializeField] private float controlsHintSeconds = 8f;

        private readonly List<(CourseTimer timer, UnityAction<float, bool> listener, System.Action<int, float, float> splits)> listening = new();
        private bool hintShown;
        // Each course's marker and the gate it's over (null: none).
        private readonly Dictionary<CourseTimer, (WorldMarker marker, TimingGate gate)> gateMarkers = new();

        /// <summary>The name tag prefab.</summary>
        public GameObject NpcLabelPrefab { get => npcLabelPrefab; set => npcLabelPrefab = value; }
        /// <summary>Added to a lap's time when it's the best yet.</summary>
        public string NewBestText => newBestText;
        /// <summary>The minimap prefab, and the minimap shown (null: none).</summary>
        public MinimapView MinimapPrefab { get => minimapPrefab; set => minimapPrefab = value; }
        public MinimapView Minimap { get; private set; }
        /// <summary>The compass prefab, and the compass shown (null: none).</summary>
        public UICompass CompassPrefab { get => compassPrefab; set => compassPrefab = value; }
        public UICompass Compass { get; private set; }
        /// <summary>Whether markers show over the courses' gates.</summary>
        public bool MarkCourseGates { get => markCourseGates; set => markCourseGates = value; }
        /// <summary>The gate a course's marker is over (null: none).</summary>
        public TimingGate MarkedGate(CourseTimer timer) => gateMarkers.TryGetValue(timer, out var entry) && entry.marker != null ? entry.gate : null;
        /// <summary>The controls hint's title.</summary>
        public string ControlsHintTitle => controlsHintTitle;

        private void Start()
        {
            foreach (CourseTimer timer in FindObjectsByType<CourseTimer>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { Listen(timer); }
            ShowMinimap(LevelMap.Find());
        }

        /// <summary>Shows the minimap over the level's map (once; none without a map, a prefab or a UI Manager).</summary>
        public void ShowMinimap(LevelMap map)
        {
            if (Minimap != null || map == null || map.Picture == null || minimapPrefab == null) { return; }
            if (UIManager.instance == null || UIManager.instance.defaultCanvas == null) { return; }
            Minimap = Instantiate(minimapPrefab, UIManager.instance.defaultCanvas, false);
            if (Minimap.transform is RectTransform rect)
            {
                rect.anchorMin = rect.anchorMax = rect.pivot = minimapAnchor;
                rect.anchoredPosition = minimapOffset;
            }
            Minimap.Source = new LevelMapSource(map);
        }

        // The compass, made on the default canvas the first time there's a camera to read, turned to the main camera's heading.
        private void TurnCompass()
        {
            Camera main = Camera.main;
            if (compassPrefab == null || main == null) { return; }
            if (Compass == null)
            {
                if (UIManager.instance.defaultCanvas == null) { return; }
                Compass = Instantiate(compassPrefab, UIManager.instance.defaultCanvas, false);
                if (Compass.transform is RectTransform rect)
                {
                    rect.anchorMin = rect.anchorMax = rect.pivot = compassAnchor;
                    rect.anchoredPosition = compassOffset;
                }
            }
            float heading = UICompass.HeadingOf(main.transform.forward);
            if (!Mathf.Approximately(heading, Compass.Heading)) { Compass.Heading = heading; }
        }

        /// <summary>A level map as a minimap's source (the UI's IMinimapSource: the UI knows nothing of the level).</summary>
        public sealed class LevelMapSource : IMinimapSource
        {
            private readonly LevelMap map;

            public LevelMapSource(LevelMap map) => this.map = map;

            public Texture Map => map != null ? map.Picture : null;
            public Rect WorldBounds => map != null ? map.Ground : default;
        }

        private void OnDestroy()
        {
            // What it made on the UI's canvases goes with it.
            foreach (var entry in gateMarkers.Values) { if (entry.marker != null) { entry.marker.Close(); } }
            gateMarkers.Clear();
            if (Minimap != null) { Destroy(Minimap.gameObject); }
            if (Compass != null) { Destroy(Compass.gameObject); }
            foreach ((CourseTimer timer, UnityAction<float, bool> listener, System.Action<int, float, float> splits) in listening)
            {
                if (timer == null) { continue; }
                timer.OnLapFinished.RemoveListener(listener);
                timer.SplitPassed -= splits;
            }
            listening.Clear();
        }

        private void Update()
        {
            if (UIManager.instance == null) { return; }
            TurnCompass();
            bool anyRunning = false;
            foreach (var entry in listening) { if (entry.timer != null && entry.timer.IsRunning) { anyRunning = true; break; } }
            foreach (var entry in listening)
            {
                CourseTimer timer = entry.timer;
                if (timer == null) { continue; }
                TimingGate gate = markCourseGates && timer.isActiveAndEnabled && (!anyRunning || timer.IsRunning) ? timer.NextGate : null;
                MarkGate(timer, gate);
            }
        }

        // Puts the course's marker over the gate (opening one if it has none), or closes it for none.
        private void MarkGate(CourseTimer timer, TimingGate gate)
        {
            gateMarkers.TryGetValue(timer, out var entry);
            if (entry.marker != null && entry.gate == gate) { return; }
            if (gate == null)
            {
                if (entry.marker != null) { entry.marker.Close(); }
                gateMarkers.Remove(timer);
                return;
            }
            Vector3 over = OverGate(gate);
            WorldMarker marker = entry.marker != null ? entry.marker : WorldMarker.Open(over);
            if (marker == null) { return; }
            marker.Mark(over);
            gateMarkers[timer] = (marker, gate);
        }

        // Over the gate's top (its collider's, else its position).
        private Vector3 OverGate(TimingGate gate)
        {
            if (!gate.TryGetComponent(out Collider collider)) { return gate.transform.position + Vector3.up * gateMarkerHeight; }
            Bounds bounds = collider.bounds;
            return new Vector3(bounds.center.x, bounds.max.y + gateMarkerHeight, bounds.center.z);
        }

        /// <summary>Shows the timer's finished laps and splits (Start does it for every timer in the scene; this, for one added later).</summary>
        public void Listen(CourseTimer timer)
        {
            if (timer == null || listening.Exists(entry => entry.timer == timer)) { return; }
            UnityAction<float, bool> listener = (time, best) => LapFinished(timer, time, best);
            System.Action<int, float, float> splits = (index, time, best) => SplitPassed(timer, index, time, best);
            timer.OnLapFinished.AddListener(listener);
            timer.SplitPassed += splits;
            listening.Add((timer, listener, splits));
        }

        /// <summary>Shows a split: its course and number, its time, and how far ahead of (-) or behind (+) the best run it is, if there's one.</summary>
        public void SplitPassed(CourseTimer timer, int index, float time, float bestRunsTime)
        {
            if (UIManager.instance == null) { return; }
            string course = timer != null ? timer.CourseName : "";
            string message = Clock(time);
            if (bestRunsTime > 0f) { message += $"  ({(time - bestRunsTime >= 0f ? "+" : "-")}{Mathf.Abs(time - bestRunsTime):0.00})"; }
            UIManager.instance.ShowNotification($"{course} {string.Format(splitTitle, index + 1)}", message, splitSeconds);
        }

        /// <summary>Shows a finished lap: its course and time, a new best as a banner across the middle.</summary>
        public void LapFinished(CourseTimer timer, float time, bool best)
        {
            if (UIManager.instance == null) { return; }
            string course = timer != null ? timer.CourseName : "";
            if (best) { UIManager.instance.ShowNotification(course, $"{Clock(time)}  {newBestText}", 0f, Notifications.Location.Center, Notifications.Type.Center); }
            else { UIManager.instance.ShowNotification(course, Clock(time)); }
        }

        /// <summary>The first time it's called (the player's character's first spawn), shows the controls hint.</summary>
        public void ShowControlsHint(Transform character)
        {
            if (hintShown || UIManager.instance == null) { return; }
            hintShown = true;
            UIManager.instance.ShowNotification(controlsHintTitle, controlsHintMessage, controlsHintSeconds);
        }

        /// <summary>Puts a name tag over the NPC (for the spawner's On Npc Spawned: a persistent listener returns nothing).</summary>
        public void AddNpcLabel(Transform npc, string npcName) => NpcLabel.Open(npcLabelPrefab, npc, npcName);

        // A time as minutes, seconds and hundredths, as the course timers show it.
        private static string Clock(float seconds) => $"{(int)(seconds / 60f)}:{seconds % 60f:00.00}";
    }
}
