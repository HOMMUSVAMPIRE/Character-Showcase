using System;
using System.Collections.Generic;
using MeridianMotion.Characters;
using MeridianMotion.UI;
using UnityEngine;

namespace MeridianMotion.CharacterUI
{
    /// <summary>
    /// The bridge from the player's character's abilities to the HUD's ability bar: a tile for each ability listed (a
    /// movement component, by its class or inspector name, and an icon from the UI's icon library), each frame Active
    /// while it has the character (MovementComponent.IsActive), Cooling Down while its cooldown runs
    /// (MovementComponent.CooldownLeft), Unavailable while the character's movement has it turned off or hasn't got it,
    /// else Ready. The bar is the scene's (Bar), or one made from Bar Prefab on the UI Manager's default canvas, at
    /// Anchor and Offset. Set Up Scene adds one to every scene it sets up.
    /// </summary>
    [AddComponentMenu("Meridian Motion/Character UI/Ability Bar Link")]
    public class AbilityBarLink : PlayerCharacterLink
    {
        /// <summary>An ability on the bar: a movement component (its class name, or its name in the inspector) and its icon.</summary>
        [Serializable]
        public struct Entry
        {
            [Tooltip("The movement component: its class name (\"Dashing\") or its name in the movement's inspector")]
            public string ability;
            [Tooltip("Its icon, by name in the UI's icon library (\"dash\")")]
            public string icon;

            public Entry(string ability, string icon) { this.ability = ability; this.icon = icon; }
        }

        [Header("Abilities")]
        [Tooltip("The abilities shown, in order")]
        [SerializeField] private List<Entry> abilities = new() { new Entry("Dashing", "dash"), new Entry("Rolling", "roll") };

        [Header("Bar")]
        [Tooltip("The ability bar it drives (empty: one made from Bar Prefab)")]
        [SerializeField] private AbilityBar bar;
        [Tooltip("The ability bar made when there's none (the package's Ability Bar)")]
        [SerializeField] private AbilityBar barPrefab;
        [Tooltip("Where a made bar goes on the screen: its anchor and pivot (0 to 1 across, 0 to 1 up)")]
        [SerializeField] private Vector2 anchor = new(0.5f, 0f);
        [Tooltip("How far from its anchor a made bar is (in the canvas's units)")]
        [SerializeField] private Vector2 offset = new(0f, 40f);

        private readonly List<(string id, string iconName)> shown = new();
        private readonly List<MovementComponent> components = new();
        private MovementMode modeShown;
        // Whether the bar is one it made (destroyed with it), not the scene's.
        private bool madeBar;

        /// <summary>The abilities shown, in order.</summary>
        public List<Entry> Abilities => abilities;
        /// <summary>The ability bar it drives.</summary>
        public AbilityBar Bar { get => bar; set { bar = value; modeShown = null; } }
        public AbilityBar BarPrefab { get => barPrefab; set => barPrefab = value; }

        private void Update()
        {
            MMotionMotor motor = Motor;
            if (bar == null && motor != null) { bar = Place(barPrefab, anchor, offset); madeBar = bar != null; }
            if (bar == null) { return; }
            bar.gameObject.SetActive(motor != null);
            if (motor == null) { return; }
            if (modeShown != motor.movementMode || !SameAsShown()) { ShowAbilities(motor); }
            for (int i = 0; i < components.Count; i++)
            {
                MovementComponent component = components[i];
                string id = shown[i].id;
                float left = 0f;
                AbilityTile.State state = component == null || !component.Enabled ? AbilityTile.State.Unavailable
                    : component.IsActive(motor) ? AbilityTile.State.Active
                    : (left = component.CooldownLeft(motor)) > 0f ? AbilityTile.State.CoolingDown : AbilityTile.State.Ready;
                Set(id, state, left);
            }
        }

        // Sets a tile's state when it's changed (or its cooldown's running): not every frame, which would redraw it.
        private void Set(string id, AbilityTile.State state, float left)
        {
            AbilityTile tile = bar.Tile(id);
            if (tile != null && (tile.CurrentState != state || state == AbilityTile.State.CoolingDown)) { tile.SetState(state, left); }
        }

        // Whether the entries are the ones shown (edited in play, they're shown again).
        private bool SameAsShown()
        {
            if (shown.Count != abilities.Count) { return false; }
            for (int i = 0; i < abilities.Count; i++)
            {
                if (shown[i].id != abilities[i].ability || shown[i].iconName != abilities[i].icon) { return false; }
            }
            return true;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (madeBar && bar != null) { Destroy(bar.gameObject); }
        }

        // A tile for each entry, and each entry's component (null if the movement hasn't got it).
        private void ShowAbilities(MMotionMotor motor)
        {
            modeShown = motor.movementMode;
            shown.Clear();
            components.Clear();
            var mode = motor.movementMode as AbilityMovementMode;
            foreach (Entry entry in abilities)
            {
                shown.Add((entry.ability, entry.icon));
                components.Add(mode != null ? Find(mode, entry.ability) : null);
            }
            bar.SetAbilities(shown);
        }

        private static MovementComponent Find(AbilityMovementMode mode, string name)
        {
            foreach (MovementComponent component in mode.Components)
            {
                if (component == null) { continue; }
                Type type = component.GetType();
                if (type.Name == name || MovementComponent.DisplayNameOf(type) == name) { return component; }
            }
            return null;
        }
    }
}
