using System;
using System.Collections.Generic;
using System.IO;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using UnityEngine;

namespace MeridianMotion.Showcase.TutorialRing
{
    /// <summary>
    /// Records clean passes through the Tutorial Ring's lessons, for their ghosts (LessonGhost), on the player's character
    /// (added by TutorialRingSetup). A pass starts when the character is respawned at a lesson's checkpoint (a respawn
    /// starts it standing still where its ghost will start: TutorialRingDevKeys' Restart Lesson Key does it), or when told
    /// to (BeginPass), and records every step's input frame. It's kept (LastPass, PassRecorded) if the character leaves the
    /// lesson's zone through its far end having done the lesson (its Clears On event, or crossing it, for a lesson that
    /// Clears On Leaving Ahead); leaving any other way, or a respawn, drops it. Save writes a pass to a file a
    /// TutorialGhostCatalog can list.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Meridian Motion/Showcase/Tutorial Ghost Recorder")]
    public class TutorialGhostRecorder : MonoBehaviour
    {
        [Tooltip("The longest pass it records (seconds): longer, it's dropped")]
        [Min(1f)] [SerializeField] private float maxSeconds = 90f;

        private MMotionCharacter character;
        private MMotionMotor motor;
        private TutorialLessonCatalog catalog;
        // The pass under way (lesson is null between passes).
        private TutorialLesson lesson;
        private LessonZone zone;
        private InputRecording frames;
        private long startTick;
        private Vector3 startFeet;
        private Quaternion startFacing;
        private bool done;
        // The buttons held on the last step (kept whether or not a pass is under way), and on the step before the pass's start.
        private InputButtons lastHeld, heldBefore;
        private readonly Dictionary<string, TutorialGhostPass> passes = new();

        /// <summary>Raised when a pass is kept (the character left its lesson's zone through its far end, the lesson done).</summary>
        public event Action<TutorialGhostPass> PassRecorded;

        /// <summary>The lesson whose pass is under way (null if none).</summary>
        public string Recording => lesson?.id;

        /// <summary>The last pass kept through the lesson with this id (null if none yet).</summary>
        public TutorialGhostPass LastPass(string lessonId) => lessonId != null && passes.TryGetValue(lessonId, out TutorialGhostPass pass) ? pass : null;

        /// <summary>The last pass kept, through any lesson (null if none yet).</summary>
        public TutorialGhostPass Latest { get; private set; }

        /// <summary>Records this character's passes through the catalog's lessons.</summary>
        public void Follow(MMotionCharacter followed, TutorialLessonCatalog lessons)
        {
            Unfollow();
            character = followed;
            catalog = lessons;
            if (character == null) { return; }
            motor = character.GetComponent<MMotionMotor>();
            character.BeforeStep += OnBeforeStep;
            if (motor != null) { motor.MovementEventRaised += OnMovementEvent; }
            Checkpoint.Respawned += OnRespawned;
            LevelPresence.VolumeExited += OnVolumeExited;
        }

        private void Unfollow()
        {
            if (character != null) { character.BeforeStep -= OnBeforeStep; }
            if (motor != null) { motor.MovementEventRaised -= OnMovementEvent; }
            Checkpoint.Respawned -= OnRespawned;
            LevelPresence.VolumeExited -= OnVolumeExited;
            character = null;
            motor = null;
            lesson = null;
        }

        private void OnDestroy() => Unfollow();

        /// <summary>
        /// Starts a pass through the lesson with this id from where the character stands now (feet, facing), which should
        /// be standing still: its ghost starts there. False if the catalog has no such lesson, or the level no zone for it.
        /// </summary>
        public bool BeginPass(string lessonId, Vector3 feet, Quaternion facing)
        {
            lesson = catalog != null ? catalog.Find(lessonId) : null;
            zone = lesson != null ? ZoneOf(lessonId) : null;
            if (lesson == null || zone == null)
            {
                lesson = null;
                return false;
            }
            int capacity = Mathf.CeilToInt(maxSeconds / Time.fixedDeltaTime);
            if (frames == null || frames.Capacity != capacity) { frames = new InputRecording(capacity, Time.fixedDeltaTime); }
            frames.Clear();
            heldBefore = lastHeld;
            startTick = -1;
            startFeet = feet;
            startFacing = facing;
            done = false;
            return true;
        }

        /// <summary>The level's zone for the lesson with this id (null if it has none).</summary>
        public static LessonZone ZoneOf(string lessonId)
        {
            foreach (LessonZone z in FindObjectsByType<LessonZone>(FindObjectsSortMode.None))
            {
                if (z.LessonId == lessonId) { return z; }
            }
            return null;
        }

        private void OnRespawned(IRespawnable who, Checkpoint point)
        {
            if (!ReferenceEquals(who, motor) || point == null) { return; }
            // A respawn at a lesson's checkpoint starts a pass through it (one at any other drops the pass under way).
            if (!BeginPass(point.Id, point.Feet, point.Facing)) { lesson = null; }
        }

        private void OnBeforeStep(MMotionCharacter who, in CharacterInputFrame frame)
        {
            InputButtons held = lastHeld;
            lastHeld = frame.held;
            if (lesson == null) { return; }
            if (frames.Count == 0) { heldBefore = held; }
            if (frames.Count == 0) { startTick = LevelClock.Tick; }
            if (frames.Count >= frames.Capacity)
            {
                lesson = null;  // Too long: dropped.
                return;
            }
            frames.Add(frame);
        }

        private void OnMovementEvent(MovementEvents raised, MovementStep step)
        {
            if (lesson != null && lesson.ClearedBy(raised, step != null ? step.state : CharacterState.None)) { done = true; }
        }

        private void OnVolumeExited(IRespawnable who, LevelVolume volume)
        {
            if (lesson == null || !ReferenceEquals(who, motor) || volume != zone) { return; }
            bool ahead = TutorialLessonTracker.IsPastFarEnd(zone, motor.Feet);
            if (ahead && (done || lesson.clearsOnLeavingAhead) && frames.Count > 0)
            {
                // A copy kept: the recording itself is reused for the next pass.
                var kept = new InputRecording(frames.Count, frames.StepLength);
                for (int i = 0; i < frames.Count; i++) { kept.Add(frames[i]); }
                var pass = new TutorialGhostPass(lesson.id, startTick, startFeet, startFacing, kept, heldBefore);
                passes[lesson.id] = pass;
                Latest = pass;
                PassRecorded?.Invoke(pass);
            }
            lesson = null;
        }

        /// <summary>Writes a pass to folder as [lesson id].ghost.bytes (making the folder), returning the file's path.</summary>
        public static string Save(TutorialGhostPass pass, string folder)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, pass.LessonId + TutorialGhostPass.FileExtension);
            File.WriteAllBytes(path, pass.ToBytes());
            return path;
        }
    }
}
