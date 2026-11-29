"""Tests of the playtest analysis tool (Tools/Playtest/analyse_replays.py), on small replays written here.

The replays are written as the game writes them (Replay.Write, InputRecording.Write: see write_replay), so these tests
need no Unity. If either format changes, change write_replay with it, and the tool's reader.

Run from the repository root:  python3 -m unittest discover -s Tools/Playtest/tests
"""

import io
import gzip
import json
import math
import struct
import sys
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import analyse_replays as tool  # noqa: E402

STEP = 0.02


def _string(text: str) -> bytes:
    # BinaryWriter.Write(string): a 7-bit encoded length, then UTF-8.
    data = text.encode("utf-8")
    length, out = len(data), bytearray()
    while True:
        byte = length & 0x7F
        length >>= 7
        out.append(byte | (0x80 if length else 0))
        if not length:
            return bytes(out) + data


def write_replay(path, keyframes, frames, scene="Test", build="test build", step=STEP, recorded=638000000000000000):
    """A .mmreplay as Replay.Write writes one. keyframes: (frame, position); frames: (move, held)."""
    out = bytearray(b"MMREPLAY")
    out += struct.pack("<i", 1)
    out += _string(scene)
    out += struct.pack("<Q", recorded)
    out += _string(build)
    out += struct.pack("<i", len(keyframes))
    for frame, position in keyframes:
        # The character state: StateSerializer's magic and version, some of the graph, then position and rotation.
        character = b"CSCS" + struct.pack("<i", 1) + bytes(37) + struct.pack("<3f", *position) + struct.pack("<4f", 0, 0, 0, 1)
        world = b"CSWS" + struct.pack("<i", 1)
        out += struct.pack("<iq", frame, frame)
        out += struct.pack("<i", len(character)) + character
        out += struct.pack("<i", len(world)) + world
    out += b"CSIR" + struct.pack("<ifQi", 1, step, 0, len(frames))
    for tick, (move, held) in enumerate(frames):
        out += struct.pack("<I4fI", tick, move[0], move[1], 0.0, 0.0, held)
    Path(path).write_bytes(bytes(out))


# A small level: a face turned 90 degrees (its +z is the world's +x), with a lesson and two course stretches placed
# along it, each 20 m long; a start checkpoint (the hub) away from them; a shortcut whose trigger is at the course's end
# and whose gate is back toward the hub.
SPEC = {
    "format": "meridian-motion-level-spec", "version": 1, "name": "Test Level", "scene": "Assets/Scenes/Test.unity",
    "parts": [
        {"name": "Ground", "pieces": [
            {"piece": "Group", "parent": "", "name": "Ring"},
            {"piece": "HazardVolume", "parent": "Ring", "name": "Fall", "centre": [0, 1, 0], "size": [400, 6, 400]},
            {"piece": "Checkpoint", "parent": "Ring", "id": "hub", "feet": [0, 10, -50], "yaw": 0, "size": [10, 3, 10], "start": True},
        ]},
        {"name": "Face", "pieces": [
            {"piece": "Turned", "parent": "Ring", "name": "Face A", "yaw": 90},
            {"piece": "Placed", "parent": "Ring/Face A", "name": "L01-move", "position": [0, 0, 0], "yaw": 0},
            {"piece": "Checkpoint", "parent": "Ring/Face A/L01-move", "id": "L01-move", "feet": [0, 10, 1], "yaw": 0, "size": [12, 3, 2]},
            {"piece": "LessonZone", "parent": "Ring/Face A/L01-move", "lesson": "L01-move", "centre": [0, 14.5, 10], "size": [14, 15, 20]},
            {"piece": "Placed", "parent": "Ring/Face A", "name": "L02-jump", "position": [0, 0, 100], "yaw": 0},
            {"piece": "LessonZone", "parent": "Ring/Face A/L02-jump", "lesson": "L02-jump", "centre": [0, 14.5, 10], "size": [14, 15, 20]},
            {"piece": "Placed", "parent": "Ring/Face A", "name": "Stretch 1", "position": [0, 0, 20], "yaw": 0},
            {"piece": "Platform", "parent": "Ring/Face A/Stretch 1", "name": "Deck", "x0": -6, "x1": 6, "z0": 0, "z1": 20, "y0": 9, "top": 10},
            {"piece": "TimingGate", "parent": "Ring/Face A/Stretch 1", "course": "Agility", "role": "start", "a": [-5, 2], "b": [5, 2], "floor": 10, "approach": [0, 1]},
            {"piece": "Placed", "parent": "Ring/Face A", "name": "Stretch 2", "position": [0, 0, 40], "yaw": 0},
            {"piece": "Platform", "parent": "Ring/Face A/Stretch 2", "name": "Deck", "x0": -6, "x1": 6, "z0": 0, "z1": 20, "y0": 9, "top": 10},
            {"piece": "TimingGate", "parent": "Ring/Face A/Stretch 2", "course": "Agility", "role": "split", "a": [-5, 2], "b": [5, 2], "floor": 10, "approach": [0, 1], "index": 0},
            {"piece": "TimingGate", "parent": "Ring/Face A", "course": "Agility", "role": "finish", "a": [-5, 60], "b": [5, 60], "floor": 10, "approach": [0, 1]},
            {"piece": "ShortcutTrigger", "parent": "Ring/Face A", "gate": "back", "centre": [0, 11.5, 62], "size": [10, 4, 4]},
            {"piece": "ShortcutGate", "parent": "Ring/Face A", "id": "back", "centre": [0, 13, 75], "size": [9, 6, 0.6], "travel": [0, -6.5, 0], "time": 1.5},
        ]},
    ],
}

# The face's frame is the world's turned 90 degrees: its +z is the world's +x.
LEVEL = tool.Level(SPEC)


def face(x, y, z):
    """A point along the face (its own frame) in the world's."""
    return LEVEL.to_world("Ring/Face A", (x, y, z))


class TestReading(unittest.TestCase):
    def test_a_replay_reads_back_its_header_keyframes_and_frames(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "Session.mmreplay"
            write_replay(path, [(0, (1.0, 2.0, 3.0)), (100, (4.0, 5.0, 6.0))],
                         [((0.0, 1.0), 0), ((0.5, 0.5), 1 | 4)], scene="TutorialRing", build="v1")
            replay = tool.read_replay(path)
        self.assertEqual((replay.scene, replay.build, replay.format), ("TutorialRing", "v1", 1))
        self.assertAlmostEqual(replay.step, STEP, places=6)
        self.assertEqual([k.frame for k in replay.keyframes], [0, 100])
        self.assertEqual(replay.keyframes[1].position, (4.0, 5.0, 6.0))
        self.assertEqual(replay.keyframes[1].rotation, (0.0, 0.0, 0.0, 1.0))
        self.assertEqual([f.held for f in replay.frames], [0, 5])
        self.assertEqual(replay.frames[1].move, (0.5, 0.5))
        self.assertTrue(replay.recorded.endswith("Z"))

    def test_a_compressed_replay_reads_as_the_same(self):
        # Replay.Save compresses (gzip); replays saved before weren't.
        with tempfile.TemporaryDirectory() as folder:
            plain, packed = Path(folder) / "Plain.mmreplay", Path(folder) / "Packed.mmreplay"
            write_replay(plain, [(0, (1.0, 2.0, 3.0)), (100, (4.0, 5.0, 6.0))], [((0.0, 1.0), 0), ((0.5, 0.5), 1 | 4)])
            packed.write_bytes(gzip.compress(plain.read_bytes()))
            a, b = tool.read_replay(plain), tool.read_replay(packed)
        self.assertEqual([(k.frame, k.position) for k in a.keyframes], [(k.frame, k.position) for k in b.keyframes])
        self.assertEqual([f.move for f in a.frames], [f.move for f in b.frames])

    def test_what_isnt_a_replay_is_said_so(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "Not.mmreplay"
            path.write_bytes(b"something else entirely")
            with self.assertRaises(tool.ReplayError):
                tool.read_replay(path)
            write_replay(path, [(0, (0, 0, 0))], [((0, 0), 0)] * 4)
            path.write_bytes(path.read_bytes()[:-30])  # Cut short.
            with self.assertRaises(tool.ReplayError):
                tool.read_replay(path)

    def test_the_results_beside_a_replay_are_found(self):
        with tempfile.TemporaryDirectory() as folder:
            replay = Path(folder) / "TutorialRing 2026-11-26 09-12-39.mmreplay"
            self.assertIsNone(tool.read_results(replay))
            (Path(folder) / "TutorialRing 2026-11-26 09-12-39.results.json").write_text('{"respawns": 3}')
            self.assertEqual(tool.read_results(replay), {"respawns": 3})


class TestLevel(unittest.TestCase):
    def test_a_turned_face_turns_as_unity_does(self):
        # Quaternion.Euler(0, 90, 0) turns +z to +x.
        x, _, z = face(0, 0, 10)
        self.assertAlmostEqual(x, 10)
        self.assertAlmostEqual(z, 0, places=6)

    def test_to_local_undoes_to_world(self):
        point = (3.0, 10.0, 7.0)
        world = LEVEL.to_world("Ring/Face A/Stretch 2", point)
        back = LEVEL.to_local("Ring/Face A/Stretch 2", world)
        for a, b in zip(point, back):
            self.assertAlmostEqual(a, b, places=6)

    def test_the_lessons_stretches_and_course_order_come_from_the_spec(self):
        self.assertEqual([lesson.id for lesson in LEVEL.lessons], ["L01-move", "L02-jump"])
        self.assertEqual(LEVEL.stretches, ["Stretch 1", "Stretch 2"])
        kinds = {section.name: section.kind for section in LEVEL.sections}
        self.assertEqual(kinds, {"L01-move": "lesson", "L02-jump": "lesson", "Stretch 1": "stretch", "Stretch 2": "stretch"})

    def test_where_a_point_is(self):
        section, local = LEVEL.where(face(1, 10, 45))
        self.assertEqual(section, "Stretch 2")
        self.assertAlmostEqual(local[2], 5, places=5)
        self.assertEqual(LEVEL.where(face(0, 10, 95))[0], "L02-jump", "Off every lane, near a section's end: that section.")
        self.assertEqual(LEVEL.where((0, 10, -50))[0], "hub")
        self.assertIsNone(LEVEL.where((150, 10, 150))[0])
        self.assertEqual(LEVEL.lesson_at(face(0, 10, 5)), "L01-move")

    def test_the_tutorial_rings_spec_reads(self):
        ring = tool.Level.load(tool.DEFAULT_SPEC)
        self.assertGreater(len(ring.lessons), 0)
        self.assertGreater(len(ring.stretches), 0)
        self.assertTrue(all(section.z1 > section.z0 for section in ring.sections))


def _session(folder, results=None):
    """A session of 30 s: the player walks the face from the lesson through both stretches, falls once in Stretch 2
    (respawned to its start), finishes, takes the shortcut, then stands idle."""
    seconds = 30
    count = int(seconds / STEP)
    frames = [((0.0, 1.0), 0)] * count
    # Jump pressed twice in the lesson's first seconds (held 0.1 s each), Sprint held 2 s on the course.
    for start in (50, 100):
        for i in range(start, start + 5):
            frames[i] = ((0.0, 1.0), 1)
    for i in range(500, 600):
        frames[i] = ((0.0, 1.0), 4)
    for i in range(1200, count):  # Idle from 24 s.
        frames[i] = ((0.0, 0.0), 0)
    # Keyframes every 2 s (100 frames): along the face, with the fall at 14 s (z 50 in Stretch 2), then back at 41.
    along = [2, 8, 16, 22, 30, 38, 44, 50, 41, 48, 56, 61, 70, 74, 74]
    keyframes = [(i * 100, face(0, 10, z)) for i, z in enumerate(along)]
    path = Path(folder) / "Test 2026-11-28 10-00-00.mmreplay"
    write_replay(path, keyframes, frames, scene="Test")
    if results is not None:
        path.with_name(path.stem + tool.RESULTS_SUFFIX).write_text(json.dumps(results))
    return path


RESULTS = {
    "replay": "Test 2026-11-28 10-00-00.mmreplay", "scene": "Test", "seconds": 30, "respawns": 1,
    "lessons": [{"id": "L01-move", "firstEntered": 0.5, "completedAfter": 1.5, "respawns": 0}],
    "courseRuns": [{"course": "Agility", "time": 20.0, "splits": [6.0], "respawns": 1, "finishedAt": 24.0}],
    "respawnLog": [{"at": 15.0, "position": dict(zip("xyz", face(0.5, 9.0, 50.5))), "cause": "Fall",
                    "checkpoint": "C2-start", "section": "Stretch 2", "local": {"x": 0.5, "y": 9.0, "z": 10.5},
                    "lesson": "", "onCourse": True}],
    "startScheme": "Gamepad", "schemes": [{"scheme": "Gamepad", "seconds": 30}],
    "devices": ["Wireless Controller (DualSenseGamepadHID)"],
    "controlsAtStart": {"bindingOverrides": [{"action": "Player/Crouch", "groups": "Gamepad", "path": "<Gamepad>/buttonEast",
                                              "overridePath": "<Gamepad>/buttonWest"}],
                        "sprintModes": [{"scheme": "Gamepad", "mode": "Toggle", "chosen": False}]},
}


class TestAnalysis(unittest.TestCase):
    def test_with_results_each_lesson_and_stretch_and_respawn_is_reported(self):
        with tempfile.TemporaryDirectory() as folder:
            path = _session(folder, RESULTS)
            session = tool.analyse(tool.read_replay(path), LEVEL, tool.read_results(path), idle_minimum=5)
        self.assertEqual(session["input"]["from"], "results")
        self.assertEqual(session["input"]["startScheme"], "Gamepad")
        self.assertEqual(session["input"]["sprintModes"], {"Gamepad": "Toggle (default)"})
        self.assertEqual(session["input"]["rebound"], ["Player/Crouch <Gamepad>/buttonEast -> <Gamepad>/buttonWest"])

        [lesson] = session["lessons"]
        self.assertEqual((lesson["lesson"], lesson["completedAfter"], lesson["done"]), ("L01-move", 1.5, True))
        self.assertEqual(lesson["seconds"], 3.5, "A lesson's time runs to the course's start (24 - 20 s).")
        self.assertEqual(lesson["presses"], {"Jump": 2})
        self.assertEqual(session["lessonsNeverEntered"], ["L02-jump"])

        self.assertEqual(session["setbacksFrom"], "respawnLog")
        [fall] = session["setbacks"]
        self.assertEqual((fall["section"], fall["cause"], fall["checkpoint"]), ("Stretch 2", "Fall", "C2-start"))
        self.assertAlmostEqual(fall["along"], 10.5, places=1)

        [run] = session["courseRuns"]
        self.assertEqual([s["stretch"] for s in run["stretches"]], ["Stretch 1", "Stretch 2"])
        self.assertEqual([s["seconds"] for s in run["stretches"]], [6.0, 14.0], "Stretch times from the splits.")
        self.assertEqual([s["setbacks"] for s in run["stretches"]], [0, 1])
        self.assertEqual(session["setbackClusters"], {"Stretch 2": [[10.5, 10.5, 1]]})

        self.assertEqual(session["shortcuts"], [{"gate": "back", "openedAt": 22.0, "takenAt": 24.0}])
        self.assertEqual(session["idle"], [{"at": 24.0, "seconds": 6.0, "section": None}])

        text = tool.report(session)
        for expected in ("Gamepad", "L01-move", "never entered: L02-jump", "Stretch 2", "Fall 1", "taken at 0:24.0"):
            self.assertIn(expected, text)

    def test_without_results_lessons_and_setbacks_come_from_the_keyframes(self):
        with tempfile.TemporaryDirectory() as folder:
            path = _session(folder)
            session = tool.analyse(tool.read_replay(path), LEVEL, None)
        self.assertEqual(session["input"]["from"], "guess")
        self.assertEqual([l["lesson"] for l in session["lessons"]], ["L01-move"])
        self.assertIsNone(session["lessons"][0]["done"], "Without results, whether it was done isn't known.")
        self.assertEqual(session["setbacksFrom"], "keyframes")
        [fall] = session["setbacks"]
        self.assertEqual((fall["section"], fall["along"], fall["at"]), ("Stretch 2", 10.0, 14.0))
        [run] = session["courseRuns"]
        self.assertEqual(run["timedBy"], "keyframes")
        self.assertEqual([s["stretch"] for s in run["stretches"]], ["Stretch 1", "Stretch 2"])
        self.assertIn("guessed", tool.report(session))

    def test_a_stick_is_told_from_a_keyboard(self):
        keyboard = tool.Replay("k", 1, "", "", "", STEP, 0, [], [tool.Frame(i, m, 0, 0, 0) for i, m in
                                                                  enumerate([(0, 1), (1, 0), (math.sqrt(0.5), math.sqrt(0.5))] * 10)])
        stick = tool.Replay("s", 1, "", "", "", STEP, 0, [], [tool.Frame(i, m, 0, 0, 0) for i, m in
                                                               enumerate([(0, 1), (0.3, 0.6), (0.1, 0.9)] * 10)])
        self.assertEqual(tool.device_guess(keyboard)["guess"], "keyboard")
        self.assertEqual(tool.device_guess(stick)["guess"], "gamepad")

    def test_sprint_use(self):
        frames = [tool.Frame(i, (0, 1), 0, 0, 4 if 10 <= i < 60 else 0) for i in range(100)]
        use = tool.sprint_use(tool.Replay("r", 1, "", "", "", STEP, 0, [], frames))
        self.assertEqual(use["presses"], 1)
        self.assertEqual(use["shareOfMoving"], 0.5)
        self.assertAlmostEqual(use["longestHold"], 1.0)
        self.assertAlmostEqual(use["longestHoldAt"], 0.2)

    def test_setbacks_close_together_cluster(self):
        self.assertEqual(tool.clusters([20, 30, 23, 26, None]), [[20, 30, 4]])
        self.assertEqual(tool.clusters([5, 20]), [[5, 5, 1], [20, 20, 1]])


class TestFinding(unittest.TestCase):
    def test_the_default_folder_is_the_games_persistent_data_path(self):
        with tempfile.TemporaryDirectory() as folder:
            settings = Path(folder) / "ProjectSettings.asset"
            settings.write_text("PlayerSettings:\n  companyName: Acme\n  productName: Ring Game\n")
            home = Path(folder) / "home"
            mac = tool.default_replays_folder("darwin", settings, home, env={})
            win = tool.default_replays_folder("win32", settings, home, env={"USERPROFILE": str(home)})
            linux = tool.default_replays_folder("linux", settings, home, env={})
        self.assertEqual(mac, home / "Library" / "Application Support" / "Acme" / "Ring Game" / "Replays")
        self.assertEqual(win, home / "AppData" / "LocalLow" / "Acme" / "Ring Game" / "Replays")
        self.assertEqual(linux, home / ".config" / "unity3d" / "Acme" / "Ring Game" / "Replays")

    def test_main_reports_a_folder_as_json_and_skips_what_isnt_a_replay(self):
        with tempfile.TemporaryDirectory() as folder:
            _session(folder, RESULTS)
            (Path(folder) / "Broken.mmreplay").write_bytes(b"nope")
            spec = Path(folder) / "spec.json"
            spec.write_text(json.dumps(SPEC))
            out, err = io.StringIO(), io.StringIO()
            with redirect_stdout(out):
                with redirect_stderr(err):
                    code = tool.main([folder, "--spec", str(spec), "--json"])
        self.assertEqual(code, 0)
        sessions = json.loads(out.getvalue())
        self.assertEqual([s["replay"] for s in sessions], ["Test 2026-11-28 10-00-00.mmreplay"])
        self.assertIn("Broken.mmreplay", err.getvalue())


if __name__ == "__main__":
    unittest.main()
