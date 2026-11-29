"""Tests of the route plan (levelspec.route) the Tutorial Ring's script writes, and of the tempo report (levelspec.tempo)
read from a saved route: run with  python3 -m unittest discover -s Tools/LevelSpec/tests.

The plan has a section for every lesson and course stretch, in the order they're run, each starting at a checkpoint the
spec has, in the part it's in, with steps that each end somehow; every crossing it plays is one the lock check holds,
its variants are jumps the crossing must stop, and a section's hash follows its steps and its own pieces and its face's
(a lesson's change not its neighbours'). The tempo report
counts presses per eighth and per half, and the gaps between them, across checkpoints too.
"""

import copy
import os
import sys
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
TOOL = os.path.dirname(HERE)
sys.path.insert(0, TOOL)
sys.path.insert(0, os.path.join(TOOL, "examples"))

import levelspec  # noqa: E402
from levelspec import route, tempo  # noqa: E402

import tutorial_ring  # noqa: E402


class Plan(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.spec = levelspec.normalize(tutorial_ring.build())
        cls.plan = tutorial_ring.route_plan(cls.spec)

    def test_every_lesson_and_stretch_has_a_section_in_the_order_run(self):
        lessons = [name for face in tutorial_ring.LESSONS for name, _ in face]
        stretches = [f"C{n + 1}-start" for n in range(len(tutorial_ring.STRETCHES))]
        main = [s["id"] for s in self.plan["sections"] if s["line"] == "main"]
        self.assertEqual(main, lessons + stretches)
        # A mastery line for each stretch that has one, starting at its stretch's checkpoint.
        mastery = [s for s in self.plan["sections"] if s["line"] == "mastery"]
        self.assertEqual([s["checkpoint"] for s in mastery], [f"C{n + 1}-start" for n in range(3)])
        self.assertEqual(self.plan["version"], route.VERSION)

    def test_each_section_starts_at_a_checkpoint_in_its_part(self):
        for section in self.plan["sections"]:
            part = next(p for p in self.spec["parts"] if p["name"] == section["eighth"])
            ids = [p.get("id") for p in part["pieces"] if p["piece"] == "Checkpoint"]
            self.assertIn(section["checkpoint"], ids, f"{section['id']}: its checkpoint should be in its part, {section['eighth']}.")
            frame = section["frame"].split("/")[-1]
            self.assertIn(section["line"], ("main", "mastery"))
            self.assertTrue(any(p["piece"] == "Placed" and p.get("name") == frame for p in part["pieces"]),
                            f"{section['id']}: its frame, {section['frame']}, should be a Placed group of its part.")

    def test_every_step_ends_somehow_and_every_press_comes(self):
        for section in self.plan["sections"]:
            self.assertTrue(section["steps"], f"{section['id']} should have steps.")
            for step in section["steps"]:
                ends = [k for k in step if k.startswith("until")]
                self.assertTrue(ends, f"{section['id']}: '{step['name']}' should end somehow.")
                if "press" in step:
                    self.assertTrue(any(k in step for k in ("pressAt", "pressAfter", "pressOn")),
                                    f"{section['id']}: '{step['name']}' should say when its press comes.")
                self.assertTrue("to" in step or "dir" in step, f"{section['id']}: '{step['name']}' should steer somewhere.")

    def test_its_crossings_are_the_lock_checks_and_their_variants_moves_it_must_stop(self):
        checked = {c.name: c for c, _ in tutorial_ring.CROSSINGS}
        for section in self.plan["sections"]:
            steps_of = {s.get("crossing") for s in section["steps"]}
            for c in section["crossings"]:
                self.assertIn(c["name"], checked, f"{section['id']}: its crossing '{c['name']}' should be one the lock check holds.")
                self.assertIn(c["name"], steps_of, f"{section['id']}: its crossing '{c['name']}' should have steps.")
                for v in c["variants"]:
                    self.assertNotIn(v["move"], checked[c["name"]].intended | checked[c["name"]].also_allowed,
                                     f"{c['name']}: its variant '{v['move']}' should be a move it stops.")
                    own = v.get("steps")
                    self.assertTrue(any(s.get("timed") for s in (own or [s for s in section["steps"] if s.get("crossing") == c["name"]])),
                                    f"{c['name']}: a variant should have a timed press to try it at.")

    def test_a_sections_hash_is_of_its_own_pieces(self):
        # A change to one lesson's pieces changes its hash, not its neighbours' on the same face.
        spec = levelspec.normalize(tutorial_ring.build())
        before = {x["id"]: x["hash"] for x in tutorial_ring.route_plan(spec)["sections"]}
        for part in spec["parts"]:
            for piece in part["pieces"]:
                if piece.get("parent") == "Tutorial Ring/Face 3/L03-sprint" and piece["piece"] == "Platform":
                    piece["top"] = piece["top"] + 0.01
                    break
        after = {x["id"]: x["hash"] for x in tutorial_ring.route_plan(spec)["sections"]}
        changed = sorted(k for k in before if before[k] != after[k])
        self.assertEqual(changed, ["L03-sprint"])
        # A change to the face itself (its ring walls, its lane) changes every section on it.
        for part in spec["parts"]:
            for piece in part["pieces"]:
                if piece.get("parent") == "Tutorial Ring/Face 3" and piece["piece"] != "Placed":
                    piece["_moved"] = True
                    break
        faced = {x["id"]: x["hash"] for x in tutorial_ring.route_plan(spec)["sections"]}
        on_face = {x["id"] for x in tutorial_ring.route_plan(spec)["sections"] if x["frame"].startswith("Face 3/")}
        self.assertEqual({k for k in after if after[k] != faced[k]}, on_face)

    def test_a_sections_hash_follows_its_steps_and_its_pieces(self):
        section = tutorial_ring.ROUTE[2]
        pieces = [{"piece": "Block"}]
        a = section.to_json(pieces)["hash"]
        self.assertEqual(a, section.to_json(copy.deepcopy(pieces))["hash"])
        self.assertNotEqual(a, section.to_json([{"piece": "Block", "x0": 1}])["hash"])
        moved = copy.deepcopy(section)
        moved.steps[0]["dir"] = [0.1, 0.99]
        self.assertNotEqual(a, moved.to_json(pieces)["hash"])


def _press(button, seconds, along=0.0):
    return {"button": button, "frame": round(seconds / 0.02), "seconds": seconds, "along": along}


class Tempo(unittest.TestCase):
    ROUTE = {"sections": [
        {"id": "A", "eighth": "Lessons 1 (SE)", "seconds": 4.0, "presses": [_press("Jump", 1.0, 5.0), _press("Dash", 1.5, 10.0)]},
        {"id": "B", "eighth": "Lessons 1 (SE)", "seconds": 2.0, "presses": [_press("Crouch", 0.5, 3.0)]},
        {"id": "C", "eighth": "Course 1 (NW)", "seconds": 3.0, "presses": []},
        {"id": "D", "eighth": "Course 1 (NW)", "seconds": 6.0, "presses": [_press("Jump", 2.0), _press("Jump", 2.4)]},
    ]}

    def test_it_counts_presses_and_gaps_per_eighth(self):
        eighths, halves, _ = tempo.tempo(self.ROUTE)
        lessons = dict(eighths)["Lessons 1 (SE)"]
        self.assertEqual(lessons["presses"], 3)
        self.assertAlmostEqual(lessons["seconds"], 6.0)
        self.assertAlmostEqual(lessons["per_minute"], 30.0)
        # 0.5 s inside A, then 2.5 s left of A and 0.5 s into B across its checkpoint.
        self.assertAlmostEqual(lessons["least_gap"], 0.5)
        self.assertAlmostEqual(lessons["most_gap"], 3.0)
        self.assertEqual(lessons["quick"], 1)
        self.assertAlmostEqual(lessons["median_metres"], 5.0)

    def test_a_section_without_presses_adds_its_time_to_the_gap_across_it(self):
        course = dict(tempo.tempo(self.ROUTE)[0])["Course 1 (NW)"]
        self.assertEqual(course["gaps"], 1)
        self.assertAlmostEqual(course["least_gap"], 0.4)
        whole = tempo.summary(self.ROUTE["sections"])
        # From B's last press (1.5 s of it left), all of C (3 s), to D's first (2 s): 6.5 s.
        self.assertAlmostEqual(whole["most_gap"], 6.5)

    def test_other_ways_are_kept_apart(self):
        route = {"sections": self.ROUTE["sections"] + [
            {"id": "D-mastery", "eighth": "Course 1 (NW)", "line": "mastery", "seconds": 5.0, "presses": [_press("Jump", 1.0)]}]}
        eighths, halves, others = tempo.tempo(route)
        self.assertEqual(dict(halves)["Course"]["presses"], 2)
        self.assertEqual([n for n, _ in others], ["D-mastery (mastery)"])

    def test_halves_are_the_eighths_first_words(self):
        _, halves, _ = tempo.tempo(self.ROUTE)
        self.assertEqual([name for name, _ in halves], ["Lessons", "Course"])
        self.assertIn("| Lessons |", tempo.table(self.ROUTE))


if __name__ == "__main__":
    unittest.main()
