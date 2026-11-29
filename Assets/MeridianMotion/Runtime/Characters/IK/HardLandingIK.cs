using UnityEngine;

namespace MeridianMotion.Characters
{
    /// <summary>
    /// A hard landing, taken in the legs (playtests: the landing roll it replaces felt wrong after some landings,
    /// especially with no input): on landing fast enough, the body drops into a squat and its centre of mass carries on a
    /// moment the way the character was moving (a lean along its inertia), then springs back upright. The feet stay where
    /// HumanoidFootPlacementIK plants them, so lowering the body bends the knees. It's the model's only: the movement lands
    /// as it always does, its momentum neither added to, lost nor overwritten.
    ///
    /// The landing's speed is how fast the character was falling just before it touched down (the animation state's
    /// vertical speed while it was in the air), and Min Impact Speed to Full Impact Speed scales the squat from nothing to
    /// its fullest; the lean also scales with the horizontal speed it landed at, up to Full Lean Speed. Its spring rises to
    /// its deepest at a quarter of Recover Time and has settled by the end of it. A landing into something posed (a slide,
    /// a roll, a vault, a climb) has none, and starting one ends it.
    /// </summary>
    [HumanoidIK(5)]
    [RequireComponent(typeof(HumanoidIK))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Meridian Motion/IK/Hard Landing IK")]
    public class HardLandingIK : AbilityIK
    {
        [Tooltip("How strongly a hard landing squats and leans the body. 0 turns it off.")]
        [Range(0f, 1f)] public float weight = 1f;
        [Tooltip("How fast (m/s, at the character's authored size) the character must be falling as it lands for any squat at all")]
        [Min(0f)] [SerializeField] private float minImpactSpeed = 7f;
        [Tooltip("How fast (m/s, at the character's authored size) a landing gives the fullest squat and lean")]
        [Min(0f)] [SerializeField] private float fullImpactSpeed = 15f;
        [Tooltip("How far (m, at the character's authored size) the body drops at the fullest squat")]
        [Min(0f)] [SerializeField] private float squatDepth = 0.32f;
        [Tooltip("How far (m, at the character's authored size) the body's centre carries on along the way it was moving, at the fullest")]
        [Min(0f)] [SerializeField] private float leanDistance = 0.12f;
        [Tooltip("How far (degrees) the body tips the way it was moving, at the fullest")]
        [Range(0f, 45f)] [SerializeField] private float leanAngle = 14f;
        [Tooltip("How fast (m/s, at the character's authored size) the character must be moving across the ground as it lands for the fullest lean (slower leans less; standing still, none)")]
        [Min(0.01f)] [SerializeField] private float fullLeanSpeed = 8f;
        [Tooltip("Seconds the recovery takes: the squat is deepest a quarter of the way in and gone by the end")]
        [Min(0.05f)] [SerializeField] private float recoverTime = 0.4f;

        // The fastest fall speed (negative: down) of the current free fall, and whether the character is in free fall:
        // in the air and held by nothing (not hanging, climbing, swinging, ziplining, swimming, running or sliding on a wall).
        private float fallSpeed;
        private bool wasInAir;
        // Where the model was last frame, to tell a respawn or teleport (a jump much further than its speed explains).
        private Vector3 lastPosition;
        private bool hasLastPosition;
        // The model's foot placement: the squat goes only as deep as it holds the feet, so they never sink into the floor.
        private HumanoidFootPlacementIK feet;
        // The landing being taken: its strength (0 to 1), its lean (strength 0 to 1, world direction), time into it.
        private float amount, leanShare;
        private Vector3 leanWay;
        private float elapsed = -1f;

        /// <summary>How deep the squat is now, from 0 (upright) to 1 (the fullest), before Weight.</summary>
        public float Squat { get; private set; }
        /// <summary>Whether a hard landing is being taken (squatting or springing back).</summary>
        public bool Recovering => elapsed >= 0f;

        protected override float Weight => weight;
        protected override float FadeTime => 0f;

        protected override void Solve(Animator animator)
        {
            if (stateSource == null || weight <= 0f) { Squat = 0f; return; }
            CharacterAnimationState state = stateSource.AnimationState;
            float dt = DeltaTime;
            float size = animator.isHuman && animator.humanScale > 0f ? animator.humanScale * transform.lossyScale.y : 1f;
            float scale = Mathf.Max(state.speedScale, 1e-4f);  // Its speeds at its size (as authored: 1).
            bool posed = state.sliding || state.rolling || state.vaulting || state.wallClimbing || state.climbing || state.hanging
                         || state.dashing || state.wallRunning || state.onLadder;
            bool held = posed || state.wallSliding || state.swinging || state.ziplining || state.swimming || state.diving || state.grabbing;
            // A respawn or teleport: the model went much further since last frame than its speed explains. Whatever it
            // was falling at before is no landing where it is now.
            bool jumped = hasLastPosition && Vector3.Distance(transform.position, lastPosition) > state.velocity.magnitude * dt * 3f + 1f;
            lastPosition = transform.position;
            hasLastPosition = true;

            if (!state.grounded && !held && !jumped)
            {
                // The fastest down since this free fall began: a fall that began after hanging, swinging or swimming counts
                // only from there (held, or put somewhere new, starts it again, below). Not the last frame's: the step that
                // lands stops the fall a frame before the character counts as grounded, so that frame reads almost none.
                fallSpeed = wasInAir ? Mathf.Min(fallSpeed, state.verticalSpeed) : state.verticalSpeed;
                wasInAir = true;
            }
            else if (held || jumped) { wasInAir = false; }
            else if (wasInAir)
            {
                wasInAir = false;
                // Touched down: as hard as it was falling just before.
                float impact = -fallSpeed / scale;
                float strength = fullImpactSpeed > minImpactSpeed ? Mathf.InverseLerp(minImpactSpeed, fullImpactSpeed, impact) : impact >= minImpactSpeed ? 1f : 0f;
                if (strength > 0f && !posed)
                {
                    amount = strength;
                    Vector3 across = new Vector3(state.velocity.x, 0f, state.velocity.z);
                    leanShare = Mathf.Clamp01(across.magnitude / scale / fullLeanSpeed);
                    leanWay = across.sqrMagnitude > 1e-6f ? across.normalized : Vector3.zero;
                    elapsed = 0f;
                }
            }
            // Taken over by something posed (a slide, a roll), or off the ground again (a jump straight out of it): it ends.
            if (posed || !state.grounded) { elapsed = -1f; }

            if (elapsed < 0f) { Squat = 0f; return; }
            elapsed += dt;
            // A spring that rises from upright to its deepest (1) at a quarter of the recovery, then settles back:
            // x(t) = (t / peak) e^(1 - t / peak). By the end of Recover Time it's under a few per cent; then it's done.
            float peak = recoverTime * 0.25f;
            float u = elapsed / peak;
            float x = u * Mathf.Exp(1f - u);
            if (elapsed >= recoverTime) { x = 0f; elapsed = -1f; }
            Squat = amount * x;

            // Only as deep as foot placement holds the feet (fading in as the character lands): at its weight w, a foot is
            // w of the way from where the body carries it to its goal on the floor, so a deeper squat sinks it.
            if (feet == null) { TryGetComponent(out feet); }
            float held01 = feet != null && feet.enabled ? feet.ActiveWeight : 0f;
            float s = Squat * weight * held01;
            if (s <= 0f) { return; }
            animator.bodyPosition += Vector3.down * (squatDepth * size * s) + leanWay * (leanDistance * size * s * leanShare);
            if (leanWay != Vector3.zero && leanAngle > 0f)
            {
                Vector3 axis = Vector3.Cross(Vector3.up, leanWay);
                animator.bodyRotation = Quaternion.AngleAxis(leanAngle * s * leanShare, axis) * animator.bodyRotation;
            }
        }
    }
}
