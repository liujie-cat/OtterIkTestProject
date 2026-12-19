# 圆脸海獭模型与姿势复查

Unity 使用 Assets/ArtResource/Otter/SeaOtter 下的 FBX 和同名底色贴图。可编辑模型在 ArtSource/SeaOtter/sea_otter.blend。上一版三份资产放在 before_round，最初的绑定骨架在 original。

## 画面

- Unity-floating 和 Unity-looking 是漂浮测试的正面和斜侧面。Unity-catch、Unity-sweep 和 Unity-tuck 分别看肩胛外展、前臂上举、俯泳收爪。
- Unity 截图用独立正交相机，临时调整主光与环境光，隐藏海面。场景文件没有保存这些预览设置。
- Final 开头的图片用 Blender 展示绑定姿态和 Unity 采集的蒙皮矩阵。print 和 print2 是本地 Sea_Otter.stl 的原始体型参考。
- otter-motion.mp4 每秒 10 帧。前 5 秒展示漂浮，原测试每秒 60 帧，每 5 帧采一次，稍慢放。后 6 秒展示四爪划水，原测试每秒 50 帧，每 5 帧采一次，使用胸廓坐标系观察肘腕转动。

## 绑定和回归

保留 40 根骨骼，网格共 18,138 个三角面。肩胛、上臂、前臂和掌垫分别建成相交的闭合曲面。近景大角度弯肘时仍能看到交界。掌垫厚度小于掌宽，掌心法线由 OtterRig.TryFootPlane 从蒙皮顶点计算。修改时检查肘部、腕弯和掌心方向。

Prefab 里为加厚的爪子调整了 chestRest 的 apart、lift、inward、proneApart，仰泳的 bellyCurl 从 125° 调至 100°。漂浮时后脚通过现有踝关节限制和缓动向外展开。回退模型时应一并复核这些设置。

本轮通过 FloatingIdle、ForeRest、PawSweeps、InterruptedSurface、SubmergedHandoff、BankedDolphinBack。ForeRest 的腕弯峰值 20.5°，肘部超出手腕 0.031 个身长。

## 重现

在项目根目录执行。以下命令覆盖当前 Blender 源文件、FBX 和颜色贴图，手动修改模型后请先另存。

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.2/blender.exe' -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/round_otter.py -- --publish
```

复查当前模型时，用 Unity 2022.3.62f3 的批处理模式依次运行下列方法。每次附加对应的 -otterPoseDir 参数。需要 Unity 截图时加 -otterPictures 并启用图形设备。测试会自行退出。

| 方法（命名空间 OtterLocomotion.EditorTools） | -otterPoseDir |
| --- | --- |
| FloatingIdlePlayModeSelfTest.Run | FinalIdle |
| InputTimingRegressionPlayModeSelfTest.RunPawSweeps | FinalPawSweeps |
| InputTimingRegressionPlayModeSelfTest.RunForeRest | FinalForeRest |

矩阵位于 Library/OtterSkinReview。用相同版本的生成脚本与矩阵重建预览。

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.2/blender.exe' -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/round_otter.py -- --review Final --movie
```
