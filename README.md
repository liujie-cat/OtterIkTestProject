# OtterIK · 海獭动作测试水道

[游泳与视野](#游泳与视野) · [口袋与敲击](#口袋与敲击) · [风与水流](#风与水流) · [水道试玩](#水道试玩) · [靠岸与站立抓取](#靠岸与站立抓取) · [接入与验证](#接入与验证)

用 Unity **2022.3.62f3** 打开 [CrestPlayground](Assets/Scenes/CrestPlayground.unity)，按 Play，点击 Game 视图。没有安装 Crest 5 时可以用解析波预览。水道长 36 米，白线间隔 1 米，橙线间隔 5 米。沿着网格游，能看清海獭转弯时身体走过的弧线。

**第一次试玩**可以先按 `F1` 停风停流，空手按住 `Q` 点击灰蓝球。抓稳后松开 `Q`，仰漂时按 `M` 把石头放在胸前。再双按 `S`，试试[掉落提示](#胸前物品闪光时)。

## 游泳与视野

| 想做什么 | 键鼠操作 | 看到什么 |
| --- | --- | --- |
| 起游、转向 | 鼠标指向要去的水域，轻按一次 `W` | 从仰漂开始仰泳。把指针移到海獭身上会暂停方向引导 |
| 俯泳、海豚泳 | 再轻按一次 `W` 进入巡游。松开后，重新按住 `W` | 先加速，再出现起伏的海豚泳。起步时一直按住只会仰泳 |
| 海豚跳 | 水面海豚泳中保持 `W`，轻按一次 `E`，腾空后松开 `W` | 落水后恢复普通游泳。过早按 `E` 不会排队，前方还要留够落水空间 |
| 翻身 | 水面巡游时按 `F` | 在仰、俯两种姿态间翻转。静止、加速、跃水和水下都不能直接翻身 |
| 减速、刹停 | 轻按 `S` 降一档，按住约 0.30 秒刹停 | 单按要等双按窗口结束。海豚泳中轻按会翻回仰泳。潜水、上浮和跃水期间 `S` 无效 |
| 直立瞭望 | 水面快速按两次 `S`，两次按下间隔不超过 0.26 秒 | 镜头拉远，移动鼠标环顾。按 `W` 接仰泳，按 `S` 回到漂浮 |
| 下潜、上浮 | 轻按空格下潜，按住继续下沉，松开保持深度。再轻按上浮 | 水下自动巡游，按住 `W` 加速。贴墙时将鼠标移向沿岸或远离岩壁的方向 |

## 口袋与敲击

| 想做什么 | 键鼠操作 | 条件与结果 |
| --- | --- | --- |
| 拾取 | 在水面空手按住 `Q`，左键点高亮物品后松开 `Q` | 目标没亮时游近些或换个角度。直立时能伸爪就原地拿，够不到则恢复起身前的泳姿游过去，抓完保持该泳姿 |
| 投掷 | 抓稳后重新按住 `Q`，等弹道出现，左键投出 | 松开 `Q` 可取消瞄准。俯泳时会翻回仰泳，直立时可直接投掷。也可带着物品海豚跳，在空中瞄准投出 |
| 敲击 | 手持物品，松开 `Q`，左键点可敲的目标 | 例如石头敲贝壳，或用贝壳敲胸前的石头。够不到会尝试游近，超出交互范围或路线受阻时先换位置 |
| 进食 | 水面按 `G` | 分两口吃手中的肉。吃胸前的肉要先腾空双爪。中途请求换姿态会加快咀嚼，咽下后执行已确认的动作 |
| 只收手中物品 | 连续轻按两次 `Q` | 放进第一个空格。空手时胸前物品留在原处。两次之间不要点击鼠标 |
| 连胸前一起收 | 轻按一次 `Q`，第二次按住约 0.35 秒 | 手里的先收，再拿起胸前的收好。只有一格空位时手里的优先。空手时也可以单收胸前物品 |
| 手与胸前互换 | 仰漂或仰泳时按 `M` | 只有一件时在两处转移。两处都有时，先把两件并排，再捧起原来胸前的那件 |
| 取到手里 | 仰漂或仰泳时按 `1`、`2`、`3` | 按键盘上排数字选格，需要双爪空着 |
| 取到胸前 | 仰漂或仰泳时按 `Shift` + 数字键 | 胸前有物品时，空着的双爪会接住原物。两处都占用时先腾出双爪 |

口袋共三格，每格一件，满袋时保留原物，重载场景后重置。取物和换物要等翻身结束、肚皮朝上。想把胸前的东西单独收好，也可以空手按 `M` 拿起，再轻按两次 `Q`。

### 胸前物品闪光时

海獭会检查整段动作，哪怕最后回到仰泳，中途翻身也可能让物品滑落。遇到这种情况，海獭会低头，胸前物品闪光并响一声。手中那件仍会握紧。

- **想保留**就先收好，或等提示过期。换姿态不会自动把物品收进口袋。
- **允许掉落**就在约 1.2 秒内重复同一操作。例如双按 `S` 算一次瞭望请求，听到提示后再双按 `S` 才会起身。一直按住 `W` 也只算一次。用 `W` 切到俯泳、按 `F` 翻身、按空格下潜，或选择中途要翻身的拾取或敲击路线，都可能触发提醒。

屏幕底部的物品栏会显示格号、图标和名称，新收纳的格子亮半秒。这里用**键盘上排数字**取物，点击格子取物是 [BankLab 河道](https://github.com/liujie-cat/OtterBankLab/tree/main) 的操作。详见[收纳与姿态设计](docs/design/pocket-and-posture.md)。

## 风与水流

这些按键用于 [CrestPlayground 的测试水流](Assets/CrestPlayground/CrestRiver.cs)。在 BankLab 中，`F1`、`F2`、`F3`、`C`、`V` 和 `X` 都有其他用途。

| 按键 | 水道变化 | 可以观察什么 |
| --- | --- | --- |
| `F1` | 停风、停流 | 旧尾波逐渐衰减，方便看双爪和浮球接触的时机 |
| `F2` | 微风逆流，沿水道流动 | 保持朝向，按 `V` 对比顺流和逆流经过一格的时间 |
| `F3` | 较强的风和横流 | 对照白线，观察海獭和球一起侧漂，再试着接住漂远的球 |
| `C` | 暂停或恢复水流 | 风浪继续，适合单独看波面升沉 |
| `V` / `X` | 流向反转 / 旋转 90° | 切换时保持鼠标方向，比较身体朝向与实际路线 |

## 水道试玩

六颗彩球是可拾取的测试物品。**灰蓝**代表石头，**粉色**代表贝壳，两颗**红色**分别代表蟹和龙虾，**奶油色**代表鱼肉，**褐色**代表树枝。重新进入 Play 可恢复全部样品。树枝能敲落岩台上的附着贝壳，水道里的粉球开局就漂在水面。

1. **胸前开壳**。仰漂时把灰蓝球放在胸前，向粉球靠近，按住 `Q`，等它高亮后点击。如果拾取路线触发掉落提示，先取消，换个角度再试。接稳后松开 `Q`，左键点胸前的石头，手里的贝壳会变成肉。按 `G` 进食。也可在进食时按空格，看吞咽与下潜如何衔接。
2. **近抓与远抓**。游到彩球附近双按 `S`，等镜头拉远，再按住 `Q` 选球。先试爪边的球，再试范围内较远的一颗。可在两次之间轻按两次 `Q` 收好第一颗。对照水底白线看海獭有没有移动。
3. **靠墙投掷**。抓稳后重新按住 `Q`，虚线末端的金圈标出落水点，红圈标出会先碰到的实体障碍。沿墙移动鼠标再投出，观察碰撞、回弹和涟漪。岸边的装饰石没有碰撞体。
4. **沿墙潜游**。按空格下潜，斜着靠近边墙，让身体顺墙滑动。指向水道中央再上浮。留意口鼻气泡、两侧蹼迹和水面上仍在漂动的球。

| 水面海豚跳 | 直立瞭望 | 潜入水道 |
| --- | --- | --- |
| ![海豚跳落水前](docs/playground/jump.png) | ![双按 S 后直立](docs/playground/lookout.png) | ![水下网格与气泡](docs/playground/dive.png) |

## 靠岸与站立抓取

空手直立时按住 Q，用左键点选漂浮物。双爪够得着时，海獭原地转向、伸爪，等两只爪垫都接触到物品才抱回胸前，保持直立。够不到或物品在伸爪时漂远，海獭先恢复起身前的仰泳或俯泳，再沿曲线游过去抓。抓完保持该泳姿，不自动加速。手臂能否够到由当前肩膀位置、臂长、爪垫和物品半径一起决定。

在接入实体岩台的场景中，手持贝壳点选岸边的岩石时，海獭会游向朝水的一面，起身靠近。只有双爪够得到、落爪时岩面还在原位，敲击才生效。对于低处的附着物，海獭优先仰泳侧停，让躯干带着前爪挥动。目标较高或侧停够不到时，海獭在游近途中对准目标，沿同一条线起身和伸爪。已经站着时会踩水转向。胸口对准且双爪够得到才会举石，敲完保留站姿。按 W 继续游泳。

[停靠逻辑](Assets/Script/OtterLocomotion/Controls/SurfacePickup.Dock.cs) 接受场景提供的临水法线 `FindLedge`、沿途空间检查 `HullClear`、最近岩面 `NearestLedge` 和脱落方向 `FallDirection`。方向均使用世界空间，距离使用世界单位。目标太高或没有安全通路时取消动作。独立测试水道使用简单几何，岩台生成和落水弧线在 BankLab 中。

[下方测试命令](#接入与验证)的 `-case` 可切换到以下回放。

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

## 接入与验证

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
| 绘本场景 | [BankLab](https://github.com/liujie-cat/OtterBankLab/tree/main) 提供地形、物品外观、局部水流、镜头和视觉裁切 |

本地验证使用授权的 Crest 5.11.2。日志中的 `BASIN Crest 5 FFT` 和 `BASIN wave field` 分别确认交互点和波场回读。每帧两批 17×17 异步查询，复用数组。未安装商业插件时使用解析波预览，控制器依然可以独立开发。仓库不含商业插件。

## 回归测试

[海獭运动训练场](Tools/MotionCoach/README.md) 在 Crest Playground 播放器里组合输入、水流和障碍物，自动标记突跳、回摆、卡岸及未完成的动作。支持按种子生成、单例回放、录帧和离线复查。用 `python -B Tools/MotionCoach/coach.py --out "$env:LOCALAPPDATA\OtterIk\CoachTrial"` 跑固定回归，每次选一个空目录。

用 **Otter → Build Crest Playground** 构建 Windows 播放器。启动 `Builds/CurrentLab/CurrentLab.exe` 时附加 `-batchmode -transition jump -screen-width 1280 -screen-height 720 -logFile <日志绝对路径>`。将 jump 依次换成 prone、dolphin、dive，覆盖普通俯泳转直立、海豚泳转直立和潜水上浮。附加 `-stills` 可在日志旁保存 PNG。

[TransitionCheck](Assets/Script/OtterLocomotion/Testing/TransitionCheck.cs) 使用 60 Hz 的模拟时间，保留物理、输入状态机与 IK。两个工程共用按键时序与转向响应，起跳前按出生点的横向偏移朝开阔水道瞄准。CSV 每行记录胸骨和头部转角、深度、路径切线和累计游程。起跳必须实际离水、落水并回到俯泳。测试中的峰值门槛只用于判定回归。

`jump` 模式只在第 266 帧按一次 E。用 `-jumpAt 315` 等参数改变按键时机，检查 `LAUNCH` 中只有一次事件以及 `TRANSITION` 中的离水、落水、恢复。`prone` 或 `dolphin` 加 `-returnSwim` 会在完全直立后再按 W，检查镜头从原始宽度放大到 1.42 倍再回到原值。`-filmFrames` 可保存每秒 30 张连续画面。

规划未来回游终点时使用与轨迹一致的平均水位，仍逐段检查水域边界、河床和碰撞体。实际结束时用实时水面确认入水。如果波谷尚未过去，求解器会寻找可安全入水的延续曲线。`PathRider.JumpPending` 和 `LastJumpBlockedAt` 可供场景区分等待划水与净空不足。

恢复期间持续消费游程，避免把已走过的路径再写一次。转直立时由直立动作接管上一帧脊柱基姿。贴岸时水平行程接近零，沿用已测切线。
