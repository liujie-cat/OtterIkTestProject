"""Synthetic faults and counterexamples, no Unity installation required."""
import unittest
from math import radians, cos, sin

from body_review import FIELDS, LIMBS, analyze
from tickets import signature
from github_tickets import marker, prior


def sample(i):
    row = dict.fromkeys(FIELDS, 0.)
    row.update(frame=i, skinRatio=1., skinVertex=311, skinFaces=6, skinRefMM2=713,
               together=1, roll=0, blocked=0, jump="-", jumpWave=0, error=0, lookout=0,
               gait="ProneTogether", pose="Prone", event="", dive=0., gap=2., chestDeg=0.)
    for limb in LIMBS:
        for k, v in dict(Angle=95, Bend=1., Pole=.5, Reach=.7, Active=1, AX=1, BY=1, NZ=1).items():
            row[limb+k] = v
    return row


class ProbeTests(unittest.TestCase):
    def setUp(self):
        self.rows = [sample(i) for i in range(45)]

    def hits(self):
        return [x["rule"] for x in analyze(self.rows)]

    def test_wrong_pole_side_and_degenerate_hint(self):
        for limb in LIMBS:
            rows = [sample(i) for i in range(16)]
            for r in rows[5:9]:
                r[limb+"Bend"] = -.8
            self.assertEqual(analyze(rows)[0]["part"], limb)
            for r in rows:
                r[limb+"Pole"] = .001
            self.assertFalse(analyze(rows))

    def test_rotating_pole_and_full_extension(self):
        for r in self.rows[12:]:
            r["HLBY"] = -1
        self.assertEqual(self.hits(), ["bendPlane"])
        self.rows[11]["HLAngle"] = 179.
        self.assertEqual(self.hits(), [])

    def test_relative_web_and_gradual_stroke(self):
        for i, r in enumerate(self.rows):
            r["rollDeg"] = 8*i
            r["HRNZ"], r["HRNY"] = cos(radians(i*12)), sin(radians(i*12))
        self.assertFalse(self.hits())
        for r in self.rows[14:]:
            r["HLNZ"] = -1
        self.assertEqual(self.hits(), ["web"])

    def test_same_mesh_patch_required(self):
        for i in range(12):
            self.rows[i].update(skinVertex=i, skinRatio=.08)
        self.assertFalse(self.hits())
        for r in self.rows[15:21]:
            r["skinRatio"] = .07
        self.assertEqual(self.hits(), ["skin"])

    def test_body_and_pair(self):
        for r in self.rows:
            r.update(hipDeg=30., chestDeg=30., torsoDeg=0., HRPhase=.5, together=0, gait="SupineAlternate")
        self.assertFalse(self.hits())
        for r in self.rows[15:]:
            r.update(HRReach=.3, together=1, gait="ProneTogether")
        self.assertEqual(set(self.hits()), {"phase", "reach"})
        for r in self.rows:
            r["roll"] = 1
        self.assertFalse(self.hits())
        self.rows[20].update(chestDeg=1., torsoDeg=29.)
        self.assertEqual(self.hits(), ["torso"])

    def test_skip_open_and_closed_issues_but_not_unrelated_pr(self):
        for status in ("open", "closed"):
            item = dict(state=status, body=marker("skin"), html_url="sample")
            self.assertEqual(prior([item], "skin"), "sample")
            self.assertIsNone(prior([item], "joints"))
            self.assertIsNone(prior([dict(item, pull_request={})], "skin"))

    def test_partial_trace_cannot_pass(self):
        del self.rows[0]["FRPole"]
        with self.assertRaises(ValueError):
            analyze(self.rows)

    def test_symmetry_and_different_context(self):
        ticket = dict(rule="web", frame=10, part="HL")
        key = signature(ticket, self.rows)
        self.assertEqual(key, signature(dict(ticket, part="HR"), self.rows))
        self.rows[10]["dive"] = .3
        self.assertNotEqual(key, signature(ticket, self.rows))


if __name__ == "__main__":
    unittest.main()
