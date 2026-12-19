# Pearl · 主角面部

[同帧对比](Faces.png)左边是 Shoal，右边是 Pearl。两张图共用 Unity 静漂第 100 帧的姿势和 Blender 灯光。[Unity 近景](Unity.png)由 Play Mode 的模型检查相机拍摄，使用项目材质和单独的检查灯光。另有[正面和侧面](Angles.png)、[仰漂全身](Pearl_raft.png)、[站姿研究](Pearl_land.png)。

全身平滑版见 [Satin](../satin/README.md)。此处留存的 [Pearl 模型](../before_satin/sea_otter.blend) 有 7,494 个三角面。脸颊、额头和口鼻使用连续曲面，眼、鼻、耳、嘴缝的边缘独立处理。胸口以下保留切面。角色沿用原有骨架和泳姿曲线，下颌的蒙皮权重逐步过渡到颈部。Coast 仍保留分面版本。旧模型、贴图及 FBX 导入设置在 [before_pearl](../before_pearl/)。

## Unity 检查

- 主角 FBX 的 Blend Shape Normals 使用 Import。调试时切换两侧 ChestFold 的权重，在静漂第 100 帧测量头部所在区域的烘焙法线。原设置有 1,267 个顶点的方向变化超过 0.25°，改后为 0。此数值仅描述该帧中由收爪形态键引起的法线变化。
- PearlFinal 的 Idle、DolphinBack、SurfaceStroke、InterruptedSurface、PawSweeps、ForeRest、SubmergedHandoff、FloatBall、CruiseFlip 九项 Play Mode 检查均通过。最终法线调整后另跑 PearlShading 的 Idle 和 DolphinBack。
- 静漂稳定段 86/86、仰泳末段 16/16 未检出非相邻面相交。完整动作仍可见大幅翻身时爪子和头部接触、脚蹼与尾部交叠。未修改泳姿曲线。

## 复现

在工程根目录用 Blender 5.2 运行。第一条命令重新导出主角，换成 --land 可重建独立站姿。最后一条读取本地 Library/OtterSkinReview 的 Unity 录制。

```
blender -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/faceted_otter.py -- --shore --cute --pearl --audit --publish
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/pearl_review.py -- PearlFinal
```

