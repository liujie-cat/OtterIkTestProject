# 海獭与河面交互

在 Unity 2022.3.62f3 打开 `Assets/Scenes/CrestPlayground.unity`，按 Play。河面、河床、岸石和水生植物在运行时生成。场景使用已有的 SeaOtter 预制体实例，关闭了测试网格、脚蹼轨迹和浮球。原版 OtterDemo 和 WebGL 入口保持原样。

## 试玩

- 点一下 Game 视图，按 W 逐档进入仰泳、俯泳。用鼠标改变方向，在俯泳时做一次左右反打，观察两侧前爪和水波。
- 按空格下潜，在水下连续左右转向，观察前爪向外划出的弧线和脚蹼蹬出的两道短线。口鼻气泡上升，旧水线随水漂走。再按一次空格上浮。
- **C** 暂停或恢复水流，**V** 反转流向，**X** 将流向旋转 90°。试着先在河心朝同一方向游，再按 V 感受顺逆流的速度差，按 X 看横流把身体带向一侧。切换流向会平滑过渡，C 不影响风浪。
- 巡航时按住 W 加速，进入海豚泳后按 E 跃水。尽量在河心留出起跳和落水的距离，贴着岸壁时动作规划器可能拒绝起跳。
- 水面按 S 减档。停下观察水面是否逐渐安静。河段长 36 米，两端有边界，接近端点时用鼠标回转。

## 调整挂点和效果

选中场景中的 SeaOtter，查看 **Otter Water Contacts**。开启 Gizmos，选中海獭时可查看青色标记。Hierarchy 搜索 `Water |` 可以单独移动挂点。FL、FR、HL、HR 对应左前爪、右前爪、左脚蹼、右脚蹼，初始位置取自蒙皮受骨骼影响的区域中心。Bow 位于胸椎，Tail 位于尾梢，Muzzle 位于口鼻。它们都是场景实例上的子物体。

| Inspector | 调节内容 |
| --- | --- |
| SeaOtter → Wake / Paddle | 胸前推水与肢体、尾巴的波纹强度 |
| SeaOtter → Spray / Bubbles | 飞沫、浮沫与口鼻、入水气泡的量 |
| SeaOtter → Stroke Lines | 潜泳划水线强度，设为 0 关闭 |
| Crest ∣ Foam, spray and bubbles → Line Lifetime | 水线消散时间，默认 0.31 秒 |
| Crest ∣ Surface → Wind Speed / Wind Direction | 背景波谱、风向 |
| Crest ∣ Surface → Current / Current Angle | 河心基准流速，默认 0.12 米/秒。0° 向 −Z，90° 向 +X，180° 向 +Z |
| Crest ∣ Surface → Shear | 默认 0.85，控制近岸、近底减速和河道内的横向流速变化。设为 0 试验匀速水流 |
| Main Camera → River View → Framing | 视距。靠近前岸或潜水时相机自动增加俯角 |

挂点在 IK 和身体曲线解算后采样。用相对胸口的速度区分划水与随身体平移，结合接近水面的程度和穿越水线的速度发出扰动。水面的 32 个扰动槽保存位置和发力方向，转向后旧波继续沿原方向传播，并随水流漂移。512 个粒子共用一个网格，飞沫落回水面后成为浮沫，气泡到达水面时消失。

潜泳时，前爪相对胸椎、脚蹼相对髋部的局部扫掠速度决定是否生成水线。下潜深度和挂点浸没程度共同控制淡入，翻身时胸口短暂入水不会触发。发力时线条更亮，回收时变细，每肢最多保留 48 个采样点，与飞沫共用网格。

## 水流怎样改变动作

`CrestRiver` 通过 `Water.CurrentAt` 提供水平流速。没有注册流场的场景默认返回零。身体按相对水的速度规划转弯、步幅和下潜进度，世界坐标上的位移再计入水流。历史身体曲线随主体一起漂移，主动转向时会略微迎流修正航向。离水跳跃沿用原有轨迹。

在 IK 解算前，浸水的手脚按局部水流与躯干处流速之差调整扫掠目标，变化量受划水阶段、收肢程度、肢长及可达范围限制。匀速流中完全浸没的海獭随水整体漂移，四肢不会再叠加一次相同的偏移。脚蹼朝向和前爪抓水使用相对水的速度。场景单独启用了 `CoatMotion`，剪纸毛发按脊柱各段相对水的运动响应，形变沿用现有骨骼与姿态修正。

## Crest 与模拟边界

沿用 OtterEnv 河流示例对 [Wave Harmonic 开源 Crest](https://github.com/wave-harmonic/crest/tree/03cad6837584918bfcc9c8cb54b8888b987178cc/crest/Assets/Crest/Crest) 的适配。波谱、Gerstner 波内核和 MIT 许可证在 `Assets/CrestPlayground/Crest/`。项目内已包含需要的代码，无需安装完整 OceanRenderer 或其他水体包。

Crest 波和局部扰动共同改变 URP 水面的网格高度和着色。挂点读取背景波高度，忽略自身尾波，避免重复触发。浮力、导航和 IK 仍采用 Water 的平均水位。流速场按位置给定，海獭自身造成的涟漪和飞沫不反推身体。岸壁使用简化碰撞体，岸石和植物仅作布景。

## 批处理复测

用 Unity 编辑器运行以下参数。保留图形设备，测试进入 Play Mode 后自行退出。

```text
-batchmode -projectPath <项目路径> -executeMethod OtterLocomotion.Playground.RiverPlaytest.Run -logFile <日志路径>
```

加 `-nearBank` 先贴近前岸潜游再返回河心。加 `-riverFrames` 输出连续帧，默认每秒一张。输出到 `Library/RiverPlaytest`，同名帧会覆盖。测试采用脚本输入驱动游戏控制器，按每秒 50 步运行 850 帧，检查静止、四肢与躯干触水、潜入、深潜、上浮和跃水。连续帧采样为每秒 25 张。可在日志中检查 `[River] PASS` 及事件计数。

单独使用 `-flowCase river` 测试场景默认流场。把 `river` 换成 `still`、`with`、`against` 或 `cross` 可复测静水、顺流、逆流或横流。五组使用相同输入，延长潜泳并连续转向，省略跃水。每组的截图和 `motion.csv` 位于 `Library/RiverPlaytest/<组名>/`。比较第 225 到 300 帧的 Z 位移可查看 1.5 秒巡航的对地进度。CSV 的 `lines` 为四肢位掩码，FL、FR、HL、HR 分别占 1、2、4、8。`pawBendMM` 和 `webBendMM` 记录水流对左右两侧扫掠目标施加的较大偏移量，单位毫米。测试检查下潜前无水线、深潜期间四肢都出现过水线且水面无新增划水波，并区分均匀流和局部流速差对扫掠的作用。
