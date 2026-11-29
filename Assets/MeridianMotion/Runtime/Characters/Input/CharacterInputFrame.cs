using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace MeridianMotion.Characters
{
    /// <summary>The buttons a character's input can hold, as flags (see CharacterInputFrame.held).</summary>
    [Flags]
    public enum InputButtons : uint
    {
        None = 0,
        Jump = 1 << 0,
        Dash = 1 << 1,
        Sprint = 1 << 2,
        Crouch = 1 << 3,
        Roll = 1 << 4,
        Interact = 1 << 5,
        /// <summary>Defined in the input actions, read by nothing yet.</summary>
        Attack = 1 << 6,
    }

    /// <summary>
    /// The character's buttons, each with the input action read for it (by name, in the player's action map), in the order
    /// the movement takes them: what the input frame (Holding), the movement's input state (InputState) and the player's
    /// reader (PlayerInputReader) all go through. A new button is a flag in InputButtons, a field on StepInputs (and its
    /// case in StepInputs' indexer), and a line here. A flag's bit is saved in recorded frames: never renumber one.
    /// </summary>
    public static class CharacterButtons
    {
        public static readonly (InputButtons flag, string action)[] All =
        {
            (InputButtons.Jump, "Jump"),
            (InputButtons.Dash, "Dash"),
            (InputButtons.Sprint, "Sprint"),
            (InputButtons.Crouch, "Crouch"),
            (InputButtons.Roll, "Roll"),
            // Grabbing objects to push or pull is the Interact button, held.
            (InputButtons.Interact, "Interact"),
            // Read into the frame, but StepInputs has no field for it: nothing uses it yet (kept for a combat system, later).
            (InputButtons.Attack, "Attack"),
        };
    }

    /// <summary>
    /// What a character's input is doing for one physics step (tick): its move input, where it's looking, and which
    /// buttons are held. Nothing derived from earlier steps (a press, how long a button's been held): the character works
    /// that out from successive frames (see InputState), so a frame says only what the player is doing, and the same
    /// frames always give the same movement, whatever the frame rate they were made at.
    /// </summary>
    /// <remarks>
    /// Unmanaged (blittable: fixed-size fields, no references), so frames can be copied, kept in a ring (InputRecording),
    /// written to a file, compared, and sent as they are. Keep it so: InputRecording requires it at compile time.
    /// </remarks>
    [Serializable]
    [StructLayout(LayoutKind.Sequential)]
    public struct CharacterInputFrame : IEquatable<CharacterInputFrame>
    {
        /// <summary>The physics step it's for (the character's MMotionMotor.Tick when it's stepped).</summary>
        public uint tick;
        /// <summary>The move input on the ground plane (x right, y forward, each -1 to 1), relative to the look (turned by its yaw).</summary>
        public Vector2 move;
        /// <summary>
        /// The way the character's input looks: its yaw (degrees about up, 0 along +Z) and pitch (degrees, up positive). The
        /// move input is relative to it, and steering in three dimensions (underwater) follows its pitch too. A player's
        /// is their camera's; an AI's, its own aim.
        /// </summary>
        public float lookYaw, lookPitch;
        /// <summary>The buttons held.</summary>
        public InputButtons held;

        /// <summary>The look as a rotation: turned lookYaw about up, then lookPitch up, with no roll.</summary>
        public readonly Quaternion Look => Quaternion.Euler(-lookPitch, lookYaw, 0f);

        /// <summary>This frame, looking along the rotation given (its yaw and pitch; a roll is dropped).</summary>
        public readonly CharacterInputFrame LookingAlong(Quaternion rotation)
        {
            CharacterInputFrame frame = this;
            Vector3 euler = rotation.eulerAngles;
            frame.lookYaw = euler.y;
            // Euler pitch is 0 to 360, down positive: as degrees up, -90 to 90.
            frame.lookPitch = -Mathf.DeltaAngle(0f, euler.x);
            return frame;
        }

        /// <summary>Whether any of the buttons given is held.</summary>
        public readonly bool Holds(InputButtons buttons) => (held & buttons) != 0;

        /// <summary>
        /// A frame of scripted input: the move input and which of its buttons are down. Its buttons' timings (presses, hold
        /// durations) aren't carried: the character works them out from successive frames. Allocates nothing.
        /// </summary>
        public static CharacterInputFrame Holding(StepInputs inputs, uint tick)
        {
            var frame = new CharacterInputFrame { tick = tick };
            if (inputs == null) { return frame; }
            frame.move = new Vector2(inputs.movementVector.x, inputs.movementVector.z);
            foreach ((InputButtons flag, string _) in CharacterButtons.All)
            {
                if (Down(inputs[flag])) { frame.held |= flag; }
            }
            return frame;
        }

        private static bool Down(InputButton button) => button != null && button.held;

        public readonly bool Equals(CharacterInputFrame other) =>
            tick == other.tick && move.Equals(other.move) && lookYaw.Equals(other.lookYaw) && lookPitch.Equals(other.lookPitch) && held == other.held;

        public override readonly bool Equals(object obj) => obj is CharacterInputFrame other && Equals(other);
        public override readonly int GetHashCode() => HashCode.Combine(tick, move, lookYaw, lookPitch, held);
        public override readonly string ToString() => $"tick {tick}: move {move}, look ({lookYaw:0.#}, {lookPitch:0.#}), held {held}";
    }
}
