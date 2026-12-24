# 游动路径与螺旋机动

水面仰泳、俯泳和海豚泳共用 `OtterControls.SteerRibbon`。鼠标改变前方的弯道，胸口按实游距离推进。`PathRider` 记录已走的轨迹，髋部和脚踝按各自的位置读取这段历史。反打时，后脚要先游过上一段弯。

- [从骨骼反推曲率](rig-curvature-limits.md) 说明转弯半径、姿态限制和实机检查方法。
- [姿态与轨迹交接](swim-trajectory-transitions.md) 说明翻身、升潜和跃水时各自控制哪些轴。

下文描述 `ManeuverPlanner` 中的 `Screw` 几何。Path Lab 只展示路径和标架。泳速、蹬腿方向和 IK 需要在 OtterDemo 中验证。

## 标架

路径上每一点有位置 \(\mathbf p\) 和标架：前进方向 \(\mathbf T\)、肚子朝向 \(\mathbf B\)（\(\perp \mathbf T\)），存成 `Quaternion.LookRotation(T, -B)`（+Z 朝前，+Y 朝背）。滚转相对重力定义：俯泳肚子朝下是 0，仰泳肚子朝上是 ±180°。切线接近竖直（\(|\mathbf T\cdot\mathbf{up}|>0.95\)）时改用平行传输把上一点的 \(\mathbf B\) 转过来。

## 轴的方向和转角（Chasles）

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

## 从平直段开始的螺旋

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

从平直段起步时，最大转率出现在行程中点。若最小半径为 \(r_{\min}\)，则弧长至少为 \(1.875 |\varphi| r_{\min} |\hat{\mathbf a} \times \mathbf T_0|\)。

从弯道中途重算时，`Screw` 还继承当前标架的转率和转率变化。轴向分量进入螺旋，横向分量在入口段衰减。翻身回环的半径和相位由 `Coil` 处理。可用 `Self-Test Swim Path` 检查终点、连续性和已游轨迹。

`Run Path Lab` 在重算交接点比较回环的朝向、转率和基础螺旋的转率导数。它还在新旧路线各向前取一个模拟步的距离，比较下一帧的姿态，检查改向时会不会突然跳动。
