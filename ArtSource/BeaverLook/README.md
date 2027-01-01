# Pippin · 河狸角色预览

![正面、侧面和背面](ThreeViews.png)

[毛绒与像素动画](Pippin.mp4) · [手脚特写](Paws.png) · [脸部特写](CloseUp.png) · [与上一版对比](Pippin.png)

## 在 Unity 打开

1. 用 Unity **2022.3.62f3** 打开项目。导入 WDallgraphics 的 **Beaver Animated**，保留原有目录 `Assets/Beaver/`。生成器按这个版本的骨骼名称、网格分区和动画路径装配角色。
2. 在编辑模式选择 **Tools → Beaver → Build Pippin**。生成器会打开新的预览场景。再次执行时会更新 `Assets/BeaverLook/Generated/` 下的文件，包括 `Pippin.prefab` 和 `Pippin.unity`。需要保留的手工调整请另存为副本。
3. 按 Play，点击 Game 视图。河狸默认坐起，双爪空着。按 `P` 切换像素层，按 `C` 查看原始外观，再按一次返回毛绒版。按住鼠标右键旋转，滚轮缩放。按 `3` 趴下后可以用空格切换到游泳，按 `S` 回到待机，按 `1` 坐起。

预制体沿用原角色的骨骼和动画控制器。新脸会跟随头部转动并眨眼，嘴部保持微笑，暂未实现啃食口型。坐姿时前爪会随转头略微前送，手腕和指尖沿同一条弧线收拢。后脚在陆地上收窄，入水时逐步解除陆地和坐姿修正，恢复原有脚蹼宽度。像素效果由预览场景相机提供，单独拖入预制体时显示毛绒材质。

仓库包含生成器、着色器和预览，不含商店素材、角色身体网格或从原模型生成的查找表。原包和本地生成目录已加入 Git 忽略规则。没有导入商店素材时仍可编译项目和查看上面的预览。

## 复核

本地导入素材后可用 Unity 命令行生成并验证。渲染需要图形设备。

```sh
Unity -batchmode -quit -projectPath . -executeMethod PippinStudio.BuildAndReview -logFile -
```

检查覆盖预制体继承关系、动画控制器、身体顶点、绑定姿势、蒙皮权重、坐姿与陆地形变权重、直游和左右转向时的形变释放，以及手持道具状态。坐姿循环另取 25 个时间点，检查左右前爪有无越过中线、两侧脚底离地高度是否在 3 毫米以内。对照帧写入 `Library/CoatPreview/`。在已生成的项目中可单独运行 `PippinStudio.Review` 或 `PippinStudio.Film`，后者还会输出两组 30 fps 的动画帧。
