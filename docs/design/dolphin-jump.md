# 海豚跃水（Dolphin Jump）设计契约

分支：`feat/dolphin-jump`。本文是实现海豚跃水的约束性设计；术语和路径模型沿用
`docs/design/swim-path-maneuvers.md`、`SwimPath`、`ManeuverPlanner`、`PathRider` 与
`GearMachine`。

## 1. 行为契约

- **触发**：玩家必须先进入 `Gait.Dolphin`，松开 W 后趁海豚波仍保留时再次按下 W。`jumpGrace` 是松开后的
  **最短**保留时间，不是固定截止时间：当前 `GearMachine` 只有在速度低于 `dolphinUntil` 且松开时间已达到
  `jumpGrace` 时才退出海豚波，所以速度仍高时资格可以继续保留。`GearMachine` 现有的
  `ControlEventKind.Jump` 是唯一的起跳请求；按住 W 只继续冲刺，不重复起跳。
  水下、已在空中、正在下潜/上浮、姿态机动或恢复未完成时不接受请求。空中的按键仍按现有规则被消费。
- **阶段**：一次跃水严格经过 `Launch`、`Airborne`、`Reentry`、`Recovery`，不能跳过到普通游动，也不能
  由碰撞把状态瞬移到另一阶段。
  - `Launch`：从当前海豚波的路径位置、标架、曲率和相位连续地抬高未来段，直到身体明确离水。
  - `Airborne`：无意外碰撞时胸口沿跃水曲线越过唯一顶点；实际胸口顶点高度必须精确等于设置值。碰撞需要安全
    提前入水时可以放弃尚未经过的顶点。
  - `Reentry`：未来段把头和胸先送回水中，切线朝下，身体其余部分沿已走过的路径依次入水。
  - `Recovery`：以浅曲率回到水面海豚轨道，保留起跳前海豚波相位的连续推进；臀、尾游过入水段且路径权重
    淡回普通海豚波后结束。
- **曲线拥有运动**：四阶段的位置、速度方向、姿态和阶段进度全部由路径弧长决定。Unity 重力、自由落体
  速度和抛体公式不拥有轨迹；无意外碰撞时不能改变顶点、飞行时间或入水角。这里的“跃”是确定性曲线跟随，
  不是弹道模拟。
- **范围明确的所有权覆盖**：`docs/design/swim-path-maneuvers.md` 中“位移仍由蹼划水推”的共同约束在正常游动和
  机动中继续成立；仅从 `Launch` 激活到 `Recovery` 完成的跃水阶段，由跃水路径临时拥有三维平移。这是局部、
  有生命周期的例外，退出后立即把平移所有权交还现有蹼推进/水中运动栈。
- **可控但不回写历史**：鼠标可在跃水中有限地改变水平目标。每次重算只替换 `SwimPath.Future`；已经由
  `Advance` 锁入的 `Past`、当前点以前的 `Travelled`、已选的顶点高度和已经走过的相位都不可变。
- **可复现**：同一初始状态、设置、固定步长和输入流必须得到逐步相同的路径样点、阶段切换和碰撞决策。
  跃水规划不使用帧时随机数。

## 2. 路径几何与不变量

胸口仍是 `SwimPath` 的现在点。每个 `PathPoint` 保持现有约定：`s` 为距现在的弧长，`frame` 为
`Quaternion.LookRotation(Ahead, -Belly)`，`turn` 为世界空间的标架转率。身体、头、尾和四肢继续消费同一条
路径；不另建只供视觉使用的弹道。

起跳时记录胸口路径高度 \(y_0\)、海豚波相位 \(\phi_0\) 和身长 \(L_b\)。设置
`apexHeightBL` 的含义固定为胸口路径顶点相对 \(y_0\) 的竖直高度：

\[
y_{\mathrm{apex}} = y_0 + \texttt{apexHeightBL}\,L_b
\]

规划器用以弧长参数化、至少二阶连续的分段曲线连接当前标架、精确顶点、头先入水标架和浅恢复标架。顶点样点
（必要时作为解析分段边界而非依赖 1 cm 采样碰巧命中）必须满足
\(y=y_{\mathrm{apex}}\) 且 \(T_y=0\)。无意外碰撞时，实际胸口轨迹的最高点也必须达到该高度，而不只是规划样点
正确；任何速度、帧率、重力、浮力或 steering 输入都不得改变该实际高度。发生意外碰撞后安全优先，尚未到达的
顶点可以被放弃，以便缩短到安全入水/恢复路线；已经走过的实际历史仍不可改写。

始终成立的不变量：

1. 位置和切线在阶段边界连续；planner-generated 路径的曲率连续且不超过 `minRadiusBL` 所定义的上限。外部碰撞
   造成的实测接触段适用第 7 节的明确例外。
2. `Past` 只由正常 `Advance` 或第 7 节的本步 contact-motion 记录增长；规划、转向和避障不得调用会整体改写
   已走路径的操作，碰撞前的 `Past` 始终不可变。
3. 无碰撞跟随时胸口速度方向与 `PathPoint.Ahead` 一致；碰撞实测段的显示标架按第 7 节有界运输。身体各节按
   `PathRider` 现有方式落在胸口实际走过的路径上。
4. 无意外碰撞时，起跳点之后只有一个解析且被实际胸口经过的顶点；正常入水时头先于胸、胸先于臀和尾穿过水面。
5. `Recovery` 的末端高度、切线、滚转和曲率与海豚轨道连续，不以位置或旋转吸附结束。
6. 海豚波相位按累计弧长继续。跃水暂时取代波的竖直偏移，但不重置、重抽或追赶相位；恢复后同一相位继续驱动
   `LimbRhythm`、`LimbStrokeAnimator.FlukePhaseAt` 和 `PathRider` 的波。
7. 每一物理步只允许一个运动权威写跃水位移；视觉插值不得推进 `Travelled` 或阶段。

## 3. 架构与所有权

### `GearMachine` / `OtterControls`

- `GearMachine` 保留触发资格和现有“海豚段松开，再按 W”手势语义；同一更新内先结算速度、宽转和宽限期，
  最终仍符合资格才发出一次 `Jump` 事件。
- `OtterControls` 只转发请求和当前鼠标目标，不施加起跳冲量，不用 `Rigidbody.velocity.y` 判断阶段。
- 跃水控制器向 `GearBody.airborne` 回报 `Launch` 离水后至 `Reentry` 明确入水前的状态，使现有空中输入规则
  生效。是否接受 `Jump` 由阶段机二次校验，事件不直接移动刚体。

### `DolphinJumpPlanner`（纯 C# 规划器）

实现时新增的纯类负责：

- 从 `SwimPath.Present` 的位置、标架、`turn`、`turnChange` 和当前海豚相位建立四阶段曲线；
- 解析地约束精确顶点、头先入水标架、恢复末端和曲率上限；
- 把鼠标目标钳制后重算未走未来段；
- 对未来段做确定性的障碍查询结果处理，选择平滑绕行、重新并入或缩短安全入水；
- 输出阶段边界弧长和每段的目标路径权重，不接触 `Rigidbody`。

纯规划 API：

- `TryCreateBeginCandidate(path, waterSurfaceY, ordinaryTrack, out candidate)` 快照水平水面和设置，但尚不激活跃水。
  `ordinaryTrack` 是纯回调，接收
  **`SwimPath` 起点起算的累计米数**、本次接受的水平航向和 `Recovery` 起点位置。用冻结的起跳相位和波长
  计算该距离的普通轨道 `PathPoint`（世界位置、标架、`turn`）；若水平轨道是局部生成的，可以用恢复起点作锚。
  规划器可能反复求值以匹配恢复曲线的实际弧长，不会把返回点旋转、移高或吸附到曲线端点。
  `AirborneEnd` 是下行穿越水面的位置，`ReentryEnd` 是水面以下 `reentryDepthBL * bodyLength` 的位置。
- 阶段和 `ApexS` 从本次起跳起算；实时前进使用 `SplitAdvance` 给出的 `Future` 精确节点距离，
  包括不足 1 µm 的剩余距离。`TryCreateSteerCandidate` 保留已批准的 look-ahead 段；无变化或不可行时不生成候选。
- 接触后调用 `TryCreateRejoinCandidate`（可以给绕障 waypoint）、`TryCreateSafeEntryCandidate` 或
  `TryCreateRecoveryCandidate`，
  传入尚未消耗的标架修正距离和目标标架。重并入优先保留原路线，只有终点的累计距离使普通轨道目标发生变化
  时才重求恢复并入。
- 起跳、转向和避障都返回只读的 `RouteCandidate`。协调者用 `Start`、`Samples` / `Sample(s)` 扫掠和检查净空，
  通过后才调用 `TryCommitCandidate`。放弃预览不改变当前路线或规划器状态；推进路径、修改路径或提交另一候选后，
  旧候选不能提交。

普通转弯/翻身仍由 `ManeuverPlanner` 负责；跃水期间它暂停拥有未来段，不能与
`DolphinJumpPlanner` 同步调用 `SwimPath.Plan`。跃水结束后从当前 `PathPoint`（包括当前曲率）把所有权交还，
不得从水平直线重新初始化。

### `PathRider`（运行时协调者）

`PathRider` 持有阶段、规划器和同一条 `SwimPath`：

1. 接收合法 `Jump`，以刚体的实际胸口作为候选起点，冻结精确顶点和相位基准。只有净空通过才更新
   `Present`；不平移 `Past`，也不把普通游动的目标与实际胸口间的误差记入弧长。
2. 每个 `FixedUpdate` 先确定下一个弧长目标，必要时钳在精确的顶点或阶段边界。物理解算后，无接触的步才提交
   `Advance(ds)`；接触步按第 7 节把本步 contact motion 重采样为新历史，不能把旧曲线的 `ds` 锁入，
   也不能把实测位移弦当成新切线。
3. 使用路径样点的前馈速度和位置误差校正驱动动态刚体；用现有 `Lay`、`NeckLook`、`TailRudder` 与
   `SpineComposer` 消费路径。
4. 在物理解算后的同一个固定步边界交还三维平移；下一物理步所有普通力同时恢复，与渲染 `Update` 的频率无关。
   普通保持力与脊椎在恢复后继续读取同一条按实际弧长推进相位的波，不清空 `Past`。

### 数据流

`W 手势 -> GearMachine.Jump -> OtterControls.Control -> PathRider 阶段机 -> DolphinJumpPlanner ->
SwimPath.Future -> PathRider.Advance/刚体跟随 -> SpineComposer、NeckLook、TailRudder、四肢与遥测`。

鼠标数据经 `GearMachine.BodyHeading` 进入规划器；障碍查询由协调者在 Unity 物理世界执行，再以纯数据
（命中距离、法线、余量）交给规划器。规划器本身不依赖帧时间或 Physics 查询顺序。

## 4. 力与运动权威的抑制

`Buoyancy` 当前会开启 `Rigidbody.useGravity` 并施加 `Push`，`WaterDrag` 和蹼也会施力。跃水激活时必须显式
仲裁，而不能期待这些力恰好互相抵消：

- 跃水控制器拥有三维平移；Unity `useGravity` 对跃水轨迹不产生净加速度。可以在整个跃水期间关闭重力，或像
  `PathRider` 现有保持力一样逐步精确抵消 `Physics.gravity`，但验证结果必须与重力设置无关。
- 离水时抑制 `Buoyancy.Push`；入水后按连续的 submerged/reentry 权重恢复。恢复过程中如仍使用浮力，路径保持力
  必须减去实际 `Push`，避免双重竖直权威。
- `WaterDrag`、`WebThrust`、刹车和其他推进可继续用于动作表现或水平 pace 预算，但在无意外碰撞时其合力不能
  改变曲线上的 `s`、顶点或阶段边界。路径跟随器必须抵消偏离曲线的分量；只有第 7 节定义的实际碰撞位移可以
  作为新的已走历史并改变剩余路线，普通物理速度不能反过来拥有路径进度。
- 蹼入水后逐步恢复划水轨迹与推力遥测；跃水拥有平移时这些冲量不进入待应用队列。禁用/启用 `Buoyancy` 不会
  修改本次跃水保存的刚体设置或当前速度指令；中止时只保留安全的水平切向运动。
- 刚体的 X/Z 旋转仍冻结，Y 偏航按路径水平切线驱动；完整俯仰和滚转由路径标架及脊椎视觉表达。
- 退出或组件禁用时恢复进入跃水前的 gravity、buoyancy 和 force-owner 状态；恢复本身必须连续，不能留住竖直
  速度脉冲。

## 5. 设置

可序列化的 `DolphinJumpSettings` 放在 `OtterControls` 的跃水区；距离统一用身长（`BL`），角度用度：

| 设置 | 契约 |
|---|---|
| `apexHeightBL` | 无意外碰撞时，实际胸口相对起跳路径点的精确顶点高度；Inspector 范围为 0.45–3 BL，默认 1.25 BL |
| `launchLengthBL` | 从当前曲率过渡到上升段的期望弧长；高度或最小半径需要时自动延长 |
| `airborneLengthBL` | 顶点两侧空中段的期望总弧长；正常规划中曲率限制可延长、不可降低顶点 |
| `reentryAngleDeg` | 正常头先入水的向下切线角 |
| `reentryDepthBL` | 进入 `Recovery` 前胸口路径到达的深度 |
| `recoveryLengthBL` | 浅恢复并重新并入海豚轨道的期望弧长 |
| `minRadiusBL` | 任一新未来段允许的最小曲率半径 |
| `steerAngleDeg` | 相对本次冻结基准航向允许的最大实时水平偏转 |
| `steerRateDeg` | 目标航向每秒允许变化的最大值；固定步长积分 |
| `steerLookAheadBL` | 转向只作用于距现在至少该距离以后的未来段 |
| `clearanceBL` | 路径扫掠体与障碍/水底之间的最小余量 |
| `collisionLookAheadBL` | 每步预测碰撞的未来距离 |
| `contactFrameBlendBL` | 碰撞历史的标架修正至少分布在这么长的路径上，防止后半身瞬时折转 |
| `rejoinLengthBL` | 避障后以受限曲率重新并入原计划所需的最小长度 |
| `forceBlendBL` | 入水和恢复时浮力/水阻重新接管的弧长 |

所有设置在一次跳跃开始时快照；Play Mode 中的 Inspector 修改只影响下一次跳跃，避免普通重算改变已批准的本次
顶点和边界。无效组合在启动时钳制并告警；起跳前若顶点、净空与 `minRadiusBL` 无法同时满足，拒绝起跳而不是
偷偷降低顶点或越过障碍。起跳后的意外碰撞则按第 7 节安全改道，允许放弃尚未经过的顶点。

## 6. 实时转向

起跳时记录水平基准航向。每个物理步将 `BodyHeading` 先限制在基准航向
`±steerAngleDeg`，再用 `steerRateDeg` 限速。规划器从 `Present` 的完整标架、转率和转率变化出发，只在
`steerLookAheadBL` 以后把未来逐渐转向该目标；近未来保留以保证曲率连续。

非碰撞的转向可以移动尚未经过的顶点水平位置、入水点和恢复并入点，但不能改变：

- 顶点的竖直高度；
- 当前点或任何 `Past` 样点；
- 已走弧长、四阶段顺序或已越过的阶段边界；
- 本次跳跃的波相位基准；
- 曲率、转向量和转向速率上限。

鼠标剧烈反向时得到的是钳制后的平滑未来，不是整条路径绕胸口旋转；禁止用 `SwimPath.RotateAround` 修改本次跳跃
的历史。

## 7. 碰撞与安全改道

每个物理步对 `collisionLookAheadBL` 内的未来路径按身体包络做确定性 sweep，而不是只射一条胸口射线。
沿同一路径检查头的前伸以及臀和尾所在的历史站位。命中按沿路径距离排序，并以稳定 collider ID 破同距。
接触后的初始重叠只允许分离：对可读非凸网格逐面检查连续扫掠，不能跳过同一网格上的另一面；
没有可读网格时只可放宽初始额外余量，实际包络仍须连续无碰撞。

1. **有绕行空间**：保持现在点的位置、切线和曲率，以 `minRadiusBL` 为下限把未走未来平滑偏离障碍；越过障碍
   后在不少于 `rejoinLengthBL` 的长度内重新并入原计划的未走部分。重新并入的位置、切线和曲率连续，且不会
   改写顶点高度或历史。
2. **来不及绕行但有安全水面入口**：缩短剩余空中段，生成更近的头先入水段。允许在原计划顶点之前提前入水并
   放弃尚未经过的顶点，因为碰撞安全高于顶点契约；入水切线、净空和曲率仍受限，随后进入加长的浅
   `Recovery`。已经走过的实际轨迹和实际最高点仍不可移动。
3. **无可行未来**：沿当前切线受控减小 pace，并保持最近的无碰撞曲线；若已经发生接触，使用接触法线从下一段
   未来开始生成曲率受限的脱离/入水路径。绝不 `transform.position`、`Rigidbody.position`、旋转或清空路径来
   脱困。
4. **接触发生在恢复末尾**：无需依赖原路线还有可接入的尾段。以实测胸口为起点重求一个短的、同相位的浅恢复端点；
   若连接段仍无解但身体和前方净空已恢复，则在实测位置、切线和相位交还普通运动。姿态和保持力共用按距离衰减的
   高度、斜率及曲率修正，连续回到原海豚波，不追向过时的目标。

任何实际接触都先使旧未来失效。该物理步结束时，胸口碰撞前后的位移是必须记录的**实际已走运动**，但它的首尾
弦绝不直接成为一个无上限的新切线。实现须优先使用本步可取得的 contact-motion 位置（求解前位置、连续碰撞/接触
位置和求解后实际胸口位置）按实际行进次序重采样。`SwimPath.RecordContactMotion` 从碰撞前 `Present` 开始，
记录实测位移并精确保留实测点：只在相邻实测位置之间插值，不从显示标架推断位置，所以实际后退时不会凭空向前
或越过实测终点。只有首尾位置时也独立插值位置和显示标架。

该实测/重建段以先前 `Present.frame` 开始，沿各小段平行传输标架，并限制每个样点的显示标架变化；朝接触后运动
方向所需的剩余标架修正至少分布在 `contactFrameBlendBL * bodyLength` 的累计路径上，未能在本步实测段内完成的
部分继续由后续 connector 承担。协调者把已限制的显示标架交给 `RecordContactMotion`；它不会用位移弦替换标架。
这样胸、臀和尾依次读到有界的标架变化，不会因为一帧的接触弦而折转或 snap。
这些重采样点作为本物理步唯一新增的 travelled history 依序追加并推进 `Travelled`；碰撞前已经存在的 `Past`
逐点不可变，不得移动、旋转、删除或重采样。

`Travelled` 是实测历史与波相位的弧长，不是跃水阶段的时钟。阶段边界和顶点用 `DolphinJumpPlanner.RouteProgress`
判断；它只计入沿已批准路线成功推进的弧长。一次来回碰撞即使增加了很长的 `Travelled`，也不会跨过尚未经过的
顶点或入水点。重并入的候选从这个逻辑位置规划，以实测终点接上新未来。

必须区分“物理世界已经造成的实测接触段”和“规划器生成的未来”。外部碰撞可能在一个物理步内造成比
`minRadiusBL` 更尖锐的实际折线；实测段是事实，允许其估算曲率超过规划上限，不能为满足上限而篡改实际位置。
即使如此，它也必须位置连续，供显示的标架变化受上述速率/距离限制。规划器随后从实际胸口位置和已运输的有界
标架出发；重新并入原路线时，connector 至少为 `rejoinLengthBL * bodyLength`，且足以走完剩余标架修正距离。
恢复末尾的新端点无需接回旧路线，但同样必须满足净空和 `minRadiusBL`。若原顶点尚未访问，可以为安全入口放弃它。

从检测到实际接触的那一步起，follower 立即停止朝旧曲线的目标点/速度施加恢复力，直到新 connector 成为唯一
未来；它只能沿新路线平滑收敛，不能把胸口拉回 stale curve，也不能把路径或刚体 snap 到新路线。碰撞响应不得把
刚体弹成 Unity 弹道；未找到安全的未来时保持受控停留。仅在恢复阶段、确认净空恢复后才允许原位交还；
不能吸附、穿越或瞬移。

## 8. 验证

### 纯逻辑与路径自测

- 同一输入运行两次，逐样点比较位置、标架、`turn`、阶段边界和决策，结果一致。
- 对多种身长验证无碰撞规划顶点样点误差小于 `1e-4 m`。
- 所有阶段边界的位置/切线连续；planner-generated 路径的数值曲率不超过
  `1 / (minRadiusBL * bodyLength)`，边界曲率无尖峰。外部碰撞造成的实测 contact segment 单独标记和测量，
  可以超限但不能位置断裂或产生无界显示标架跳变。
- 每次 live steering 前后逐字节比较 `Past` 和 `Travelled`；仅 `Future` 改变，水平偏转与变化率均受限。
- 验证正常次序 `Launch -> Airborne -> Reentry -> Recovery`、空中输入消费、单次 W press 只触发一次。
- 验证相位按弧长连续，恢复后首个海豚波样点与未跳跃的相位预测一致，不发生 phase reset。

### Play Mode / 回放

- 扩展控件自测：只有“已进入海豚波 -> 松开 W -> 海豚波仍保留时再按 W”产生 `Jump`；验证低速时至少保留
  `jumpGrace`，高速时超过 `jumpGrace` 仍可起跳；水下、空中和恢复中不产生。
- 新增固定回放覆盖直跳、最大左右 steering、顶点前后 steering、不同身长和不同 fixed timestep。
- 无意外碰撞的回放以胸口实际世界位置的最大 Y（并检查相邻实际切线跨过 \(T_y=0\)）验证顶点：
  \(|y_{\mathrm{actual\ apex}}-y_{\mathrm{apex}}| \le 0.001\text{ m}\)。切换 `Physics.gravity`、启停/改变浮力后仍须
  落在同一容差内；这是实际运动验收，不得用计划样点代替。
- 逐帧确认头、胸、臀、尾的入水顺序；恢复无位置、旋转、速度、脊椎或波相位跳变。
- 分别开启/关闭重力、浮力、蹼推进扰动做权威测试；路径和阶段相同，只有允许的跟踪误差不同。
- 放置正面、侧面和低顶障碍：验证平滑绕行并入、缩短安全入水和无解受控停留；记录最大曲率、净空与单帧位移，
  不得出现 snapping。额外断言碰撞步的 contact-motion 重采样点成为唯一新增历史，raw displacement chord
  未被直接用作新切线，较早 `Past` 逐字节不变，显示标架修正在至少 `contactFrameBlendBL` 内有界分布，follower
  不再拉向旧曲线；强制尖锐接触时只允许实测段超过曲率上限，生成的 rejoin future 仍满足 `minRadiusBL`。顶点前
  碰撞可安全提前入水而不要求到达原顶点。
- 保持现有 baseline、turns、speeds、circles、dolphin、dive、diveturn 与控件自测通过；未触发跃水时生产行为
  和遥测不变。

Unity 的 **Tools → Otter Locomotion** 菜单可运行 Dolphin Jump Planner、Dolphin Jump Runtime，以及正常、碰撞
和重力/浮力扰动的 Dolphin Jump Play Mode 自测。批处理还可调用 `DolphinJumpPlayModeSelfTest.RunLateContact`
和 `RunBatchedFixed`，验证恢复末尾的阻挡移除及一次渲染前完成多次物理步的接缝。
跃水高度在海獭 `OtterControls` 的 **Dolphin jump → Apex Height BL** 中调整。

完成标准是轨迹与阶段由曲线唯一决定、无碰撞时实际顶点精确、较早历史不可变、转向有界、入水和恢复连续；发生
碰撞时，本步实际 contact motion 经有界标架运输和重采样后成为唯一新增历史，之后只从该实际状态建立满足
`minRadiusBL` 的安全未来。
