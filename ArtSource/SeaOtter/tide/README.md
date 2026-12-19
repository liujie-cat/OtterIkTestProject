# 海獭模型与姿态检查 · Tide

优先看 [Luma 四视图](Luma_views.png) 和 [Coast 四视图](Coast_views.png)。[对比视频](otters.mp4) 上排是上一版，下排是这次的模型与动作。两次录制使用相同的测试输入和帧号。模型的脚蹼会影响推进力，翻身的时刻会有差异。

## 对照依据

- [NOAA 仰漂实拍](https://oceanservice.noaa.gov/facts/otter.jpg) 用于对照肩、肘、腕和前爪落点。把肘部留在胸廓两侧，掌心朝向胸口，手腕随呼吸小幅起伏。
- [Georgia Aquarium 海獭资料](https://www.georgiaaquarium.org/animal/southern-sea-otter/) 和[加拿大物种评估报告](https://wildlife-species.canada.ca/species-risk-registry/virtual_sara/files/cosewic/sr_loutre_mer_sea_otter_0907_e.pdf#page=11) 用于核对短前肢、宽大后蹼、较长的外趾和扁尾。灰白头颈、腹斑和多边形色块沿用美术参考。

## 资产和姿态

| 版本 | 游泳模型 | 三角面 | 独立站姿研究 |
| --- | --- | ---: | --- |
| Luma | [主模型](../sea_otter.blend) | 6,594 | [四足着地](Luma_land.blend) |
| Coast | [参考版](../sea_otter_reference.blend) | 5,334 | [四足着地](Coast_land.blend) |

Unity 使用原来的两个预制体和 FBX 路径。上一版的模型与贴图在 [before_tide](../before_tide/)。站姿使用独立的落掌绑定，游戏中的游泳骨架保留了原有层级。两个模型每个顶点最多四个骨骼权重。

前肢使用左右独立的 ChestFoldL、ChestFoldR。将肩胛、屈肘方向、腕落点和掌面方向一起过渡，IK 解算后再按收臂程度施加形态键。形态键使用胸部坐标里的弯臂截面，经混合蒙皮矩阵的逆变换写回绑定空间。标定矩阵在 Tools/Blender/chest_fold.json 中。修改前臂绑定时需要一起复核掌面朝向和矩阵。

两版预制体调整了 backKick 的回收、伸展、外展和屈膝方向。脚蹼末端设计宽度从 72 mm 增至 90 mm。WebThrust 根据网格测算面积，areaScale 从 1.75 调到 1.12，以免宽蹼同时放大静漂扰动和巡航推力。原来的姿态切换曲线和测试阈值保持不变。

## 验证

[Unity 仰漂](Unity_raft.png) 和 [Unity 仰泳](Unity_backstroke.png) 是主角预制体的独立相机画面。水景是 Blender 用 Unity 的骨骼矩阵和形态键权重重新渲染的，水面与光照用于展示。Coast 使用同组运动数据。运动测试与下表的网格统计针对 Luma。

| 检查区间 | 每 5 帧采样 | 无自交样本 | 两侧爪垫最近采样点与胸口距离的中位数 |
| --- | ---: | ---: | ---: |
| Idle 第 75 到 500 帧 | 86 | 86 | 1.60 mm |
| DolphinBack 第 370 到 445 帧 | 16 | 16 | 1.58 mm |

距离按爪垫和指端截面的顶点到胸部三角面计算。自交检查排除共享顶点的三角面。统计只覆盖上表中的稳定区间，接触距离为近似值。动作切换仍需检查，尤其是 DolphinBack 第 225 帧前爪与脸、Idle 第 555 帧起身时的头颈和腿尾，以及 SurfaceStroke 第 125 帧的脚蹼和尾根。相交面数量无法直接反映画面里穿插的面积。

Unity 2022.3.62f3 的 Idle、DolphinBack、SurfaceStroke、InterruptedSurface、PawSweeps、ForeRest、SubmergedHandoff、FloatBall、CruiseFlip 均通过。仰泳转换最低速度为每秒 0.77 个身长，静漂水平位移峰值为 0.0092 个身长。

## 复查方法

从 Unity 项目根目录运行，Blender 版本为 5.2。下列命令使用本机 Library/OtterSkinReview 中的录制。清空 Library 后可用 Unity 批处理的 -otterPoseDir TideFinalIdle 等同名参数重新录制。旧版视频对照还需保留 CoveFinalIdle 和 CoveBeforeDolphinBack。

```powershell
blender -b ArtSource/SeaOtter/sea_otter.blend -P Tools/Blender/skin_contacts.py -- TideFinalIdle TideFinalDolphinBack TideFinalSurfaceStroke
blender -b --factory-startup -P Tools/Blender/shore_review.py -- TideFinal
blender -b --factory-startup -P Tools/Blender/compare_otters.py -- CoveFinal TideFinal --tide --movie
```
