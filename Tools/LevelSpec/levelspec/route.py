"""A level's route plan (S15: docs/superpowers/specs/2026-11-28-played-route-level-checks-design.md): the intended way
through each of its sections, step by step, for the route player (Assets/Showcase/Tests/TutorialRing/Route) to play in
the built scene, finding each timed press's window and trying the moves that mustn't get across.

A section starts standing still on its checkpoint (the rejoin point: the state there is the same however the route
arrived) and is laid out in a frame of its own: the level's Placed group it's built in, z along the way, x across it, y
up (absolute, as the spec's). Each step steers toward a point (to) or along a direction (dir) in that frame, holds
buttons (sprint, hold), can press one button once (press: at an along distance, after a time from the step's start, or
on a state of the character's), and ends when all its until conditions hold (or fails after max seconds, or on a
respawn). A step's press can be timed: the route player searches its moment, step by step, for the range that still
gets across its crossing, and holds the crossing to a reaction window of it (MovementCapabilities.Window.ReactionTime).
A crossing's variants are the moves that mustn't get across: the crossing's own steps with Sprint not held (noSprint),
presses left out (noPress) or another direction (dir), or steps of their own (steps, played instead of the crossing's
from its start: Section.variant_steps), tried at every moment of their first timed press.

The plan's JSON is read by Unity's JsonUtility, so it keeps to fixed fields: a field left out is the C# class's default.
"""

import hashlib
import json

#: The plan's format version: the route player refuses another.
VERSION = 1
#: How near (m, across the floor) a step steering toward a point must come to it to end there, when it says nothing else.
NEAR = 0.3


class Section:
    """One section of the route: its id, the eighth of the level it's in (its part, for the tempo report), its frame
    (the Placed group's path below the level's root), which way through it is (line: "main", the intended way, or
    another, "mastery", which the tempo report keeps apart), the checkpoint it starts at, and its steps and crossings."""

    def __init__(self, id, eighth, frame, line="main"):
        self.id, self.eighth, self.frame, self.line = id, eighth, frame, line
        self.checkpoint = id  # Where it starts: its own checkpoint, unless it's another way from one (a mastery line).
        # Another section whose played route this one starts as (its first follows steps are that one's, played as it
        # played them: the windows' middles its search found), or None.
        self.follows_section, self.follows = None, 0
        self.steps, self.crossings = [], []
        self.crossing = None  # The crossing steps go into, while one's open.

    def step(self, name, to=None, dir=None, sprint=True, hold=(), until=None, max_seconds=None, **press):
        """A step: steering toward to ([x, z]) or along dir ([x, z]), Sprint held unless sprint is False, the buttons in
        hold held, and a press (press=button, at=, after=, on=, timed=, press_hold=, search=, idle_until_press=). until:
        along, across, above, below, near (within that far of to), state, not_state, event, grounded, stopped
        (the feet put a while: a crate pushed against a wall), seconds, after_press.
        With no until, a step with to ends within NEAR of it."""
        s = {"name": name, "sprint": bool(sprint)}
        if to is not None:
            s["to"] = [round(float(to[0]), 3), round(float(to[1]), 3)]
        if dir is not None:
            s["dir"] = [round(float(dir[0]), 4), round(float(dir[1]), 4)]
        if hold:
            s["hold"] = list(hold)
        if press.get("press"):
            s["press"] = press["press"]
            for key, field in (("at", "pressAt"), ("after", "pressAfter"), ("on", "pressOn"), ("press_hold", "pressHold"),
                               ("search", "search")):
                if press.get(key) is not None:
                    s[field] = round(float(press[key]), 3) if key != "on" else press[key]
            if press.get("timed"):
                s["timed"] = True
            if press.get("idle_until_press"):
                s["idleUntilPress"] = True
        if press.get("kicks"):
            # Up a shaft between two walls marked for wall slides: kicking from one to the other (press: each kick, after
            # pressAfter on the slide), kickWidth apart across the way, until the feet are within a ledge grab of kickTop.
            s["kicks"] = True
            s["kickWidth"] = round(float(press["kick_width"]), 3)
            s["kickTop"] = round(float(press["kick_top"]), 3)
        until = dict(until or {})
        if not until and to is not None:
            until["near"] = NEAR
        for key, value in until.items():
            field = "until" + "".join(part.capitalize() for part in key.split("_"))
            s[field] = round(float(value), 3) if isinstance(value, (int, float)) and not isinstance(value, bool) else value
        if max_seconds is not None:
            s["max"] = float(max_seconds)
        if self.crossing is not None:
            s["crossing"] = self.crossing["name"]
        self.steps.append(s)
        return s

    def begin(self, name, intended, variants=(), also=()):
        """Opens a crossing (its name as the lock check's), the steps until end() are its. variants: the moves that
        mustn't get across, as changes to its steps ({"move": ..., "noSprint": True, "noPress": [...], "dir": [x, z]}),
        or as steps of their own ({"move": ..., "name": ..., "steps": variant_steps(...)}). move is the lock check's
        name for the move; name, if given, tells apart variants of the same move in the route's report."""
        self.crossing = {"name": name, "intended": intended, "variants": list(variants), "also": list(also)}
        self.crossings.append(self.crossing)
        return self.crossing

    def end(self):
        self.crossing = None

    def variant_steps(self, build):
        """The steps build(self) adds, kept apart from the section's: a variant's own (its "steps"), played from the
        crossing's start instead of the crossing's steps."""
        kept = self.steps
        self.steps = []
        try:
            build(self)
            return self.steps
        finally:
            self.steps = kept

    def to_json(self, pieces):
        """The section as the plan has it, with its hash: of its steps and the pieces it's built of (pieces: the level's
        script says which), so a change to either has the route player play it again."""
        body = {"id": self.id, "eighth": self.eighth, "frame": self.frame, "line": self.line, "checkpoint": self.checkpoint,
                "followsSection": self.follows_section or "", "follows": self.follows,
                "steps": self.steps, "crossings": self.crossings}
        digest = hashlib.sha1(json.dumps([body, pieces], sort_keys=True).encode("utf-8")).hexdigest()
        return dict(body, hash=digest)


def plan(scene, sections, pieces_of):
    """The plan's JSON: the scene and its sections in the order they're run (pieces_of(section): the pieces it's built of)."""
    return {"version": VERSION, "scene": scene, "sections": [s.to_json(pieces_of(s)) for s in sections]}


def write(path, data):
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, indent=1)
        f.write("\n")
