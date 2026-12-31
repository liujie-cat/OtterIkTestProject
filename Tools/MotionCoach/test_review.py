"""Fast checks of the controller-independent scoring and trial generator."""
import tempfile
import unittest
from pathlib import Path

from coach import cases, variations
from review import delta, evaluate, read_trace


class MotionChecks(unittest.TestCase):
    def setUp(self):
        self.plan = dict(name="synthetic", mode="downshift")
        self.rows = [dict(frame=i, pose="Supine", gear="Slow", gait="ProneTogether",
                          headDeg=0, chestDeg=0, step=0, headStep=0, overlap=0,
                          roll=int(i < 20), error=0, side=0, heading=179, yaw=179,
                          lookout=0, dive=0, jump="-", event="") for i in range(25)]

    def flags(self):
        return [(i["rule"], i["frame"]) for i in evaluate(self.plan, self.rows)["issues"]]

    def test_straight_sway_and_intended_turn(self):
        self.rows[9].update(heading=-179, error=30)
        self.assertEqual(delta(-179, 179), 2)
        self.assertEqual(self.flags(), [("sway", 9)])
        self.rows[8]["yaw"] = 120
        self.assertEqual(self.flags(), [])

    def test_head_sway_and_snap_are_separate(self):
        self.rows[3]["side"] = .08
        self.rows[10]["chestDeg"] = 176
        self.assertIn(("chestDeg", 10), self.flags())
        self.assertIn(("sway", 3), self.flags())

    def test_missing_action_is_not_a_pass(self):
        for r in self.rows:
            r.update(gear="Park", gait="Rest", roll=0)
        self.assertEqual(set(dict(self.flags())), {"cruise", "downshift"})

    def test_bad_recording(self):
        with tempfile.TemporaryDirectory() as folder:
            csv = Path(folder) / "pose.csv"
            for frame, axis in [(3, "1"), (2, "NaN")]:
                csv.write_text(f"frame,axis,heading\n0,0,0\n1,0,0\n{frame},{axis},0\n")
                with self.assertRaises(ValueError):
                    read_trace(csv, 3)

    def test_deterministic_inputs(self):
        plans = cases() + list(variations(173, 21))
        self.assertEqual(plans, cases() + list(variations(173, 21)))
        self.assertEqual(len(plans), len({p["name"] for p in plans}))
        for plan in plans:
            frames = [s["at"] for s in plan["steps"]]
            self.assertEqual(frames[0], 0)
            self.assertEqual(frames, sorted(set(frames)))
            self.assertLess(frames[-1], plan["frames"])


if __name__ == "__main__":
    unittest.main()
