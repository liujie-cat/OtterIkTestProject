# 海獭四视角模型

[两版面部对照](expression.png) · [仰漂全身](drift.png) · [转头与仰漂视频](otters.mp4) · [Unity 仰漂截图](Unity.png) · [Unity 划水截图](Unity_Sweep.png)

| 版本 | Unity 预制体 | 游泳版 Blender | 游泳版三角面 | 四足站姿 Blender | 四视角 |
|---|---|---|---:|---|---|
| Coast 参考版 | [SeaOtterReference](../../../Assets/Prefabs/SeaOtterReference.prefab) | [参考版](../sea_otter_reference.blend) | 5,330 | [5,394 面](Coast_land.blend) | [查看](Coast_views.png) |
| Luma 混合版 | [SeaOtter](../../../Assets/Prefabs/SeaOtter.prefab) | [主角](../sea_otter.blend) | 6,590 | [6,654 面](Luma_land.blend) | [查看](Luma_views.png) |

两版都降低肩线、加宽胸腹和臀部、放大后腿，调整前掌和后蹼的落点。背部用大块切面。眼窝和耳根与周围头部网格相连。Coast 采用较小的头、切面鼻和十根独立的立体长须。Luma 的眼睛和鼻翼使用更密的曲面，虹膜反光、小嘴和短须画在贴图上。高光不随视角移动。

## 画面与实际运行

- 当前场景使用 Luma。两份游泳版 FBX 保留 40 根骨骼的名称与父子关系，调整了四肢关节位置。项目从蒙皮后的顶点估计掌面和后蹼面积，改蹼形也会影响游泳时的推力。
- 四视角图在 Blender 中渲染。上排左侧是手动摆姿的水下游泳，右侧使用 Unity 仰漂的躯干记录，另调了头、爪和后蹼的朝向。下排是独立绑定的站姿研究模型，脚掌落地，尾巴下垂。站姿和水景仅用于展示，未加入游戏动作系统。
- [动态对照](otters.mp4)前四秒展示 Luma 的头部，随后左侧为 Coast，右侧为 Luma。两版在 Blender 里回放同一组 Unity 骨骼记录。上方两张 Unity 截图来自主角的 Play Mode 测试。
- Unity 分别加载了两份预制体，并检查了两套材质贴图、三角面数、绑定矩阵数量与蒙皮网格烘焙。Luma 通过 Floating Idle、PawSweeps、ForeRest、InterruptedSurface 和 SubmergedHandoff。后蹼尺寸调整后，InterruptedSurface 中的头部单步姿态变化从 9.0° 降到 5.3°，低于项目的 8° 限值。未修改运动逻辑或测试阈值。
- 上一轮的两份 Blender、FBX 和贴图在 [before_shore](../before_shore/)。

## 复现

从 Unity 工程根目录运行 Blender 5.2。下面的命令只检查游泳版。增加 `--land` 会保存对应的四足站姿，增加 `--publish` 会覆盖相应游泳版的 Blender、FBX 和贴图。请分开运行。

```powershell
blender -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/faceted_otter.py -- --shore --audit
blender -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/faceted_otter.py -- --shore --cute --audit
```

重建下列展示图需要本机 Library/OtterSkinReview 中的 ShoreFinalIdle 和 ShoreFinalPawSweeps 记录。单独重建站姿图时，在第一条命令末尾加 `--studio`，无需骨骼记录。

```powershell
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/shore_review.py -- ShoreFinal
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/compare_otters.py -- ShoreFinal ShoreFinal --shore
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/compare_otters.py -- ShoreFinal ShoreFinal --shore --movie
```
