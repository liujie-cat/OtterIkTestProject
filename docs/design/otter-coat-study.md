# 海獭的剪纸毛簇

[查看版本、形变开关和冲刺三组对照](../../ArtSource/SeaOtter/coat-study/index.html) · [仰漂](../../ArtSource/SeaOtter/coat-study/quiet.png) · [巡航](../../ArtSource/SeaOtter/coat-study/cruise.png) · [冲刺](../../ArtSource/SeaOtter/coat-study/sleek.png)

圆润版的存档是 `3536df3`，首版毛簇是 `6070d41`。本实验独立使用 Contour 模型副本。打开 OtterDemo，进入 Play Mode，选择 **Tools → Otter → Try Paper Coat (Play Mode)**。只替换本次播放中海獭的网格与材质，停止播放后恢复。默认场景和预制体沿用原来的外观。

## 值得保留什么

仰漂时最有说服力的是前爪下方的几撮米白色毛尖。它们让人读出浅色腹毛压在深色侧腹之上。眼鼻和掌心保持干净。巡航时让深色笔触变淡，冲刺时用一长一短两道暖光掠过背脊。首轮密铺的深色短笔触容易读成迷彩，最终每侧只安排 18 组，每组由一长两短三笔构成，身体两侧共用同一张图。

[毛簇布局](../../Tools/CoatStudy/locks.py) 同时驱动明暗图和毛簇下方的体积。笔触由尾向头叠放，毛尖下方压一层窄暗部，背部用一片较暖的弧形色面把笔触连起来。肩侧朝下展开，后腰转向尾根。浅色腹毛边缘在笔触附近收紧，保留开阔的亮面。

## 微形变

[Blender 导出脚本](../../Tools/CoatStudy/field.py) 在实验副本里增加 `CoatBib` 和 `CoatMantle`。先用毛簇弧线生成连续的隆起，平滑后沿法线抬高，再按胸腹和背部的覆盖比例拆成两份。两项都开到 100% 时，Blender 基础网格共有 486 个顶点移动，最大位移 1.658 毫米。头、四肢环线和尾尖保持原位。原有两个前臂折叠修形的索引不变。

播放时在 Coat Motion 组件中将 **Relief** 从 1 降到 0，可以保留笔触，只关闭形变。两个权重分别由胸肋、躯干至髋部的压伏程度和原有蓬松值控制。静止时自然撑起，压力上升时压低，离水后随压力释放逐渐恢复。

在对照页选择**只看形变**，放大后交替点击左右标签。仰漂时看胸腹外沿，巡航时看肩背。用静帧背景色分出轮廓，逐列比较上下缘，1200 × 760 的测试图中仰漂最大差约 3 像素，巡航约 2 像素。这个数字随镜头距离和分辨率变化。整体风格仍主要来自明暗设计。

## 三层分工

1. **运动**　[CoatMotion.cs](../../Assets/ArtResource/Otter/CoatStudy/CoatMotion.cs) 在姿态更新后读取胸、肋和骨盆的线速度与轴向转动，用水深、Fluke 和出水状态调节。三段压伏、三段侧偏、一个蓬松值由指数响应滤波，另有一次性冲刺光带的进度。胸到尾根用二次 Bernstein 权重插值。压伏建立时间常数 0.075 秒，回落 0.24 秒，出水后 0.48 秒还剩约 37%。Fluke 低于 0.25 后重新准备，超过 0.58 且未离水时触发一次 0.34 秒的光带。所有时间都是美术参数。没有接触模拟、真实流场或新增 IK 约束。
2. **外观**　原色板 UV 继续决定底色。独立的纵向 UV 让笔触跟随蒙皮，另一组数据控制作用范围和左右方向。把较大的位移交给 UV，把局部明暗留给低秩基底。顶点阶段以压伏、侧偏和蓬松的二次多项式预测三个系数。片元阶段用一张线性 RGBA8 纹理，R 保存带增益的均值，GBA 保存归一化基底。四通道均以字节 128 为零，避免未画笔触的地方整体偏色。
3. **受光**　[PaperCoat.shader](../../Assets/ArtResource/Otter/CoatStudy/PaperCoat.shader) 从变形后的表面位置与毛流 UV 导数求切向，用受压程度改变梳理方向，再用主光和视线控制光带强度。冲刺时两段带尖的光形沿背部移动。光形随角色走，亮度随光照变。毛簇体积由两项修形提供，沿用常规蒙皮和投影。

## 三个模式够不够

[采样和拟合脚本](../../Tools/CoatStudy/fit.py) 用 45 组控制量训练，另用固定随机种子的 16 组控制量测试。每组生成一张 512 × 256 的标量明暗图。先减去训练均值，用 Gram 矩阵求主成分，再把样本系数拟合到十项二次多项式。下表含控制量拟合和 RGBA8 编解码误差。

| 合成样本 | 1 个模式 | 2 个模式 | 3 个模式 | 3 个模式 RMSE |
| --- | ---: | ---: | ---: | ---: |
| [小位移、明暗为主](../../ArtSource/SeaOtter/coat-study/fit.json) | 75.3% | 89.5% | **94.5%** | 0.00176 |
| [轮廓大幅弯动](../../ArtSource/SeaOtter/coat-study/moving.json) | 25.2% | 38.7% | **42.0%** | 0.01235 |

百分比为 1 − 测试重建平方误差和 / 只使用训练均值的测试平方误差和。小位移组直接投影到三个浮点基底的上限为 94.7%。第四个模式可把浮点投影提高到 97.6%，但要再安排存储通道。

两组控制量一致，生成图案的弯曲幅度和宽度不同。这个比较说明快速移动的尖锐边缘难以用少量线性基底表示，不能当成相同目标下两套算法的胜负。分数只针对合成明暗图的原始分辨率，未纳入 UV 偏移、纹理过滤、蒙皮、光照或观察者偏好。也没有使用真实毛发渲染样本。

## 成本与验证边界

- 对比 Contour，几何仍为 7,996 个三角面。Unity 导入得到 4,262 个顶点、40 根蒙皮骨骼、两个胸部修形和两个毛簇修形。实验 FBX 新增两套二维顶点数据，独立保存以便回退。
- 基底的未压缩显存理论值为 512 KiB，含整套 mip 约 683 KiB。只有明暗重建部分额外采样一张贴图并做点积。总开销还包括底色、系数、求导、光照、阴影、每只角色的属性更新和两项额外修形。未测 GPU 耗时、批处理影响或移动设备表现。
- 两个骨骼快照来自已有姿态记录。每组固定镜头、灯光和姿态，手工指定材质参数。仰漂的基础图关闭毛簇与柔光，仍使用同一个卡通着色器。冲刺对照以同一俯游姿势展示材质和起伏对压力变化的响应。静帧无法验证翻滚延迟、实际跃出时序和运动闪烁。未运行逐帧扫描。
- 目前尚未比较低秩重建与简单静态调色的性能和视觉收益。大范围移动的锐利边缘仍可能重影，主要位移留给 UV，形变保留在毫米量级。

## 研究依据

[Real-Time Hatching](https://gfx.cs.princeton.edu/proj/hatching/) 对笔触在不同明暗和尺度下保持连贯的处理，启发了固定大形、控制笔触显隐的选择。[Clustered Principal Components for Precomputed Radiance Transfer](https://www.microsoft.com/en-us/research/publication/clustered-principal-components-precomputed-radiance-transfer/) 讨论的是预计算光传输的分簇压缩。本实验只借用了低秩重建思路，对全图做一次 PCA。

[GPU Gems 第 33 章](https://developer.nvidia.com/gpugems/gpugems/part-v-performance-and-practicalities/chapter-33-converting-production-renderman) 的毛发着色部分解释了切向参与受光的方式。本实验将反射归纳为手工控制的宽色带。[Real-Time Fur over Arbitrary Surfaces](https://hhoppe.com/proj/fur/) 在轮廓处增加垂直表面的小片来补足毛发体积，可作为未来近景剪影的备选。

## 复现

项目根目录下运行。只需要看成品时可直接使用已提交的资源。重新导出才需要 Blender。Python 端使用 NumPy 和 Pillow。基底纹理与生成的 HLSL 应成对更新。

```powershell
blender -b ArtSource/SeaOtter/contour/sea_otter.blend -P Tools/CoatStudy/field.py
python Tools/CoatStudy/fit.py
python Tools/CoatStudy/fit.py --moving
Unity.exe -batchmode -quit -projectPath . -executeMethod OtterLocomotion.EditorTools.CoatStudyReview.Render
```

最后一条使用 Unity 2022.3.62f3，在编辑器没有占用项目时执行。它输出六张静帧。对照页中的 first.png 和 first-cruise.png 分别留自 6070d41 的 quiet.png 和 cruise.png。
