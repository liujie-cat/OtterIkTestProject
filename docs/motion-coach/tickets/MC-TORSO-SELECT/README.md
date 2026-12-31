# MC-TORSO-SELECT · 胸髋转动不同步

**采集时待复核**　61 组输入，61 条候选记录。归并只表示观测相似，根因待定。

## 实测

landing-bank · Supine · SupineAlternate · 顺流 · 第 40–41 帧，峰值在第 41 帧（0.683 秒）。

髋部转动 27.6°，胸部 3.5°，胸相对髋转动 24.1°。目标航向 0.00°，下潜深度 0.000 m，身体中心到最近障碍 1.959 m。

40 帧 Select、Shift:go。

独立回放结果为重复出现（第 41 帧）。复核条件为同一输入、同一规则和部位，两个时间窗口相隔不超过 6 帧。

## 复现

Unity 2022.3.62f3 · Crest 5 FFT。Crest Playground，60 Hz，随机种子 17517，附加障碍物前向距离 0.0000 m（0 表示不放置）。

| 帧 | 持续输入 | 目标 | 水流预设 |
| --- | --- | --- | --- |
| 0 | 松开 | 航向 0.00° | 顺流 |
| 40 | W | 航向 0.00° | 顺流 |

从项目根目录执行，用该工单的实际目录替换下方路径。完整输入见 [replay.json](replay.json)，实测窗口见 [window.csv](window.csv)。

```powershell
python -B Tools/MotionCoach/coach.py --replay "docs/motion-coach/tickets/MC-TORSO-SELECT/replay.json" --film --out "$env:LOCALAPPDATA\OtterIk\MC-TORSO-SELECT-$(Get-Date -Format yyyyMMdd-HHmmss)"
```

核对 34–47 帧。录像每 2 帧采一张，峰值附近看 0020.png 和 0021.png。跨机器回放允许有少量时序差，请对照控制事件。

## 复核依据

单帧胸相对髋转动超过 20°，且髋和胸在世界坐标的转角差超过 10°。甩尾和转身可以故意让髋部领转。请核对前后帧、输入时机和身体轨迹是否连贯。

复核者可以确认、提出异议、补证、标记符合设计、检测误判或未复现。请说明观察视角、输入差异或反例。教官不作修复决定。

讨论和最新结论以所属 GitHub Issue 为准。
