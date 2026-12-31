"""Offline, reviewable findings. Never mutates a rig, source trace or remote tracker."""
import csv
import json
import re
from collections import defaultdict



RULES = {
    "opposite": ("关节与引导方向相反", "弯向与投影引导向量点积低于 −0.35，持续至少 2 帧",
                 "确认引导点有没有随动作主动换侧。接近直线时弯曲平面可能不可靠。"),
    "bendPlane": ("关节弯向快速变化", "4 帧间隔内弯向变化至少 100°，肢体轴变化不超过 35°，内角全程在 28° 与 160° 之间",
                  "肩或髋的主动旋转也能改变弯曲平面。核对前后帧和引导方向，单凭这个数值无法断定反关节。"),
    "web": ("脚蹼快速翻面", "相对小腿的有向蹼面法线在 1 帧内转过 70° 以上或 3 帧内转过 105° 以上",
            "从回收切入蹬水时可能主动翻掌。对照双侧、趾向和发力权重，确认是否有视觉折返。"),
    "skin": ("局部蒙皮面积收缩", "同一顶点周边至少 4 个有效三角面，总面积连续 6 帧以上低于初始面积的 12%",
             "褶皱、刻意压缩和被遮挡的内侧也可能达标。最近骨点只标位置，核对基础网格和实际外轮廓。"),
    "torso": ("胸髋转动不同步", "单帧胸相对髋转动超过 20°，且髋和胸在世界坐标的转角差超过 10°",
              "甩尾和转身可以故意让髋部领转。请核对前后帧、输入时机和身体轨迹是否连贯。"),
    "phase": ("后肢节拍偏差", "稳定泳姿下左右相位偏离同步或交替目标超过 0.2 周期，持续至少 12 帧",
              "转向、非对称负载和节拍器重置可能需要短时相位差，请核对可见腿部动作。"),
    "reach": ("同步蹬水伸展差异", "同步泳姿下左右后肢伸展率相差超过 22 个百分点，持续至少 10 帧",
              "水流和转弯可能要求单侧多出力，确认有无主动调整。"),
}
WATER = {"still": "平水", "left": "向左横流", "right": "向右横流", "up": "逆流", "down": "顺流"}


def save(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf8")


def signature(issue, rows):
    rule, frame = issue["rule"], min(len(rows)-1, max(0, issue["frame"]))
    r = rows[frame]
    recent = rows[max(0, frame-6):frame+1]
    if rule == "skin":
        tag = issue["part"]
    elif rule == "torso":
        tag = ("select" if any("Select:" in x["event"] for x in recent)
               else "bank" if r["blocked"] or r["gap"] < .5 else r["gait"])
    elif rule in ("bendPlane", "opposite"):
        tag = ("fore-" if issue["part"].startswith("F") else "hind-") + r["pose"]
    elif rule == "web":
        tag = "dive" if r["dive"] > .04 or any("Dive:" in x["event"] for x in rows[max(0, frame-160):frame+1]) else r["gait"]
    else:
        tag = r["gait"]
    return re.sub("[^A-Z0-9-]", "-", f"MC-{rule}-{tag}".upper())


def attach(result, rows):
    for issue in result["issues"]:
        frame = min(max(0, issue["frame"]), len(rows)-1)
        issue["ticket"] = signature(issue, rows)
        start, end = issue.get("start", frame), issue.get("end", frame)
        issue["state"] = {key: rows[frame][key] for key in ("pose", "gait", "water", "keys", "yaw", "roll", "dive", "gap")}
        issue["nearby"] = [[int(r["frame"]), r["event"]] for r in rows[max(0, start-120):end+3] if r["event"]]


def group(results):
    groups = defaultdict(list)
    for result in results:
        for issue in result["issues"]:
            groups[issue["ticket"]].append((result, issue))
    return groups


def instructions(plan, end):
    commands = []
    for s in plan["steps"]:
        if s["at"] > end:
            break
        keys = " + ".join({"L": "左键", "D": "空格"}.get(k, k) for k in s["keys"]) or "松开"
        aim = "指向石头" if s.get("stone") else f'航向 {s["yaw"]:.2f}°'
        commands.append(f'| {s["at"]} | {keys} | {aim} | {WATER.get(s["water"], s["water"])} |')
    return "\n".join(commands)


def render(directory):
    ticket = json.loads((directory / "ticket.json").read_text(encoding="utf8"))
    plan = json.loads((directory / "replay.json").read_text(encoding="utf8"))
    event = ticket["example"]
    frame = event["frame"]
    start, end = event.get("start", frame), event.get("end", frame)
    state = event["state"]
    rule = event["rule"]
    title, criteria, challenge = RULES.get(rule, (rule, event["detail"], "核对场景前提、操作是否生效及动作设计允许范围。"))
    path = directory.name
    events = "，".join(f'{i} 帧 {v.replace(":|", "|").strip("|").replace("|", "、")}' for i, v in event["nearby"]) or "前 120 帧内无控制事件"
    location = " · ".join((plan["name"], state["pose"], state["gait"], WATER.get(state["water"], state["water"])))
    label = ticket["source"]
    text = f"""# {path} · {title}

**采集时待复核**　{ticket['cases']} 组输入，{ticket['count']} 条候选记录。归并只表示观测相似，根因待定。

## 实测

{location} · 第 {start}–{end} 帧，峰值在第 {frame} 帧（{frame/60:.3f} 秒）。

{event['detail']}。目标航向 {state['yaw']:.2f}°，下潜深度 {state['dive']:.3f} m，身体中心到最近障碍 {state['gap']:.3f} m。

{events}。

独立回放结果为{ticket["repeat"]}。复核条件为同一输入、同一规则和部位，两个时间窗口相隔不超过 6 帧。

## 复现

{label}。Crest Playground，60 Hz，随机种子 {plan['seed']}，附加障碍物前向距离 {plan['wall']:.4f} m（0 表示不放置）。

| 帧 | 持续输入 | 目标 | 水流预设 |
| --- | --- | --- | --- |
{instructions(plan, end)}

从项目根目录执行，用该工单的实际目录替换下方路径。完整输入见 [replay.json](replay.json)，实测窗口见 [window.csv](window.csv)。

```powershell
python -B Tools/MotionCoach/coach.py --replay "docs/motion-coach/tickets/{path}/replay.json" --film --out "$env:LOCALAPPDATA\\OtterIk\\{path}-$(Get-Date -Format yyyyMMdd-HHmmss)"
```

核对 {max(0,start-6)}–{end+6} 帧。录像每 2 帧采一张，峰值附近看 {frame//2:04d}.png 和 {frame//2+1:04d}.png。跨机器回放允许有少量时序差，请对照控制事件。

## 复核依据

{criteria}。{challenge}

复核者可以确认、提出异议、补证、标记符合设计、检测误判或未复现。请说明观察视角、输入差异或反例。教官不作修复决定。

讨论和最新结论以所属 GitHub Issue 为准。
"""
    (directory / "README.md").write_text(text, encoding="utf8")
    return dict(id=path, title=title, category=category(rule),
                example=plan["name"], frame=frame, cases=ticket["cases"], count=ticket["count"],
                repeat=ticket["repeat"])

def category(rule):
    for name, rules in {"joints": ("opposite", "bendPlane"), "flippers": ("web",),
                        "skin": ("skin",), "coordination": ("torso", "phase", "reach")}.items():
        if rule in rules:
            return name
    return "locomotion"


def compare(folder, plan, issue):
    from review import read_trace
    from body_review import analyze
    if folder is None or issue["rule"] not in RULES:
        return "未复跑"
    path = folder / (plan["name"] + ".csv")
    if not path.exists():
        return "没有对应回放"
    if json.loads(path.with_suffix(".json").read_text(encoding="utf8")) != plan:
        return "输入不同，不能对照"
    rows = read_trace(path, plan["frames"])
    matches = [i for i in analyze(rows) if i["rule"] == issue["rule"] and i["part"] == issue["part"]
               and i["start"] <= issue["end"] + 6 and i["end"] >= issue["start"] - 6]
    if not matches:
        return "复跑未越过阈值"
    hit = min(matches, key=lambda i: abs(i["frame"] - issue["frame"]))
    return f'重复出现（第 {hit["frame"]} 帧）'


def export(results, out, comparison=None):
    directory = out / "tickets"
    directory.mkdir()
    summary = []
    groups = group(results)
    for key, pairs in sorted(groups.items()):
        folder = directory / key
        folder.mkdir()
        result, issue = max(pairs, key=lambda p: p[1].get("score", 0))
        plan = result["plan"]
        source = out / (result["name"] + ".log")
        env = "Unity 版本未记录"
        if source.exists():
            log = source.read_text(encoding="utf8", errors="replace")
            match = re.search(r"Initialize engine version: ([\w.]+)", log)
            if match:
                env = "Unity " + match[1]
            if "BASIN Crest 5 FFT" in log and "BASIN wave field" in log:
                env += " · Crest 5 FFT"
        save(folder / "ticket.json", dict(id=key, source=env, example=issue,
                                         count=len(pairs), cases=len({r["name"] for r, _ in pairs}),
                                         repeat=compare(comparison, plan, issue)))
        save(folder / "replay.json", plan)
        peak = issue["frame"]
        with (out / (result["name"] + ".csv")).open(encoding="utf8", newline="") as src, \
                (folder / "window.csv").open("w", encoding="utf8", newline="") as dest:
            reader = csv.DictReader(src)
            writer = csv.DictWriter(dest, fieldnames=reader.fieldnames, lineterminator="\n")
            writer.writeheader()
            for row in reader:
                if issue.get("start", peak) - 3 <= int(row["frame"]) <= issue.get("end", peak) + 3:
                    writer.writerow(row)
        summary.append(render(folder))
    save(directory / "index.json", summary)
    with (directory / "occurrences.csv").open("w", newline="", encoding="utf8") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow(["id", "case", "part", "start", "peak", "end", "score"])
        for key, pairs in sorted(groups.items()):
            for result, issue in pairs:
                frame = issue["frame"]
                writer.writerow([key, result["name"], issue.get("part"), issue.get("start", frame),
                                 frame, issue.get("end", frame), issue.get("score")])
    return summary
