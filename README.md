# OtterIK · 海獭动作测试水道

在 Unity 2022.3.62f3 打开 [CrestPlayground](Assets/Scenes/CrestPlayground.unity)，进入 Play。白线相隔 1 米，橙线相隔 5 米。用水底网格观察漂移和潜水方向，用球体测试抓取和投掷。下图均来自 Windows 播放器。

![海豚跳落水前](docs/playground/jump.png)

| 操作 | 观察点 |
| --- | --- |
| 按一次 W，再按一次，随后长按 | 从静止进入仰泳、俯泳和海豚泳 |
| 水面海豚泳中保持 W，轻按一次 E，腾空后松开 W | 落水后恢复普通游泳，留够前方净空 |
| 在俯泳或海豚泳中连按两次 S | 镜头随胸部抬起拉远到 1.42 倍。按 W 恢复游泳和原视野 |
| 空格潜水，再按一次上浮 | 看水下网格和气泡。水面目标继续漂流 |
| Q 和鼠标左键 | 选择球、抓取，再按住 Q 瞄准并点击投出 |
| F1 / F2 / F3 | 停流停风 / 微风逆流 / 强风横流。已有尾波会继续衰减 |
| C / V / X | 暂停水流、反向、转 90° |

![双按 S 后直立](docs/playground/lookout.png)
![水下视野](docs/playground/dive.png)

## 两个工程的分工

| 职责 | 实现 |
| --- | --- |
| 路径、游程、跳跃和直立 | [OtterControls](Assets/Script/OtterLocomotion/Controls/OtterControls.cs) 和 [PathRider](Assets/Script/OtterLocomotion/Visual/PathRider.cs) |
| 多点水流和浮力 | [HullMotion](Assets/Script/OtterLocomotion/Water/HullMotion.cs) 在首、中、尾取样。平移随平均流速，转向参考首尾横流差。背景波影响整体升沉，完整波面用于触水反馈 |
| 头颈、抓取和投掷 | [NeckLook](Assets/Script/OtterLocomotion/Visual/NeckLook.cs)、[NeckHandoff](Assets/Script/OtterLocomotion/Visual/NeckHandoff.cs) 和 [SurfacePickup](Assets/Script/OtterLocomotion/Controls/SurfacePickup.cs) |
| 测试水道 | [Crest 5 适配器](Assets/CrestPlayground/Engine/Crest5/CrestBasin.cs) 提供 FFT、动态波、泡沫和七个交互点。[CrestRiver](Assets/CrestPlayground/CrestRiver.cs) 指定测试水流，便于重复改变流向和剪切 |
| 绘本场景 | [BankLab](https://github.com/liujie-cat/OtterBankLab/tree/style/shared-current) 提供地形、物品外观、局部水流、镜头和视觉裁切 |

本地验证使用授权的 Crest 5.11.2。日志中的 `BASIN Crest 5 FFT` 和 `BASIN wave field` 分别确认交互点和波场回读。每帧两批 17×17 异步查询，复用数组。未安装商业插件时使用解析波预览，控制器依然可以独立开发。仓库不含商业插件。

## 回归测试

用 **Otter → Build Crest Playground** 构建 Windows 播放器。启动 `Builds/CurrentLab/CurrentLab.exe` 时附加 `-batchmode -transition jump -screen-width 1280 -screen-height 720 -logFile <日志绝对路径>`。将 jump 依次换成 prone、dolphin、dive，覆盖普通俯泳转直立、海豚泳转直立和潜水上浮。附加 `-stills` 可在日志旁保存 PNG。

[TransitionCheck](Assets/Script/OtterLocomotion/Testing/TransitionCheck.cs) 使用 60 Hz 的模拟时间，保留物理、输入状态机与 IK。两个工程共用按键时序与转向响应，起跳前按出生点的横向偏移朝开阔水道瞄准。CSV 每行记录胸骨和头部转角、深度、路径切线和累计游程。起跳必须实际离水、落水并回到俯泳。测试中的峰值门槛只用于判定回归。

`jump` 模式只在第 266 帧按一次 E。用 `-jumpAt 315` 等参数改变按键时机，检查 `LAUNCH` 中只有一次事件以及 `TRANSITION` 中的离水、落水、恢复。`prone` 或 `dolphin` 加 `-returnSwim` 会在完全直立后再按 W，检查镜头从原始宽度放大到 1.42 倍再回到原值。`-filmFrames` 可保存每秒 30 张连续画面。

规划未来回游终点时使用与轨迹一致的平均水位，仍逐段检查水域边界、河床和碰撞体。实际结束时用实时水面确认入水。如果波谷尚未过去，求解器会寻找可安全入水的延续曲线。`PathRider.JumpPending` 和 `LastJumpBlockedAt` 可供场景区分等待划水与净空不足。

恢复期间持续消费游程，避免把已走过的路径再写一次。转直立时由直立动作接管上一帧脊柱基姿。贴岸时水平行程接近零，沿用已测切线。
