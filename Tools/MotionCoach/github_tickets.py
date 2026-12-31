"""Preview annotated review requests, or publish missing categories on explicit request."""
import argparse
import json
import re
import subprocess
from pathlib import Path

from tickets import RULES

ROOT = Path(__file__).resolve().parents[2]
ARCHIVE = "docs/motion-coach/tickets"
NAMES = {"joints": "肘膝弯向", "flippers": "脚蹼翻面", "skin": "局部蒙皮收缩",
         "coordination": "全身动作协调", "locomotion": "轨迹与操作响应"}


def run(*cmd, stdin=None):
    return subprocess.run(cmd, input=stdin, cwd=ROOT, stdout=subprocess.PIPE,
                          encoding="utf8", check=True).stdout.strip()


def marker(key):
    return f"<!-- motion-coach:{key} -->"


def prior(issues, category):
    return next((item["html_url"] for item in issues
                 if "pull_request" not in item and marker(category) in (item["body"] or "")), None)


def draft(repo, revision, category, entries, notes):
    base = f"https://github.com/{repo}/blob/{revision}/{ARCHIVE}"
    title = f"[Motion Coach][待复核] {NAMES[category]} · {len(entries)} 个代表场景"
    rows, questions = [], {}
    for entry in entries:
        name = entry["id"]
        record = json.loads((ROOT / ARCHIVE / name / "ticket.json").read_text(encoding="utf8"))
        hit = record["example"]
        if hit["rule"] in RULES:
            questions[hit["rule"]] = RULES[hit["rule"]][2]
        frame = hit["frame"]
        link = f"[{entry['example']}]({base}/{name}/README.md)"
        rows.append(f"| {link} | {hit.get('start',frame)}–{hit.get('end',frame)} | {hit['detail']} | {entry['repeat']} |")
    sample = entries[0]["id"]
    body = f"""{marker(category)}
**待复核** · 这些信号尚未定性，允许逐例提出异议。相似观测可能有不同成因。

{notes}

| 操作序列与输入 | 帧段（60 Hz） | 观测 | 独立回放 |
| --- | --- | --- | --- |
{chr(10).join(rows)}

### 如何复现

1. 使用记录版本 `{revision}` 的 Crest Playground，在 Unity 中执行 **Otter → Build Crest Playground**。
2. 在仓库根目录运行下面的命令。表中每个链接都有独立的 replay.json、按键时序、水流、目标方向、障碍物与 [逐段记录]({base}/occurrences.csv)。
3. 对照输出的 index.html 和 30 fps 录帧，查看动作前后约 0.1 秒。每两个模拟帧一张，必要时对照 CSV 确认中间帧。

```powershell
python -B Tools/MotionCoach/coach.py --replay "{ARCHIVE}/{sample}/replay.json" --film --out "$env:LOCALAPPDATA\\OtterIk\\{sample}-$(Get-Date -Format yyyyMMdd-HHmmss)"
```

### 请在本 Issue 里逐例复核

{chr(10).join('- '+q for q in questions.values())}

请附场景名、帧号、观察视角和判断依据。可以标记为 **确认问题 / 符合设计 / 检测误判 / 未复现 / 需要更多证据**。欢迎补充反例。确认需要调整时，由 Otter IK 维护者另行处理，保留原输入供复测。
"""
    return title, body


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", required=True, help="owner/repo")
    parser.add_argument("--notes", type=Path, help="Optional directory of per-category Markdown notes")
    parser.add_argument("--publish", action="store_true", help="Create missing GitHub Issues")
    args = parser.parse_args()
    if not re.fullmatch(r"[\w.-]+/[\w.-]+", args.repo):
        parser.error("expected owner/repo")
    revision = run("git", "rev-parse", "HEAD")
    data = json.loads((ROOT / ARCHIVE / "index.json").read_text(encoding="utf8"))
    issues = []
    if args.publish:
        if run("git", "status", "--porcelain", "--", ARCHIVE):
            parser.error("commit the evidence first")
        run("gh", "api", f"repos/{args.repo}/commits/{revision}", "--jq", ".sha")
        pages = run("gh", "api", "--paginate", "--slurp",
                    f"repos/{args.repo}/issues?state=all&per_page=100")
        issues = [i for page in json.loads(pages) for i in page]
    for key in NAMES:
        entries = [x for x in data if x["category"] == key]
        if not entries:
            continue
        previous = prior(issues, key)
        if previous:
            print(key, "existing", previous)
            continue
        note = args.notes / (key + ".md") if args.notes else None
        title, body = draft(args.repo, revision, key, entries,
                            note.read_text(encoding="utf8").strip() if note and note.is_file() else "")
        if args.publish:
            print(key, run("gh", "issue", "create", "-R", args.repo, "--title", title,
                           "--body-file", "-", stdin=body), flush=True)
        else:
            print(title, body, sep="\n")


if __name__ == "__main__":
    main()
