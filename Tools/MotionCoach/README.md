# 海獭运动训练场

在 Windows 项目根目录运行。用 Unity 的 **Otter → Build Crest Playground** 构建当前分支。需要 Python 3.10+，只用标准库。测试调用本地播放器和显卡，正常启动游戏时不会启用。沿用项目安装的水体配置，要核实 Crest 真正工作，请看日志里的 `BASIN Crest 5 FFT` 和 `BASIN wave field`。

## 一次训练

```powershell
$review = Join-Path $env:LOCALAPPDATA ("OtterIk\Coach\" + (Get-Date -Format yyyyMMdd-HHmmss))
python -B Tools/MotionCoach/coach.py --out $review --extra 28 --seed 83 --jobs 2
Start-Process -FilePath "$review\index.html"
```

省略 `--extra` 只跑 12 组固定回归。附加组合从 7 类动作链轮流取样，改变水流、转角、按键时机、障碍物位置和翻身随机种子。海豚跳保留起跳空间，落地后才给转向输入。每个案例独立启动一次播放器。用 `--exe` 指定其它路径。默认串行，显存不足时使用默认值。

| 动作链 | 重点检查 |
| --- | --- |
| 持石俯泳 → 按住 Q → 仰泳瞄准 → 点击 | 拾取先完成，翻身期间不横摆，按时进入可投状态，物品确实飞出 |
| 俯泳 → F → F，或单按 S | 两次翻身都要做完，降档后保持慢速仰泳 |
| 翻身中改变水流和航向 → 下潜 → S → S → 上浮 | 横流实际生效，入水和水下阶段都不应停车，最后回到水面俯泳 |
| 双按 S 瞭望 → W | 站到位再回仰泳 |
| 顶住障碍潜浮 → 大角度驶离 | 碰撞体间距、重叠量、深度、胸部突跳以及能否离开同一个障碍物 |
| 冲刺 → E → 落水 → 急转 | 实际离水后恢复俯泳。固定用例包括翻身末尾起跳、顺流贴岸反向 |

## 回看与复跑

```powershell
python -B Tools/MotionCoach/coach.py --replay "$review\stone-west.json" --film --out "$review-replay"
python -B Tools/MotionCoach/coach.py --read $review --out "$review-rescored"
python -B Tools/MotionCoach/test_review.py
```

- 打开 `index.html`。点击警报定位异常帧，点输入或响应标签比较意图和执行时机。曲线可以拖动查看，滑块支持方向键。对应的 CSV、输入 JSON、播放器日志在同一目录。汇总数据是 `results.json`。
- `--case stone-west` 可单跑固定案例。`--film` 只配合单个案例或回放，每两个模拟帧保存一张 PNG。第 595 帧的前后画面为 0297 和 0298。每次输出使用新目录，避免覆盖现场。
- `--read` 只对原来的输入与 CSV 重新评分。验证代码修复请重新构建并使用 `--replay`。相同种子固定输入和翻身规划选择，Crest 异步回读及物理时序仍可能有微小偏差。
- 退出码 0 表示通过，1 表示有动作警报，2 表示参数、播放器或记录异常。没有成功跑出的用例不能视为通过。

## 怎样增加回归

在 `coach.py` 的 `cases()` 中为有价值的失败输入加上具名用例，锁定水流、时机、方向、种子和障碍物。用 `trial()` 创建新的操作，输入持续到下一条指令。D 表示空格，L 表示左键，WE 表示按住 W 的同时按 E。修改动作链时也要在 `review.py` 验证动作确实发生过。脚本通过输入接口控制海獭，使用预设方向代替屏幕指针投影，设置试验水流、石头和碰撞体，保留状态机、真实轨迹、物理、IK 和镜头。

## 判定范围

每秒采样 60 次。前两帧保留作诊断，避开绑定姿势切入 IK 的瞬间。其余帧检查头部或胸部单帧旋转超过 12° 或 15°，主体跳动超过 75 mm，头相对胸的位置变化超过 35 mm，以及身体碰撞体重叠超过 12 mm。

只对持续至少 12 帧、起始胸部偏航小于 16°、目标和身体航向变化均小于 5° 的直线翻身检查回摆，剔除瞭望、潜水和跳跃。胸部偏航极差超过 24° 或头相对胸的横移极差超过 65 mm 就标记复查。主动转弯仍检查瞬时突跳。阈值用于筛选可疑片段，不能鉴定真实关节活动范围、脚蹼受力、网格穿模或动作美感。
