using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeridianMotion.Levels
{
    /// <summary>What a switch does when it's used.</summary>
    public enum SwitchKind
    {
        /// <summary>Each use turns it on, or off again (a lever).</summary>
        Toggle,
        /// <summary>A use turns it on for Hold Seconds, then it goes off by itself (a button); a use while on starts the hold again.</summary>
        Momentary,
        /// <summary>The first use turns it on for good; it can't be used again (a shortcut's switch).</summary>
        Once,
    }

    /// <summary>
    /// A switch in the level, used by a character (the Using ability, which finds it through All): a lever that toggles,
    /// a button held on for a while, or a switch that turns on once. What it switches reads whether it's on (IsOn): a
    /// SwitchedGate lists its switches and opens while they're on. It knows nothing about the character (the level never
    /// does). Whether it's on goes by the level's clock (LevelClock): a Momentary switch is on for Hold Seconds from the
    /// tick it was used at, so it goes off on the same step on every machine. Its state is saved with the
    /// level (its SavedLevelPart), so rolling back or a replay's keyframes put it back.
    ///
    /// The character uses it from its front (Forward, its own +Z, points to where the character stands), at its
    /// position. With a Handle, the handle turns by Handle On Angles and moves by Handle On Offset while it's on (a lever's
    /// arm thrown, a button pressed in).
    /// A designer's responses (a light, a sound) go on a LevelSwitchEvents beside it. It can be carried (a child of
    /// a moving platform): it's found by where physics has it.
    /// </summary>
    [RequireComponent(typeof(SavedLevelPart))]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(TickedPlatform.MoveOrder)]
    [AddComponentMenu("Meridian Motion/Levels/Level Switch")]
    public class LevelSwitch : MonoBehaviour
    {
        [Tooltip("A name for the switch, unique in the level: what play logs and level specs name it by")]
        [SerializeField] private string id = "";
        [Tooltip("What a use does: Toggle turns it on or off; Momentary turns it on for Hold Seconds; Once turns it on for good")]
        [SerializeField] private SwitchKind kind = SwitchKind.Toggle;
        [Tooltip("Whether a Toggle switch is on when the level starts")]
        [SerializeField] private bool startsOn;
        [Tooltip("How long (s) a Momentary switch stays on after a use")]
        [Min(0.05f)] [SerializeField] private float holdSeconds = 3f;

        [Header("Look")]
        [Tooltip("What moves to show it's on (a lever's arm, a button's cap). None: nothing moves")]
        [SerializeField] private Transform handle;
        [Tooltip("How the handle turns (degrees, about its own axes) from where it rests when the switch is off, while it's on")]
        [SerializeField] private Vector3 handleOnAngles = new(0f, 0f, -60f);
        [Tooltip("How far (m, along its parent's axes) the handle moves from where it rests when the switch is off, while it's on (a button pressed in)")]
        [SerializeField] private Vector3 handleOnOffset;
        [Tooltip("How quickly the handle follows the switch (per second): higher snaps it over sooner")]
        [Min(0.1f)] [SerializeField] private float handleSpeed = 20f;

        /// <summary>The tick a switch that hasn't been used was used at: never.</summary>
        public const long NeverUsed = long.MinValue / 4;

        private static readonly List<LevelSwitch> active = new();

        /// <summary>What changes as it's used: saved with the level (see SavedLevelPart).</summary>
        private sealed class State
        {
            // Whether a Toggle or Once switch is on (a Momentary's goes by usedTick).
            public bool on;
            public long usedTick = NeverUsed;
            // The tick a Momentary switch last went on (a use while it's on keeps it on, from then).
            public long turnedOnTick = NeverUsed;
            // Whether it was on at its last step, so its going off by itself is raised once.
            public bool wasOn;
        }

        private readonly State state = new();
        private Quaternion handleRest;
        private Vector3 handleRestPosition;

        /// <summary>
        /// Raised as any switch is used (with it), before AnyChanged if the use switched it (static, so a listener hears
        /// every switch's without finding them). LevelSwitchEvents gives one switch's to a designer.
        /// </summary>
        public static event Action<LevelSwitch> AnyUsed;
        /// <summary>Raised as a switch goes on or off (with it: see IsOn), by a use or, for a Momentary one, by itself.</summary>
        public static event Action<LevelSwitch> AnyChanged;

        /// <summary>Every enabled switch, for characters to look for one.</summary>
        public static IReadOnlyList<LevelSwitch> All => active;

        /// <summary>The switch's name, unique in the level.</summary>
        public string Id { get => id; set => id = value ?? ""; }
        /// <summary>What a use does.</summary>
        public SwitchKind Kind { get => kind; set => kind = value; }
        /// <summary>Whether a Toggle switch is on when the level starts (setting it before the level starts puts it so).</summary>
        public bool StartsOn { get => startsOn; set { startsOn = value; if (state.usedTick == NeverUsed) { state.on = state.wasOn = value && kind == SwitchKind.Toggle; } } }
        /// <summary>How long (s) a Momentary switch stays on after a use.</summary>
        public float HoldSeconds { get => holdSeconds; set => holdSeconds = Mathf.Max(0.05f, value); }
        /// <summary>What moves to show it's on (null for nothing).</summary>
        public Transform Handle { get => handle; set { handle = value; RestHandle(); } }
        /// <summary>How the handle turns while it's on (degrees about its own axes).</summary>
        public Vector3 HandleOnAngles { get => handleOnAngles; set => handleOnAngles = value; }
        /// <summary>How far the handle moves while it's on (m, along its parent's axes).</summary>
        public Vector3 HandleOnOffset { get => handleOnOffset; set => handleOnOffset = value; }

        /// <summary>The way it faces, toward where a character stands to use it (unit length).</summary>
        public Vector3 Forward => transform.forward;
        /// <summary>The level's tick it was last used at (NeverUsed if it hasn't been).</summary>
        public long UsedTick => state.usedTick;
        /// <summary>Whether it's on now (at the level's tick).</summary>
        public bool IsOn => IsOnAt(LevelClock.Tick);
        /// <summary>Whether it can be used now: any time, but a Once switch that's been turned on.</summary>
        public bool CanUse => kind != SwitchKind.Once || !state.on;

        /// <summary>Whether it's on at a tick of the level's clock (a Momentary switch for Hold Seconds from its last use).</summary>
        public bool IsOnAt(long tick)
        {
            if (kind != SwitchKind.Momentary) { return state.on; }
            if (state.usedTick == NeverUsed || tick < state.usedTick) { return false; }
            return tick - state.usedTick < HoldTicks;
        }

        /// <summary>How many of the level's steps a Momentary switch stays on for after a use (Hold Seconds, at least one).</summary>
        public long HoldTicks => Math.Max(1L, (long)Math.Ceiling(holdSeconds / LevelClock.StepLength - 1e-4));

        /// <summary>
        /// The tick it last went on or off, as of a tick of the level's clock (NeverUsed if it never has): its last use, or
        /// for a Momentary switch, when it went on, or when its hold ran out. What's switched by it (a SwitchedGate) goes
        /// from this tick, not from when it noticed, so it moves alike however often it looks.
        /// </summary>
        public long ChangedTickAt(long tick)
        {
            if (kind != SwitchKind.Momentary || state.usedTick == NeverUsed) { return state.usedTick; }
            return IsOnAt(tick) ? state.turnedOnTick : state.usedTick + HoldTicks;
        }

        /// <summary>The enabled switch with this id, or null.</summary>
        public static LevelSwitch Find(string switchId)
        {
            for (int i = 0; i < active.Count; i++) { if (active[i].id == switchId) { return active[i]; } }
            return null;
        }

        /// <summary>
        /// Uses the switch (at the level's tick), as its kind says: a Toggle goes on or off, a Momentary goes on for Hold
        /// Seconds, a Once goes on for good. Whether it was used (a Once switch that's on can't be).
        /// </summary>
        public bool Use()
        {
            if (!CanUse) { return false; }
            long tick = LevelClock.Tick;
            if (kind == SwitchKind.Momentary && !IsOnAt(tick)) { state.turnedOnTick = tick; }
            state.usedTick = tick;
            state.on = kind == SwitchKind.Toggle ? !state.on : true;
            AnyUsed?.Invoke(this);
            RaiseIfChanged(tick);
            return true;
        }

        private void RaiseIfChanged(long tick)
        {
            bool now = IsOnAt(tick);
            if (now == state.wasOn) { return; }
            state.wasOn = now;
            AnyChanged?.Invoke(this);
        }

        private void Awake()
        {
            state.on = state.wasOn = startsOn && kind == SwitchKind.Toggle;
            RestHandle();
        }

        // Where the handle rests while the switch is off: where it is as the switch is set up.
        private void RestHandle()
        {
            if (handle == null) { return; }
            handleRest = handle.localRotation;
            handleRestPosition = handle.localPosition;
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
        }

        // A Momentary switch going off by itself is noticed here, at the step it does (before the characters step).
        private void FixedUpdate() => RaiseIfChanged(LevelClock.Tick);

        // Its look only: the handle eased toward where it is while on or off.
        private void Update()
        {
            if (handle == null) { return; }
            bool isOn = IsOn;
            Quaternion target = isOn ? handleRest * Quaternion.Euler(handleOnAngles) : handleRest;
            Vector3 targetPosition = isOn ? handleRestPosition + handleOnOffset : handleRestPosition;
            float t = 1f - Mathf.Exp(-handleSpeed * Time.deltaTime);
            handle.localRotation = Quaternion.Slerp(handle.localRotation, target, t);
            handle.localPosition = Vector3.Lerp(handle.localPosition, targetPosition, t);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, 0.15f);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward * 0.6f);
        }
    }
}
