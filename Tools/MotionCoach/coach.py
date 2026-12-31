"""Reproducible, real-input locomotion stress tests for CurrentLab.exe. Python 3.10+."""
import argparse
import json
import random
import re
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def trial(name, mode, seed=1, water="still", yaw=0, jitter=0, wall=0, turn=0, delay=50):
    """Expand gestures into a portable input timeline. D means Space, L means left click."""
    steps = []
    def add(at, keys="", direction=None, stream=None, stone=False):
        steps.append(dict(at=at, keys=keys, yaw=direction if direction is not None else steps[-1]["yaw"],
                          water=stream if stream else steps[-1]["water"], stone=stone))

    def tap(at, key):
        add(at, key)
        add(at + 4)

    pickup = mode == "throw"
    add(0, "", 0, "still" if pickup else water)
    if pickup:
        add(24, "Q", stone=True)
        add(40, "QL", stone=True)
        add(41, "Q", stone=True)
        add(45)
        add(210, "", yaw, water)
        tap(218, "W")
        tap(295, "W")
        at = 484 + jitter
        add(at, "Q")
        add(at + 235, "QL")
        add(at + 236)
        end = at + 330
    else:
        tap(40, "W")
        tap(155, "W")
        at = 368 + jitter
        if mode == "wall":
            add(256, "", turn)
            tap(at, "D")
            tap(at + 130, "D")
            add(at + 252, "", 165 if turn >= 0 else -165)
            end = at + 510
        elif mode == "jump":
            add(210, "W", yaw)
            add(266 + jitter, "WE")
            add(267 + jitter, "W")
            add(490, "", turn)
            end = 800
        else:
            add(204, "", yaw)
            if mode == "flip":
                tap(at, "F")
                tap(at + 227, "F")
            elif mode == "downshift":
                tap(at, "S")
            elif mode == "lookout":
                tap(at, "S")
                tap(at + 11, "S")
                tap(at + 212, "W")
            elif mode == "combo":
                tap(at, "F")
                add(at + 21, "", turn, "left" if water == "right" else "right")
                tap(at + delay, "D")
                tap(at + delay + 45, "S")    # while the roll still owns the dive
                tap(at + delay + 145, "S")   # after the depth guide takes over
                tap(at + delay + 160, "D")
            else:
                raise ValueError(mode)
            end = at + 500
    assert all(a["at"] < b["at"] for a, b in zip(steps, steps[1:]))
    return dict(name=name, mode=mode, seed=seed, frames=end, wall=wall, pickup=pickup, steps=steps)


def cases():
    return [
        trial("stone", "throw"),
        trial("stone-west", "throw", yaw=-83.2),
        trial("coast", "downshift"),
        trial("flip", "flip"),
        trial("cross-flip", "flip", water="right"),
        trial("eddy", "combo", water="up", turn=-62),
        trial("lookout", "lookout", water="left"),
        trial("wall-dive", "wall", wall=2.45, water="up"),
        trial("jump", "jump"),
        # Keep discovered regressions even when running without a random sweep.
        trial("roll-launch", "jump", seed=13399, water="up", jitter=14, turn=89.35313),
        trial("wall-rise", "wall", seed=78579, water="down", wall=2.38627, jitter=-1),
        trial("landing-bank", "jump", seed=17517, water="down", turn=-124.919),
    ]


def play(plan, exe, folder, film=False):
    folder.mkdir(parents=True, exist_ok=True)
    name = plan["name"]
    if not re.fullmatch(r"[a-z0-9-]+", name):
        raise ValueError(name)
    path = folder / (name + ".json")
    path.write_text(json.dumps(plan, indent=2), encoding="utf8")
    log = path.with_suffix(".log")
    cmd = [str(exe), "-batchmode", "-force-d3d11", "-screen-width", "1280",
           "-screen-height", "720", "-screen-fullscreen", "0", "-motionCoach", str(path),
           "-logFile", str(log)]
    if film:
        cmd.append("-coachFilm")
    proc = subprocess.run(cmd, cwd=exe.parent, timeout=120, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    text = log.read_text(encoding="utf8", errors="replace")
    if proc.returncode or "COACH completed" not in text or re.search(r"\w+Exception:|Shader error", text):
        raise RuntimeError(f"Player failed ({proc.returncode}), see {log}")
    return path.with_suffix(".csv")


def variations(seed, count):
    # Stratify by gesture instead of drawing dozens of identical cruise runs.
    rng = random.Random(seed)
    for i in range(count):
        mode = ("throw", "flip", "wall", "combo", "downshift", "lookout", "jump")[i % 7]
        water = rng.choice(("still", "up", "down", "left", "right"))
        yaw = rng.choice((-1, 1)) * rng.choice((0, 8, 24, 47, 83.2))
        turn = rng.choice((-1, 1)) * rng.uniform(35, 145)
        wall = 0
        jitter = rng.randint(-16, 28)
        if mode == "jump":
            # Leave the landing corridor open until re-entry.
            yaw = 0
            water = rng.choice(("still", "up", "down"))
        if mode == "wall":
            wall = rng.uniform(2.15, 2.58)
            water = rng.choice(("still", "up", "down"))
            turn = rng.choice((-7, 0, 7))
        yield trial(f"mix-{seed}-{i:03d}-{mode}", mode, rng.randrange(1, 100000),
                    water, yaw, jitter, wall, turn, rng.randrange(35, 116))


def inspect(plan, path, *, allow_legacy=False):
    from review import evaluate, read_trace
    from body_review import FIELDS, analyze
    from tickets import attach
    rows = read_trace(path, plan["frames"])
    result = evaluate(plan, rows)
    result["body"] = bool(FIELDS.intersection(rows[0]))
    if result["body"] or not allow_legacy:
        result["issues"].extend(analyze(rows))
    attach(result, rows)
    result["plan"] = plan
    result["tracks"] = {key: [round(r[key], 3) for r in rows]
                        for key in ("error", "side", "depth", "chestDeg", "headDeg", "gap", "overlap")}
    if result["body"]:
        for k in ("hipDeg", "torsoDeg", "skinRatio", "HLWebStep", "HRWebStep",
                  "FLAngle", "FRAngle", "HLAngle", "HRAngle", "HLReach", "HRReach"):
            result["tracks"][k] = [round(r[k], 4) for r in rows]
    result["events"] = [[int(r["frame"]), r["event"]] for r in rows if r["event"]]
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--exe", type=Path, default=ROOT / "Builds/CurrentLab/CurrentLab.exe")
    parser.add_argument("--out", type=Path, required=True, help="New report directory")
    parser.add_argument("--seed", type=int, default=83)
    parser.add_argument("--extra", type=int, default=0, help="Add N generated chains to the fixed checks")
    parser.add_argument("--jobs", type=int, default=1)
    parser.add_argument("--compare", type=Path, help="Check representative ticket windows against a second capture directory")
    parser.add_argument("--film", action="store_true", help="Capture 30 fps PNGs for a single replay")
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--replay", type=Path, help="Replay a saved input JSON")
    group.add_argument("--read", type=Path, help="Re-score saved JSON/CSV pairs without running Unity")
    group.add_argument("--case", choices=[p["name"] for p in cases()])
    args = parser.parse_args()
    if args.jobs < 1 or args.extra < 0 or args.seed < 0:
        parser.error("expected positive jobs and non-negative seed and extra")
    if args.film and not (args.replay or args.case):
        parser.error("use --film with --case or --replay")
    if args.extra and (args.read or args.replay or args.case):
        parser.error("--extra is for the full suite")
    exe = args.exe.resolve()
    out = args.out.resolve()
    if args.read or args.replay:
        files = [args.replay] if args.replay else sorted(args.read.glob("*.json"))
        plans = [json.loads(p.read_text(encoding="utf8")) for p in files if p.name != "results.json"]
    else:
        plans = [p for p in cases() if not args.case or p["name"] == args.case]
        plans += list(variations(args.seed, args.extra))
    if not plans or len(set(p["name"] for p in plans)) != len(plans):
        parser.error("expected one or more uniquely named trials")
    if not args.read and not exe.is_file():
        parser.error(f"Build the Crest Playground first. Missing {exe}")
    if out.exists() and any(out.iterdir()):
        parser.error("choose an empty output directory to preserve previous evidence")
    out.mkdir(parents=True, exist_ok=True)

    def run(plan):
        name = plan["name"]
        try:
            if not re.fullmatch("[a-z0-9-]+", name):
                raise ValueError("invalid trial name")
            if args.read:
                path = out / (name + ".csv")
                path.write_bytes((args.read / path.name).read_bytes())
                log = (args.read / path.name).with_suffix(".log")
                if log.is_file():
                    path.with_suffix(".log").write_bytes(log.read_bytes())
                path.with_suffix(".json").write_text(json.dumps(plan, indent=2), encoding="utf8")
            else:
                path = play(plan, exe, out, args.film)
            result = inspect(plan, path, allow_legacy=bool(args.read))
            flags = ", ".join(f"{i['rule']}@{i['frame']}" for i in result["issues"])
            print(name, flags or "PASS", flush=True)
            return result
        except (OSError, ValueError, KeyError, IndexError, TypeError, StopIteration,
                RuntimeError, subprocess.TimeoutExpired) as error:
            print(name, "ERROR", str(error), flush=True)
            return dict(name=name, error=str(error), issues=[], rolls=[], plan=plan)

    with ThreadPoolExecutor(args.jobs) as pool:
        results = list(pool.map(run, plans))
    from tickets import export
    tickets = export(results, out, args.compare)
    print(f"{len(tickets)} candidate groups. Full body traces: {sum(bool(r.get('body')) for r in results)}/{len(results)}.")
    compact = [{k: v for k, v in r.items() if k not in ("tracks", "plan")} for r in results]
    (out / "results.json").write_text(json.dumps(compact, indent=2, ensure_ascii=False), encoding="utf8")
    template = Path(__file__).with_name("report.html").read_text(encoding="utf8")
    payload = json.dumps(results, ensure_ascii=False, separators=(",", ":")).replace("<", "\\u003c")
    (out / "index.html").write_text(template.replace("/*DATA*/", payload), encoding="utf8")
    errors = sum("error" in r for r in results)
    findings = sum(bool(r["issues"]) for r in results)
    print(f"{len(plans)} cases, {findings} flagged, {errors} errors. {out / 'index.html'}")
    return 2 if errors else 1 if findings else 0


if __name__ == "__main__":
    sys.exit(main())
