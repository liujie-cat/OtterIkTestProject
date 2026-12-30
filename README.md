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
| 双按 Q | 只收手中物品 |
| 轻按 Q，第二次按住 | 先收手中物品，再收胸前物品 |
| F1 / F2 / F3 | 停流停风 / 微风逆流 / 强风横流。已有尾波会继续衰减 |
| C / V / X | 暂停水流、反向、转 90° |

![双按 S 后直立](docs/playground/lookout.png)
![水下视野](docs/playground/dive.png)

## 靠岸与站立抓取

空手直立时按住 Q，用左键点选漂浮物。双爪够得着时，海獭原地转向、伸爪，等两只爪垫都接触到物品才抱回胸前，保持直立。够不到或物品在伸爪时漂远，海獭先恢复起身前的仰泳或俯泳，再沿曲线游过去抓。抓完保持该泳姿，不自动加速。手臂能否够到由当前肩膀位置、臂长、爪垫和物品半径一起决定。

点选岸边的实体岩石时，海獭会游向朝水的一面，起身靠近。只有双爪够得到、落爪时岩面还在原位，敲击才生效。对于低处的附着物，海獭优先仰泳侧停，让躯干带着前爪挥动。目标较高或侧停够不到时，海獭在游近途中对准目标，沿同一条线起身和伸爪。已经站着时会踩水转向。胸口对准且双爪够得到才会举石，敲完保留站姿。按 W 继续游泳。

[停靠逻辑](Assets/Script/OtterLocomotion/Controls/SurfacePickup.Dock.cs) 接受场景提供的临水法线 `FindLedge`、沿途空间检查 `HullClear`、最近岩面 `NearestLedge` 和脱落方向 `FallDirection`。方向均使用世界空间，距离使用世界单位。目标太高或没有安全通路时取消动作。独立测试水道使用简单几何，岩台生成和落水弧线在 BankLab 中。

下方测试命令的 `-case` 可切换到以下回放。

| 用例 | 检查 |
| --- | --- |
| `pickLookoutNear` | 站着伸爪，水平位移小于 2.5 厘米，一次接住 |
| `pickLookout` | 站姿点选远处球，恢复仰泳并保持到收爪后 |
| `pickLookoutProne`、`pickLookoutProneScoop` | 俯泳时双按 S，远处抓取分别走侧身和下潜弧线，抓完保持俯泳 |
| `pickScoop`、`pickFlank` | 普通拾取的双爪接触和头部最小间距 |
| `pickRock` | 持贝壳点击岩顶。路上有障碍物时不靠岸，移除后游近，在朝水的岩面敲一次并开壳 |
| `pickRockGone` | 落爪前撤掉岩石，贝壳保持完整，动作正常结束 |
| `pickPocket` | 检查手持与胸前取食全程的肘角连续性，咬合时的前臂扭转、腕部轮廓修正、掌垫接触和眯眼，吞咽后姿势恢复，物品保持隐藏 |
| `pickMealDive`、`pickMealHold` | 吃到一半轻按或按住空格，咽下后下潜，确认只消耗一次且松开停止下沉 |
| `pickCargoChain`、`pickCargoFull` | 连续收纳顺序和最后一格的分配 |
| `pickCargoSwap`、`pickCargoSwapM`、`pickCargoSwapSwim` | 静止及仰泳时换物。检查两件物品先并排、双爪接触原物后提起、新物滑到空位，最后能分别收好 |
| `pickCargoConsent`、`pickCargoFlip`、`pickCargoHand` | 确认超时、不同按键、长按、翻身和手持物保留 |
| `pickCargoLookGrip`、`pickCargoLookLift`、`pickCargoLookChest`、`pickCargoLookBoth` | 直接抓住石头、按 M 拿起石头、石头放在胸前、手中另拿着贝壳时分别起身。检查两只爪垫与手持物的距离，只有胸前物品需要确认掉落 |
| `pickCargoLook`、`pickCargoKeep` | 吃饭时确认起身，或留下石头再用 M 和双按 Q 收好 |
| `pickCargoFlank`、`pickCargoScoop` | 两条同样回到仰泳的拾取曲线，只有中途翻过来的路线会提醒 |
| `pickThrowWall` | 分别加 `-flank` 和 `-scoop`，检查首次撞击与预览一致，回弹不穿过口鼻 |
| `pickCruise`、`pickPort`、`pickSprint` | 俯泳中从右侧、左侧接近，或在海豚泳时拾取。附加 `-scoop` 或 `-flank` 可分别复测两种路线 |

## 口袋与敲击

屏幕底部的三格物品栏始终显示编号，放入物品后显示图标和名称。刚收进去的格子会亮半秒。仰泳时，空手按 M 拿起胸前物品，再双按 Q 收纳。可以在拿起动作期间双按 Q，等双爪接稳后才会收进口袋。空手双按 Q 会让胸前物品留在原位。按住 Q 进入瞄准或点击鼠标会取消连按计数。

水道里的彩球代表同一套可携带物品。灰蓝色是石头，粉色是贝壳，红色是甲壳类，奶油色是肉，褐色是树枝。用它们可以在简单几何场景中复查动作。打开场景后需要重置样品时重新进入 Play。

| 输入 | 效果 |
| --- | --- |
| Q + 左键 | 站着能直接够到时原地抓，其余情况游近拾取。手里有东西时，按住 Q 等瞄准线出现，再点左键投出 |
| 连续轻按两次 Q | 手中物品收进第一个空格。三格满时保留原物 |
| 轻按 Q，第二次按住约 0.35 秒 | 第二次按下时先收手里的，按够时间后双爪再拿起胸前的收好。空手时直接收胸前物品 |
| 仰泳时按 1、2、3 | 取出对应格的物品。按住 Shift 再选格子放在胸前 |
| M | 空手时拿起胸前物品。手里有东西时放到胸前，胸前已有物品就交换两件物品 |
| 左键 | 手持石头点贝壳、蟹或龙虾。也可以拿着甲壳敲胸前的石头或近水硬物。超过手臂范围时先沿弧线靠近 |
| G | 捧起手中或胸前的肉，低头分两口吃完。中途请求换姿态会加快咀嚼，咽下后再执行已确认的动作 |

仰泳时按一次 M 即可交换手里和胸前的物品。双爪先把新物放在旧物旁边，再捧起旧物。空位让出来后，新物顺着胸腹滑过去。空手时按 Shift + 数字键可以从口袋取出新物来换，旧物留在爪里。手和胸前都已有物品时，先腾出双爪才能从口袋取第三件。

胸前物品随胸骨移动，切换泳姿时不会自动收纳。整段动作中只要有翻落风险，海獭就会先低头看一眼，物品闪一下并响一声。约 1.2 秒内重复同一操作才执行。双按 S 算一次起身，长按 W 算一次。放弃确认时，胸前物品留在原处。确认后物品随身体倾斜滑入水中，手里那件仍然拿稳。详见[海獭收纳与掉落确认](docs/design/pocket-and-posture.md)。重载场景会重置物品。

### 接入与验证

给 `SurfacePickup` 设置 `spawnKinds`，或运行时用 `Describe` 标记物品和岩石上的附着状态。物品始终使用原来的索引，`Changed` 通知宿主换模型，`Consumed` 通知宿主回收。普通场景使用碰撞体，程序化河岸可提供 `FindHardSurface`。自定义输入源可实现 `IPocketInput`。贴岩贝壳先脱落，下一次有效冲击再开壳。龙虾使用虾肉类型。

在 Unity 2022.3.62f3 中运行下面的 Play Mode 回放，检查单按、双按、长按瞄准和点击的区分，以及装满三格后收纳第四件、手胸互换、敲击、进食和翻身。测试会自行退出。

```powershell
& "C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe" -batchmode -projectPath $PWD.Path -executeMethod OtterLocomotion.Playground.RiverPlaytest.Run -pickup -case pickPocket -logFile Pocket.log
```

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
