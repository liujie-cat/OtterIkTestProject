# 海獭口鼻与后肢 · Shoal

## 先看对照

- [口鼻和后肢](Anatomy.png)与[动作回放](otters.mp4)均为上排 Tide、下排 Shoal。视频按相同测试帧编号排列，两个版本的划水相位可能略有差别。12 fps，全长约 20.6 秒，依次为静漂、翻身转仰泳、水面划行。
- [新版骨骼投影](Shoal_bones.png)与[旧版](Tide_bones.png)从站姿文件读取关节坐标。后腿的三个金点从上往下是髋、膝、踝，白点沿脚蹼延伸。连线是控制骨架的侧投影。
- [Luma](Luma_views.png)和[Coast](Coast_views.png)的水上和水下图由 Blender 回放 Unity 主角的实际骨骼与形态键生成，水面与灯光为展示搭景。四足图使用本目录的独立站姿模型。游戏沿用游泳绑定。
- [主角源文件](../sea_otter.blend)有 6,666 个三角面，胡须画在贴图上。[参考版](../sea_otter_reference.blend)有 5,406 个三角面，保留几何胡须。上一版游泳资产保存在 [before_shoal](../before_shoal/)。

## 造型与骨骼

鼻翼下接左右两块前凸的胡须垫，边缘回卷进入口缝。下唇与下巴向后错开，口缝由网格形成。保留旧版眼窝、耳根、前掌搭胸和白色胸腹。

参考 [Stoskopf 等的海獭骨骼 CT 研究](https://emc.ncsu.edu/wp-content/uploads/sites/309/2018/09/Stoskopf_et_al-1990-sea-otter-volumetric-Veterinary_Radiology.pdf#page=2) 和 [海獭后肢比较解剖研究](https://scholars.cityu.edu.hk/ws/portalfiles/portal/108107701/36588600.pdf#page=2)，取较短股骨、大腿外展和宽蹼的运动特征。下表为角色适配值，单位为模型毫米。坐标系为 Blender 世界空间，前方为负 Y，列出左腿，另一侧沿 X 镜像。

| 绑定 | 髋 | 膝 | 踝 |
| --- | --- | --- | --- |
| Tide 游泳 | 37.5, 85.8, 141.4 | 57, 95, 97 | 62, 130, 76 |
| Shoal 游泳 | 40, 88, 144 | 61, 89, 105 | 65, 130, 77 |
| Shoal 站姿 | 55, 92, 144 | 79, 52, 97 | 86, 94, 32 |

游泳模型中髋到膝和膝到踝的长度比从约 1.20 调到 0.89。厚实的大腿上段由骨盆和腿骨共同带动，骨盆影响逐步减弱，末端仍由脚蹼骨骼控制。膝后让出折弯空间，尾根提前收窄。保留原有 IK 骨名、控制器和姿态切换曲线。

## 检查结果

Unity 2022.3.62f3 主角 Play Mode 录制前缀为 Shoal9。Idle、DolphinBack、SurfaceStroke、InterruptedSurface、PawSweeps、ForeRest、SubmergedHandoff、FloatBall、CruiseFlip 均通过。头部切换冲量峰值 6.9°，水面划行的尾腿碰撞体最大重叠 7.5 mm。

另用 Blender 回放 Luma 的线性蒙皮，每 5 帧记录一次。静漂稳定段 86/86、仰泳末段 16/16 未检出非相邻三角面相交。水面划行第 185 帧起，检查大腿近端网格自身及其与腹侧的相交，旧版 44/76 帧通过，新版 76/76 帧通过。此局部检查不覆盖其他部位。

完整水面划行全身无相交采样从 43/112 增至 71/112。第 125 帧仍有脚蹼与尾部相交，DolphinBack 第 225 帧仍有前爪与头颈相交。碰撞体测试和逐三角面检查的范围不同。Coast 共用骨架和姿势，未独立运行九项回归。

## 复现

在工程根目录使用 Blender 5.2。重新生成资产会覆盖当前导出。以下以主角为例，去掉 `--cute` 可构建 Coast。站姿使用 `--land` 替换 `--publish`。回放需要本机 Library/OtterSkinReview 下的 Unity 录制。

```
blender -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/faceted_otter.py -- --shore --audit --cute --publish
blender -b ArtSource/SeaOtter/sea_otter.blend -P Tools/Blender/skin_contacts.py -- Shoal9Idle Shoal9DolphinBack Shoal9SurfaceStroke
blender -b --factory-startup -P Tools/Blender/shore_review.py -- Shoal9
blender -b --factory-startup -P Tools/Blender/shore_review.py -- Shoal9 --study
blender -b --factory-startup -P Tools/Blender/compare_otters.py -- TideFinal Shoal9 --shoal --movie
```

