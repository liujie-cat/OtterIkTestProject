"""Offline motion assertions on the final pose, in metres/degrees at 60 Hz."""
import csv
import itertools
import math

TEXT = {"keys", "water", "event", "gear", "pose", "gait", "aim", "jump"}


def delta(a, b):
    return (a - b + 180) % 360 - 180


def span(values):
    values = list(values)
    return max(values) - min(values)


def read_trace(path, expected):
    with path.open(encoding="utf8", newline="") as src:
        rows = [{k: v if k in TEXT else float(v) for k, v in r.items()} for r in csv.DictReader(src)]
    if expected < 3 or len(rows) != expected or any(r["frame"] != i for i, r in enumerate(rows)):
        raise ValueError("missing or unordered simulation frames")
    for r in rows:
        if not all(math.isfinite(v) for k, v in r.items() if k not in TEXT):
            raise ValueError(f"non-finite pose at {r['frame']}")
        r["error"] = delta(r["axis"], r["heading"])
    return rows


def evaluate(plan, rows):
    issues, rolls = [], []
    def flag(key, at, note):
        issues.append(dict(rule=key, frame=int(at), detail=note))

    # The first two rendered samples straddle the bind-pose / IK handoff.
    # Keep them in the trace, but measure discontinuities after that handoff.
    for key, limit, unit in [("headDeg", 12, "°"), ("chestDeg", 15, "°"),
                             ("step", .075, " m"), ("headStep", .035, " m"),
                             ("overlap", .012, " m")]:
        peak = max(rows[2:], key=lambda r: r[key])
        if peak[key] > limit:
            flag(key, peak["frame"], f"{peak[key]:.4f}{unit} > {limit}{unit}")

    # A commanded bend, steering lag at entry, or vertical dive is not a
    # straight roll. Compare with the intended body axis, not camera pixels.
    for active, group in itertools.groupby(rows, key=lambda r: r["roll"]):
        segment = list(group)
        start, end = segment[0], segment[-1]
        if not active or len(segment) < 12:
            continue
        valid = (abs(start["error"]) < 16
                 and span(delta(r["heading"], start["heading"]) for r in segment) < 5
                 and span(delta(r["yaw"], start["yaw"]) for r in segment) < 5
                 and all(r["lookout"] < .1 and abs(r["dive"]) < .04
                         and r["jump"] == "-" and "Dive:" not in r["event"] for r in segment))
        sway = span(r["error"] for r in segment)
        side = span(r["side"] for r in segment)
        rolls.append(dict(start=int(start["frame"]), end=int(end["frame"]), pose=start["pose"],
                          steady=valid, yaw=round(sway, 2), mm=round(side * 1000, 1)))
        if valid and (sway > 24 or side > .065):
            field = "error" if sway > 24 else "side"
            peak = max(segment, key=lambda r: abs(r[field]))
            flag("sway", peak["frame"], f'{start["pose"]} · {sway:.1f}° / {1000 * side:.0f} mm')

    mode = plan["mode"]
    last = rows[-1]
    def require(value, rule, hint, frame=last["frame"]):
        if not value:
            flag(rule, frame, hint)

    # Missing an input entirely must never produce a passing, motionless run.
    require(any(r["gait"] == "ProneTogether" for r in rows), "cruise", "未进入俯泳")
    if mode == "throw":
        fetch = next((r for r in rows if r["hand"] == 0), None)
        aim = next((r for r in rows if "Shift:throw" in r["event"]), None)
        release = next(s["at"] for s in plan["steps"] if "L" in s["keys"] and not s["stone"])
        require(fetch and aim and fetch["frame"] < aim["frame"], "pickup", "未完成持石俯泳转预备")
        require(aim and any(r["pose"] == "Supine" and r["roll"] for r in rows[int(aim["frame"]):release]),
                "roll", "投掷前没有执行仰泳翻身", release)
        require(any(r["ready"] and r["aim"] == "Supine" for r in rows[:release]), "aim",
                "点击前未完成瞄准", release)
        require(any(r["flight"] for r in rows[release:]) and last["hand"] < 0,
                "throw", "点击后未出手", release)
    elif mode == "flip":
        taps = [s["at"] for s in plan["steps"] if "F" in s["keys"]]
        for i, t in enumerate(taps):
            stop = taps[i+1] if i+1 < len(taps) else len(rows)
            wanted = ("Supine", "Prone")[i]
            require(any(r["pose"] == wanted and r["roll"] for r in rows[t:stop])
                    and rows[stop-1]["pose"] == wanted and not rows[stop-1]["roll"],
                    "flip", f"未在下一次输入前完成 {wanted}", t)
    elif mode == "downshift":
        require(last["pose"] == "Supine" and last["gear"] == "Slow" and not last["roll"],
                "downshift", "降档后未回到仰泳")
    elif mode == "lookout":
        require(max(r["lookout"] for r in rows) > .96 and last["lookout"] < .01
                and last["pose"] == "Supine" and last["gear"] == "Slow", "lookout", "瞭望或恢复未完成")
    elif mode == "jump":
        require(any(r["jump"] == "air" for r in rows) and last["jump"] == "-"
                and last["gait"] == "ProneTogether", "jump", "未离水或未恢复俯泳")
    elif mode in ("combo", "wall"):
        require(any("Dive:" in r["event"] for r in rows) and any("Surface:" in r["event"] for r in rows)
                and abs(last["dive"]) < .015 and last["pose"] == "Prone", "dive", "未完成潜浮")
        require(max(r["dive"] for r in rows) > .13, "depth", "未实际下潜")
        if mode == "wall":
            closest = min(r["wallGap"] for r in rows)
            require(closest < .46, "approach", "未到达障碍物")
            require(last["wallGap"] - closest > .18, "stuck", "转向后未离开岸边")
        else:
            flip = next(s["at"] for s in plan["steps"] if "F" in s["keys"])
            switch = next(s["at"] for s in plan["steps"] if s["at"] > flip and s["water"] != rows[flip]["water"])
            require(any(r["pose"] == "Supine" and r["roll"] for r in rows[flip:switch]),
                    "chain", "切流前未开始翻身", flip)
            require(max(abs(r["flowX"]) for r in rows[switch:]) > .05, "flow", "横流没有生效", switch)
            brakes = [s["at"] for s in plan["steps"] if "S" in s["keys"]]
            for brake in brakes:
                require(all(r["gear"] not in ("Park", "Slow") for r in rows[brake:brake + 12]),
                        "brake", "下潜期间 S 导致降档或停车", brake)
            if len(brakes) > 1:
                require(rows[brakes[-1]]["dive"] > .13, "submerged", "第二次 S 没覆盖水下阶段", brakes[-1])
    else:
        raise ValueError(f"unknown mode {mode}")
    return dict(name=plan["name"], issues=issues, rolls=rolls)
