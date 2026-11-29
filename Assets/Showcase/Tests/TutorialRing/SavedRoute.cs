using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MeridianMotion.Showcase.Tests.TutorialRing
{
    /// <summary>
    /// A level's saved route (S15): what the route player (RoutePlayer) found playing each section of its plan, kept beside
    /// the plan (RoutePlan.Folder) as [scene].route.json, with each section's played inputs and keyframes as a replay
    /// ([scene]/[section].mmreplay.gz, a Replay, gzipped). A later check replays a section whose plan hash and tuning are unchanged,
    /// keeping its verdicts, and searches only what changed.
    /// </summary>
    [Serializable]
    public sealed class SavedRoute
    {
        public const int Version = 1;

        public int version = Version;
        public string scene;
        public List<SavedSection> sections = new();

        public SavedSection Section(string id) => sections.Find(s => s.id == id);

        public static string PathFor(string scene) => System.IO.Path.Combine(RoutePlan.Folder, $"{scene}.route.json");
        public static string ReplayPath(string scene, string section) => System.IO.Path.Combine(RoutePlan.Folder, scene, $"{section}.mmreplay.gz");

        public static SavedRoute Load(string scene)
        {
            string path = PathFor(scene);
            if (!File.Exists(path)) { return new SavedRoute { scene = scene }; }
            SavedRoute route = JsonUtility.FromJson<SavedRoute>(File.ReadAllText(path));
            return route != null && route.version == Version ? route : new SavedRoute { scene = scene };
        }

        public void Save()
        {
            Directory.CreateDirectory(RoutePlan.Folder);
            File.WriteAllText(PathFor(scene), JsonUtility.ToJson(this, true) + "\n");
        }
    }

    /// <summary>One section as played: its plan's hash and the tuning it was played with, how long it took, its presses, and its crossings' verdicts.</summary>
    [Serializable]
    public sealed class SavedSection
    {
        public string id, eighth, hash, tuning;
        /// <summary>Its plan's line ("main", "mastery"): the tempo report counts the main ones.</summary>
        public string line = "main";
        /// <summary>The check it was played by (RoutePlayer.CheckFingerprint): its verdicts hold for that.</summary>
        public string check = "";
        /// <summary>Why it couldn't be played through (the step it stopped at), or empty.</summary>
        public string failed = "";
        public int frames;
        public float seconds, stepLength;
        /// <summary>The feet at its end, in the level (x, y, z).</summary>
        public float[] end = Array.Empty<float>();
        /// <summary>The frames the feet were noted at (every RoutePlayer.CheckEvery), and the feet at each (x, y, z for each in turn): what a replay is checked against.</summary>
        public List<int> keyframes = new();
        public List<float> keyFeet = new();
        /// <summary>The frame each of its plan's steps started on.</summary>
        public List<int> stepStarts = new();
        /// <summary>The level's moving parts at its start (their paths, StableId's way: "/name#k" from the scene's root), for telling which a replay can't find.</summary>
        public List<string> worldParts = new();
        public List<SavedPress> presses = new();
        public List<SavedCrossing> crossings = new();
    }

    /// <summary>A press of a button other than Sprint (a button going down): what the tempo report counts.</summary>
    [Serializable]
    public sealed class SavedPress
    {
        public string button, step, crossing;
        public int frame;
        public float seconds, along;
    }

    /// <summary>A crossing's verdict: each timed press's window, and whether each move that mustn't got across.</summary>
    [Serializable]
    public sealed class SavedCrossing
    {
        public string name, intended;
        public bool passed;
        public string note = "";
        public List<SavedWindow> windows = new();
        public List<SavedVariant> variants = new();
    }

    /// <summary>
    /// A timed press's window: the steps (from its nominal moment) it was tried at that got across, first to last, and
    /// the one played (the middle). Wide if it spans the reaction window.
    /// </summary>
    [Serializable]
    public sealed class SavedWindow
    {
        public string step, button;
        /// <summary>Why it didn't get across at its moment, if it didn't.</summary>
        public string note = "";
        public int first, last, played, tried;
        public float seconds;
        public bool wide;
    }

    /// <summary>A move that mustn't get across: whether it did (at which step from its nominal press), of how many tries.</summary>
    [Serializable]
    public sealed class SavedVariant
    {
        public string move;
        public bool crossed;
        public int at, tries;
    }
}
