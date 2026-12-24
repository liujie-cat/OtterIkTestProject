# 海獭头部和仰漂检查

主角 Luma 使用 6,594 个三角面，胡须画在吻部贴图上。Coast 使用 5,334 个三角面，保留几何胡须。游泳模型的 Blender 源文件在上一级目录，Unity 项目沿用 SeaOtter 和 SeaOtterReference 两个预制体。上次发布的源模型、贴图和 FBX 已保存在 ../before_roundback。该目录仅备份美术资源。

## 看动作

- otters.mp4 上方为旧版，下方为新版。两次 Unity Play Mode 测试分别录制，按对应的帧号在 Blender 回放。先看仰漂与转头，再看划水。两次测试的具体转向时刻可能有少许差异。
- Unity_float.png、Unity_top.png 和 Unity_side.png 来自 Unity 测试相机。相机隔离了主角，分别拍摄 Idle 第 100 帧的斜侧面、俯视和 PawSweeps 第 180 帧的侧面。
- 两张 *_views.png 上排读取 Unity 主角的 SurfaceStroke 第 410 帧和 Idle 第 100 帧。水面、光照和机位由 Blender 提供。Coast 也使用同一份主角骨骼记录，便于比较五官。下排是独立四足站姿模型，正侧面没有转头。站姿模型未送入游泳控制器。

## 蒙皮与驱动

CatSample 的 cat_lowpoly.fbx 里，肩部由胸椎、颈根、肩胛等共同带动。stretch 动作中，左前臂在第 25 帧局部 Y 缩放约为 1.104，爪子相应为 0.916。样例使用烘焙动画，检查到的两个控制器没有启用 IK Pass。这里只参考了权重分布和伸展时保持掌形的做法。

两只海獭使用连通的肩窝、肘腕和掌部截面。导出前在相邻顶点间平滑并归一化权重，每个顶点至多四根变形骨。颈侧保留支撑点以避免长三角形跨过折弯线。

LimbStrokeAnimator 在 IK 求解前按目标距离平滑改变肘和腕的局部位置，最大伸长 9%。不缩放掌骨。求解及手掌定向后再驱动两根扭转骨。PawSweeps 这次记录的最大实际伸长约 2.35%。FloatingIdle 用同一呼吸周期带动手和脚，手腕略滞后。NeckLook 在大幅卷颈时沿胸部坐标系移动颈链，为下巴和胸前留空间。

## 如何复查

以下命令从项目根目录执行。使用 Blender 5.2，命令中的 blender 可以换成可执行文件路径。--publish 会更新游戏用的源文件、FBX 和贴图，改用 --draft 可以只生成检查文件。去掉 --cute 可以构建 Coast。

```powershell
blender -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/faceted_otter.py -- --shore --cute --audit --publish
blender -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/faceted_otter.py -- --shore --cute --audit --land
```

Unity 2022.3.62f3 用 -batchmode -projectPath 指向此项目。每项单独启动，测试自行退出。-executeMethod 和 -otterPoseDir 按表填写，额外传 -otterPictures 可导出测试相机图。骨骼矩阵输出在 Library/OtterSkinReview，需要时可重新录制。

| 方法 | 录制目录 |
| --- | --- |
| OtterLocomotion.EditorTools.FloatingIdlePlayModeSelfTest.Run | CoveFinalIdle |
| OtterLocomotion.EditorTools.InputTimingRegressionPlayModeSelfTest.RunPawSweeps | CoveFinalPawSweeps |
| OtterLocomotion.EditorTools.InputTimingRegressionPlayModeSelfTest.RunSurfaceStroke | CoveFinalSurfaceStroke |

```powershell
blender -b ArtSource/SeaOtter/sea_otter.blend --python-exit-code 1 -P Tools/Blender/skin_contacts.py -- CoveFinalIdle CoveFinalPawSweeps
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/shore_review.py -- CoveFinal
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/compare_otters.py -- ShoreFinal CoveFinal --cove --movie
```

对比视频还需要上一版的 ShoreFinalIdle 和 ShoreFinalPawSweeps 录制。单版四视图和网格检查可独立运行。

## 本次主角检查结果

检查脚本用 Unity 导出的骨骼矩阵变形 Blender 源网格，每五帧采样一次，排除共用顶点的三角面。数字表示相交面片对数，不能代表穿插面积或可见程度。

| 场景 | 旧版中位数 | 新版中位数 | 新版峰值 |
| --- | ---: | ---: | ---: |
| 稳定仰漂，第 75 到 500 帧，共 86 个采样 | 193 | 0 | 0 |
| 含起身和返回仰漂的完整测试，共 196 个采样 | 193 | 0 | 120 |
| 快速划水和转向，旧版 73 个采样，新版 74 个采样 | 167 | 73 | 240 |

起身第 585 帧可复查脚与尾根、肩窝和大腿内侧。PawSweeps 第 80 帧可复查划水收臂时掌与上臂交叠。动作测试检查的是控制器行为，不能替代这些局部形变检查。
