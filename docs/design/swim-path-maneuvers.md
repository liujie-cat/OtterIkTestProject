# 游动路径与机动（Swim Path & Maneuvers）设计

分支：`feat/swim-path-maneuvers`（从 `feat/natural-otter-motion` 拉出，做完合回去）。

## 1. 要解决的问题和验收标准

| 问题 | 现在的原因（代码里） | 验收标准 |
|---|---|---|
| 大转身慢吞吞 | 身体绕自己限速偏航（原地 150°/s、游动 180°/s、增益 5/s，`headLead` 0.12 s），180° 要 1.3 s 以上，头不领先 | 停驻 180° 转身：头 0.3 s 内指向新方向，身体游出约 0.5–1 个身长的弧线，0.8 s 内整体对准；C 形从头滑到尾 |
| 姿态切换像当过兵 | `PostureMachine` 0.6 s SmoothStep；滚转 provider 让整根脊椎同角度 LerpAngle 到 180° | 仰↔俯翻身是一次绕斜轴的螺旋：拧转沿身体从胸传到臀（臀的滚转落后于胸，落后量 ≈ 身体游过那段路的时间），中途身体离开原来的直线 |
| 弯着下潜卡一下 | `DolphinTrack` 在 0.15 s 内把 harmonizer 柔度降到 0、阻尼降到 0.01 s，撤掉瞄准的弯曲，改按质心轨迹弯 | 弯成 C 形时下潜：脊椎每个关节的角度逐帧变化不超过当前转弯时的变化量，不出现回正停顿 |

共同的硬约束：

- 终点方向 100% 听鼠标（随机性只在过程里）。
- 回放可复现：随机数用固定种子，同一个回放跑两遍逐字节相同。
- 现有回放（baseline、turns、speeds、circles、dolphin、dive、periscope）里与本改动无关的指标不退步，控件自测全过。
- 位移仍由蹼划水推（`WebThrust`），刚体只能绕竖直轴转。

## 2. 已经定下来的决定

1. 停驻或慢速时的大转身，身体自己游出一小段弧线，不原地转。
2. 弧线上的位移由划水推：动作开始时蹬水，前爪参与；四肢的动作按路径几何安排——按路程（后脚蹬水）、按转角（外侧前爪划水）、按滚转（前爪逆着滚转扫水）。往前看路径决定什么时候划，划出去的不收回；计数用实际游过的量，路径重算不会重复触发或漏掉。
3. 新写 `SpineComposer` 替换 `ExpShadowSpineHarmonizer`：路径给基础姿态（滚转可拧任意圈），瞄准、踢水波包、腰部摆动、站立这些 provider 叠加在上面；`SpineDecouplerWithShadows` 的影子节点照用；harmonizer 换下后删除。
4. 未来路径按弧长积分标架生成（Chasles 螺旋），风格层另加。
5. 不引入任何 spline 包；动作模板是几组数（可序列化设置），Play 时在 Inspector 里调；Scene 视图画出路径、标架和肚子朝向。
6. `Periscope`（站立踩水）暂不进路径系统，保持现状。

## 3. 数学

### 3.1 标架

路径上每一点有位置 \(\mathbf p\) 和标架：前进方向 \(\mathbf T\)、肚子朝向 \(\mathbf B\)（\(\perp \mathbf T\)），存成 `Quaternion.LookRotation(T, -B)`（+Z 朝前，+Y 朝背）。滚转相对重力定义：俯泳肚子朝下是 0，仰泳肚子朝上是 ±180°。切线接近竖直（\(|\mathbf T\cdot\mathbf{up}|>0.95\)）时改用平行传输把上一点的 \(\mathbf B\) 转过来。

### 3.2 轴的方向和转角（Chasles）

起始标架 \(R_0=[\mathbf T_0,\mathbf S_0,\mathbf B_0]\) 是胸口当前的标架；目标标架 \(R_1\)：

- \(\mathbf T_1\)：鼠标给的方向，按目标俯仰（下潜、上浮、平游）倾斜。
- \(\mathbf B_1\)：俯泳取垂直于 \(\mathbf T_1\) 的“朝下”，仰泳取“朝上”。

\[
\Delta R=R_1R_0^{\mathsf T}\;\Rightarrow\;(\hat{\mathbf a},\varphi),\qquad
\texttt{(q1 * Inverse(q0)).ToAngleAxis(out φ, out a)}
\]

用四元数求，180° 时也稳定。水平地从仰泳翻到俯泳并转 \(\psi\)：轴永远水平、落在新旧方向的角平分线（\(\psi/2\)）上，\(\varphi=180^\circ\)（已数值验证）。

**选边**：\(\varphi\) 接近 180° 时两边一样长——这就是“往哪边拧”的自由度。规则依次为：

1. 让头先往下钻（背朝轴、圈往水下绕）。
2. 两边都不往下（直线翻身）：朝转弯那一侧，没有转弯就用随机数。
3. 选定后整个动作保持同一边，重算时不换边。

不是 180° 时默认走短路，远路 \(\varphi\mp360^\circ\) 只作为风格选项。

### 3.3 拧出来的路径

\[
\theta(s)=\varphi\,g\!\left(\tfrac{s}{L}\right),\quad g(u)=6u^5-15u^4+10u^3
\]
\[
\mathbf T(s)=\mathrm{Rot}(\hat{\mathbf a},\theta(s))\,\mathbf T_0,\quad
\mathbf B(s)=\mathrm{Rot}(\hat{\mathbf a},\theta(s))\,\mathbf B_0,\quad
\mathbf p(s)=\mathbf p_0+\int_0^s\mathbf T\,d\sigma
\]

这条路径有以下性质：

- 终点标架就是目标。
- 前进方向始终与路径相切。
- 曲率 \(\kappa=\theta'(s)\,|\hat{\mathbf a}\times\mathbf T_0|\) 两端为 0、中间最大。
- 随鼠标重算时，从胸口当前标架重新解，路径连续。

**动作长度 \(L\)**：

- 曲率上限给出下限：\(L\ge 1.875\,|\varphi|\,r_{\min}\,|\hat{\mathbf a}\times\mathbf T_0|\)。其中 1.875 是 \(g'\) 的最大值，\(r_{\min}\) 是脊椎能弯到的最小半径（以身长计，初值取 `DivePath.bendRadius` 0.15 m 对应的身长）。
- 机动模板给出期望长度（例如翻身 0.8 个身长），两者取大。

**进入时已有曲率**（下潜卡一下的根源）：胸口当前的角速度（每米）\(\boldsymbol\omega_0\) 分成两部分：

- 沿 \(\hat{\mathbf a}\) 的分量 \(k\) 由 \(\theta'(0)\) 接住：\(\theta(u)=\varphi\,g(u)+kL\,c(u)\)，\(c(u)=u-6u^3+8u^4-3u^5\)（\(c(0)=0,\ c'(0)=1\)，在 1 处值、一阶、二阶导数都为 0）。
- 垂直于 \(\hat{\mathbf a}\) 的分量 \(\boldsymbol\omega_\perp\) 在 \(\ell\)（约 0.15 个身长）内按 \(1-g\) 衰减到 0，净转动 \(E_\ell=\mathrm{Rot}(\boldsymbol\omega_\perp\,\ell/2)\)。

标架 \(R(s)=A(s)\,E_1(s)\,E_2(s)\,R_0\)，\(A\) 是螺旋本身。求轴时用 \(E_\ell R_0\) 作起点，所以终点永远精确是目标。\(\boldsymbol\omega_\perp\) 依赖轴、轴又依赖 \(E_\ell\)，迭代三次让两者靠拢；剩下的差 \(\mathbf r=\boldsymbol\omega_0-k\hat{\mathbf a}-\boldsymbol\omega_\perp\) 由 \(E_2=\mathrm{Rot}(\mathbf r\,\ell\,c(s/\ell))\) 接住（起始速率为 \(\mathbf r\)、净转动为 0）。这样起点曲率连续、终点精确，都不依赖迭代是否收敛（单纯迭代在剩余转角很小而进入曲率较大时会振荡）。

### 3.4 风格层（不改变终点）

- **多拧整圈**：绕自身切线额外滚 \(360^\circ k\cdot h(u)\)，\(h\) 是五次 smootherstep。路径不变，只让身体多拧几圈（酒瓶起子）。
- **钟形偏移**：\(\mathbf p\mathrel{+}=b(u)\,r\,\hat{\mathbf e}\)，\(b(u)=64u^3(1-u)^3\)，两端位置、一阶、二阶导数都为 0。\(\hat{\mathbf e}\) 取侧向或向下。用在直线翻身这种螺旋退化成原地滚转的情况，让身体荡出去或往下压。
- **海豚波**：路径高度叠加 \(\text{rise}\cdot\cos 2\pi(\text{phase}+s/\text{stride})\)。原 `DolphinTrack` 的波从此成为风格层。

### 3.5 花活预算和随机

| 输入变化 | 动作 |
|---|---|
| 方向变化 < 45°，姿态不变 | 只是一段平缓的螺旋（即普通转弯），无风格层 |
| 方向变化 > 120°、姿态切换或下潜 | 完整机动：给 \(L\) 下限、动作开始时蹬水，并在模板允许时加风格层 |

随机只用来选边（直线翻身时）、选是否多拧一圈，以及给 \(L\)、\(r\) 加 ±12% 扰动。每个动作开始时抽一次，重算不再抽。种子在 `OnEnable` 设定，回放时固定。

## 4. 架构

```mermaid
flowchart LR
  Gears[GearMachine<br/>目标: 方向/姿态/潜水] --> Planner
  Dive[DivePath<br/>下潜分段: 目标俯仰] --> Planner
  Planner[ManeuverPlanner<br/>解轴/生成未来/风格/随机] --> Path
  Path[SwimPath<br/>过去锁死 + 现在 + 未来] --> Rider
  Rider[PathRider<br/>推进/刚体朝向与高度/摆脊椎] --> Composer
  Providers[瞄准/踢水波包/腰摆/站立] --> Composer
  Composer[SpineComposer<br/>基础姿态 + provider 叠加] --> Shadows[脊椎影子节点]
  Path --> Neck[NeckLook: 头沿未来段]
  Path --> Tail[TailRudder: 尾沿过去段]
  Path --> Limbs[LimbStrokeAnimator: 按路径几何安排划水]
  Path --> Posture[PostureMachine: 滚转读自路径]
  Path --> Brain[Brain: 方向取前方切线]
```

### 4.1 组件

- **`SwimPath`**（纯类，`Core/`）：胸口的路径。
  - 存储：样点 `{s, p, q}`，间距 1 cm。过去段保留到身长加尾长再加余量（约 1.5 个身长）；现在点是胸口；未来段由规划器每帧重建，约 1 个身长。
  - 查询：`Sample(s)`（插值位置与标架；\(s<0\) 在胸后，\(s>0\) 在胸前）、曲率、滚转。
  - `Advance(d)`：把未来段前 \(d\) 锁进过去段，现在点前移。
  - 位置的水平分量按胸口实际位置平移（只关心相对几何），高度在路径接管时取规划值，在水面漂浮时取实际值。
- **`ManeuverPlanner`**（纯类，`Core/`）：
  - 由胸口标架、角速度和目标，按第 3 节生成未来段。
  - 管理动作的开始、选边、风格和结束；结束条件是胸口标架与目标的差 < 5° 且滚转 < 5°。
  - 往前看路径输出四肢的提示：前方 \(\Delta s\) 内的路程、转角、滚转。
- **`PathRider`**（MonoBehaviour，替换 `DolphinTrack`）：持有 `SwimPath` 和规划器。
  - `Update`：按胸口这一帧往前游的距离推进；从 gears 和 `DivePath` 取目标并重新规划；给 `SpineComposer` 写各关节的基础姿态——从胸口往后，每个关节落在过去段上与前一关节相距一节骨长的位置（二分），旋转把静止骨节对准弦线，滚转取那一点的 \(\mathbf B\)。
  - `FixedUpdate`：把刚体的偏航对准胸口切线的水平投影。竖直附近保持当前偏航，投影反向后再以 ≤720°/s 转过去，视觉不受影响，因为基础姿态在世界空间计算。在下潜、海豚波和机动中，用保持力把高度拉到路径上（同 `DolphinTrack` 的做法）。
- **`SpineComposer`**（MonoBehaviour，替换 harmonizer，放在 `Body` 上）：
  - 第 0 期与 harmonizer 逐位相同。
  - 之后加基础姿态通道：最终旋转 = 基础 × 链式平滑后的 provider 增量。基础不进平滑链；滚转用连续角，不再归一化到 ±180°。

### 4.2 消费方的改动

| 组件 | 改成 |
|---|---|
| `OtterControls.FixedUpdate` 偏航 | 路径接管时由 `PathRider` 设偏航，否则照旧 |
| `OtterLocomotionBrain` 意图方向 | 前方 \(\Delta s\) 处的路径切线（让分配器仍按转向安排四肢） |
| `PostureMachine` | `SupineFraction`、`RollDeg`、`IsFlipping` 读自胸口滚转；`Current` 仍是目标姿态 |
| `PostureFlipSync` 和翻身滚转 provider | 删除（滚转与侧倾进路径） |
| `NeckLook` | 头沿未来段（替换现在的轨迹俯仰），指针的看向叠加 |
| `TailRudder` | 尾沿过去段（替换 `AboveHipsLine`） |
| `LimbStrokeAnimator`、`LimbRhythm` | 动作开始的蹬水、按路径的前爪划水和滚转扫水 |
| `SpineKickWave`、`WebThrust`、`AimGuide`、遥测 | 原来读 `DolphinTrack`/`DivePath` 的地方改读 `PathRider` |

## 5. 分期（每步都测、都提交）

**第 0 期 基础（行为不变）**

- 0.1 `SpineComposer` 替换 harmonizer：七个回放的 CSV 与替换前逐字节相同，控件自测全过；删除 harmonizer。
- 0.2 `SwimPath`、螺旋求解、标架积分 + 自测菜单（Self-Test Swim Path）：终点误差 < 1e-4、两端曲率 < 1e-3/m、重算连续、选边规则、样点锁定。不接入运行。

**第 1 期 脊椎上路径**

- 1.1 `PathRider` 接管 `DolphinTrack`：海豚波和下潜时脊椎由路径摆，波和下潜的高度作为路径高度。dolphin、dive 回放的背部波形、臀部出水、速度在原值 ±10% 内。删除 `DolphinTrack`。
- 1.2 平常游动也上路径：转弯时后半身沿走过的弧线跟进，瞄准只负责胸口以前。turns、circles 回放里与转弯半径一致的身体弯曲，hips 转角落后于 chest。

**第 2 期 下潜不卡**：未来段由规划器生成，目标俯仰来自 `DivePath`，带着当前曲率进入；新回放段“弯着下潜”，检查关节角度逐帧变化。

**第 3 期 大转身**：刚体偏航跟路径；>120° 时触发机动（蹬水加前爪，停驻也游出弧线）；turns 回放的 180° 转身时间达标。

**第 4 期 螺旋翻身**：姿态切换走螺旋；`PostureMachine` 读路径；前爪逆滚转扫水对准拧转段；新回放 flips（直线翻、翻加 90°、翻加掉头、仰泳下潜）。

**第 5 期 风格与随机**：多拧整圈、钟形偏移、选边随机、预算；固定种子复现。

## 6. 风险

- **竖直附近的偏航**（翻加掉头经过竖直）：用 4.1 的保持再转过去处理；四肢的身体系分配在那一刻短暂失准，可接受。
- **harmonizer 的欧拉角怪癖**：第 0 期原样复制，以保证回放相同；第 1 期以后由基础姿态通道绕开。
- **浮力按皮肤姿态算**：机动中往下压会改变吃水；机动期间高度由保持力管，结束后交回浮力，过渡用 `blendTime`。
- **性能**：约 200 个样点，每关节二分 14 次，4 个关节，可忽略。
