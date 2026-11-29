using UnityEngine;

namespace MeridianMotion.Levels
{
    /// <summary>
    /// A top-down picture of the level and the ground it covers, for a minimap: north (world +z) up, its left edge at
    /// Ground's xMin and its bottom edge at Ground's yMin (world z), in metres. A plain level element: it knows nothing
    /// of the UI, whose minimap a HUD feeds from it. The showcase's level builds make it (a picture baked as the level's
    /// built, in its Environment folder).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Meridian Motion/Levels/Level Map")]
    public class LevelMap : MonoBehaviour
    {
        [Tooltip("The level seen from above, north (world +z) up")]
        [SerializeField] private Texture2D picture;
        [Tooltip("The ground the picture covers (x: world x, y: world z, metres)")]
        [SerializeField] private Rect ground = new(-50f, -50f, 100f, 100f);

        public Texture2D Picture { get => picture; set => picture = value; }
        public Rect Ground { get => ground; set => ground = value; }

        /// <summary>The scene's level map (the first found), or null.</summary>
        public static LevelMap Find() => FindAnyObjectByType<LevelMap>();

        /// <summary>Where a world point falls on the picture (0 to 1 across, 0 to 1 up).</summary>
        public Vector2 PictureSpot(Vector3 world) =>
            new(ground.width > 0f ? (world.x - ground.xMin) / ground.width : 0f, ground.height > 0f ? (world.z - ground.yMin) / ground.height : 0f);
    }
}
