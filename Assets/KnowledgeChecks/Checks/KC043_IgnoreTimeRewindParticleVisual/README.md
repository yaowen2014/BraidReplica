# KC043 IgnoreTimeRewind Particle Visual

## 目标

用独立的视觉实验场景理解 `IgnoreTimeRewindVisual` 的绿色光点效果：它如何随密度和世界面积变化，以及为什么在时间回溯期间仍会持续生成和淡出。

## 场景路径

`Assets/KnowledgeChecks/Checks/KC043_IgnoreTimeRewindParticleVisual/Scenes/KC043_IgnoreTimeRewindParticleVisual.unity`

## 样本说明

上排从左至右依次为：

1. **Normal object**：不带 `IgnoreTimeRewind` 的对照物体，不显示绿色发光或光点。
2. **Immune, density 0**：带回溯免疫标识，但光点密度为 `0`；只显示既有的绿色脉冲发光。
3. **Immune, default density**：使用默认密度 `2.5 个/世界单位²`。
4. **Immune, high density**：密度为默认值的两倍，光点应明显更多。
5. **Immune, double area**：密度与默认样本相同、可视面积约为两倍；目标同时存在的光点数也应约为两倍。

每个样本下方会显示由实际 `SpriteRenderer.bounds` 计算出的世界尺寸、面积、密度及目标光点数量。

下排为范围回归样本：

1. **Hidden far child**：根节点下存在一个远端但未激活的子 SpriteRenderer；它不能扩大光点范围。
2. **Separated renderers**：两个彼此分离的 SpriteRenderer 共同参与范围；光点只能出现在任意一个 SpriteRenderer 内，不能出现在中间空白区。
3. **Explicit range renderer**：存在一个远端且激活的子 SpriteRenderer，但 Inspector 的 `Particle Range Renderers` 只指定主 SpriteRenderer；远端子节点不能获得光点。

绿色光点范围的优先级为：`Particle Range Renderers` 显式列表、`Particle Visual Root`、当前组件下的有效 SpriteRenderer。自动收集只使用当前激活、启用且具有 Sprite 的 Renderer。

## 操作

- 运行场景后观察绿色脉冲和光点的随机出现、短暂停留与平滑淡出。
- 按住 `Shift` 进入时间回溯；带 `IgnoreTimeRewind` 的样本仍会继续生成与淡出光点，因为粒子使用非暂停时间。
- 观察下排样本，确认远端隐藏节点、分离 Renderer 之间的空白区域和显式排除的活跃节点都不会出现光点。

## 重建方式

菜单：

`Tools/KC043/Build Or Rebuild IgnoreTimeRewind Particle Visual Scene`

Builder 可以重复运行：它会重建场景并确保该场景在 Build Settings 中只登记一次。
