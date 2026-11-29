using System;
using System.IO;
using System.Text;
using MeridianMotion.Characters;
using UnityEngine;

namespace MeridianMotion.Showcase.TutorialRing
{
    /// <summary>
    /// A clean pass through one of the Tutorial Ring's lessons, for its ghost to run (LessonGhost): where it started (the
    /// feet and facing, standing still), the level's tick its first step was on (so a lesson with moving parts, the roll
    /// lesson's blockers, is run in step with them), and the input frames of every step from there to leaving the lesson's
    /// zone through its far end. Recorded by TutorialGhostRecorder; saved as a .bytes file a TutorialGhostCatalog lists.
    /// </summary>
    public sealed class TutorialGhostPass
    {
        /// <summary>What a pass's file is named with, after its lesson's id: "L06-roll.ghost.bytes" (a .bytes file is a TextAsset).</summary>
        public const string FileExtension = ".ghost.bytes";

        // A file starts with these bytes, then the format version.
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("MMGHOST");
        private const int FormatVersion = 2;  // 2: HeldBefore (a version 1 file reads as holding nothing before).

        /// <summary>The lesson it's a pass through (its id in the lesson catalog).</summary>
        public string LessonId { get; }
        /// <summary>The level's tick (LevelClock.Tick) its first frame's step was on.</summary>
        public long StartTick { get; }
        /// <summary>Where the character's feet were as it started, standing still.</summary>
        public Vector3 StartFeet { get; }
        /// <summary>Which way it faced as it started.</summary>
        public Quaternion StartFacing { get; }
        /// <summary>Its input frames, one a step, from its start.</summary>
        public InputRecording Frames { get; }
        /// <summary>The buttons held on the step before its start (so its ghost, waiting, holds them too: no press it never made).</summary>
        public InputButtons HeldBefore { get; }

        public TutorialGhostPass(string lessonId, long startTick, Vector3 startFeet, Quaternion startFacing, InputRecording frames,
            InputButtons heldBefore = InputButtons.None)
        {
            HeldBefore = heldBefore;
            LessonId = lessonId ?? "";
            StartTick = startTick;
            StartFeet = startFeet;
            StartFacing = startFacing;
            Frames = frames ?? throw new ArgumentNullException(nameof(frames));
        }

        /// <summary>Its file's bytes: the header, its start, then its frames (InputRecording's own format).</summary>
        public byte[] ToBytes()
        {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(Magic);
                writer.Write(FormatVersion);
                writer.Write(LessonId);
                writer.Write(StartTick);
                writer.Write(StartFeet.x); writer.Write(StartFeet.y); writer.Write(StartFeet.z);
                writer.Write(StartFacing.x); writer.Write(StartFacing.y); writer.Write(StartFacing.z); writer.Write(StartFacing.w);
                writer.Write((uint)HeldBefore);
            }
            Frames.Write(stream);
            return stream.ToArray();
        }

        /// <summary>Reads what ToBytes wrote. Throws InvalidDataException if it isn't a pass, or is of another format.</summary>
        public static TutorialGhostPass FromBytes(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            byte[] magic = reader.ReadBytes(Magic.Length);
            if (magic.Length != Magic.Length || Encoding.ASCII.GetString(magic) != Encoding.ASCII.GetString(Magic)) { throw new InvalidDataException("Not a ghost pass."); }
            int version = reader.ReadInt32();
            if (version < 1 || version > FormatVersion) { throw new InvalidDataException($"A ghost pass of format {version}; this reads 1 to {FormatVersion}."); }
            string lesson = reader.ReadString();
            long tick = reader.ReadInt64();
            var feet = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            var facing = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            var heldBefore = version >= 2 ? (InputButtons)reader.ReadUInt32() : InputButtons.None;
            return new TutorialGhostPass(lesson, tick, feet, facing, InputRecording.Read(stream), heldBefore);
        }
    }
}
