# 海獭与河面交互

在 Unity 2022.3.62f3 打开 `Assets/Scenes/CrestPlayground.unity`，按 Play。河面、河床、岸石和水生植物在运行时生成。场景使用已有的 SeaOtter 预制体实例，关闭了测试网格、脚蹼轨迹和浮球。原版 OtterDemo 和 WebGL 入口保持原样。

## 试玩

- 点一下 Game 视图，按 W 逐档进入仰泳、俯泳。用鼠标改变方向，在俯泳时做一次左右反打，观察两侧前爪和水波。
- 按空格下潜，再按一次上浮。潜水中口鼻有气泡上升，水面原有的波纹继续扩散直至消退。
- 巡航时按住 W 加速，进入海豚泳后按 E 跃水。尽量在河心留出起跳和落水的距离，贴着岸壁时动作规划器可能拒绝起跳。
- 水面按 S 减档。停下观察水面是否逐渐安静。河段长 36 米，两端有边界，接近端点时用鼠标回转。

## 调整挂点和效果

选中场景中的 SeaOtter，查看 **Otter Water Contacts**。开启 Gizmos，选中海獭时可查看青色标记。Hierarchy 搜索 `Water |` 可以单独移动挂点。FL、FR、HL、HR 对应左前爪、右前爪、左脚蹼、右脚蹼，初始位置取自蒙皮受骨骼影响的区域中心。Bow 位于胸椎，Tail 位于尾梢，Muzzle 位于口鼻。它们都是场景实例上的子物体。

| Inspector | 调节内容 |
| --- | --- |
| SeaOtter → Wake / Paddle | 胸前推水与肢体、尾巴的波纹强度 |
| SeaOtter → Spray / Bubbles | 飞沫、浮沫与口鼻、入水气泡的量 |
| Crest ∣ Surface → Wind Speed / Wind Direction / Current | 背景波谱、风向和沿河漂移速度 |
| Main Camera → River View → Framing | 视距。靠近前岸或潜水时相机自动增加俯角 |

挂点在 IK 和身体曲线解算后采样。用相对胸口的速度区分划水与随身体平移，结合接近水面的程度和穿越水线的速度发出扰动。水面的 32 个扰动槽保存世界位置和发力方向，转向后旧波继续沿原方向传播。512 个粒子共用一个网格，飞沫落回水面后成为浮沫，气泡到达水面时消失。

## Crest 与模拟边界

沿用 OtterEnv 河流示例对 [Wave Harmonic 开源 Crest](https://github.com/wave-harmonic/crest/tree/03cad6837584918bfcc9c8cb54b8888b987178cc/crest/Assets/Crest/Crest) 的适配。波谱、Gerstner 波内核和 MIT 许可证在 `Assets/CrestPlayground/Crest/`。项目内已包含需要的代码，无需安装完整 OceanRenderer 或其他水体包。

Crest 波和局部扰动共同改变 URP 水面的网格高度和着色。挂点读取背景波高度，忽略自身尾波，避免重复触发。浮力、导航和 IK 仍采用 Water 的平均水位。水流影响水纹和粒子，暂不向身体施加额外水动力。岸壁使用简化碰撞体，岸石和植物仅作布景。

## 批处理复测

用 Unity 编辑器运行以下参数。保留图形设备，测试进入 Play Mode 后自行退出。

```text
-batchmode -projectPath <项目路径> -executeMethod OtterLocomotion.Playground.RiverPlaytest.Run -logFile <日志路径>
```

加 `-nearBank` 先贴近前岸潜游再返回河心。加 `-riverFrames` 输出连续帧，默认每秒一张。输出到 `Library/RiverPlaytest`，同名帧会覆盖。测试采用脚本输入驱动游戏控制器，按每秒 50 步运行 850 帧，检查静止、四肢与躯干触水、潜入、深潜、上浮和跃水。连续帧采样为每秒 25 张。可在日志中检查 `[River] PASS` 及事件计数。
