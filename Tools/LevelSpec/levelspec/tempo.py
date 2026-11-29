"""A level's tempo, from its saved route (S15: Tools/LevelSpec/routes/[scene].route.json, which the route player in Unity
writes, TutorialRingRouteTests): how often the intended way through it asks for an input other than moving and
sprinting (Jump, Crouch, Roll, Dash, Interact: a button going down, as the route played it), per eighth of the level (its
spec's parts) and per half (its lessons and its course).

Each section starts standing still on its checkpoint, so the time between the last press of one section and the first of
the next (across a checkpoint) is the route's, from a standing start: a player arriving at speed is a little quicker.
Those gaps are counted, and marked, apart from the ones inside a section.
"""

import json
import statistics

#: Two presses closer than this (s) are a quick pair (the tempo table's last column).
QUICK = 0.6


def load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def _gaps(sections):
    """The time (s) and distance (m, along each section's way: None across a checkpoint) between each press and the
    next, in the order played, with whether it's across a checkpoint."""
    gaps = []
    last = None  # (seconds left in its section after it, its along) of the last press seen, or None.
    for section in sections:
        presses = sorted(section.get("presses", []), key=lambda p: p["frame"])
        if not presses:
            if last is not None:
                last = (last[0] + section.get("seconds", 0.0), None)
            continue
        first = presses[0]
        if last is not None:
            gaps.append((last[0] + first["seconds"], None, True))
        for a, b in zip(presses, presses[1:]):
            gaps.append((b["seconds"] - a["seconds"], b["along"] - a["along"], False))
        last = (section.get("seconds", 0.0) - presses[-1]["seconds"], presses[-1]["along"])
    return gaps


def summary(sections):
    """The tempo of a run of sections: presses, seconds of play, presses a minute, and the gaps between presses (s)."""
    seconds = sum(s.get("seconds", 0.0) for s in sections)
    presses = sum(len(s.get("presses", [])) for s in sections)
    gaps = _gaps(sections)
    times = [g[0] for g in gaps]
    inside = [g[0] for g in gaps if not g[2]]
    metres = [g[1] for g in gaps if g[1] is not None]
    return {
        "sections": len(sections),
        "presses": presses,
        "seconds": seconds,
        "per_minute": 60.0 * presses / seconds if seconds > 0 else 0.0,
        "mean_gap": statistics.mean(times) if times else None,
        "median_gap": statistics.median(times) if times else None,
        "least_gap": min(times) if times else None,
        "most_gap": max(times) if times else None,
        "median_inside": statistics.median(inside) if inside else None,
        "median_metres": statistics.median(metres) if metres else None,
        "quick": sum(1 for t in times if t < QUICK),
        "gaps": len(times),
        "buttons": _buttons(sections),
    }


def _buttons(sections):
    counts = {}
    for s in sections:
        for p in s.get("presses", []):
            counts[p["button"]] = counts.get(p["button"], 0) + 1
    return dict(sorted(counts.items(), key=lambda kv: -kv[1]))


def tempo(route):
    """Per eighth (in the order played) and per half ("Lessons", "Course": an eighth's first word), the tempo summary of
    the intended way (the sections whose line is "main"); and of each other way (a mastery line) by itself."""
    every = route.get("sections", [])
    sections = [s for s in every if s.get("line", "main") == "main"]
    eighths = []
    for s in sections:
        if not eighths or eighths[-1][0] != s.get("eighth"):
            eighths.append((s.get("eighth"), []))
        eighths[-1][1].append(s)
    halves = {}
    for name, group in eighths:
        halves.setdefault(name.split()[0], []).extend(group)
    others = [(f"{s['id']} ({s.get('line')})", summary([s])) for s in every if s.get("line", "main") != "main"]
    return [(name, summary(group)) for name, group in eighths], [(name, summary(group)) for name, group in halves.items()], others


def _s(value, unit=" s"):
    return "-" if value is None else f"{value:.2f}{unit}"


def table(route):
    """The tempo as Markdown tables: per eighth, then per half."""
    eighths, halves, others = tempo(route)
    head = ("| {0} | Sections | Inputs | Play (s) | Inputs a minute | Between inputs: mean | Median | Least | Most | "
            f"Under {QUICK:g} s apart | Median (m, inside a section) | Inputs |")
    rule = "| --- " * 12 + "|"

    def row(name, t):
        buttons = ", ".join(f"{b} {n}" for b, n in t["buttons"].items())
        return (f"| {name} | {t['sections']} | {t['presses']} | {t['seconds']:.1f} | {t['per_minute']:.1f} | {_s(t['mean_gap'])} | "
                f"{_s(t['median_gap'])} | {_s(t['least_gap'])} | {_s(t['most_gap'])} | {t['quick']} of {t['gaps']} | "
                f"{_s(t['median_metres'], ' m')} | {buttons} |")

    lines = [head.format("Eighth"), rule] + [row(n, t) for n, t in eighths]
    lines += ["", head.format("Half"), rule] + [row(n, t) for n, t in halves]
    if others:
        lines += ["", head.format("Other ways"), rule] + [row(n, t) for n, t in others]
    return "\n".join(lines)
