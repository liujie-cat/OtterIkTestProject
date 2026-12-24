# 海獭模型对照

## 新体型与面部细节

当前 Unity 主角使用 [Luma](../sea_otter.blend)，[Coast](../sea_otter_reference.blend) 保留立体长须。两版都重搭了肩、胯、手腕和后蹼。[四视角预览、站姿源文件和复现说明](../shore/README.md)。

## 上一版低多边形圆脸

[历史 FBX](../before_shore/sea_otter.fbx) 对应的 [Blender 源文件](../before_shore/sea_otter.blend) 有 5,102 个三角面和 40 根骨骼。头部、眼窝和耳廓共用连续的网格。上眼缘在眉骨下方，颊面遮住眼睛下缘和耳廓的前下部。移除了毛束和毛纹，眼中高光、嘴线和短须保留在同一张 2048 × 1024 贴图中。

[新头像](../planes/portrait.png) · [同角度灰模](../planes/clay.png) · [Unity 仰漂](../planes/Unity.png) · [动态对照](../planes/otters.mp4)

[表情](../planes/expression.png) · [侧面](../planes/profile.png) · [全身](../planes/drift.png) · [划水](../planes/paddle.png)

静态对照图左边为上一版，右边为新版。视频先单独展示新版头部，再用同一组 Unity 仰漂骨骼记录对照两个模型。侧面图在 Blender 单独摆姿。灰模关闭了整个颜色贴图，所以高光、嘴线和短须都不显示。

静态网格通过封闭性、自相交、权重和 UV 检查。与上一版的骨骼绑定矩阵、躯干和四肢权重一致。Unity 已通过 FloatingIdle、PawSweeps 和 ForeRest。保留本机 PlanesIdle 和 PlanesPawSweeps 记录时，可以运行以下命令重建对照，末尾加 `--movie` 输出视频。

```powershell
blender -b --factory-startup -P Tools/Blender/compare_otters.py -- Planes Planes --planes
```

## 上一版绒毛模型

[绒毛版源文件](../before_planes/sea_otter.blend)共 6,870 个三角面，40 根骨骼。耳廓接入头部网格，颊毛从前下方覆盖耳根，毛色、眼睛反光、嘴线和胡须共用一张 2048 × 1024 贴图。短毛随头部蒙皮运动。

[耳朵和脸颊对比](../tufts/expression.png) · [转头视频](../tufts/otters.mp4) · [侧面](../tufts/profile.png) · [Unity 仰漂截图](../tufts/Unity.png)

本组画面左侧为柔化圆脸版，右侧为绒毛版。两边共用 Unity 测试记录的骨骼矩阵，侧面图单独摆姿。绒毛版通过 Floating Idle、PawSweeps 和 ForeRest 测试。保留 TuftIdle 和 TuftPawSweeps 记录时，可以在工程根目录重新渲染对照图，末尾加 `--movie` 可生成视频。

```powershell
blender -b --factory-startup -P Tools/Blender/compare_otters.py -- Tuft Tuft --tufts
```

## 柔化圆脸版

[柔化圆脸版](../before_tufts/sea_otter.blend) 共 4,146 个三角面。该版在原有眼窝中增加弧形眼面，耳缘和鼻头改为圆弧。高光、嘴线和胡须画入同一张贴图。骨架和动作控制沿用上一版。

[同姿势表情对照](../soft/expression.png) · [仰漂全身](../soft/drift.png) · [Unity 截图](../soft/Unity.png) · [动态对照](../soft/otters.mp4)

本节的对照图和视频左侧为初版圆脸，右侧为柔化圆脸版，使用相同的 Unity 骨骼记录在 Blender 渲染。视频每隔 5 帧采样一次，按 12 fps 回放。柔化圆脸版通过 Floating Idle、PawSweeps、ForeRest 测试。可在本机保留 SoftFinalIdle 和 SoftFinalPawSweeps 记录时用下面的命令重建对照图，末尾加 `--movie` 可生成视频。

```powershell
blender -b --factory-startup -P Tools/Blender/compare_otters.py -- SoftFinal SoftFinal --soft
```

## 早期参考版与圆脸版

下方为柔化前的对照记录。左侧为参考版，右侧为上一版圆脸。

| 版本 | Unity | Blender | 三角面 |
|---|---|---|---:|
| 参考版，立体长须 | [FBX 备份](../before_shore/sea_otter_reference.fbx) | [sea_otter_reference](../before_shore/sea_otter_reference.blend) | 3,500 |
| 上一版圆脸，脸颊贴图须 | [FBX 备份](../before_soft/sea_otter.fbx) | [上一版源文件](../before_soft/sea_otter.blend) | 3,244 |

[头部近照](faces.png) · [抬头侧面](profile.png) · [仰漂](drift.png) · [划水](paddle.png) · [转台与动作对比](otters.mp4)

[参考版 Unity 截图](Reference_Unity.png)和[上一版圆脸 Unity 截图](Cute_Unity.png)使用测试相机和独立灯光。抬头侧面是另摆的 Blender 展示姿态。视频先旋转展示绑定姿态，再以每秒 12 帧播放 Unity 仰漂和划水测试中每隔 5 帧记录的蒙皮矩阵。视频速度由采样间隔决定。

## 修改模型

打开 Blender 后可从大纲视图选择 root，开启视图叠加层查看骨架。两个文件都已内嵌各自的贴图。脸、颈、躯干和四肢共用连续网格。参考版的十根立体须各自封闭，根部插入脸颊。圆脸版的胡须使用贴图右半边的镜像 UV。

项目用前掌顶点估计掌面法线。调整爪形后，建议在 Unity 里复查 ForeRest 的腕部弯折和扭转，并在 PawSweeps 观察收掌、出掌和肘窝。两版这两项及 Floating Idle 均通过。上一版圆脸另通过 InterruptedSurface 和 SubmergedHandoff。

## 从脚本重建

在工程根目录用 Blender 5.2 运行。以下命令使用原始骨架，分别检查早期参考版和上一版低多边形圆脸版并生成预览。加入 `--publish` 会覆盖相应的 Blender、FBX 和贴图文件，包括在这些文件中手工做的修改。

```powershell
blender -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/faceted_otter.py -- --audit --preview bind
blender -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/faceted_otter.py -- --cute --audit --preview bind
```

[对比渲染脚本](../../../Tools/Blender/compare_otters.py)默认从已保存的两份 Blender 文件渲染。重建泳姿预览还需要本机 Library/OtterSkinReview 下两次测试的骨骼记录，清理 Library 后需重新采集。
