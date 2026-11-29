"""The lock check: whether each crossing of a level (a gap, a climb, a low passage) can only be crossed by the moves it's
meant for, against what the character can do (envelope.json). The Tutorial Ring's script (examples/tutorial_ring.py)
runs it on every lesson and course crossing it lays out, and writes no spec if one fails.

A crossing names its intended moves. It passes when:
- each intended move reaches it, with room to spare: a measured move's reach is at least the need over INTENDED_SHARE
  (the need at most 95% of the reach); a move the envelope doesn't measure (a wall jump, a rope, a ladder...) reaches
  only where the crossing has its fixture (FIXTURE_MOVES);
- and every other move the player has by then (taught) falls short, with room to spare (its reach at most OTHER_SHARE,
  90%, of the need), or is ruled out by the crossing's geometry:
  - a ceiling lower than the character's standing height rules out every jump (and the wall run, which starts with one);
    a ceiling over standing height only shortens a jump, so it isn't counted (the check stays on the safe side);
  - no marked wall beside it (wall_beside, or "walls" among its fixtures) rules out the wall run and the wall jump: the
    character only runs along or slides down a wall marked for it (a TraversableWall), so a plain wall is no help;
  - a marked band that starts high over the floor (wall_band, its bottom's height: plain wall below it) rules out the
    wall run from the floor when no jump takes the body's top over its bottom (the top at a jump's peak, maxJumpHeight
    over the floor and standHeight more, at most OTHER_SHARE of the band's height). A move onto it off a bounce pad
    there (one named with "bounce" and "wall run": the level gives its reach, in reaches) needs the pad's launch to take
    the feet over the band's bottom (lift, the feet's rise: the band at most INTENDED_SHARE of it), and a crossing with a
    lift fails if a jump from the floor gets the body onto the band (its wall run wouldn't need the lift);
  - a move named with "bounce" needs a bounce pad;
  - something in the dash's straight line (dash_blocked) rules out the dash;
  - no run-up (run_up False) rules out what needs sprinting speed (the sprint jump, and the slide until the dash is
    taught: a dash from standing then Crouch slides on the dash's end, so with "dash" taught and its line clear, no
    run-up doesn't stop the slide);
  - timing (timed: moving blockers) rules out the slow way through (crouch-walking);
  - deep water (underwater) rules out everything but swimming;
  - a fixture move needs its fixture.
A crossing can also name moves it accepts besides its intended ones (also_allowed): a gap a sprint jump is meant for
that a dash can always reach too, since nothing in a gap stops a dash's straight line without stopping a jump's. And it
can name known holes (known_holes): moves that get across it though they shouldn't, which the level's design hasn't
closed yet. Where the level works out how far a move gets over a crossing itself (reaches: a wall run from a bounce
pad's height, a bounce's flight, which the envelope doesn't measure), that's its reach there, over the envelope's; a
move named there that the envelope doesn't know is checked as a measured one, when it's among the moves taught. They don't fail the check, but they're listed every time (open_holes), and one that no longer gets across
does fail it, so the list is taken down as they're closed.

Across a gap, a jump that must fall short is held to its catching reach (catch_reach), not its measured distance. The
envelope measures a jump on a floor, to where it comes back down to the height it left (its distance); off a deck's lip
toward another deck it does better: Jump can be pressed within coyote time after running off the lip, a jump that
comes down short can land a step low and step up onto the far side (the body hovers a step over the feet), and one that
comes down further short can catch the far deck's lip, vaulting up onto it from mid-air (a lip from just over a step
to just under a ledge grab above the feet) or grabbing it as a ledge and climbing up. So for the single jumps the
envelope also has the widest gap they cross between decks, measured by running the movement: widestGap, stepping up
only, and widestGapCatchingLip, by any of those. A crossing whose far lip can be caught (catches_lip, as every deck's
can: its face is a wall from the ground) holds them to widestGapCatchingLip, one whose lip can't (a sloped underside,
a lip too thin to hold) to widestGap. A jump the envelope has no such figure for (the air-dash moves) is held to its
distance and a step-up allowance (step_up_allowance): an estimate. An intended move is held to its measured distance,
so it still crosses at the height it left, with no help at the far side.

Where the envelope has a jump's reaction window (its "windows": Jump pressed at the start, middle and end of a player's
reaction window (MovementCapabilities.Window.ReactionTime) off a lip, the end the last step coyote time allows, each with the widest gap it crosses to a far deck at a
few heights over the lip, measured by running the movement; see MovementCapabilities.Window), a gap crossing is held to
it instead of the shares (S15: the margin is the player's reaction time, not a share of the distance). An intended
windowed jump must cross the gap at all three moments (window_reach: the least of the three, to a far deck at the
crossing's landing height); a windowed jump that isn't meant to cross must fall short at its best (best_reach: the most
of the three, or its full search's widest gap catching the lip, whichever is further). Only the three moments are
checked: no denser.

Kinds of crossing, and the moves measured for each (the envelope's figures, or its keys):
- "gap": across, at the same height or near it (jump, sprint jump, sprint jump and air dash, dash jump and air dash
  (dash off the lip, jump in coyote time, air dash past the peak), wall run: the widest gap a wall run along a marked
  wall beside it gets across, wallRunGap);
- "climb": up (step up, jump up, jump to the ledge);
- "passage": a low way through, its ceiling given (roll, slide; crouch gets through any length that fits it; standing,
  "walk", through one at least WALK_SHARE of the standing height).
"""

import math
from dataclasses import dataclass, field

#: An intended move must reach the need with it at most this share of its reach (no frame-perfect crossings).
INTENDED_SHARE = 0.95
#: Every other move must reach at most this share of the need (so it clearly falls short).
OTHER_SHARE = 0.90
#: How finely a crossing's need is kept (the specs' coordinates, to 0.1 mm): a need sized at exactly INTENDED_SHARE of a
#: reach (the course's hardest stretch) is rounded, so it's compared within half of this.
NEED_ROUNDING = 0.00005
#: A low passage fits a crouch if its ceiling is at least the crouch height over this; standing, if it's at least this
#: share of the standing height.
CROUCH_FIT_SHARE = 0.95
WALK_SHARE = 0.95

#: The moves a crossing's geometry can't rule out by measuring them: each counts as reaching only where the crossing has
#: the fixture or geometry it needs.
FIXTURE_MOVES = {
    "wall jump": "walls",      # Facing walls (a shaft, a corridor) to jump between.
    "climb": "panel",          # A climbable panel.
    "ladder": "ladder",
    "crate": "crate",          # A crate to push into place and climb.
    "bounce": "bounce pad",
    "rope": "rope",
    "zipline": "zipline",
    "swim": "water",
    "slide": "slot",           # A low slot whose slide carries the character over the gap at its end.
    "vault": "low wall",
}

#: What the envelope measures, by kind: the move, and where its reach is ("jumps"/"climbs" by its move, or a key).
MEASURED = {
    "gap": {"jump": ("jumps", "jump"), "sprint jump": ("jumps", "sprint jump"),
            "sprint jump and air dash": ("jumps", "sprint jump and air dash"),
            # Expert tech, not taught in the lessons: dash off a lip, jump in coyote time, air dash past the peak.
            "dash, jump and air dash": ("jumps", "dash, jump and air dash"), "wall run": ("key", "wallRunGap")},
    "climb": {"step up": ("climbs", "step up"), "jump up": ("climbs", "jump up"),
              "jump to the ledge": ("climbs", "jump to the ledge")},
    "passage": {"roll": ("key", "rollLength"), "slide": ("key", "slideLength")},
}

#: Every move the check knows.
MOVES = sorted({m for kind in MEASURED.values() for m in kind} | set(FIXTURE_MOVES) | {"crouch", "walk", "dash"})


class LockError(Exception):
    """A move the check needs isn't in the envelope (or is NaN): the level can't be sized for the character."""


@dataclass
class Crossing:
    """One crossing of a level: what kind it is, how far (or high, or long) it is, the moves meant for it, and its
    geometry: a ceiling's clearance over it (m above its floor), whether a wall is beside it, whether a dash's straight
    line is blocked, whether there's a run-up to it, whether it's timed, whether it's under deep water, the fixtures it
    has, the moves it accepts besides its intended ones, (a gap) whether its far side's lip can be caught by a jump that
comes down short (vaulted onto or grabbed: see catch_reach), the moves known to get across it that shouldn't, how high
over its floor its marked wall's band starts (wall_band: None, from the floor) and how high a fixture there lifts the
feet (lift: a bounce pad's launch height), and the reaches its level worked out for moves over it (reaches: m)."""
    name: str
    kind: str
    need: float
    intended: set
    ceiling: float = None
    wall_beside: bool = False
    dash_blocked: bool = False
    run_up: bool = True
    timed: bool = False
    underwater: bool = False
    fixtures: set = field(default_factory=set)
    also_allowed: set = field(default_factory=set)
    catches_lip: bool = True
    known_holes: set = field(default_factory=set)
    wall_band: float = None
    lift: float = None
    reaches: dict = field(default_factory=dict)
    #: For a gap: how high (m) its far side is over its near side (negative: lower), for the windows' reaches.
    landing: float = 0.0


def no_air_jumps(envelope):
    """A copy of the envelope without its air jumps (every move with "double jump" in it): the Tutorial Ring's character."""
    env = dict(envelope)
    for key in ("jumps", "climbs"):
        env[key] = [m for m in envelope.get(key, []) if "double jump" not in m["move"]]
    return env


def _number(value, what):
    if not isinstance(value, (int, float)) or math.isnan(value):
        raise LockError(f"The envelope has no figure for {what}: write it again (Write Movement Envelope).")
    return float(value)


def reach(move, env, kind=None):
    """How far a measured move reaches (m): for kind, or the first kind that measures it. Raises LockError if the
    envelope has no figure for it (absent or NaN)."""
    kinds = [kind] if kind else [k for k in MEASURED if move in MEASURED[k]]
    for k in kinds:
        source = MEASURED.get(k, {}).get(move)
        if source is None:
            continue
        where, name = source
        if where == "key":
            return _number(env.get(name), f"{move} ({name})")
        listed = [m for m in env.get(where, []) if m.get("move") == name]
        key = "distance" if where == "jumps" else "height"
        return _number(listed[0].get(key) if listed else None, f"{move} ({where})")
    raise LockError(f"No kind of crossing measures '{move}'.")


def step_up_allowance(move, env):
    """How much further (m) a jump across a gap reaches by landing a step low (the envelope's stepHeight) and stepping up
    onto the far side: the horizontal distance it travels while its feet drop that step below the height it left.

    The envelope has no speeds, so it's taken from a parabola: the jump's measured distance (to where it comes back down
    to the height it left), peaking at the jump's height (maxJumpHeight). Under one gravity the descent mirrors the rise,
    so the further drop of h past the landing height adds distance/2 * (sqrt(1 + h / height) - 1). That's on the long
    side for the plain jumps: the hang at the peak (Apex Hang Time) spends some of the distance level, which leaves the
    descent steeper than the parabola's. For a jump with an air dash, whose last fall starts lower, it's an estimate."""
    step = _number(env.get("stepHeight"), "the step height")
    height = _number(env.get("maxJumpHeight"), "the jump height")
    if height <= 0 or step <= 0:
        return 0.0
    return reach(move, env, "gap") / 2 * (math.sqrt(1 + step / height) - 1)


def _jump_entry(move, env):
    """The envelope's entry for a jump (its "jumps" list), or None if the move isn't one."""
    source = MEASURED["gap"].get(move)
    if source is None or source[0] != "jumps":
        return None
    listed = [m for m in env.get("jumps", []) if m.get("move") == source[1]]
    return listed[0] if listed else None


def catch_reach(move, env, catches_lip=True):
    """How far a jump reaches across a gap when it's meant to fall short: the widest gap the envelope measured it
    crossing between decks (widestGapCatchingLip, or widestGap where the far lip can't be caught: see the module), where
    it has that figure; otherwise its measured distance and the step-up allowance (step_up_allowance), an estimate.
    Never less than its distance. The lock check uses it for every jump that isn't the crossing's intended move."""
    distance = reach(move, env, "gap")
    entry = _jump_entry(move, env)
    key = "widestGapCatchingLip" if catches_lip else "widestGap"
    if entry is not None and key in entry:
        return max(distance, _number(entry[key], f"{move} ({key})"))
    return distance + step_up_allowance(move, env)


def _windows(move, env):
    """The envelope's reaction window for a jump (its three moments), or None if it has none."""
    entry = _jump_entry(move, env)
    windows = entry.get("windows") if entry else None
    return windows if windows else None


def _widest_at(window, landing):
    """A window moment's widest gap to a far deck landing metres over the lip: interpolated between the heights measured,
    or None outside them (a reach held from the nearest height would overstate or understate it)."""
    points = sorted((float(k), v) for k, v in window.get("widest", {}).items() if v is not None)
    if not points:
        return None
    if landing < points[0][0] or landing > points[-1][0]:
        return None
    for (h0, w0), (h1, w1) in zip(points, points[1:]):
        if h0 <= landing <= h1:
            return w0 + (w1 - w0) * (landing - h0) / (h1 - h0)
    return None


def window_reach(move, env, landing=0.0):
    """The widest gap (m) a jump crosses for every press of a player's reaction window: the least of its window's three
    moments (start, middle, end), to a far deck landing metres over the lip. None if the envelope has no window for it."""
    windows = _windows(move, env)
    if not windows:
        return None
    reaches = [_widest_at(w, landing) for w in windows]
    return None if any(r is None for r in reaches) else min(reaches)


def best_reach(move, env, landing=0.0, catches_lip=True):
    """The widest gap (m) a jump crosses at its best: the most of its window's moments, or its full search's widest
    (catch_reach), whichever is further. For a jump that must fall short."""
    windows = _windows(move, env)
    best = catch_reach(move, env, catches_lip) if landing == 0.0 else 0.0
    if windows:
        reaches = [_widest_at(w, landing) for w in windows]
        if landing != 0.0 and any(r is None for r in reaches):
            return math.inf  # Not measured at that height: taken as getting across, the safe side for a lock.
        best = max([best] + [r for r in reaches if r is not None])
        if landing != 0.0:
            # Off the lip's height there's only the window's moments, each with one air dash timing: the full search at
            # the lip's height crosses this much more, so it's allowed for here too.
            best += max(0.0, catch_reach(move, env, catches_lip) - max((r for r in (_widest_at(w, 0.0) for w in windows) if r is not None), default=0.0))
    return best


def _windowed(move, c, env):
    """Whether the crossing holds this move to its reaction window (a gap, a jump the envelope has a window for, no
    figure of the level's own), rather than to the shares."""
    return c.kind == "gap" and move not in c.reaches and _windows(move, env) is not None and c.catches_lip


def _ruled_out(move, c, env, taught=()):
    """Why the crossing's geometry rules the move out (or None), with the moves taught by then (taught)."""
    if c.underwater and move != "swim":
        return "deep water"
    if move in FIXTURE_MOVES and FIXTURE_MOVES[move] not in c.fixtures and not (c.kind == "passage" and move == "slide"):
        return f"no {FIXTURE_MOVES[move]}"
    if c.ceiling is not None and c.kind != "passage" and ("jump" in move or move == "wall run") and c.ceiling < _number(env.get("standHeight"), "the standing height"):
        return "the ceiling"
    if not c.wall_beside and move in ("wall run", "wall jump") and "walls" not in c.fixtures:
        return "no wall"
    if "bounce" in move and "bounce pad" not in c.fixtures:
        return "no bounce pad"
    if "wall run" in move and c.wall_band is not None and not band_within_a_jump(c, env):
        if "bounce" not in move:
            return "the marked band is out of a jump's reach from the floor"
        if lift_short(c):
            return "the bounce pad's launch doesn't take the feet over the marked band"
    if c.dash_blocked and "dash" in move:
        return "the dash's line is blocked"
    if not c.run_up and ("sprint" in move or move == "dash, jump and air dash"):
        return "no run-up"
    # A slide needs sprinting speed, which a dash gives from standing (a Crouch at a dash's end slides: Crouching's Dash
    # Slide Window), so no run-up rules it out only while the dash can't be used there.
    if not c.run_up and move == "slide" and ("dash" not in taught or c.dash_blocked):
        return "no run-up (and no dash to slide from)"
    if c.timed and move == "crouch":
        return "too slow for its timing"
    if c.kind == "passage" and move in ("crouch", "slide", "roll") and c.ceiling is not None:
        if c.ceiling < _number(env.get("crouchHeight"), "the crouch height") / CROUCH_FIT_SHARE:
            return "too low to fit crouched"
    return None


def band_within_a_jump(c, env):
    """Whether a jump from the crossing's floor takes the body's top onto its raised marked band (wall_band): the top at
    the jump's peak (maxJumpHeight over the floor, and standHeight more) over OTHER_SHARE of the band's height. A wall
    run starts with the body beside the band, so one under it can't."""
    top = _number(env.get("maxJumpHeight"), "the jump height") + _number(env.get("standHeight"), "the standing height")
    return top > OTHER_SHARE * c.wall_band


def lift_short(c):
    """Whether the crossing's lift (a bounce pad's launch height: the feet's rise) leaves the feet under its raised
    band, or too near its bottom (the band over INTENDED_SHARE of the lift)."""
    return c.lift is None or c.wall_band > INTENDED_SHARE * c.lift + NEED_ROUNDING


def _reach_for(move, c, env):
    """How far the move gets over the crossing (math.inf for one that gets through any length, 0 for none)."""
    if move in c.reaches:
        return float(c.reaches[move])
    if move in MEASURED.get(c.kind, {}):
        return reach(move, env, c.kind)
    if c.kind == "passage" and move == "crouch":
        return math.inf
    if c.kind == "passage" and move == "walk":
        stand = _number(env.get("standHeight"), "the standing height")
        return math.inf if c.ceiling is None or c.ceiling >= stand * WALK_SHARE else 0.0
    if move in FIXTURE_MOVES:
        return math.inf if FIXTURE_MOVES[move] in c.fixtures else 0.0
    return 0.0


def check_crossing(c, taught, env):
    """The ways the crossing fails its lock (empty when it passes): its intended moves must reach it, and every other
    move taught must fall short or be ruled out (see the module)."""
    failures = []
    if c.kind not in MEASURED:
        return [f"{c.name}: unknown kind '{c.kind}'"]
    if c.wall_band is not None and c.lift is not None:
        if band_within_a_jump(c, env):
            failures.append(f"{c.name}: a jump from the floor gets the body onto the marked band ({c.wall_band:.2f} m up): "
                            f"the wall run doesn't need the lift")
        if lift_short(c):
            failures.append(f"{c.name}: the lift ({c.lift:.2f} m) doesn't take the feet over the marked band ({c.wall_band:.2f} m up) "
                            f"with room (the band at most {INTENDED_SHARE:.0%} of it)")
    for move in sorted(c.intended):
        why = _ruled_out(move, c, env, taught)
        if why:
            failures.append(f"{c.name}: its intended move, {move}, is ruled out ({why})")
            continue
        if _windowed(move, c, env):
            w = window_reach(move, env, c.landing)
            if w is None or c.need > w + NEED_ROUNDING:
                failures.append(f"{c.name}: {move} crosses {w if w is not None else 0:.2f} m for every press of a player's "
                                f"reaction window, short of the {c.need:.2f} m needed")
            continue
        r = _reach_for(move, c, env)
        if r <= 0:
            failures.append(f"{c.name}: its intended move, {move}, can't cross a {c.kind}")
        elif c.need > INTENDED_SHARE * r + NEED_ROUNDING:
            failures.append(f"{c.name}: {move} reaches {r:.2f} m, too close to the {c.need:.2f} m needed "
                            f"(at most {INTENDED_SHARE:.0%} of its reach: {INTENDED_SHARE * r:.2f} m)")
    for move in sorted(set(taught) - set(c.intended) - set(c.also_allowed)):
        r = _other_reach(move, c, env, taught)
        across = _gets_across(move, r, c, env)
        if move in c.known_holes:
            if not across:
                failures.append(f"{c.name}: {move} is listed as a known hole but falls short or is ruled out: take it off the list")
            continue
        if across:
            got = "gets through" if math.isinf(r) else f"reaches {r:.2f} m"
            failures.append(f"{c.name}: {move} {got}, against {c.need:.2f} m needed: it should fall short "
                            f"(at most {OTHER_SHARE:.0%} of the need) or be ruled out")
    return failures


def _gets_across(move, r, c, env):
    """Whether a move that isn't meant to cross gets over the crossing, reaching r: a windowed jump at its best, no share
    (its reach at least the need); any other at more than OTHER_SHARE of the need."""
    if _windowed(move, c, env):
        return r + NEED_ROUNDING >= c.need
    return r > OTHER_SHARE * c.need


def _other_reach(move, c, env, taught):
    """How far a move that isn't the crossing's intended one gets over it (0 when its geometry rules it out)."""
    if _ruled_out(move, c, env, taught):
        return 0.0
    if move in c.reaches:
        return float(c.reaches[move])  # The level's own figure, catching the far lip included where it can.
    if _windowed(move, c, env):
        return best_reach(move, env, c.landing, c.catches_lip)  # Its best press, the far lip caught as the movement does.
    if c.kind == "gap" and MEASURED["gap"].get(move, ("",))[0] == "jumps":
        return catch_reach(move, env, c.catches_lip)  # Off the lip in coyote time, a step up, the far lip caught.
    return _reach_for(move, c, env)


def open_holes(crossings, env):
    """The known holes (see the module) that still get across, one line each: (crossing, taught) pairs, as check_all."""
    lines = []
    for c, taught in crossings:
        for move in sorted(set(c.known_holes) & set(taught)):
            r = _other_reach(move, c, env, taught)
            if _gets_across(move, r, c, env):
                got = "gets through" if math.isinf(r) else f"reaches {r:.2f} m"
                lines.append(f"{c.name}: {move} {got}, against {c.need:.2f} m needed (a known hole)")
    return lines


def check_all(crossings, env):
    """Every failure of every (crossing, taught) pair, in order."""
    failures = []
    for c, taught in crossings:
        failures += check_crossing(c, taught, env)
    return failures
