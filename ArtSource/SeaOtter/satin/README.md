# Luma 全身平滑版

2026-12-15 确定采用 Satin 作为主角默认模型。[OtterDemo 场景](../../../Assets/Scenes/OtterDemo.unity) 通过 [SeaOtter 预制体](../../../Assets/Prefabs/SeaOtter.prefab) 加载此版。后续造型与泳姿调整以此版为基准。

[同姿势前后对比](Bodies.png) 左边是 Pearl，右边是全身平滑版 Satin。上排是仰漂，下排是独立的站姿研究。[动作对比视频](otters.mp4) 中上方为 Pearl，下方为 Satin。两只海獭都使用 SatinFinal 录制的同一组 Unity 骨骼矩阵和胸口形态键。视频为 Blender Workbench 回放，共 247 帧，12 fps。

[Unity 旧版](Pearl_Unity.png) 和 [Unity 新版](Satin_Unity.png) 均由 Play Mode 检查相机在静漂第 100 帧拍摄，使用项目材质与检查灯光。另见 [仰视全身](Satin_front.png)、[面部近景](Satin_portrait.png)、[划水侧面](Satin_swim.png)。

## 模型与成本

主角使用 [sea_otter.blend](../sea_otter.blend) 和 [Unity FBX](../../../Assets/ArtResource/Otter/SeaOtter/sea_otter.fbx)。[四足站姿](Luma_land.blend) 有 7,622 个三角面，用于检查轮廓。上一版备份在 [before_satin](../before_satin/)。分面参考角色 Coast 保持原样。

Unity 2022.3.62f3 在同一工程的 Play Mode 中读取 SkinnedMeshRenderer.sharedMesh，测量对象是泳姿主角。原始记录见 [mesh.csv](mesh.csv)。

| 项目 | 旧版 | 全身平滑版 |
| --- | ---: | ---: |
| 三角面 | 7,494 | 7,494 |
| 导入后顶点 | 9,770 | 4,011 |
| 每顶点字节数 | 80 | 64 |
| 原始顶点缓冲字节数 | 781,600 | 256,704 |
| 原始索引缓冲字节数 | 44,964 | 44,964 |
| 子网格 / 材质 | 1 / 1 | 1 / 1 |
| 骨骼 / 形态键 | 40 / 2 | 40 / 2 |

顶点缓冲按顶点数乘各流步长之和计算，下降 67.2%。加上索引后合计下降 63.5%。此统计不含形态键、蒙皮输出、贴图、驱动分配和其他场景资源。未测量 GPU 帧时间。平滑着色保留原始轮廓，近距离仍能看到脚趾和背线的折角。

Blender 导出时按共享顶点烘焙法线和毛色渐变，脸部与爪尖保留细节。继续使用一张 2048 × 1024 的基础色贴图和原来的材质。当前没有法线贴图，因此 Unity 导入设置使用 Normals = Import、Blend Shape Normals = Import、Tangents = None。将来若使用切线空间法线贴图，需要重新展开身体的二维 UV，并开启切线计算。

## 动作验证

SatinFinal 的 Idle、DolphinBack、SurfaceStroke、InterruptedSurface、PawSweeps、ForeRest、SubmergedHandoff、FloatBall、CruiseFlip 九项 Play Mode 测试全部通过。

合并着色顶点后，旧的脚蹼平面拟合受顶点重复数量影响。现在 OtterRig.TryFootPlane 按三角形角点计算分布，避免硬边和 UV 缝改变脚蹼面积估计。未改泳姿切换曲线或测试阈值。InterruptedSurface 里头部角度突变的峰值从初次平滑后的 8.8° 回到 6.9°，低于 8° 上限。

静漂稳定段 86/86、仰泳末段 16/16 个样本未发现非相邻三角面相交。划水进入稳定段的 76/76 个样本中，大腿近端未发现与自身或腹部相交。完整测试里快速翻转时前爪与头、脚蹼与尾巴仍可能穿插。

## 复现

在工程根目录用 Blender 5.2 运行。第一条命令更新主角，改用 --land 可生成站姿。附加 --pearl 可重建旧的分面身体。对比脚本读取本地 Library/OtterSkinReview 下 SatinFinalIdle、SatinFinalDolphinBack 与 SatinFinalSurfaceStroke 的记录。

```
blender -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/faceted_otter.py -- --shore --cute --audit --publish
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/satin_review.py -- SatinFinal
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/compare_otters.py -- SatinFinal SatinFinal --satin --movie
blender -b ArtSource/SeaOtter/sea_otter.blend --python-exit-code 1 -P Tools/Blender/skin_contacts.py -- SatinFinalIdle SatinFinalDolphinBack SatinFinalSurfaceStroke
```
