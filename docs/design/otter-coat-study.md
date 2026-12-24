# 海獭的剪纸毛簇

[查看颈侧和两肋、浅色毛簇及 IK 姿势对照](../../ArtSource/SeaOtter/coat-study/index.html) · [仰漂](../../ArtSource/SeaOtter/coat-study/quiet.png) · [巡航](../../ArtSource/SeaOtter/coat-study/cruise.png) · [冲刺](../../ArtSource/SeaOtter/coat-study/sleek.png)

圆润版的存档是 `3536df3`，首版毛簇是 `6070d41`。本实验独立使用 Contour 模型副本。打开 OtterDemo，进入 Play Mode，选择 **Tools → Otter → Try Paper Coat (Play Mode)**。只替换本次播放中海獭的网格与材质，停止播放后恢复。默认场景和预制体沿用原来的外观。

## 颈侧与两肋

[侧颈近景](../../ArtSource/SeaOtter/coat-study/swim-cards.png) · [腹毛边缘](../../ArtSource/SeaOtter/coat-study/coat-belly.png) · [俯游全身](../../ArtSource/SeaOtter/coat-study/swim-tufts.png)

对照页的**颈侧与两肋**用六个机位比较 `c415654` 和本版。**插片开关**只切换几何毛尖，保留底下的毛色和纹理。进入 Play Mode 后，在 **Coat Motion → Fur Cards** 也能切换。

- [蒙皮贴片](../../Tools/CoatStudy/edges.py) 在每侧布置 4 张奶白颈毛、9 张深浅棕色侧毛。根据毛流坐标定位皮肤三角形，插值四角的法线、骨骼权重和修形位移。毛根埋入皮肤，外端倾斜，水压升高时向内贴合。与原有身体共用蒙皮骨骼，随颈部和腰背一起弯曲。
- [表面笔触](../../Tools/CoatStudy/locks.py) 在原图集补入 19 组笔触，两侧共用。毛尖局部改变奶白与棕色的分界，使贴片压低时仍能读到交叠。原有 18 组躯干笔触仍单独控制表层隆起。
- [贴片材质](../../Assets/ArtResource/Otter/CoatStudy/PaperTufts.shader) 双面裁剪，毛根淡入，掠射角加深。与上一版同样使用一个额外的材质绘制，不增加纹理采样。关闭贴片会裁掉像素，几何提交仍存在。开启混合后，水面交界和远景细边的表现需要在动态镜头下另行确认。
- 只在实验 FBX 上合并尾部平缓区域的 12 对左右对称顶点，共腾出 48 个三角面。身体 7,948，贴片 52，合计 8,000。Blender 源模型不变。

## 浅色毛簇

[脸颊](../../ArtSource/SeaOtter/coat-study/swim-cards.png) · [正脸](../../ArtSource/SeaOtter/coat-study/coat-face.png) · [头顶](../../ArtSource/SeaOtter/coat-study/coat-crown.png) · [胸腹](../../ArtSource/SeaOtter/coat-study/coat-belly.png)

在对照页的**浅色毛簇**下切换五个镜头。每组左边沿用 `e71936c` 的外观，右边更新浅色区域。脸颊插片在每组内保持同一开关状态。在 Play Mode 的 **Coat Motion** 中分别调整 **Face Fur** 和 **Belly Fur**，范围 0 到 1.5，默认均为 1。它们控制毛簇明暗，插片和形变仍单独控制。

旧版的纵向坐标在后颈截断，腹毛主要集中在棕白边缘。这次把图集中的躯干笔触向右平移 110 像素，腾出左侧给头部。模型上的纵向坐标从后颈向前延伸到负值，采样时加回偏移。头部遮罩用负值与身体区分，眼窝、口鼻和耳内留白。头部的水流偏移缩至躯干的 34%，冲刺光带依然只扫过背部。

头部新增 17 组短毛，从眉心向耳根扇形展开。下颌和胸腹另加 14 组，胸前收窄，腹部拉长。浅毛用亮尖与窄暗边做出前后层次。左右错开一点，避免额头出现左右对称的长线。使用同一张基底图和已有修形，头骨和五官没有新增形变。

## 水中四肢

[推水](../../ArtSource/SeaOtter/coat-study/swim-tufts.png) · [回收](../../ArtSource/SeaOtter/coat-study/swim-recover.png) · [海豚泳](../../ArtSource/SeaOtter/coat-study/swim-fluke.png) · [插片近景](../../ArtSource/SeaOtter/coat-study/swim-cards.png)

旧图 cruise 和 sleek 用同一骨骼姿势比较材质。新图 swim-tufts、swim-recover、swim-fluke 分别读取三次实际解算的骨骼快照。swim-kick 和 swim-tufts 复用同一姿势，前者关闭贴片。水压、侧偏和高光位置仍由静帧脚本指定。旧姿势与新推水图的相位不同，不能拿两张图的全部差异衡量 IK 改动。

[加拿大海獭物种评估](https://www.canada.ca/en/environment-climate-change/services/species-risk-public-registry/cosewic-assessments-status-reports/sea-otter-2022.html) 描述了扁平的后蹼及前肢的用途。这里把参考图用作巡航推水的美术目标。前腕略向两侧分开，手指朝后，冲刺继续用原驱动收臂。巡航伸腿末端降低脚跟，推水时展开后蹼，回收时留一点角度和宽度。推进中的蹼角会影响受力，未做全程速度、转向或跳跃回归。

| 方案 | 针对本项目的判断 |
| --- | --- |
| 风格化着色和两项修形 | 继续负责干净的色块、方向光与身体的起伏。 |
| [局部插片](https://dev.epicgames.com/documentation/en-us/unreal-engine/setting-up-cards-and-meshes-for-grooms-in-unreal-engine) | 用于耳后、侧颈和两肋。保持前额、口鼻及四肢的轮廓干净。 |
| [多层壳与轮廓鳍片](https://hhoppe.com/proj/fur/) | 若以后做干燥幼獭特写，可单独试局部短壳。以当前身体为底，额外八层壳会多提交 63,584 个三角面，像素成本还取决于投影面积和裁剪。按 [Unity 2022.3 手册](https://docs.unity3d.com/2022.3/Documentation/Manual/GPUInstancing.html)，常规 GPU Instancing 不支持 SkinnedMeshRenderer。 |
| 独立发丝 | 复杂度偏高，本次没有实现。 |

## 值得保留什么

仰漂时最有说服力的是前爪下方的几撮米白色毛尖。它们让人读出浅色腹毛压在深色侧腹之上。眼鼻和掌心保持干净。巡航时让深色笔触变淡，冲刺时用一长一短两道暖光掠过背脊。首轮密铺的深色短笔触容易读成迷彩，躯干原有的笔触每侧保留 18 组，每组由一长两短三笔构成，身体两侧共用同一张图。

[毛簇布局](../../Tools/CoatStudy/locks.py) 同时驱动明暗图和毛簇下方的体积。笔触由尾向头叠放，毛尖下方压一层窄暗部，背部用一片较暖的弧形色面把笔触连起来。肩侧朝下展开，后腰转向尾根。浅色腹毛边缘在笔触附近收紧，保留开阔的亮面。

## 微形变

[Blender 导出脚本](../../Tools/CoatStudy/field.py) 在实验副本里增加 `CoatBib` 和 `CoatMantle`。先用毛簇弧线生成连续的隆起，平滑后沿法线抬高，再按胸腹和背部的覆盖比例拆成两份。两项都开到 100% 时，Blender 基础网格共有 486 个顶点移动，最大位移 1.658 毫米。头、四肢环线和尾尖保持原位。原有两个前臂折叠修形的索引不变。

播放时在 Coat Motion 组件中将 **Relief** 从 1 降到 0，可以保留笔触，只关闭形变。两个权重分别由胸肋、躯干至髋部的压伏程度和原有蓬松值控制。静止时自然撑起，压力上升时压低，离水后随压力释放逐渐恢复。

在对照页选择**只看形变**，放大后交替点击左右标签。仰漂时看胸腹外沿，巡航时看肩背。用静帧背景色分出轮廓，逐列比较上下缘，1200 × 760 的测试图中仰漂最大差约 5 像素，巡航约 2 像素。这个数字随镜头距离和分辨率变化。整体风格仍主要来自明暗设计。

## 三层分工

1. **运动**　[CoatMotion.cs](../../Assets/ArtResource/Otter/CoatStudy/CoatMotion.cs) 在姿态更新后读取胸、肋和骨盆的线速度与轴向转动，用水深、Fluke 和出水状态调节。三段压伏、三段侧偏、一个蓬松值由指数响应滤波，另有一次性冲刺光带的进度。胸到尾根用二次 Bernstein 权重插值。压伏建立时间常数 0.075 秒，回落 0.24 秒，出水后 0.48 秒还剩约 37%。Fluke 低于 0.25 后重新准备，超过 0.58 且未离水时触发一次 0.34 秒的光带。所有时间都是美术参数。没有接触模拟、真实流场或新增 IK 约束。
2. **外观**　原色板 UV 继续决定底色。独立的纵向 UV 让笔触跟随蒙皮，另一组数据控制作用范围和左右方向。把较大的位移交给 UV，把局部明暗留给低秩基底。顶点阶段以压伏、侧偏和蓬松的二次多项式预测三个系数。片元阶段用一张线性 RGBA8 纹理，R 保存带增益的均值，GBA 保存归一化基底。四通道均以字节 128 为零，避免未画笔触的地方整体偏色。
3. **受光**　[PaperCoat.shader](../../Assets/ArtResource/Otter/CoatStudy/PaperCoat.shader) 从变形后的表面位置与毛流 UV 导数求切向，用受压程度改变梳理方向，再用主光和视线控制光带强度。冲刺时两段带尖的光形沿背部移动。光形随角色走，亮度随光照变。毛簇体积由两项修形提供，沿用常规蒙皮和投影。

## 三个模式够不够

[采样和拟合脚本](../../Tools/CoatStudy/fit.py) 用 45 组控制量训练，另用固定随机种子的 16 组控制量测试。每组生成一张 512 × 256 的标量明暗图。先减去训练均值，用 Gram 矩阵求主成分，再把样本系数拟合到十项二次多项式。下表含控制量拟合和 RGBA8 编解码误差。

| 合成样本 | 1 个模式 | 2 个模式 | 3 个模式 | 3 个模式 RMSE |
| --- | ---: | ---: | ---: | ---: |
| [小位移、明暗为主](../../ArtSource/SeaOtter/coat-study/fit.json) | 75.4% | 90.0% | **94.3%** | 0.00294 |
| [轮廓大幅弯动](../../ArtSource/SeaOtter/coat-study/moving.json) | 22.6% | 37.0% | **40.3%** | 0.02229 |

百分比为 1 − 测试重建平方误差和 / 只使用训练均值的测试平方误差和。小位移组直接投影到三个浮点基底的上限为 94.6%。第四个模式可把浮点投影提高到 97.7%，但要再安排存储通道。

两组控制量一致，生成图案的弯曲幅度和宽度不同。这个比较说明快速移动的尖锐边缘难以用少量线性基底表示，不能当成相同目标下两套算法的胜负。分数只针对合成明暗图的原始分辨率，未纳入 UV 偏移、纹理过滤、蒙皮、光照或观察者偏好。也没有使用真实毛发渲染样本。

## 成本与验证边界

- 含贴片的实验网格共有 8,000 个三角面。Unity 导入得到 4,366 个顶点、40 根蒙皮骨骼、两个胸部修形和两个毛簇修形。实验 FBX 新增两套二维顶点数据，独立保存以便回退。
- 基底的未压缩显存理论值为 512 KiB，含整套 mip 约 683 KiB。只有明暗重建部分额外采样一张贴图并做点积。总开销还包括底色、系数、求导、光照、阴影、每只角色的属性更新和两项额外修形。未测 GPU 耗时、批处理影响或移动设备表现。
- 骨骼快照来自已有姿态记录。每组固定镜头、灯光和姿态，手工指定材质参数。仰漂的基础图关闭毛簇与柔光，仍使用同一个卡通着色器。冲刺对照以同一俯游姿势展示材质和起伏对压力变化的响应。静帧无法验证翻滚延迟、实际跃出时序和运动闪烁。未运行逐帧扫描。
- 目前尚未比较低秩重建与简单静态调色的性能和视觉收益。大范围移动的锐利边缘仍可能重影，主要位移留给 UV，形变保留在毫米量级。

## 研究依据

[Real-Time Hatching](https://gfx.cs.princeton.edu/proj/hatching/) 对笔触在不同明暗和尺度下保持连贯的处理，启发了固定大形、控制笔触显隐的选择。[Clustered Principal Components for Precomputed Radiance Transfer](https://www.microsoft.com/en-us/research/publication/clustered-principal-components-precomputed-radiance-transfer/) 讨论的是预计算光传输的分簇压缩。本实验只借用了低秩重建思路，对全图做一次 PCA。

[GPU Gems 第 33 章](https://developer.nvidia.com/gpugems/gpugems/part-v-performance-and-practicalities/chapter-33-converting-production-renderman) 的毛发着色部分解释了切向参与受光的方式。本实验将反射归纳为手工控制的宽色带。[Real-Time Fur over Arbitrary Surfaces](https://hhoppe.com/proj/fur/) 在轮廓处增加垂直表面的小片来补足毛发体积，可作为未来近景剪影的备选。

## 复现

要更新三份动作输入，在没有其他 Unity 编辑器占用项目时执行下列命令。它复用键盘控制流程，仅在推水、回收和海豚泳驱动超过 0.98 时分别保存一份矩阵。未加研究开关的 RunForeRest 仍执行原先的回归测试。

```powershell
Unity.exe -batchmode -nographics -otterSwimStudy -projectPath . -executeMethod OtterLocomotion.EditorTools.InputTimingRegressionPlayModeSelfTest.RunForeRest
Copy-Item -LiteralPath Library/OtterSkinReview/SwimStudy/kick.txt,Library/OtterSkinReview/SwimStudy/recovery.txt,Library/OtterSkinReview/SwimStudy/sprint.txt -Destination ArtSource/SeaOtter/coat-study/
```

项目根目录下运行。只需要看成品时可直接使用已提交的资源。重新导出才需要 Blender。Python 端使用 NumPy 和 Pillow。基底纹理与生成的 HLSL 应成对更新。

```powershell
blender -b ArtSource/SeaOtter/contour/sea_otter.blend -P Tools/CoatStudy/field.py
python Tools/CoatStudy/fit.py
python Tools/CoatStudy/fit.py --moving
Unity.exe -batchmode -quit -projectPath . -executeMethod OtterLocomotion.EditorTools.CoatStudyReview.Render
```

最后一条使用 Unity 2022.3.62f3，在编辑器没有占用项目时执行。它输出材质、泳姿、插片以及正脸、头顶和胸腹的对照图。`before-*.png` 和 `ivory-*.png` 分别是更新浅色毛簇前、更新颈侧与两肋前保留的同机位图，脚本不覆盖它们。对照页中的 first.png 和 first-cruise.png 分别留自 6070d41 的 quiet.png 和 cruise.png。
