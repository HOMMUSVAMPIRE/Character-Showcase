#!/usr/bin/env python3
"""Reads playtest replays (.mmreplay) and their results (.results.json) and says how each session went.

Usage (from the repository root):

    python3 Tools/Playtest/analyse_replays.py                      # every replay in the player's Replays folder
    python3 Tools/Playtest/analyse_replays.py "path/to/Session.mmreplay" another/folder
    python3 Tools/Playtest/analyse_replays.py --json > sessions.json
    python3 Tools/Playtest/analyse_replays.py --spec Assets/Showcase/Levels/TutorialRing.level.json --idle 8

Per session it reports what the player played with (the control scheme and devices, from the results file when it says,
else guessed from the move input: an analog stick gives values a keyboard's can't), how they used Sprint, each lesson
(when first entered, how long it took, whether it was done, its respawns and the buttons pressed in it, and the lessons
never entered), each course stretch (its time, its setbacks and where along it they cluster), whether a shortcut was
taken, and the stretches of time the player did nothing.

What it reads of a replay (docs/replays.md, Analysing playtests): the header, each keyframe's character position (the
last seven floats of its character state, StateSerializer.WriteCharacter: position, then rotation), and the input
frames (InputRecording). Nothing else of the state, so a replay whose state no longer loads into the game still reads.
Where the level's lessons and stretches are comes from its level spec (the Turned and Placed pieces give each one's
frame; LessonZone, Checkpoint, TimingGate and ShortcutTrigger pieces what's in them). Respawns come from the results'
respawnLog (PlaytestSessionLog, exact) when it's there, else are guessed from the keyframes (a jump back along a lesson
or stretch).

Python 3, standard library only.
"""

from __future__ import annotations

import argparse
import datetime as _dt
import gzip
import json
import math
import os
import re
import struct
import sys
from dataclasses import dataclass, field
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_SPEC = ROOT / "Assets" / "Showcase" / "Levels" / "TutorialRing.level.json"
PROJECT_SETTINGS = ROOT / "ProjectSettings" / "ProjectSettings.asset"

REPLAY_EXTENSION = ".mmreplay"
RESULTS_SUFFIX = ".results.json"  # PlaytestSessionLog.ResultsSuffix

# InputButtons (CharacterInputFrame.cs), by bit.
BUTTONS = {1: "Jump", 2: "Dash", 4: "Sprint", 8: "Crouch", 16: "Roll", 32: "Interact", 64: "Attack"}
SPRINT = 4

# Move input below this is no input (a stick's dead zone already zeroes it).
MOVING = 0.01
# A move input this close to 1 long, or to 1 along an axis, is one a keyboard can give.
DIGITAL_TOLERANCE = 0.01
# A session with more than this share of its moving frames analog was on a stick. A keyboard's share is none at all; a
# stick's is low too (held all the way over, it gives the keyboard's lengths), but never none.
ANALOG_SHARE = 0.02
# Without a respawn log: a keyframe this much further back along a lesson or stretch than the one before is a setback (m).
SETBACK_JUMP = 4.0
# Setbacks along a stretch closer together than this are one cluster (m).
CLUSTER_GAP = 5.0
# How far either side of a section's middle its lane reaches when the spec gives it nothing to measure (m).
DEFAULT_HALF_WIDTH = 8.0
DEFAULT_LENGTH = 130.0
# Slack around a section's lane, and a shortcut's corridor (m).
LANE_SLACK = 1.0
# Off the ends of every section's lane (the landings at the ring's corners), a point this near one's end is put in it (m).
NEAR_END = 8.0
# How far past a shortcut's gate a keyframe still counts as through it (m).
PAST_GATE = 20.0
# How near the start checkpoint counts as the hub (m).
HUB_RADIUS = 12.0


# ---------------------------------------------------------------------------------------------------------------- replays

@dataclass
class Keyframe:
    frame: int
    tick: int
    position: tuple
    rotation: tuple


@dataclass
class Frame:
    tick: int
    move: tuple
    look_yaw: float
    look_pitch: float
    held: int


@dataclass
class Replay:
    path: str
    format: int
    scene: str
    recorded: str  # ISO 8601, UTC ("" if it can't be read)
    build: str
    step: float
    tuning: int
    keyframes: list
    frames: list

    @property
    def seconds(self) -> float:
        return len(self.frames) * self.step

    def time_of(self, frame_index: int) -> float:
        return frame_index * self.step


class ReplayError(ValueError):
    """A file that isn't a replay this reads."""


def _read_7bit(data: bytes, offset: int):
    # BinaryWriter.Write(string): its UTF-8 length as a 7-bit encoded int, then the bytes.
    value = shift = 0
    while True:
        if offset >= len(data):
            raise ReplayError("the file ends inside a string's length")
        byte = data[offset]
        offset += 1
        value |= (byte & 0x7F) << shift
        shift += 7
        if byte < 0x80:
            return value, offset


def _read_string(data: bytes, offset: int):
    length, offset = _read_7bit(data, offset)
    if offset + length > len(data):
        raise ReplayError("the file ends inside a string")
    return data[offset:offset + length].decode("utf-8"), offset + length


def _recorded(binary: int) -> str:
    # DateTime.ToBinary: the ticks (100 ns since 0001-01-01) in the low 62 bits, the kind in the top two. A local time is
    # stored as its UTC ticks, so either way they're read as UTC.
    ticks = binary & 0x3FFFFFFFFFFFFFFF
    try:
        moment = _dt.datetime(1, 1, 1) + _dt.timedelta(microseconds=ticks // 10)
    except OverflowError:
        return ""
    return moment.replace(microsecond=0).isoformat() + "Z"


def read_replay(path) -> Replay:
    """Reads a .mmreplay (Replay.Write): the header, the keyframes' positions, the input frames (InputRecording.Write).
    Compressed (gzip, as Replay.Save saves one now) or not (as replays were saved before)."""
    data = Path(path).read_bytes()
    if data[:2] == b"\x1f\x8b":
        try:
            data = gzip.decompress(data)
        except (OSError, EOFError) as error:
            raise ReplayError(f"the file isn't whole ({error})") from None
    try:
        return _parse_replay(str(path), data)
    except struct.error as error:
        raise ReplayError(f"the file ends early ({error})") from None


def _parse_replay(path: str, data: bytes) -> Replay:
    if data[:8] != b"MMREPLAY":
        raise ReplayError("this isn't a replay file")
    offset = 8
    (fmt,) = struct.unpack_from("<i", data, offset)
    offset += 4
    if fmt != 1:
        raise ReplayError(f"a replay of format {fmt}; this reads format 1")
    scene, offset = _read_string(data, offset)
    (recorded,) = struct.unpack_from("<Q", data, offset)
    offset += 8
    build, offset = _read_string(data, offset)
    (count,) = struct.unpack_from("<i", data, offset)
    offset += 4
    keyframes = []
    for _ in range(count):
        frame, tick = struct.unpack_from("<iq", data, offset)
        offset += 12
        (length,) = struct.unpack_from("<i", data, offset)
        offset += 4
        character = data[offset:offset + length]
        offset += length
        (length,) = struct.unpack_from("<i", data, offset)
        offset += 4 + length  # The world's state: not read.
        if len(character) < 28:
            raise ReplayError("a keyframe's character state is too short to hold a position")
        # StateSerializer.WriteCharacter ends with the body's position (3 floats) and rotation (4).
        position = struct.unpack_from("<3f", character, len(character) - 28)
        rotation = struct.unpack_from("<4f", character, len(character) - 16)
        keyframes.append(Keyframe(frame, tick, position, rotation))
    if data[offset:offset + 4] != b"CSIR":
        raise ReplayError("no input frames after the keyframes")
    offset += 4
    version, step, tuning, count = struct.unpack_from("<ifQi", data, offset)
    offset += 20
    if version != 1:
        raise ReplayError(f"input frames of format {version}; this reads format 1")
    frames = []
    for i in range(count):
        tick, mx, my, yaw, pitch, held = struct.unpack_from("<I4fI", data, offset + i * 24)
        frames.append(Frame(tick, (mx, my), yaw, pitch, held))
    return Replay(path, fmt, scene, _recorded(recorded), build, step, tuning, keyframes, frames)


def read_results(replay_path):
    """The results file beside a replay ("[replay without its extension].results.json"), or None."""
    path = Path(replay_path)
    results = path.with_name(path.stem + RESULTS_SUFFIX)
    if not results.is_file():
        return None
    with results.open(encoding="utf-8") as file:
        return json.load(file)


# ---------------------------------------------------------------------------------------------------------------- the level

def _rotate(x: float, z: float, yaw: float):
    # A point turned yaw degrees about the up axis, as Unity's Quaternion.Euler(0, yaw, 0) turns it.
    a = math.radians(yaw)
    return x * math.cos(a) + z * math.sin(a), -x * math.sin(a) + z * math.cos(a)


@dataclass
class Placement:
    """A group's frame in its parent's: turned yaw degrees, then moved by offset."""
    yaw: float = 0.0
    offset: tuple = (0.0, 0.0, 0.0)


@dataclass
class Box:
    centre: tuple
    size: tuple

    def holds(self, local, slack: float = 0.0, ignore_height: bool = False) -> bool:
        for axis in range(3):
            if axis == 1 and ignore_height:
                continue
            if abs(local[axis] - self.centre[axis]) > self.size[axis] / 2 + slack:
                return False
        return True


@dataclass
class Section:
    """A lesson's or a course stretch's part of the level: a Placed group, along its own z."""
    name: str
    path: str
    kind: str  # "lesson", "stretch" or "other"
    z0: float
    z1: float
    half_width: float
    lessons: list = field(default_factory=list)


@dataclass
class Lesson:
    id: str
    section: str
    zone: Box  # In its section's frame.


@dataclass
class Shortcut:
    gate: str
    group: str
    trigger: Box  # In its group's frame.
    gate_box: Box | None  # In its group's frame too (None: the spec has no gate for it there).

    def opened_by(self, local) -> bool:
        return self.trigger.holds(local, 2 * LANE_SLACK, ignore_height=True)

    def through(self, local) -> bool:
        """Whether a point (in the group's frame) is past the gate, on its far side from the trigger, or between them
        clear of both: on the way the shortcut goes."""
        if self.gate_box is None:
            return False
        t, g = self.trigger.centre, self.gate_box.centre
        along = 0 if abs(t[0] - g[0]) > abs(t[2] - g[2]) else 2
        across = 2 - along
        if abs(local[across] - g[across]) > self.gate_box.size[across] / 2 + LANE_SLACK:
            return False
        direction = 1.0 if g[along] > t[along] else -1.0
        # How far past the trigger's far side, and past the gate.
        from_trigger = (local[along] - t[along]) * direction - self.trigger.size[along] / 2
        past_gate = (local[along] - g[along]) * direction
        return from_trigger > LANE_SLACK and past_gate <= PAST_GATE


class Level:
    """Where a level spec's lessons, stretches, checkpoints and shortcuts are."""

    def __init__(self, spec: dict):
        self.name = spec.get("name", "")
        self.scene = spec.get("scene", "")
        pieces = [piece for part in spec.get("parts", []) for piece in part.get("pieces", [])]
        self.groups: dict[str, tuple[str, Placement]] = {}
        for piece in pieces:
            kind = piece.get("piece")
            parent = piece.get("parent", "")
            if kind in ("Group", "Turned", "Placed"):
                path = f"{parent}/{piece['name']}" if parent else piece["name"]
                if kind == "Turned":
                    placement = Placement(piece.get("yaw", 0.0))
                elif kind == "Placed":
                    placement = Placement(piece.get("yaw", 0.0), tuple(piece.get("position", (0, 0, 0))))
                else:
                    placement = Placement()
                self.groups[path] = (parent, placement)
        placed = [f"{p.get('parent', '')}/{p['name']}" for p in pieces if p.get("piece") == "Placed"]
        extents: dict[str, list] = {path: [] for path in placed}
        for piece in pieces:
            parent = piece.get("parent", "")
            if parent in extents and all(k in piece for k in ("x0", "x1", "z0", "z1")):
                extents[parent].append((piece["x0"], piece["x1"], piece["z0"], piece["z1"]))
        self.lessons: list[Lesson] = []
        self.checkpoints: dict[str, tuple[str, tuple]] = {}
        self.start_checkpoint = None
        gates: list[tuple[int, str]] = []
        self.shortcuts: list[Shortcut] = []
        triggers, gate_boxes = {}, {}
        for piece in pieces:
            kind, parent = piece.get("piece"), piece.get("parent", "")
            if kind == "LessonZone":
                zone = Box(tuple(piece["centre"]), tuple(piece["size"]))
                self.lessons.append(Lesson(piece["lesson"], parent, zone))
                c, s = zone.centre, zone.size
                if parent in extents:
                    extents[parent].append((c[0] - s[0] / 2, c[0] + s[0] / 2, c[2] - s[2] / 2, c[2] + s[2] / 2))
            elif kind == "Checkpoint":
                self.checkpoints[piece["id"]] = (parent, tuple(piece.get("feet", (0, 0, 0))))
                if piece.get("start"):
                    self.start_checkpoint = piece["id"]
            elif kind == "TimingGate":
                order = {"start": -1, "split": piece.get("index", 0), "finish": 1 << 30}[piece.get("role", "split")]
                gates.append((order, parent))
            elif kind == "ShortcutTrigger":
                triggers[piece["gate"]] = (parent, Box(tuple(piece["centre"]), tuple(piece["size"])))
            elif kind == "ShortcutGate":
                gate_boxes[piece["id"]] = (parent, Box(tuple(piece["centre"]), tuple(piece["size"])))
        for gate, (group, trigger) in triggers.items():
            box = gate_boxes[gate][1] if gate in gate_boxes and gate_boxes[gate][0] == group else None
            self.shortcuts.append(Shortcut(gate, group, trigger, box))
        # The course's stretches, in the order its timing gates are passed (the finish gate's group isn't a stretch).
        self.stretches: list[str] = []
        for order, group in sorted(gates):
            if order == 1 << 30 or group not in extents:
                continue
            name = group.split("/")[-1]
            if name not in self.stretches:
                self.stretches.append(name)
        lesson_groups = {lesson.section for lesson in self.lessons}
        self.sections: list[Section] = []
        for path in placed:
            name = path.split("/")[-1]
            boxes = extents[path]
            if boxes:
                z0, z1 = min(b[2] for b in boxes), max(b[3] for b in boxes)
                half = max(max(abs(b[0]), abs(b[1])) for b in boxes)
            else:
                z0, z1, half = 0.0, DEFAULT_LENGTH, DEFAULT_HALF_WIDTH
            kind = "lesson" if path in lesson_groups else "stretch" if name in self.stretches else "other"
            self.sections.append(Section(name, path, kind, z0, z1, half,
                                         [lesson.id for lesson in self.lessons if lesson.section == path]))
        self.by_name = {section.name: section for section in self.sections}

    @classmethod
    def load(cls, path) -> "Level":
        with open(path, encoding="utf-8") as file:
            return cls(json.load(file))

    def _chain(self, group: str) -> list[Placement]:
        chain = []
        while group in self.groups:
            parent, placement = self.groups[group]
            chain.append(placement)
            group = parent
        return chain  # The group's own first, the outermost last.

    def to_world(self, group: str, local) -> tuple:
        x, y, z = local
        for placement in self._chain(group):
            x, z = _rotate(x, z, placement.yaw)
            x, y, z = x + placement.offset[0], y + placement.offset[1], z + placement.offset[2]
        return (x, y, z)

    def to_local(self, group: str, world) -> tuple:
        x, y, z = world
        for placement in reversed(self._chain(group)):
            x, y, z = x - placement.offset[0], y - placement.offset[1], z - placement.offset[2]
            x, z = _rotate(x, z, -placement.yaw)
        return (x, y, z)

    def where(self, world):
        """The section a world position is in (or, off every section's lane, near the end of), and the position in its
        frame; else ("hub", world) near the start checkpoint, or (None, world)."""
        best = None
        for section in self.sections:
            local = self.to_local(section.path, world)
            if abs(local[0]) > section.half_width + LANE_SLACK:
                continue
            if not section.z0 - LANE_SLACK <= local[2] <= section.z1 + LANE_SLACK:
                continue
            # Sections abut: the one whose middle is nearest wins.
            off = abs(local[2] - (section.z0 + section.z1) / 2) / max(section.z1 - section.z0, 1e-6)
            if best is None or off < best[0]:
                best = (off, section.name, local)
        if best is not None:
            return best[1], best[2]
        near = None
        for section in self.sections:
            local = self.to_local(section.path, world)
            if abs(local[0]) > section.half_width + LANE_SLACK:
                continue
            off = max(section.z0 - local[2], local[2] - section.z1)
            if off <= NEAR_END and (near is None or off < near[0]):
                near = (off, section.name, local)
        if near is not None:
            return near[1], near[2]
        if self.start_checkpoint is not None:
            group, feet = self.checkpoints[self.start_checkpoint]
            hub = self.to_world(group, feet)
            if math.hypot(world[0] - hub[0], world[2] - hub[2]) <= HUB_RADIUS:
                return "hub", world
        return None, world

    def lesson_at(self, world):
        """The lesson zone holding a world position, or None."""
        for lesson in self.lessons:
            if lesson.zone.holds(self.to_local(lesson.section, world)):
                return lesson.id
        return None


# ---------------------------------------------------------------------------------------------------------------- analysis

def _pressed(frames, start: int, end: int):
    """Each button's presses (held this frame, not the one before) among frames[start:end]."""
    counts = {}
    previous = frames[start - 1].held if 0 < start <= len(frames) else 0
    for frame in frames[max(start, 0):min(end, len(frames))]:
        new = frame.held & ~previous
        previous = frame.held
        for bit, name in BUTTONS.items():
            if new & bit:
                counts[name] = counts.get(name, 0) + 1
    return counts


def _holds(frames, bit: int, step: float):
    """Each hold of a button: (start time, seconds held)."""
    holds, start = [], None
    for i, frame in enumerate(frames):
        if frame.held & bit and start is None:
            start = i
        elif not frame.held & bit and start is not None:
            holds.append((start * step, (i - start) * step))
            start = None
    if start is not None:
        holds.append((start * step, (len(frames) - start) * step))
    return holds


def _is_moving(frame) -> bool:
    return math.hypot(*frame.move) > MOVING


def _is_digital(move) -> bool:
    x, y = move
    return (abs(math.hypot(x, y) - 1) < DIGITAL_TOLERANCE or abs(abs(x) - 1) < DIGITAL_TOLERANCE
            or abs(abs(y) - 1) < DIGITAL_TOLERANCE)


def device_guess(replay: Replay) -> dict:
    moving = [f for f in replay.frames if _is_moving(f)]
    analog = sum(1 for f in moving if not _is_digital(f.move))
    share = analog / len(moving) if moving else 0.0
    return {"analogShare": round(share, 3), "guess": "gamepad" if share > ANALOG_SHARE else "keyboard"}


def sprint_use(replay: Replay) -> dict:
    holds = _holds(replay.frames, SPRINT, replay.step)
    moving = [f for f in replay.frames if _is_moving(f)]
    sprinting = sum(1 for f in moving if f.held & SPRINT)
    durations = sorted(d for _, d in holds)
    longest = max(holds, key=lambda h: h[1]) if holds else None
    return {
        "presses": len(holds),
        "shareOfMoving": round(sprinting / len(moving), 3) if moving else 0.0,
        "medianHold": round(durations[len(durations) // 2], 2) if durations else 0.0,
        "longestHold": round(longest[1], 2) if longest else 0.0,
        "longestHoldAt": round(longest[0], 1) if longest else None,
    }


def _vector(value):
    if isinstance(value, dict):
        return (value.get("x", 0.0), value.get("y", 0.0), value.get("z", 0.0))
    return tuple(value)


def _position_at(replay: Replay, time: float):
    """The keyframe position nearest before a time (None before the first)."""
    found = None
    for keyframe in replay.keyframes:
        if replay.time_of(keyframe.frame) > time + 1e-6:
            break
        found = keyframe.position
    return found


def setbacks(replay: Replay, level: Level, results) -> tuple[list, str]:
    """Each respawn (or, without a respawn log, each jump back along a section): time, section, metres along it, cause.
    The second value says where they came from: "respawnLog" or "keyframes"."""
    log = (results or {}).get("respawnLog")
    out = []
    if log is not None:
        for entry in log:
            world = _vector(entry.get("position", (0, 0, 0)))
            section, local = level.where(world)
            if section is None and entry.get("section"):
                section, local = entry["section"], _vector(entry.get("local", world))
            out.append({
                "at": round(entry.get("at", 0.0), 2),
                "section": section,
                "along": round(local[2], 1) if section else None,
                "position": [round(v, 2) for v in world],
                "cause": entry.get("cause", ""),
                "checkpoint": entry.get("checkpoint", ""),
                "lesson": entry.get("lesson", ""),
                "onCourse": entry.get("onCourse", False),
            })
        return out, "respawnLog"
    previous = None
    for keyframe in replay.keyframes:
        section, local = level.where(keyframe.position)
        if previous and section is not None and section == previous[0] and level.by_name.get(section):
            if local[2] < previous[1][2] - SETBACK_JUMP:
                out.append({
                    "at": round(replay.time_of(previous[2]), 1),
                    "section": section,
                    "along": round(previous[1][2], 1),
                    "position": [round(v, 2) for v in previous[3]],
                    "cause": "",
                    "checkpoint": "",
                    "lesson": "",
                    "onCourse": level.by_name[section].kind == "stretch",
                })
        previous = (section, local, keyframe.frame, keyframe.position)
    return out, "keyframes"


def clusters(alongs: list) -> list:
    """Setbacks' places along a stretch grouped where they're within CLUSTER_GAP of each other: [from, to, count]."""
    groups = []
    for z in sorted(a for a in alongs if a is not None):
        if groups and z - groups[-1][1] <= CLUSTER_GAP:
            groups[-1][1] = z
            groups[-1][2] += 1
        else:
            groups.append([z, z, 1])
    return groups


def _lesson_windows(results, replay: Replay, level: Level):
    """Each lesson entered: (id, first entered, completed after or None, respawns or None, end of its time)."""
    if results and results.get("lessons") is not None:
        entered = sorted(results["lessons"], key=lambda lesson: lesson.get("firstEntered", 0.0))
        rows = [(l["id"], l.get("firstEntered", 0.0),
                 l["completedAfter"] if l.get("completedAfter", -1) >= 0 else None, l.get("respawns")) for l in entered]
    else:
        first = {}
        for keyframe in replay.keyframes:
            lesson = level.lesson_at(keyframe.position)
            if lesson is not None and lesson not in first:
                first[lesson] = replay.time_of(keyframe.frame)
        rows = [(lesson, at, None, None) for lesson, at in sorted(first.items(), key=lambda item: item[1])]
    # A lesson's time ends at the next one's first entering, or the course's: its first run's start, or the player's
    # first time on a stretch, whichever was first (a run starts again each time its start gate's passed).
    starts = [run.get("finishedAt", 0.0) - run.get("time", 0.0) for run in (results or {}).get("courseRuns", [])]
    on_course = next((replay.time_of(k.frame) for k in replay.keyframes
                      if level.where(k.position)[0] in level.stretches), None)
    if on_course is not None:
        starts.append(on_course)
    course_start = min(starts) if starts else None
    windows = []
    for i, (lesson, at, done, respawns) in enumerate(rows):
        end = rows[i + 1][1] if i + 1 < len(rows) else replay.seconds
        if course_start is not None and at < course_start < end:
            end = course_start
        windows.append((lesson, at, done, respawns, end))
    return windows


def _stretch_times(replay: Replay, level: Level, results):
    """Per course run, each stretch's time: from its splits when the results have the run, else from the keyframes."""
    runs = []
    previous_end = 0.0
    for run in (results or {}).get("courseRuns", []):
        splits = list(run.get("splits") or [])
        marks = [0.0] + splits + [run.get("time", 0.0)]
        finished = run.get("finishedAt", 0.0)
        start = finished - run.get("time", 0.0)
        stretches = []
        for i in range(len(marks) - 1):
            name = level.stretches[i] if i < len(level.stretches) else f"Stretch {i + 1}"
            stretches.append({"stretch": name, "from": round(start + marks[i], 2), "to": round(start + marks[i + 1], 2),
                              "seconds": round(marks[i + 1] - marks[i], 2)})
        # Respawned back past the start gate, a run starts again when it's passed: the attempt began when the player
        # first came into the first stretch after the run before.
        attempt = start
        if level.stretches:
            for keyframe in replay.keyframes:
                t = replay.time_of(keyframe.frame)
                if previous_end <= t <= start and level.where(keyframe.position)[0] == level.stretches[0]:
                    attempt = t
                    break
        if stretches:
            stretches[0]["from"] = round(attempt, 2)
            stretches[0]["sinceFirstIn"] = round(stretches[0]["to"] - attempt, 2)
        runs.append({"course": run.get("course", ""), "time": round(run.get("time", 0.0), 2),
                     "from": round(start, 2), "attemptFrom": round(attempt, 2), "to": round(finished, 2),
                     "respawns": run.get("respawns"), "stretches": stretches, "timedBy": "splits"})
        previous_end = finished
    if runs or not level.stretches:
        return runs
    # No results: a stretch's time is from the first keyframe in it to the first in the next (or the last in it).
    first, last = {}, {}
    for keyframe in replay.keyframes:
        section, _ = level.where(keyframe.position)
        if section in level.stretches:
            t = replay.time_of(keyframe.frame)
            first.setdefault(section, t)
            last[section] = t
    if not first:
        return runs
    stretches = []
    for i, name in enumerate(level.stretches):
        if name not in first:
            continue
        nxt = next((first[n] for n in level.stretches[i + 1:] if n in first), last[name])
        stretches.append({"stretch": name, "from": round(first[name], 1), "to": round(nxt, 1),
                          "seconds": round(nxt - first[name], 1)})
    return [{"course": "", "time": None, "from": stretches[0]["from"], "attemptFrom": stretches[0]["from"],
             "to": stretches[-1]["to"], "respawns": None, "stretches": stretches, "timedBy": "keyframes"}]


def _shortcuts(replay: Replay, level: Level):
    """Each shortcut: when its trigger was first reached (opening its gate), and when the player first went on through
    the gate after that (None: not reached, or not taken)."""
    out = []
    for shortcut in level.shortcuts:
        opened = taken = None
        for keyframe in replay.keyframes:
            local = level.to_local(shortcut.group, keyframe.position)
            t = round(replay.time_of(keyframe.frame), 1)
            if opened is None:
                if shortcut.opened_by(local):
                    opened = t
            elif shortcut.through(local):
                taken = t
                break
        out.append({"gate": shortcut.gate, "openedAt": opened, "takenAt": taken})
    return out


def idle_stretches(replay: Replay, level: Level, minimum: float):
    """Each run of frames with no move input and no button held, at least minimum seconds long."""
    out, start = [], None
    frames = replay.frames
    for i in range(len(frames) + 1):
        idle = i < len(frames) and not _is_moving(frames[i]) and frames[i].held == 0
        if idle and start is None:
            start = i
        elif not idle and start is not None:
            seconds = (i - start) * replay.step
            if seconds >= minimum:
                at = replay.time_of(start)
                position = _position_at(replay, at)
                section = level.where(position)[0] if position else None
                out.append({"at": round(at, 1), "seconds": round(seconds, 1), "section": section})
            start = None
    return out


def _input_summary(results, replay: Replay):
    guess = device_guess(replay)
    info = {"analogShare": guess["analogShare"], "guess": guess["guess"]}
    if results and results.get("startScheme") is not None:
        info["startScheme"] = results.get("startScheme", "")
        info["schemes"] = [{"scheme": s.get("scheme", ""), "seconds": round(s.get("seconds", 0.0), 1)}
                           for s in results.get("schemes", [])]
        info["devices"] = list(results.get("devices", []))
        controls = results.get("controlsAtStart") or {}
        info["rebound"] = [f"{b.get('action')} {b.get('path')} -> {b.get('overridePath')}"
                           for b in controls.get("bindingOverrides", [])]
        info["sprintModes"] = {m.get("scheme", ""): m.get("mode", "") + ("" if m.get("chosen") else " (default)")
                               for m in controls.get("sprintModes", [])}
        info["from"] = "results"
    else:
        info["from"] = "guess"
    return info


def analyse(replay: Replay, level: Level, results=None, idle_minimum: float = 5.0) -> dict:
    """Everything the report says of one session, as plain data (what --json prints)."""
    frames = replay.frames
    marks, source = setbacks(replay, level, results)
    lessons = []
    entered = set()
    for lesson, at, done, respawns, end in _lesson_windows(results, replay, level):
        entered.add(lesson)
        if respawns is None:
            respawns = sum(1 for m in marks if at <= m["at"] < end and not m["onCourse"])
        lessons.append({
            "lesson": lesson,
            "firstEntered": round(at, 2),
            "seconds": round(end - at, 2),
            "completedAfter": round(done, 2) if done is not None else None,
            "done": done is not None if results else None,
            "respawns": respawns,
            "presses": _pressed(frames, int(at / replay.step), int(end / replay.step)),
        })
    never = [lesson.id for lesson in level.lessons if lesson.id not in entered]
    runs = _stretch_times(replay, level, results)
    stretch_setbacks = {}
    for mark in marks:
        if mark["section"] in level.stretches:
            stretch_setbacks.setdefault(mark["section"], []).append(mark["along"])
    for run in runs:
        for stretch in run["stretches"]:
            inside = [m for m in marks if m["section"] == stretch["stretch"] and stretch["from"] <= m["at"] < stretch["to"]]
            stretch["setbacks"] = len(inside)
            stretch["setbacksAlong"] = [m["along"] for m in inside]
    return {
        "replay": os.path.basename(replay.path),
        "scene": replay.scene,
        "recorded": replay.recorded,
        "build": replay.build,
        "seconds": round(replay.seconds, 1),
        "hasResults": results is not None,
        "input": _input_summary(results, replay),
        "sprint": sprint_use(replay),
        "lessons": lessons,
        "lessonsNotDone": [l["lesson"] for l in lessons if l["done"] is False],
        "lessonsNeverEntered": never,
        "respawns": results.get("respawns") if results else None,
        "setbacks": marks,
        "setbacksFrom": source,
        "courseRuns": runs,
        "setbackClusters": {name: clusters(alongs) for name, alongs in stretch_setbacks.items()},
        "shortcuts": _shortcuts(replay, level),
        "idle": idle_stretches(replay, level, idle_minimum),
    }


# ---------------------------------------------------------------------------------------------------------------- report

def _clock(seconds) -> str:
    if seconds is None:
        return "-"
    minutes, rest = divmod(float(seconds), 60)
    return f"{int(minutes)}:{rest:04.1f}"


def report(session: dict) -> str:
    """The short text report of one session."""
    lines = [f"== {session['replay']} ({session['scene']}, {_clock(session['seconds'])}"
             + (f", recorded {session['recorded']}" if session["recorded"] else "") + ")"]
    if not session["hasResults"]:
        lines.append("   (no results file: lessons and respawns guessed from the keyframes)")
    inp = session["input"]
    if inp["from"] == "results":
        schemes = ", ".join(f"{s['scheme']} {_clock(s['seconds'])}" for s in inp["schemes"]) or "-"
        lines.append(f"Input: started on {inp['startScheme'] or '?'}; schemes {schemes}; devices {', '.join(inp['devices']) or '-'}")
        lines.append(f"       analog stick on {inp['analogShare']:.0%} of moving frames")
        if inp["rebound"]:
            lines.append("       rebound at start: " + "; ".join(inp["rebound"]))
        if inp["sprintModes"]:
            lines.append("       Sprint: " + ", ".join(f"{k or '?'} {v}" for k, v in inp["sprintModes"].items()))
    else:
        lines.append(f"Input: {inp['guess']} (guessed: analog stick on {inp['analogShare']:.0%} of moving frames)")
    s = session["sprint"]
    lines.append(f"Sprint: held on {s['shareOfMoving']:.0%} of moving frames; {s['presses']} presses, median "
                 f"{s['medianHold']:.1f} s, longest {s['longestHold']:.1f} s"
                 + (f" (at {_clock(s['longestHoldAt'])})" if s["longestHoldAt"] is not None else ""))
    lines.append("Lessons:")
    for lesson in session["lessons"]:
        done = ("done in " + f"{lesson['completedAfter']:.1f} s") if lesson["completedAfter"] is not None else (
            "NOT DONE" if lesson["done"] is False else "")
        presses = " ".join(f"{k} {v}" for k, v in sorted(lesson["presses"].items()))
        lines.append(f"  {lesson['lesson']:<14} at {_clock(lesson['firstEntered']):>7}  {lesson['seconds']:6.1f} s  "
                     f"{done:<16} respawns {lesson['respawns']}  [{presses}]")
    if session["lessonsNeverEntered"]:
        lines.append("  never entered: " + ", ".join(session["lessonsNeverEntered"]))
    for run in session["courseRuns"]:
        title = f"Course {run['course'] or '(from keyframes)'}"
        if run["time"] is not None:
            title += f": {run['time']:.1f} s, {run['respawns']} respawns"
        started = f"started at {_clock(run['from'])}"
        if run["attemptFrom"] < run["from"] - 1:
            started += f", first into {run['stretches'][0]['stretch']} at {_clock(run['attemptFrom'])}"
        lines.append(f"{title} ({started})")
        for stretch in run["stretches"]:
            along = ", ".join(f"{a:.0f}" for a in stretch["setbacksAlong"] if a is not None)
            since = stretch.get("sinceFirstIn")
            extra = f" ({since:.0f} s since first in)" if since is not None and since > stretch["seconds"] + 1 else ""
            lines.append(f"  {stretch['stretch']:<10} {stretch['seconds']:6.1f} s{extra}  setbacks {stretch['setbacks']}"
                         + (f" (at {along} m)" if along else ""))
    if session["setbackClusters"]:
        lines.append(f"Setbacks along the stretches ({'respawn log' if session['setbacksFrom'] == 'respawnLog' else 'guessed from keyframes'}):")
        for name, groups in sorted(session["setbackClusters"].items()):
            text = ", ".join(f"{a:.0f}-{b:.0f} m x{n}" if n > 1 else f"{a:.0f} m" for a, b, n in groups)
            lines.append(f"  {name:<10} {text}")
    causes = {}
    for mark in session["setbacks"]:
        if mark["cause"]:
            causes[mark["cause"]] = causes.get(mark["cause"], 0) + 1
    if causes:
        lines.append("Respawn causes: " + ", ".join(f"{k} {v}" for k, v in sorted(causes.items())))
    for shortcut in session["shortcuts"]:
        if shortcut["openedAt"] is None:
            text = "not opened"
        else:
            text = f"opened at {_clock(shortcut['openedAt'])}, " + (
                f"taken at {_clock(shortcut['takenAt'])}" if shortcut["takenAt"] is not None else "not taken")
        lines.append(f"Shortcut '{shortcut['gate']}': {text}")
    if session["idle"]:
        lines.append("Idle: " + ", ".join(f"{_clock(i['at'])} for {i['seconds']:.0f} s ({i['section'] or '?'})"
                                          for i in session["idle"]))
    return "\n".join(lines)


# ---------------------------------------------------------------------------------------------------------------- finding replays

def _project_names(settings=PROJECT_SETTINGS):
    company, product = "DefaultCompany", ROOT.name
    try:
        text = Path(settings).read_text(encoding="utf-8")
    except OSError:
        return company, product
    found = re.search(r"^\s*companyName:\s*(.*?)\s*$", text, re.M)
    if found:
        company = found.group(1)
    found = re.search(r"^\s*productName:\s*(.*?)\s*$", text, re.M)
    if found:
        product = found.group(1)
    return company, product


def default_replays_folder(platform: str = sys.platform, settings=PROJECT_SETTINGS, home=None, env=None) -> Path:
    """Where the game saves replays: Replays in Application.persistentDataPath, for this platform and project."""
    company, product = _project_names(settings)
    env = os.environ if env is None else env
    home = Path(home) if home else Path.home()
    if platform == "darwin":
        base = home / "Library" / "Application Support"
    elif platform.startswith("win"):
        profile = env.get("USERPROFILE")
        base = (Path(profile) if profile else home) / "AppData" / "LocalLow"
    else:
        config = env.get("XDG_CONFIG_HOME")
        base = (Path(config) if config else home / ".config") / "unity3d"
    return base / company / product / "Replays"


def find_replays(paths) -> list:
    found = []
    for path in paths:
        path = Path(path)
        if path.is_dir():
            found.extend(sorted(p for p in path.iterdir() if p.suffix == REPLAY_EXTENSION))
        elif path.is_file():
            found.append(path)
        else:
            raise FileNotFoundError(f"no replay or folder at {path}")
    return found


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description="Report how playtest sessions went, from their replays and results.")
    parser.add_argument("paths", nargs="*", help="replay files or folders (default: the game's Replays folder)")
    parser.add_argument("--spec", default=str(DEFAULT_SPEC), help="the level spec (default: the Tutorial Ring's)")
    parser.add_argument("--scene", help="only replays of this scene (default: the spec's scene)")
    parser.add_argument("--all-scenes", action="store_true", help="read replays of any scene against the spec")
    parser.add_argument("--idle", type=float, default=5.0, help="report idle stretches at least this long (s)")
    parser.add_argument("--json", action="store_true", help="print the sessions as JSON instead of the text report")
    args = parser.parse_args(argv)

    level = Level.load(args.spec)
    paths = args.paths or [default_replays_folder()]
    try:
        files = find_replays(paths)
    except FileNotFoundError as error:
        print(error, file=sys.stderr)
        return 2
    # The spec names its scene by its path; a replay, by its name.
    scene = args.scene or (Path(level.scene).stem if level.scene else "")
    sessions, problems = [], []
    for path in files:
        try:
            replay = read_replay(path)
        except (ReplayError, OSError) as error:
            problems.append(f"{path}: {error}")
            continue
        if not args.all_scenes and scene and replay.scene != scene:
            continue
        sessions.append(analyse(replay, level, read_results(path), args.idle))
    for problem in problems:
        print(f"skipped {problem}", file=sys.stderr)
    if args.json:
        json.dump(sessions, sys.stdout, indent=2)
        print()
    else:
        if not sessions:
            print(f"No replays of {scene or 'any scene'} in {', '.join(str(p) for p in paths)}.")
        print("\n\n".join(report(session) for session in sessions))
    return 0


if __name__ == "__main__":
    sys.exit(main())
