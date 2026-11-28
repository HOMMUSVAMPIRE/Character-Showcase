"""Tests of levelspec.locks, the lock check: run with  python3 -m unittest discover -s Tools/LevelSpec/tests  (CI does).

They use the envelope's figures as they were measured (a fixture here, so retuning doesn't change what's tested): the
air jumps taken out, a lesson's lock passes with the right move and fails with another that reaches (a jump that must
fall short held to the widest gap it crosses between decks, catching the far lip where it can), geometry (ceilings,
walls, a blocked dash line, timing, fixtures) rules moves out, and known holes are listed rather than failed.
"""

import math
import os
import sys
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

from levelspec import locks  # noqa: E402
from levelspec.locks import Crossing, LockError, check_crossing, no_air_jumps, reach  # noqa: E402

ENVELOPE = {
    "stepHeight": 0.35, "crouchHeight": 0.97, "standHeight": 1.76, "minJumpHeight": 0.5, "maxJumpHeight": 2,
    "jumps": [
        {"distance": 3.3, "widestGap": 3.8, "widestGapCatchingLip": 4.9, "move": "jump"},
        {"distance": 6.6, "widestGap": 7.7, "widestGapCatchingLip": 9.7, "move": "sprint jump"},
        {"distance": 11.97, "move": "sprint jump and air dash"},
        {"distance": 16.45, "move": "dash, jump and air dash"},
        {"distance": 13, "move": "double jump"},
        {"distance": 18.37, "move": "double jump and air dash"},
    ],
    "climbs": [
        {"height": 0.35, "move": "step up"},
        {"height": 2.37, "move": "jump up"},
        {"height": 4.29, "move": "jump to the ledge"},
        {"height": 4.37, "move": "double jump up"},
        {"height": 6.28, "move": "double jump to the ledge"},
    ],
    "slideLength": 13.41, "rollLength": 5.05, "wallRunLength": 10.99, "wallRunDrop": 3.8, "wallRunGap": 14.0,
}
ENV = no_air_jumps(ENVELOPE)
BASICS = {"walk", "jump", "step up", "jump up", "sprint jump", "crouch", "slide", "roll"}
BEFORE_DASH = BASICS | {"jump to the ledge", "wall run", "wall jump", "climb", "ladder", "crate", "bounce", "rope", "zipline", "swim"}
EVERYTHING = BEFORE_DASH | {"sprint jump and air dash", "dash"}


class Envelope(unittest.TestCase):
    def test_no_air_jumps_removes_both_double_jumps(self):
        moves = [m["move"] for m in ENV["jumps"] + ENV["climbs"]]
        self.assertFalse(any("double jump" in m for m in moves))
        self.assertEqual(len(ENV["jumps"]), 4)
        self.assertEqual(len(ENV["climbs"]), 3)
        self.assertEqual(len(ENVELOPE["jumps"]), 6, "The envelope itself is left as it was.")

    def test_missing_move_raises(self):
        env = dict(ENV, wallRunGap=float("nan"))
        with self.assertRaises(LockError):
            reach("wall run", env)
        with self.assertRaises(LockError):
            reach("sprint jump", dict(ENV, jumps=[]))

    def test_every_move_is_known(self):
        for move in ("jump", "wall jump", "rope", "crouch", "sprint jump and air dash"):
            self.assertIn(move, locks.MOVES)


class Lessons(unittest.TestCase):
    def test_ledge_lesson_passes_without_air_jumps(self):
        c = Crossing("ledge", "climb", 4.0, {"jump to the ledge"})
        self.assertEqual(check_crossing(c, BASICS | {"jump to the ledge"}, ENV), [])

    def test_ledge_lesson_fails_with_a_double_jump(self):
        env = dict(ENVELOPE)
        env["climbs"] = ENVELOPE["climbs"]
        c = Crossing("ledge", "climb", 4.0, {"jump to the ledge"})
        locks.MEASURED["climb"]["double jump up"] = ("climbs", "double jump up")
        try:
            self.assertTrue(check_crossing(c, BASICS | {"jump to the ledge", "double jump up"}, env), "A double jump reaches the ledge.")
        finally:
            del locks.MEASURED["climb"]["double jump up"]

    def test_wall_run_lesson_gap_11m_with_wall_passes_before_dash(self):
        # The sprint jump catching the far lip reaches 9.7 m: under 90% of 11 m; the wall run crosses 14 m.
        c = Crossing("wall run", "gap", 11.0, {"wall run"}, wall_beside=True)
        self.assertEqual(check_crossing(c, BASICS | {"jump to the ledge", "wall run"}, ENV), [])

    def test_dash_lesson_gap_beside_a_wall_fails(self):
        c = Crossing("dash", "gap", 10.0, {"sprint jump and air dash"}, wall_beside=True)
        failures = check_crossing(c, EVERYTHING, ENV)
        self.assertTrue(any("wall run" in f for f in failures), "A wall run crosses 14 m beside a wall.")

    def test_dash_lesson_gap_11m_no_wall_passes(self):
        c = Crossing("dash", "gap", 11.0, {"sprint jump and air dash"})
        self.assertEqual(check_crossing(c, EVERYTHING, ENV), [])

    def test_course_gap_needs_wall_run_but_dash_reaches_fails_unless_dash_blocked(self):
        c = Crossing("course", "gap", 11.0, {"wall run"}, wall_beside=True)
        self.assertTrue(any("air dash" in f for f in check_crossing(c, EVERYTHING, ENV)))
        c.dash_blocked = True
        self.assertEqual(check_crossing(c, EVERYTHING, ENV), [])

    def test_intended_beyond_95_percent_fails(self):
        c = Crossing("sprint", "gap", 6.5, {"sprint jump"})
        self.assertTrue(any("too close" in f for f in check_crossing(c, BASICS, ENV)))
        c.need = 6.2
        self.assertEqual(check_crossing(c, {"walk", "jump", "sprint jump"}, ENV), [])

    def test_another_move_within_90_percent_fails(self):
        c = Crossing("sprint", "gap", 3.5, {"sprint jump"})
        self.assertTrue(any(f.startswith("sprint: jump reaches") for f in check_crossing(c, {"jump", "sprint jump"}, ENV)))


class LipCatch(unittest.TestCase):
    """A jump meant to fall short is held to the widest gap it crosses between decks (catch_reach): off the lip in coyote
    time, landing a step low and stepping up, and, where the far lip can be caught, vaulting onto it or grabbing it. The
    jump meant to cross is held to its measured distance."""

    def test_its_the_widest_gap_catching_the_lip_or_not(self):
        self.assertEqual(locks.catch_reach("sprint jump", ENV), 9.7)
        self.assertEqual(locks.catch_reach("sprint jump", ENV, catches_lip=False), 7.7)
        self.assertEqual(locks.catch_reach("jump", ENV), 4.9)

    def test_never_less_than_its_distance(self):
        env = dict(ENV, jumps=[dict(m, widestGap=1.0, widestGapCatchingLip=1.0) if m["move"] == "sprint jump" else m for m in ENV["jumps"]])
        self.assertEqual(locks.catch_reach("sprint jump", env), 6.6)

    def test_a_gap_crossed_only_by_catching_the_lip_fails_unless_its_lip_cant_be_caught(self):
        # 9 m: the sprint jump crosses 7.7 m stepping up (86%), 9.7 m catching the lip (108%).
        c = Crossing("wall run", "gap", 9.0, {"wall run"}, wall_beside=True)
        failures = check_crossing(c, BEFORE_DASH, ENV)
        self.assertTrue(any(f.startswith("wall run: sprint jump reaches 9.70 m") for f in failures), failures)
        c.catches_lip = False
        self.assertEqual(check_crossing(c, BEFORE_DASH, ENV), [])

    def test_a_gap_wide_enough_for_the_catch_passes(self):
        # 9.7 m is 89.8% of 10.8 m.
        c = Crossing("wall run", "gap", 10.8, {"wall run"}, wall_beside=True)
        self.assertEqual(check_crossing(c, BEFORE_DASH, ENV), [])

    def test_the_intended_jump_is_held_to_its_measured_distance(self):
        # A sprint jump meant for a gap at 95% of its measured distance still passes, and one past it fails, however
        # far it gets off a lip: the intended move crosses with no help at the far side.
        c = Crossing("sprint", "gap", 6.27, {"sprint jump"})
        self.assertEqual(check_crossing(c, {"walk", "jump", "sprint jump"}, ENV), [])
        c.need = 6.5
        self.assertTrue(any("too close" in f for f in check_crossing(c, {"walk", "jump", "sprint jump"}, ENV)))

    def test_the_wall_run_is_held_to_the_widest_gap_it_crosses(self):
        self.assertEqual(reach("wall run", ENV), 14.0)

    def test_a_jump_without_measured_gaps_gets_the_step_up_allowance(self):
        # The fixture's sprint jump and air dash has no widest gaps: a parabola over its 11.97 m peaking at the jump's
        # 2 m, a further 0.35 m down past where it lands.
        expected = 11.97 / 2 * (math.sqrt(1 + 0.35 / 2) - 1)
        self.assertAlmostEqual(locks.step_up_allowance("sprint jump and air dash", ENV), expected)
        self.assertAlmostEqual(locks.catch_reach("sprint jump and air dash", ENV), 11.97 + expected)
        self.assertEqual(locks.step_up_allowance("sprint jump and air dash", dict(ENV, stepHeight=0)), 0.0)
        # 13.5 m: 88.7% of it bare, 92.4% with the allowance; 13.9 m: 89.7%.
        c = Crossing("ropes", "gap", 13.5, {"rope"}, fixtures={"rope"})
        self.assertTrue(any(f.startswith("ropes: sprint jump and air dash reaches 12.47 m") for f in check_crossing(c, EVERYTHING, ENV)))
        c.need = 13.9
        self.assertEqual(check_crossing(c, EVERYTHING, ENV), [])

    def test_it_needs_its_figures(self):
        with self.assertRaises(LockError):
            locks.step_up_allowance("sprint jump and air dash", dict(ENV, stepHeight=float("nan")))
        env = dict(ENV, jumps=[dict(m, widestGapCatchingLip=float("nan")) if m["move"] == "sprint jump" else m for m in ENV["jumps"]])
        with self.assertRaises(LockError):
            locks.catch_reach("sprint jump", env)


class KnownHoles(unittest.TestCase):
    """A move known to get across a crossing it shouldn't (known_holes) is listed, not failed, until it no longer does."""

    def test_a_known_hole_is_listed_not_failed(self):
        c = Crossing("rope", "gap", 9.0, {"rope"}, fixtures={"rope"}, known_holes={"sprint jump"})
        self.assertEqual(check_crossing(c, BEFORE_DASH, ENV), [])
        holes = locks.open_holes([(c, BEFORE_DASH)], ENV)
        self.assertEqual(len(holes), 1)
        self.assertTrue(holes[0].startswith("rope: sprint jump reaches 9.70 m"), holes)

    def test_a_closed_hole_still_listed_fails(self):
        c = Crossing("rope", "gap", 12.0, {"rope"}, fixtures={"rope"}, known_holes={"sprint jump"})
        self.assertTrue(any("take it off the list" in f for f in check_crossing(c, BEFORE_DASH, ENV)))
        self.assertEqual(locks.open_holes([(c, BEFORE_DASH)], ENV), [])

    def test_only_its_own_moves_are_let_through(self):
        c = Crossing("rope", "gap", 9.0, {"rope"}, fixtures={"rope"}, known_holes={"jump"})
        self.assertTrue(any(f.startswith("rope: sprint jump reaches") for f in check_crossing(c, BEFORE_DASH, ENV)))


class DashJumpAndAirDash(unittest.TestCase):
    """The longest one-jump gap (dash off a lip, coyote jump, air dash past the peak): expert tech, measured."""

    EXPERT = EVERYTHING | {"dash, jump and air dash"}

    def test_its_reach_is_measured(self):
        self.assertEqual(reach("dash, jump and air dash", ENV), 16.45)

    def test_a_gap_only_it_crosses_passes(self):
        c = Crossing("mastery gap", "gap", 14.5, {"dash, jump and air dash"})
        self.assertEqual(check_crossing(c, self.EXPERT, ENV), [])

    def test_a_gap_a_sprint_jump_and_air_dash_nearly_reaches_fails(self):
        c = Crossing("mastery gap", "gap", 12.5, {"dash, jump and air dash"})
        self.assertTrue(check_crossing(c, self.EXPERT, ENV), "A sprint jump and air dash reaches 11.97 m, over 90% of 12.5.")

    def test_it_needs_a_run_up(self):
        c = Crossing("mastery gap", "gap", 14.5, {"dash, jump and air dash"}, run_up=False)
        self.assertTrue(check_crossing(c, self.EXPERT, ENV), "With no run-up to the lip, it can't be done.")


class Geometry(unittest.TestCase):
    def test_ceiling_rules_out_jumps(self):
        c = Crossing("slot", "gap", 1.5, {"slide"}, ceiling=1.3, fixtures={"slot"})
        self.assertEqual(check_crossing(c, BASICS, ENV), [], "Under the slot's ceiling only the slide crosses.")
        c.ceiling = None
        self.assertTrue(check_crossing(c, BASICS, ENV), "Without the ceiling a jump crosses too.")

    def test_a_crouch_passage_fits_a_crouch_but_not_standing(self):
        c = Crossing("tunnel", "passage", 6.0, {"crouch"}, ceiling=1.3)
        self.assertEqual(check_crossing(c, {"walk", "jump", "sprint jump", "crouch"}, ENV), [])
        c.ceiling = 1.8
        self.assertTrue(any("walk" in f for f in check_crossing(c, {"walk", "crouch"}, ENV)), "Too high: it can be walked.")
        c.ceiling = 0.9
        self.assertTrue(any("ruled out" in f for f in check_crossing(c, {"walk", "crouch"}, ENV)), "Too low: it can't be crouched through.")

    def test_timing_and_no_run_up_leave_only_the_roll(self):
        c = Crossing("roll", "passage", 4.5, {"roll"}, ceiling=1.2, timed=True, run_up=False, dash_blocked=True)
        self.assertEqual(check_crossing(c, EVERYTHING, ENV), [])
        c.timed = False
        self.assertTrue(any("crouch" in f for f in check_crossing(c, EVERYTHING, ENV)))

    def test_a_need_rounded_from_exactly_the_intended_share_passes(self):
        # The course's hardest stretch sizes a gap at exactly INTENDED_SHARE of a reach, which the specs round to 0.1 mm.
        need = round(locks.INTENDED_SHARE * 7.8, 4)
        env = dict(ENV, jumps=[dict(m, distance=7.8) if m["move"] == "sprint jump" else m for m in ENV["jumps"]])
        c = Crossing("gap", "gap", need, {"sprint jump"}, also_allowed={"sprint jump and air dash"})
        self.assertEqual(check_crossing(c, BASICS, env), [])

    def test_no_run_up_rules_out_the_slide_only_until_the_dash_is_taught(self):
        # A dash from standing, then Crouch, slides on the dash's end (Crouching's Dash Slide Window): once the dash is
        # taught, no run-up doesn't stop the slide, unless the dash's line is blocked too.
        c = Crossing("roll", "passage", 4.5, {"roll"}, ceiling=1.2, timed=True, run_up=False)
        self.assertEqual(check_crossing(c, BEFORE_DASH, ENV), [], "Before the dash, no run-up rules out the slide.")
        self.assertTrue(any(f.startswith("roll: slide ") for f in check_crossing(c, EVERYTHING, ENV)),
                        "With the dash taught, a dash into a slide gets through.")
        c.dash_blocked = True
        self.assertEqual(check_crossing(c, EVERYTHING, ENV), [], "With the dash's line blocked, there's no dash to slide from.")

    def test_fixture_moves_need_their_fixture(self):
        c = Crossing("rope", "gap", 14.0, {"rope"}, fixtures={"rope"})
        self.assertEqual(check_crossing(c, BEFORE_DASH, ENV), [])
        c.fixtures = set()
        self.assertTrue(any("ruled out" in f for f in check_crossing(c, BEFORE_DASH, ENV)))

    def test_an_unrelated_fixture_move_present_fails(self):
        c = Crossing("panel", "climb", 6.0, {"climb"}, fixtures={"panel", "ladder"})
        self.assertTrue(any("ladder gets through" in f for f in check_crossing(c, BEFORE_DASH, ENV)))

    def test_reach_is_infinite_for_crouching(self):
        c = Crossing("tunnel", "passage", 100.0, {"crouch"}, ceiling=1.3)
        self.assertTrue(math.isinf(locks._reach_for("crouch", c, ENV)))


class RaisedBand(unittest.TestCase):
    """A marked band starting high on its wall (wall_band), a bounce pad lifting the character onto it (lift), and the
    reaches a level works out itself for a crossing (reaches). In the fixture a jump's peak takes the body's top to
    maxJumpHeight + standHeight = 3.76 m, so a band from 4.2 m is out of a jump's reach."""

    def gap(self, need=19.0, band=4.2, lift=9.0, reaches=None, **kw):
        reaches = {"bounce, air dash and wall run": 22.0, "bounce and wall run": 16.0, "bounce and air dash": 15.0} if reaches is None else reaches
        reaches.setdefault("bounce", 12.0)
        return Crossing("raised", "gap", need, {"bounce, air dash and wall run"}, wall_beside=True, fixtures={"bounce pad"},
                        wall_band=band, lift=lift, reaches=reaches, **kw)

    def taught(self, c):
        return EVERYTHING | set(c.reaches)

    def test_a_band_out_of_a_jumps_reach_rules_out_the_wall_run_from_the_floor(self):
        c = Crossing("high band", "gap", 11.0, {"sprint jump and air dash"}, wall_beside=True, wall_band=4.2)
        self.assertEqual(locks._ruled_out("wall run", c, ENV, EVERYTHING), "the marked band is out of a jump's reach from the floor")
        self.assertEqual(check_crossing(c, EVERYTHING, ENV), [])

    def test_a_band_within_a_jumps_reach_doesnt(self):
        c = Crossing("low band", "gap", 11.0, {"sprint jump and air dash"}, wall_beside=True, wall_band=4.0)
        self.assertIsNone(locks._ruled_out("wall run", c, ENV, EVERYTHING))
        self.assertTrue(any("wall run reaches" in f for f in check_crossing(c, EVERYTHING, ENV)))

    def test_the_lifted_way_passes_and_the_rest_fall_short(self):
        c = self.gap()
        self.assertEqual(check_crossing(c, self.taught(c), ENV), [])

    def test_a_lift_with_the_band_in_a_jumps_reach_fails(self):
        c = self.gap(band=4.0)
        self.assertTrue(any("doesn't need the lift" in f for f in check_crossing(c, self.taught(c), ENV)))

    def test_a_lift_that_doesnt_clear_the_band_fails_and_rules_out_its_wall_run(self):
        c = self.gap(lift=4.3)
        failures = check_crossing(c, self.taught(c), ENV)
        self.assertTrue(any("doesn't take the feet over the marked band" in f for f in failures))
        self.assertTrue(any("its intended move, bounce, air dash and wall run, is ruled out" in f for f in failures))

    def test_moves_named_with_bounce_need_a_pad(self):
        c = self.gap()
        c.fixtures = set()
        self.assertEqual(locks._ruled_out("bounce and air dash", c, ENV, self.taught(c)), "no bounce pad")

    def test_its_reaches_are_held_to_as_measured_moves(self):
        c = self.gap(reaches={"bounce, air dash and wall run": 22.0, "bounce and air dash": 17.5})
        self.assertTrue(any("bounce and air dash reaches 17.50 m" in f for f in check_crossing(c, self.taught(c), ENV)))
        c = self.gap(reaches={"bounce, air dash and wall run": 19.5})
        self.assertTrue(any("too close" in f for f in check_crossing(c, self.taught(c), ENV)))

    def test_its_reaches_count_only_where_taught(self):
        c = self.gap(reaches={"bounce, air dash and wall run": 22.0, "bounce and air dash": 18.5})
        self.assertEqual(check_crossing(c, EVERYTHING | {"bounce, air dash and wall run"}, ENV), [])


if __name__ == "__main__":
    unittest.main()
