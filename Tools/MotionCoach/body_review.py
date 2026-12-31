"""Candidate observations on a 60 Hz final IK pose. No runtime feedback."""
from itertools import groupby
from math import acos, degrees

LIMBS = ("FL", "FR", "HL", "HR")
ZONES = ("head", "chest", "hip") + tuple(l + j for l in LIMBS for j in ("Root", "Mid", "End"))
LABELS = dict(FL="左前肢", FR="右前肢", HL="左后肢", HR="右后肢")
FIELDS = {"torsoDeg", "hipDeg", "together", "skinRatio", "skinVertex", "skinZone", "skinFaces", "skinRefMM2"}
for limb in LIMBS:
    FIELDS.update(limb + k for k in ("Angle", "Bend", "Pole", "Reach", "Phase", "Active",
                                     "BX", "BY", "BZ", "AX", "AY", "AZ"))
for limb in ("HL", "HR"):
    FIELDS.update(limb + k for k in ("NX", "NY", "NZ", "WebStep", "ToeStep", "Push"))


def turn(a, b, prefix):
    x = [a[prefix + k] for k in "XYZ"]
    y = [b[prefix + k] for k in "XYZ"]
    if min(sum(v*v for v in xyz) for xyz in (x, y)) < .9:
        return None
    return degrees(acos(min(1., max(-1., sum(i*j for i, j in zip(x, y))))))


def bent(r, l):
    # Both a nearly straight limb and a folded-back target make the
    # projected bend plane poorly conditioned.
    return 28 < r[l+"Angle"] < 160 and r[l+"Reach"] > .23


def runs(rows, predicate, minimum):
    for key, group in groupby(rows, key=predicate):
        if key is not None:
            segment = list(group)
            if len(segment) >= minimum:
                yield segment


def coordination(r):
    if (r["roll"] or r["lookout"] > .01 or r["blocked"] or r["jump"] != "-" or r["jumpWave"]
            or abs(r["error"]) > 10 or not (r["HLActive"] and r["HRActive"])):
        return None
    if r["gait"] not in ("ProneTogether", "SupineAlternate", "Dolphin"):
        return None
    return r["gait"], r["together"]


def phase_error(r):
    expected = 0 if r["together"] else .5
    return abs((r["HLPhase"] - r["HRPhase"] - expected + .5) % 1 - .5)


def analyze(rows):
    # Rows before the first IK solve are never reference motion.
    missing = FIELDS.difference(rows[0])
    if missing:
        raise ValueError("incomplete body trace: " + ", ".join(sorted(missing)))
    hits = {}
    def note(rule, part, a, b, peak, score, detail):
        # Merge adjacent overlapping windows, keeping the worst observed
        # measurement, its own frame window and every separate occurrence.
        key = (rule, part)
        events = hits.setdefault(key, [])
        event = dict(rule=rule, part=part, frame=int(peak["frame"]), start=int(a["frame"]),
                     end=int(b["frame"]), score=round(score, 4), detail=detail)
        if events and event["start"] <= events[-1]["until"] + 1:
            if score > events[-1]["score"]:
                events[-1].update(event)
        else:
            events.append(event)
        events[-1]["until"] = event["end"]

    body = rows[2:]
    for l in LIMBS:
        label = LABELS[l]
        # Check the solver against the hint, then the hint itself against
        # the incoming pose, even when the solver obeys it perfectly.
        for seg in runs(body, lambda r: l if (bent(r, l) and r[l+"Pole"] > .2
                                             and r[l+"Bend"] < -.35) else None, 2):
            r = min(seg, key=lambda x: x[l+"Bend"])
            note("opposite", l, seg[0], seg[-1], r, -r[l+"Bend"],
                 f'{label}弯向与引导方向点积 {r[l+"Bend"]:.2f}，关节内角 {r[l+"Angle"]:.1f}°，持续 {len(seg)} 帧')
        for i in range(4, len(body)):
            a, b = body[i-4], body[i]
            angle = turn(a, b, l+"B")
            if angle is None or angle < 100:
                continue
            swing = turn(a, b, l+"A")
            if swing is None or swing > 35 or not all(bent(r, l) for r in body[i-4:i+1]):
                continue
            note("bendPlane", l, a, b, b, angle,
                 f'{label}弯向转过 {angle:.1f}°，近端至末端方向仅变 {swing:.1f}°，内角 {a[l+"Angle"]:.1f}° → {b[l+"Angle"]:.1f}°')

    for l in ("HL", "HR"):
        for i, b in enumerate(body):
            for width, threshold in ((1, 70), (3, 105)):
                if i < width:
                    continue
                a = body[i-width]
                angle = turn(a, b, l+"N")
                if angle is None:
                    raise ValueError(f"missing {l} web normal at {b['frame']}")
                if angle > threshold:
                    toe = max(r[l+"ToeStep"] for r in body[i-width+1:i+1])
                    note("web", l, a, b, b, angle,
                         f'{LABELS[l]}蹼面相对小腿转过 {angle:.1f}°，趾向单帧峰值 {toe:.1f}°，发力权重 {a[l+"Push"]:.2f} → {b[l+"Push"]:.2f}')

    for seg in runs(body, lambda r: r["skinVertex"] if r["skinRatio"] < .12 else None, 6):
        r = min(seg, key=lambda x: x["skinRatio"])
        zone = ZONES[int(r["skinZone"])]
        note("skin", "v" + str(int(r["skinVertex"])), seg[0], seg[-1], r, 1-r["skinRatio"],
             f'{zone} 附近顶点 {r["skinVertex"]:.0f} 的 {r["skinFaces"]:.0f} 个相邻三角面，参考面积 {r["skinRefMM2"]:.1f} mm²，最低剩 {r["skinRatio"]:.1%}，连续 {len(seg)} 帧低于 12%')

    for a, r in zip(body, body[1:]):
        if r["torsoDeg"] > 20 and abs(r["hipDeg"] - r["chestDeg"]) > 10:
            note("torso", "spine", a, r, r, r["torsoDeg"],
                 f'髋部转动 {r["hipDeg"]:.1f}°，胸部 {r["chestDeg"]:.1f}°，胸相对髋转动 {r["torsoDeg"]:.1f}°')
    # The oscillator and the final leg geometry are independent witnesses.
    for steady in runs(body, coordination, 12):
        for seg in runs(steady, lambda r: 1 if phase_error(r) > .2 else None, 12):
            r = max(seg, key=phase_error)
            note("phase", "hind", seg[0], seg[-1], r, phase_error(r),
                 f'后肢节拍偏离预期 {phase_error(r):.2f} 周期，连续 {len(seg)} 帧超过 0.2 周期')
        if steady[0]["together"]:
            def mismatch(r):
                return abs(r["HLReach"] - r["HRReach"])
            for seg in runs(steady, lambda r: 1 if mismatch(r) > .22 else None, 10):
                r = max(seg, key=mismatch)
                note("reach", "hind", seg[0], seg[-1], r, mismatch(r),
                     f'同步蹬水时后肢伸展率相差 {mismatch(r):.1%}，持续 {len(seg)} 帧')
    return sorted(({k: v for k, v in e.items() if k != "until"}
                   for group in hits.values() for e in group), key=lambda i: i["frame"])
