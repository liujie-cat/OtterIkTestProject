# 从脊柱活动范围反推游动曲率

基线是 `feat/dolphin-jump` 的 `e775d18`。从水平转向开始，逐步接入下潜和翻身。鼠标决定目标朝向，控制器按可用曲率决定每米能转多少。保持速度和泳姿相同，后腿收拢时可用曲率更大，腿伸展时走更宽的弧线。若原规划器给出的弯已经够宽，就沿用它。

## 在 Unity 里看

在 OtterDemo 的 Play Mode 里选中带 [PathRider](../../Assets/Script/OtterLocomotion/Visual/PathRider.cs) 的对象，展开 **Maneuvers → Rig Turn**。Inspector 顶部显示世界左转、右转的建议最大曲率和最小半径，以及限制它们的关节，还能查看下潜和翻身的建议半径。J1 从髋侧第一个内关节开始。下方的实际侧弯读数取自渲染骨架的相邻影子节点。

| Mode | 用途 |
|---|---|
| Apply | 实机默认值。将约束传给转向、姿态切换和预览 |
| Observe | 计算并显示建议值，不将上限传给规划器，仰泳仍沿曲线游动 |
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
5. [水面转向](../../Assets/Script/OtterLocomotion/Core/DolphinSwimCurve.cs) 在选定反打方向后取原划水能力与骨架上限的较小值。轨迹的单位身长约为 0.661 m，身体控制器约为 0.438 m，两者从每米分别换算。[机动规划器](../../Assets/Script/OtterLocomotion/Core/ManeuverPlanner.cs) 将切线变化投影到水平侧向，与原半径共同决定所需路程。极小曲率下每次最多预看 12 个身长的受限弧段，下一次再追踪原目标。

## 仰泳和姿态切换

- **仰泳**。水面交替蹬腿时，[控制器](../../Assets/Script/OtterLocomotion/Controls/OtterControls.cs) 用实际游过的距离推进曲线，胸和髋跟随走过的弧线。后腿外摆跟随髋部和胸部在已游过的路径上的切线夹角。脚踝在各自蹬水的位置读取弧线，按髋部当前的朝向区分内外侧。仰泳时左腿位于行进方向的右侧。Slow 档目标从 0.8 调到 1.15 身长/秒，后蹼入水时的正向推力系数调到 1.75，速度仍受蹬水节奏和阻力影响。
- **下潜**。按髋到胸的顺序，**Pitch Degrees** 配置每个关节背屈和腹屈的角度，默认值为 (21°, 23°) 和 (24°, 26°)。下潜和回平都需要弯曲，取两个方向中较紧的一侧。[DivePath](../../Assets/Script/OtterLocomotion/Controls/DivePath.cs) 在入水、反向或接回路径时取一次半径，与设计半径、垂直加速度要求的半径三者取大。预览与实游共用这个值，避免蹬腿时刹停点漂移。
- **翻身**。新回环开始时，取侧弯与俯仰各方向中较紧的一侧。保留速度、泳姿与伸腿余量，回环控制朝向时释放瞄准余量。[Coil](../../Assets/Script/OtterLocomotion/Core/Coil.cs) 在直线基底上采样中心线的最大曲率，按需拉长行程，最长为原长两倍。保持原有宽度、方向与滚转角。已经进入回环的动作沿原有进度继续。

这些都是规划阶段的估计。移动中的基础曲线、胸段跟随切线、附加波动和滚转仍会改变最终关节角。即使行程加倍也可能达不到极紧的曲率限制。冲刺退出的专用翻身、原地翻转和出水飞行保留各自的规划器。

## 转向和升降如何同时进行

水平转弯和升降共用一次行程。俯泳时，`OtterControls.SteerRibbon` 沿鼠标给出的方向规划下一段弧线。`DivePath` 按刚体实际走过的水平距离计算高度和俯仰，限制弯曲半径并预留海床上方的收平距离。`PathRider` 将两者合成一条供脊柱和四肢跟随的三维路径。遇到障碍时，未走完的距离不会提前消耗深度曲线。翻身仍由 `ManeuverPlanner` 规划，结束时用 `DivePath.Join` 接续离开翻身轨迹时的深度和切线。

升降时由 `SwimTrajectoryHandoff.PaceDrive` 把前进速度平滑交给曲线，同时淡出对应的水平水阻和脚蹼推力。这样即使仰角很大，脚蹼的水平分力减小也不会让上浮拖慢。冲刺波形由独立的 `Drive` 权重控制。巡航下潜仍沿用巡航的肢体动作。

在海獭预制体的 `OtterControls → Gears → Dive Speed BL` 调整升降段的水平目标速度，默认每秒 1.85 个身长。普通下潜进入收平段时，速度逐渐回到当前挡位。停驻挡沿用翻身的最低机动速度，等切线恢复水平再停住。海床余量和目标深度由 `DiveSettings` 控制。

定深后由脚蹼推进。俯泳时，`LimbStrokeAnimator` 和 `WebThrust` 共用 `PathRider.RibbonPronePose`，让脚蹼张开、迎水和回收的时机在水面与水下保持一致。`SurfacePronePose` 随入水淡出，只用于水面补偿。水下由 `underwaterTilt` 旋转蹬腿方向，水面的倾角随之淡出。腰部随蹬腿弯曲的幅度受 `RibbonPaceDrive` 限制，在升降和海豚泳时让出，定深后恢复。

### 从仰泳翻身入水

慢速仰泳和巡航按 F 后的仰泳都可以直接按空格。慢速档立即升为巡航，巡航档保持不变，身体沿入水弧线翻到俯身。下潜、定深、继续下潜及上浮都维持俯身，期间按 F 会被丢弃。回到水面后需要重新按 F 才能翻回仰泳。

仰泳入水时，`PathRider` 将目标深度和俯身朝向一起交给 `ManeuverPlanner`。基础曲线朝下弯，`Coil.Bulge` 在同一段路程中侧向展开并滚转半周，收回时不会抵消下潜。入水时已有明确转向就向该侧展开。若按空格时上一次翻身仍在进行，则延续那段翻身，保持滚转连续。

检查动作时，先看水面到胸骨的距离。翻身阶段由 `SwimPath` 引导，`DivePath.Depth` 此时仍可能为零。到 `DivePath.Join` 接管时，保留路径的高度和俯仰角，髋和尾继续沿已走过的弧线跟进。

## 重跑检查

在 Unity 2022.3.62f3 对同一工程执行以下入口，可使用 `-batchmode -nographics -executeMethod`。比较控制器时需要重新跑输入。[Motion Lab](motion-lab.md) 录制的姿态可用于比较不同外观。

- `OtterLocomotion.EditorTools.SwimPathSelfTest.Run` 检查骨长、反向、零余量、预览一致性、垂直加速度优先级与两个方向的翻身。
- `OtterLocomotion.EditorTools.InputTimingRegressionPlayModeSelfTest.RunDivePace` 在巡航中轻按空格下潜。抵达目标深度后等待 2 秒，让入水余速消退，再用 4 秒水平位移检查实际速度是否在巡航目标的 ±10% 内。再次轻按空格，计时上浮和最后 14 厘米。分别在下潜、定深和上浮期间按 F，检查全程维持同一段俯泳曲线。随后长按空格并转向 55°，检查路线连续性、泳姿、速度和距底余量。
- `OtterLocomotion.EditorTools.InputTimingRegressionPlayModeSelfTest.RunBackstrokeDive` 从慢速仰泳开始，按空格并转向 65°，检查翻身中段的胸口深度、轨迹切线、交接深度和最终朝向。
- `OtterLocomotion.EditorTools.InputTimingRegressionPlayModeSelfTest.RunCruiseBackstrokeDive` 从水面巡航按 F 翻到仰泳，再按空格下潜，检查交接深度、转向和俯泳档位。
- `OtterLocomotion.EditorTools.InputTimingRegressionPlayModeSelfTest.RunInterruptedSurface` 在 90 和 32 帧/秒之间交替，快速切换俯泳与海豚泳，同时大角度反打。切入和退出海豚泳时都要缓冲头部朝向。后蹼掠过尾巴、接触方向突然反转时，尾巴先按回落速度卸掉先前的偏转。配合 `RunSurfaceStroke` 检查常规蹬水时尾巴和后腿的重叠量。
- `OtterLocomotion.EditorTools.RigTurnPlayModeSelfTest.RunObserve` 与 `Run` 按相同的按键和世界方向各跑 1,440 帧，输出 `Logs/RigTurn-Observe.csv` 和 `Logs/RigTurn-Apply.csv`。两种模式都检查仰泳反打后前 0.2 秒和后续弯中的内侧蹬腿外摆幅度。
- `OtterLocomotion.EditorTools.InputTimingRegressionPlayModeSelfTest` 下的 `RunCruiseFlip` 和 `RunTurningFlip` 分别检查水面直游和持续转向时的往返翻身。最后一项交替用 90 和 45 帧/秒，在两次翻身之间一直把目标保持在身体右侧 30°。

## 同输入对照

左侧为 `b94fb92`，右侧为本次修改。两版在 OtterDemo 中分别从初始状态运行，每版 1,660 帧，50 Hz。按帧号从 0 开始，模拟 W（10、38、525 帧）、空格（725、950 帧）和 F（1180、1420 帧），方向依次为 0°、90°（155 帧）、−72°（300 帧）、0°（520 帧）。1180 帧还在上浮交接，两版都没有开始翻身。表中用 1420 帧发起的完整回环。

| 动作 | 优化前 | 优化后 |
|---|---|---|
| 仰泳右转 90°，区间平均速度 | 0.70 身长/秒 | 1.09 身长/秒 |
| 同一转弯，朝向与航向最大偏差 | 56.53° | 1.64° |
| 同一转弯，到位距离和时间 | 0.49 身长，0.76 秒 | 1.29 身长，1.24 秒 |
| 仰泳反打，朝向与航向最大偏差 | 57.98° | 1.89° |
| W 升挡同时转向，胸段夹角峰值和机动时间 | 31.60°，1.96 秒 | 20.93°，2.90 秒 |
| 下潜，最大引导深度和躯干俯冲角 | 0.80 m，56.65° | 0.80 m，54.87° |
| F 从俯泳翻到仰泳，胸段夹角峰值和机动时间 | 24.94°，2.28 秒 | 18.34°，3.10 秒 |

速度和距离按控制器身长计算。朝向是刚体前向，航向取水平速度方向，到位指首次进入目标朝向 ±15°。胸段夹角取最后两个脊柱影子节点前向的夹角，反映弯曲，不计绕自身轴线的扭转。深度为下潜引导曲线的读数。两版相同输入会产生不同的速度和入弯姿态，表中数值体现联合改动的效果。
