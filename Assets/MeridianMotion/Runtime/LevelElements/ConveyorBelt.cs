using UnityEngine;

namespace MeridianMotion.Levels
{
    /// <summary>
    /// A conveyor belt: a surface that carries whatever stands on it along its forward (its local +z) at its speed, as
    /// a moving platform carries what rides it, though it stays where it is. A character standing on it (on a collider on
    /// this object) is moved with it each step (MMotionMotor's ground carry, which reads SurfaceVelocity), and keeps its
    /// speed jumping or walking off it, as off a moving platform. Its speed never changes, so it needs no clock and no saved
    /// state: the same step always moves the same.
    ///
    /// For show, it can slide its stripes along (Stripes: children moved in the render frame, by the level's clock), so
    /// the way it runs reads at a glance.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Meridian Motion/Levels/Conveyor Belt")]
    public class ConveyorBelt : MonoBehaviour
    {
        [Tooltip("How fast (m/s) the belt carries what stands on it, along its forward (its local +z); negative runs it backward")]
        [SerializeField] private float speed = 12f;
        [Tooltip("Stripes slid along with the belt, for show, wrapping round every Stripe Spacing. Optional")]
        [SerializeField] private Transform stripes;
        [Tooltip("How far apart (m) the stripes are: they're slid along and wrapped back by this much, so they seem to run on")]
        [Min(0.01f)] [SerializeField] private float stripeSpacing = 2f;

        private Vector3 stripesHome;
        private bool hasStripesHome;

        /// <summary>How fast (m/s) the belt carries what stands on it along its forward.</summary>
        public float Speed { get => speed; set => speed = value; }
        /// <summary>Stripes slid along with the belt, for show (null for none).</summary>
        public Transform Stripes { get => stripes; set { stripes = value; hasStripesHome = false; } }
        /// <summary>How far apart (m) the stripes are, which they're wrapped back by.</summary>
        public float StripeSpacing { get => stripeSpacing; set => stripeSpacing = Mathf.Max(0.01f, value); }

        /// <summary>The velocity (m/s, world) it carries what stands on it at: its forward times its speed.</summary>
        public Vector3 SurfaceVelocity => transform.forward * speed;

        // Drawn only: the stripes move in the render frame and are never collided with, so they're no part of the movement.
        private void Update()
        {
            if (stripes == null) { return; }
            if (!hasStripesHome)
            {
                stripesHome = stripes.localPosition;
                hasStripesHome = true;
            }
            // By the level's clock (as its moving platforms go), drawn between its steps, so the stripes keep their place in
            // a replay too.
            double seconds = LevelClock.SecondsAt(LevelClock.Tick) + Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime) * Time.fixedDeltaTime;
            float travelled = Mathf.Repeat((float)(seconds * speed), stripeSpacing);
            stripes.localPosition = stripesHome + Vector3.forward * travelled;
        }
    }
}
