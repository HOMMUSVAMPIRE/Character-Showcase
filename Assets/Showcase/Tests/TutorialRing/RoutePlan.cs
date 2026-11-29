using System;
using System.IO;
using UnityEngine;

namespace MeridianMotion.Showcase.Tests.TutorialRing
{
    /// <summary>
    /// A level's route plan (S15), as the Tutorial Ring's script writes it (Tools/LevelSpec/levelspec/route.py, which says
    /// what each field means): the intended way through each section of the level, step by step, in the section's own
    /// frame (z along the way, x across it, y up, absolute). Read with JsonUtility, so a field the plan leaves out keeps
    /// its default here (NaN for an unset number).
    /// </summary>
    [Serializable]
    public sealed class RoutePlan
    {
        /// <summary>The plan's format version this reads (levelspec.route.VERSION).</summary>
        public const int Version = 1;

        public int version;
        public string scene;
        public RouteSection[] sections = Array.Empty<RouteSection>();

        /// <summary>The project's folder for route plans and saved routes.</summary>
        public static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Tools", "LevelSpec", "routes"));

        public static RoutePlan Load(string path)
        {
            RoutePlan plan = JsonUtility.FromJson<RoutePlan>(File.ReadAllText(path));
            if (plan == null || plan.version != Version)
            {
                throw new InvalidDataException($"'{path}' isn't a version {Version} route plan: write it again (Tools/LevelSpec/examples/tutorial_ring.py).");
            }
            return plan;
        }
    }

    /// <summary>One section: from standing on its checkpoint, through its steps; its crossings name the steps that are theirs.</summary>
    [Serializable]
    public sealed class RouteSection
    {
        public string id, eighth, frame, checkpoint, hash;
        /// <summary>Which way through it is: "main" (the intended way), or another ("mastery": an optional line).</summary>
        public string line = "main";
        /// <summary>Another section whose played route this one starts as: its first follows steps, played as that one played them.</summary>
        public string followsSection = "";
        public int follows;
        /// <summary>Whether it goes by the level's clock (it has moving platforms): only one such plays at a time, owning the clock.</summary>
        public bool usesClock;
        public RouteStep[] steps = Array.Empty<RouteStep>();
        public RouteCrossing[] crossings = Array.Empty<RouteCrossing>();

        public RouteCrossing Crossing(string name) => Array.Find(crossings, c => c.name == name);
    }

    /// <summary>One step: where it steers, what it holds and presses, and what ends it.</summary>
    [Serializable]
    public sealed class RouteStep
    {
        public string name = "";
        // Steering: toward a point (to, [x, z]) or along a direction (dir); neither, no move input.
        public float[] to = Array.Empty<float>();
        public float[] dir = Array.Empty<float>();
        public bool sprint = true;
        public string[] hold = Array.Empty<string>();
        // One press of a button: when the feet pass pressAt along the way, pressAfter seconds after the step starts, or
        // pressAfter seconds after the character's state first has pressOn; held pressHold seconds (negative: to the end).
        public string press = "";
        public float pressAt = float.NaN, pressAfter = float.NaN, pressHold = 0.25f;
        public string pressOn = "";
        // A timed press's moment is searched, search seconds either way of its nominal one (RoutePlayer.DefaultSearch if unset).
        public bool timed;
        public float search = float.NaN;
        // No move input until the press (waiting for its moment).
        public bool idleUntilPress;
        // Up a shaft of facing walls, kicking from one to the other (RoutePlayer's kicks).
        public bool kicks;
        public float kickWidth = float.NaN, kickTop = float.NaN;
        // What ends it: every one of these that's set, and its press made.
        public float untilAlong = float.NaN, untilAbove = float.NaN, untilBelow = float.NaN, untilSeconds = float.NaN, untilAfterPress = float.NaN;
        // Within this far (m, across the floor) of to.
        public float untilNear = float.NaN;
        // The feet at least this far across the way (x).
        public float untilAcross = float.NaN;
        public string untilState = "", untilNotState = "", untilEvent = "";
        public bool untilGrounded;
        // The feet put a while (RoutePlayer.StoppedFor): something pushed has met a wall.
        public bool untilStopped;
        // How long it may take (s) before it fails.
        public float max = 10f;
        public string crossing = "";

        public bool HasPress => !string.IsNullOrEmpty(press) || kicks;
    }

    /// <summary>A crossing's moves: the one it's meant for (its steps), and the ones that mustn't get across (variants).</summary>
    [Serializable]
    public sealed class RouteCrossing
    {
        public string name, intended;
        public RouteVariant[] variants = Array.Empty<RouteVariant>();
        public string[] also = Array.Empty<string>();
    }

    /// <summary>
    /// A move that mustn't get across: the crossing's steps without Sprint (noSprint), without some presses (noPress), or
    /// along another direction (dir); or steps of its own (steps), played from the crossing's start instead of its steps
    /// (noSprint, noPress and dir apply to those too, if set).
    /// move is the lock check's name for the move; name, if given, tells it apart from the crossing's other variants of it.
    /// </summary>
    [Serializable]
    public sealed class RouteVariant
    {
        public string move, name = "";
        public bool noSprint;
        public string[] noPress = Array.Empty<string>();
        public float[] dir = Array.Empty<float>();
        public RouteStep[] steps = Array.Empty<RouteStep>();

        /// <summary>What the route's report calls it.</summary>
        public string Label => string.IsNullOrEmpty(name) ? move : name;
    }
}
