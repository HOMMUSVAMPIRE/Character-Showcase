using UnityEngine;
using UnityEngine.Events;

namespace MeridianMotion.Levels
{
    /// <summary>
    /// A designer's responses to a switch (the LevelSwitch on this object or a parent): a light turned on, a sound, a
    /// door of a game's own. A component of its own, so a switch nobody listens to carries no events. It listens to
    /// LevelSwitch.AnyUsed and AnyChanged and raises its events for its own switch. The level's movement never depends on
    /// these: what a character can get to goes by the switch's IsOn (a SwitchedGate reads it), so a response here is only
    /// something to see or hear.
    /// </summary>
    [AddComponentMenu("Meridian Motion/Levels/Level Switch Events")]
    public class LevelSwitchEvents : MonoBehaviour
    {
        [Tooltip("The switch these respond to. None: the one on this object or a parent")]
        [SerializeField] private LevelSwitch levelSwitch;
        [Tooltip("Raised whenever the switch is used")]
        [SerializeField] private UnityEvent onUsed = new();
        [Tooltip("Raised as the switch goes on")]
        [SerializeField] private UnityEvent onTurnedOn = new();
        [Tooltip("Raised as the switch goes off (a Momentary switch by itself, when its hold runs out)")]
        [SerializeField] private UnityEvent onTurnedOff = new();

        /// <summary>The switch these respond to.</summary>
        public LevelSwitch Switch => levelSwitch != null ? levelSwitch : levelSwitch = GetComponentInParent<LevelSwitch>();
        public UnityEvent OnUsed => onUsed;
        public UnityEvent OnTurnedOn => onTurnedOn;
        public UnityEvent OnTurnedOff => onTurnedOff;

        private void OnEnable()
        {
            LevelSwitch.AnyUsed += HandleUsed;
            LevelSwitch.AnyChanged += HandleChanged;
        }

        private void OnDisable()
        {
            LevelSwitch.AnyUsed -= HandleUsed;
            LevelSwitch.AnyChanged -= HandleChanged;
        }

        private void HandleUsed(LevelSwitch used)
        {
            if (used == Switch) { onUsed.Invoke(); }
        }

        private void HandleChanged(LevelSwitch changed)
        {
            if (changed != Switch) { return; }
            if (changed.IsOn) { onTurnedOn.Invoke(); }
            else { onTurnedOff.Invoke(); }
        }
    }
}
