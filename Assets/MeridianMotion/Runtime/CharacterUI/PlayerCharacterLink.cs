using MeridianMotion.Characters;
using MeridianMotion.UI;
using UnityEngine;

namespace MeridianMotion.CharacterUI
{
    /// <summary>
    /// What the bridges between the player's character and the HUD share: the character they show (set, or else the
    /// scene spawner's player, once it spawns) and its motor; and putting a HUD widget's prefab on the UI Manager's
    /// default canvas, anchored where the bridge says (the widgets have no place of their own).
    /// </summary>
    public abstract class PlayerCharacterLink : MonoBehaviour
    {
        [Tooltip("The character it shows (empty: the scene spawner's player, once it spawns)")]
        [SerializeField] private MMotionCharacter character;

        private CharacterSpawner spawner;
        private MMotionMotor motor;

        /// <summary>The character it shows.</summary>
        public MMotionCharacter Character { get => character; set { character = value; motor = null; } }

        /// <summary>The character's motor, while it has one that's on (else null).</summary>
        protected MMotionMotor Motor
        {
            get
            {
                if (motor == null && character != null) { motor = character.GetComponent<MMotionMotor>(); }
                return motor != null && motor.isActiveAndEnabled ? motor : null;
            }
        }

        protected virtual void Start()
        {
            if (character != null) { return; }
            spawner = FindAnyObjectByType<CharacterSpawner>();
            if (spawner == null) { return; }
            spawner.CharacterSpawned += OnSpawned;
            if (spawner.PlayerCharacter != null) { OnSpawned(spawner.PlayerCharacter); }
        }

        protected virtual void OnDestroy()
        {
            if (spawner != null) { spawner.CharacterSpawned -= OnSpawned; }
        }

        private void OnSpawned(GameObject spawned)
        {
            var target = spawned != null ? spawned.GetComponent<MMotionCharacter>() : null;
            if (target != null && target.ControlledBy == ControlledBy.LocalPlayer) { Character = target; }
        }

        /// <summary>
        /// The prefab's instance on the UI Manager's default canvas, its anchor and pivot at anchor (0 to 1 across the
        /// screen) and offset from there (in the canvas's units); null without a prefab or a UI Manager.
        /// </summary>
        protected static T Place<T>(T prefab, Vector2 anchor, Vector2 offset) where T : Component
        {
            if (prefab == null || UIManager.instance == null || UIManager.instance.defaultCanvas == null) { return null; }
            T placed = Instantiate(prefab, UIManager.instance.defaultCanvas, false);
            if (placed.transform is RectTransform rect)
            {
                rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
                rect.anchoredPosition = offset;
            }
            return placed;
        }
    }
}
