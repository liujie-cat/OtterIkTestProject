# Motion Coach 复现档案

这批数据在 PR #11 的游戏逻辑 `ee2f942` 上加装测试采样取得。复现需要含本目录和 MotionProbes 的版本。环境为 Windows、Unity 2022.3.62f3、Crest 5.11.2，采样 60 Hz。训练场记录 12 组固定输入和两批生成输入（种子 83 的 28 组、173 的 21 组），合计 61 组、52,193 帧。

[12 组代表案例](tickets/index.json) 和 [254 条命中记录](tickets/occurrences.csv) 均为待复核证据。每组输入都在第 40 帧首次选中，产生同一项起步观测。命中次数不能当作独立缺陷数。独立录帧复跑中，12 组均在相应阈值窗口内重复出现。一次额外的初步录帧中，顶点 122 的收缩没达到连续帧门槛，需特别注意临界样本。结论和讨论以 GitHub Issue 为准。

| 复核对象 | 代表场景 |
| --- | --- |
| 肘膝弯向 | [翻身接下潜](tickets/MC-BENDPLANE-FORE-PRONE/README.md) · [回到仰泳](tickets/MC-BENDPLANE-FORE-SUPINE/README.md) |
| 脚蹼 | [下潜后发力](tickets/MC-WEB-DIVE/README.md) · [俯泳接管](tickets/MC-WEB-PRONETOGETHER/README.md) |
| 蒙皮 | [左前肢近端](tickets/MC-SKIN-V311/README.md) · [右前肢近端](tickets/MC-SKIN-V70/README.md) · [左前肢末端](tickets/MC-SKIN-V1169/README.md) · [右前肢末端 184](tickets/MC-SKIN-V184/README.md) · [右前肢末端 122](tickets/MC-SKIN-V122/README.md) · [头部附近](tickets/MC-SKIN-V1923/README.md) |
| 胸髋协调 | [首次选中](tickets/MC-TORSO-SELECT/README.md) · [贴岸急转](tickets/MC-TORSO-BANK/README.md) |

用 [训练场脚本](../../Tools/MotionCoach/README.md) 的 `--replay` 运行各目录内的 replay.json。每组的 window.csv 是原始采样窗口。FL、FR、HL、HR 分别为左前、右前、左后和右后。B 为身体局部弯向，A 为肢体轴，N 为小腿局部蹼面法线，Reach 为近端与末端距离除以总骨长。skinZone 由 [ZONES](../../Tools/MotionCoach/body_review.py) 映射。蒙皮只看基础网格总面积，需要额外观察轮廓。

首次选中的两个对照输入分别为 [延后到第 90 帧按 W](controls/late-go.json) 和 [150 帧无输入](controls/untouched.json)。这两组第 35–99 帧的胸髋相对转角峰值分别约为 1.46° 和 1.37°。无输入对照预期不会进入俯泳，忽略该组常规动作完成检查，只看起步窗口。
