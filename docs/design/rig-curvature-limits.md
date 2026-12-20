# 从脊柱活动范围反推游动曲率

基线是 `feat/dolphin-jump` 的 `e775d18`。这版实现水平转向。鼠标决定目标朝向，控制器按可用曲率决定每米能转多少。保持速度和泳姿相同，后腿收拢时可用曲率更大，腿伸展时走更宽的弧线。若原规划器给出的弯已经够宽，就沿用它。

## 在 Unity 里看

在 OtterDemo 的 Play Mode 里选中带 [PathRider](../../Assets/Script/OtterLocomotion/Visual/PathRider.cs) 的对象，展开 **Maneuvers → Rig Turn**。Inspector 顶部显示世界左转、右转的建议最大曲率和最小半径，以及限制它们的关节。J1 从髋侧第一个内关节开始。下方的实际侧弯读数取自渲染骨架的相邻影子节点。

| Mode | 用途 |
|---|---|
| Apply | 实机默认值。将约束传给转向和路径预览 |
| Observe | 计算并显示建议值，保留原控制器 |
| Off | 关闭反推 |

[PathLab](../../Assets/Script/OtterLocomotion/Testing/PathLab.cs) 的方块没有骨架，默认 Observe。**Rig preview** 采用 OtterDemo 的实测骨长比例。设为 Apply，保持同一档位和目标，拖动 **Leg Extension** 比较蜷身和舒展，也可以把左右限角设成不同值再翻身。这里用模拟伸展量，实机直接读取已求解的双腿。

## 计算

[求解器](../../Assets/Script/OtterLocomotion/Core/RigCurvature.cs) 以静息骨段为弦。相邻两段长 `a`、`b` 米，可用偏转角 `θ` 以弧度计。两段弦组成三角形，其外接圆给出平面圆弧模型下的最大曲率。

```text
κ = 2 sin(θ) / sqrt(a² + b² + 2ab cos(θ))
a = b = L 时，κ = 2 sin(θ/2) / L ≈ θ / L
```

1. 从胸到髋量取静息骨长。当前模型按髋到胸排列约为 0.04088、0.07955、0.07884 m。两个内关节默认左右各 26°、30°，参考旧版转向实测的弯曲范围选定。这些是可调动画参数，没有按真实动物的解剖极限标定。更换骨架时按内关节数配置 **Bend Degrees**，X 为解剖左，Y 为解剖右。仰泳交换世界左右。
2. [SpineComposer](../../Assets/Script/OtterLocomotion/Visual/SpineComposer.cs) 提供路径以外的相对俯仰，加上水面蹬水波的俯仰差。用 `sqrt(max(0, θ² - pitch²))` 估计可用侧弯。这个角度分配是近似值。轴向滚转和上一帧路径的偏航不重复扣除。
3. [LimbStrokeAnimator](../../Assets/Script/OtterLocomotion/Limbs/LimbStrokeAnimator.cs) 读取髋至踝的实际距离除以两段腿长之和，映射 0.64–0.98 到 0–1。内侧腿占 70%，对侧占 30%。速度、伸展和额外俯仰按 0.22 秒时间常数平滑。默认给瞄准和胸段切线留 38%，伸腿再留最多 13%，从慢游到冲刺逐步多留 12%，俯泳多留 7%。各项都可调。
4. 对每一侧取全链最紧的曲率。链长和配置数量不符或没有有效骨段时回退。有效的零角度会禁止该方向新增路径弯曲。缓入的已有曲率仍自然衰减。
5. [俯泳和冲刺](../../Assets/Script/OtterLocomotion/Core/DolphinSwimCurve.cs) 在选定反打方向后取原划水能力与骨架上限的较小值。轨迹的单位身长约为 0.661 m，身体控制器约为 0.438 m，两者从每米分别换算。[仰泳](../../Assets/Script/OtterLocomotion/Core/DemandLayer.cs) 按实际前进速度把曲率换成转速，低速保留随身体整体旋转的部分。[机动规划器](../../Assets/Script/OtterLocomotion/Core/ManeuverPlanner.cs) 将切线变化投影到水平侧向，与原半径共同决定所需路程。极小曲率下每次最多预看 12 个身长的受限弧段，下一次再追踪原目标。

约束作用于水平基础曲线。已提交的翻滚回环、下潜纵剖面、出水飞行仍由各自的规划器处理。胸段跟随切线、附加波动、滚转及入弯惯性都会影响最终画面。建议半径无法保证每一帧的局部关节角或脚蹼碰撞都符合限制。

## 可复现实测

用 Unity 批处理对同一工程分别执行以下入口，使用 `-batchmode -nographics -executeMethod`，由测试自主退出。两次 Play Mode 各 1,440 帧，50 帧/秒，按相同的按键和世界方向重新模拟。[Motion Lab](motion-lab.md) 的姿态回放可辅助看外观，对照规划器需要重新跑输入。

- `OtterLocomotion.EditorTools.SwimPathSelfTest.Run` 检查等长、异长、缩放、反向、零余量、几何约束和既有路径行为。
- `OtterLocomotion.EditorTools.RigTurnPlayModeSelfTest.RunObserve` 输出 `Logs/RigTurn-Observe.csv`。
- `OtterLocomotion.EditorTools.RigTurnPlayModeSelfTest.Run` 输出 `Logs/RigTurn-Apply.csv`。

下表取 Unity 2022.3.62f3 的 OtterDemo 批处理对照。到位指首次进入目标方向 ±15°，半径由基础轨迹峰值曲率换算，胸段侧弯取绝对值峰值。箭头左侧为 Observe，右侧为 Apply。

| 动作 | 最小半径 (m) | 胸段侧弯 | 到位时间 (s) |
|---|---|---|---|
| 仰泳 90° | 划水转向 | 27.4° → 27.4° | 0.74 → 0.74 |
| 仰泳反打 | 划水转向 | 24.9° → 24.5° | 1.26 → 1.26 |
| 俯泳 | 0.416 → 0.416 | 28.8° → 28.8° | 1.94 → 1.94 |
| 俯泳反打 | 0.394 → 0.415 | 29.1° → 28.1° | 2.46 → 2.50 |
| 冲刺 | 0.403 → 0.497 | 27.2° → 22.9° | 1.66 → 1.74 |
| 冲刺反打 | 0.430 → 0.504 | 23.9° → 23.6° | 2.14 → 2.20 |
