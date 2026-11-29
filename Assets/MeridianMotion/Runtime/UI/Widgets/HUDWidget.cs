using UnityEngine;

namespace MeridianMotion.UI
{
    /// <summary>
    /// A HUD widget put on the screen: its prefab made on the UI Manager's default canvas as it starts, anchored at Anchor
    /// and Offset (the widgets have no place of their own), and shown or hidden with SetShown, for an event to call (the
    /// camera rig's On Aiming Changed, showing a reticle while aiming). Knows nothing of what calls it.
    /// </summary>
    [AddComponentMenu("Meridian Motion/UI/HUD/HUD Widget")]
    public class HUDWidget : MonoBehaviour
    {
        [Tooltip("The widget made (a reticle, say)")]
        [SerializeField] private GameObject prefab;
        [Tooltip("Where it goes on the screen: its anchor and pivot (0 to 1 across, 0 to 1 up)")]
        [SerializeField] private Vector2 anchor = new(0.5f, 0.5f);
        [Tooltip("How far from its anchor it is (in the canvas's units)")]
        [SerializeField] private Vector2 offset;
        [Tooltip("Whether it shows from the start (else once SetShown(true) is called)")]
        [SerializeField] private bool shownAtStart;

        private bool shown;

        public GameObject Prefab { get => prefab; set => prefab = value; }
        public Vector2 Anchor { get => anchor; set => anchor = value; }
        public bool ShownAtStart { get => shownAtStart; set => shownAtStart = value; }
        /// <summary>The widget made (null until it's started, or without a prefab or a UI Manager).</summary>
        public GameObject Instance { get; private set; }
        /// <summary>Whether it's showing.</summary>
        public bool Shown => shown;

        private void Awake() => shown = shownAtStart;

        private void Start() => Make();

        private void OnDestroy()
        {
            if (Instance != null) { Destroy(Instance); }
        }

        /// <summary>Shows or hides it (for a UnityEvent&lt;bool&gt; to call).</summary>
        public void SetShown(bool show)
        {
            shown = show;
            if (Instance == null) { Make(); }
            if (Instance != null) { Instance.SetActive(shown); }
        }

        private void Make()
        {
            if (Instance != null || prefab == null || UIManager.instance == null || UIManager.instance.defaultCanvas == null) { return; }
            Instance = Instantiate(prefab, UIManager.instance.defaultCanvas, false);
            if (Instance.transform is RectTransform rect)
            {
                rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
                rect.anchoredPosition = offset;
            }
            Instance.SetActive(shown);
        }
    }
}
