# Issue #95：回溯免疫绿色光点范围修复执行计划

## 关联事项

- 原始 Issue：[#95 增强回溯免疫物体视觉：在视觉节点内生成可配置密度的绿色光点](https://github.com/yaowen2014/BraidReplica/issues/95)
- 原始实现计划：`Docs/ImplementationPlans/Issue095_IgnoreTimeRewind_GreenParticleVisual_ExecutionPlan.md`
- 目标脚本：`Assets/Common/Scripts/Rewind/IgnoreTimeRewindVisual.cs`
- 教学场景：`KC043_IgnoreTimeRewindParticleVisual`

## 问题描述

`IgnoreTimeRewindVisual` 生成的绿色光点，在部分对象上会在水平方向明显超出该对象实际 SpriteRenderer 的视觉覆盖范围。

## 原因分析

当前实现的范围计算存在两个主要风险。

### 1. 自动收集范围过宽

视觉组件通过 `GetComponentsInChildren<SpriteRenderer>(true)` 收集根节点下全部子级 SpriteRenderer，并将它们合并为一个范围。

这会导致：

1. 远处的装饰、备用或非视觉用途的子 SpriteRenderer 也可能被纳入。
2. `TryGetVisualBounds` 仅检查 `renderer.enabled`，不排除 `activeInHierarchy == false` 的隐藏子节点。
3. 一个 prefab 中只要存在位置偏远的子 Renderer，整体粒子区域就会被横向拉大。

### 2. 合并 AABB 与 ParticleSystem Shape 不保证视觉贴合

当前实现将所有有效 SpriteRenderer 的世界空间 Bounds 合并为一个连续 AABB，并写入 `ParticleSystem.Shape`：

1. 多个相距较远的 SpriteRenderer 会形成一个包含中间空白区的大矩形。
2. 光点会出现在 SpriteRenderer 之间不存在视觉内容的区域。
3. 世界空间 Bounds 再转换到粒子系统局部 Shape 时，还会受到父级缩放、翻转及 Shape 缩放规则影响，调试困难。

对 KC043 与代表性 World3 对象的运行时检查表明：单一或连续 Renderer 的粒子可落在合并范围内。因此问题更符合“特定 prefab 层级的额外子 Renderer 或合并 AABB 过宽”，而不是所有对象都存在的随机偏移。

## 修复目标

1. 光点只在明确的、当前可见的视觉 Renderer 范围内生成。
2. 多个 SpriteRenderer 分离时，光点不能出现在它们之间的空白区域。
3. 隐藏、未激活、备用或明确排除的子节点不能扩大粒子范围。
4. 保持既有密度单位、短暂淡出、低 GC、回溯期间使用非暂停时间以及生命周期清理行为。

## 实施方案

### 1. 明确粒子范围的视觉来源

在 `IgnoreTimeRewindVisual` 中增加粒子范围配置：

1. 可选的 `particleVisualRoot`（Transform），用于指定哪一个视觉节点及其子树可以参与粒子范围。
2. 可选的 `particleRangeRenderers`（SpriteRenderer 列表），用于复杂 prefab 的精确覆盖。
3. 优先级：显式 Renderer 列表 > 指定视觉根节点 > 当前组件所在节点的有效视觉子树。

自动收集时只纳入同时满足以下条件的 Renderer：

1. `gameObject.activeInHierarchy == true`
2. `enabled == true`
3. `sprite != null`

原有发光材质仍可继续作用于所有既有视觉 Renderer；本次限制只针对光点生成范围，避免改变既有闪烁效果的覆盖语义。

### 2. 以单个 Renderer 为单位采样

不再将多个 Bounds 合并为一个粒子生成矩形。

1. 为每个参与粒子范围的 SpriteRenderer 记录其世界 Bounds 与面积。
2. 总面积为所有参与 Renderer 的面积之和。
3. 每次产生光点时，按各 Renderer 面积加权随机选择一个范围。
4. 在被选 Renderer 的世界 Bounds 内随机采样位置。

这样可保证：

1. 多个可视块之间的空白区不生成光点。
2. 密度仍按“个/世界单位²”随总可视面积变化。
3. 单一 SpriteRenderer 的范围完全由其实际 Bounds 决定。

### 3. 使用精确发射位置替代 Shape 区域发射

取消 `ParticleSystem.Shape` 作为光点位置的来源。

1. 关闭 Shape 的自动发射区域。
2. 以 `targetParticleCount / lifetime` 计算目标发射速率。
3. 使用非暂停时间累积发射额度，达到整数额度时发射光点并保留小数余量。
4. 每个光点通过 `ParticleSystem.EmitParams` 写入精确位置。
5. 在世界 Bounds 中采样后转换为粒子系统局部坐标，再以局部模拟方式发射，使光点保持随对象移动。

这种方式消除“世界 Bounds → Shape scale → 层级缩放”的多重换算，并避免 Shape 覆盖空白区域。

### 4. 范围变化与旧粒子清理

以下情况发生时，重新构建粒子范围并清空已有粒子：

1. 参与范围的 Renderer 集合发生变化。
2. 指定视觉根节点、显式 Renderer 列表或对象尺寸发生变化。
3. Renderer 启用状态、对象激活状态或 Sprite 发生变化。

清空后按新范围继续发射，避免旧范围中的存活粒子在视觉变化后暂时出现在对象外部。

### 5. KC043 回归样本

扩展 `KC043_IgnoreTimeRewindParticleVisual`：

| 样本 | 目的 |
| --- | --- |
| 远端隐藏子 SpriteRenderer | 验证未激活的子 Renderer 不会扩大光点生成范围。 |
| 分离的双 SpriteRenderer | 验证光点只会落在两个 SpriteRenderer 各自 Bounds 内，不会出现在中间空白区。 |
| 显式范围 Renderer | 验证复杂 prefab 可由 Inspector 指定精确的粒子覆盖集合。 |

每个样本显示：参与 Renderer 数、总世界面积、密度和目标同时存在光点数。必要时为选中样本提供 Gizmo，绘制参与范围的 Bounds，辅助排查 prefab 层级。

## 验证计划

### 自动/运行时验证

1. 在运行时读取每个绿色粒子的世界坐标。
2. 验证每个粒子均位于至少一个参与范围 SpriteRenderer 的 Bounds 内。
3. 对单一 Renderer、多 Renderer、分离 Renderer、隐藏子节点、非均匀缩放和翻转对象分别执行验证。

### 功能验证

1. 确认光点不会超出单一 SpriteRenderer 的水平或垂直范围。
2. 确认分离 Renderer 之间的空白区没有光点。
3. 确认密度仍按参与 Renderer 总世界面积成比例变化。
4. 确认密度为 `0` 时原有绿色脉冲发光不受影响。
5. 确认对象禁用、移除 `IgnoreTimeRewind` 或销毁时，光点立即停止并清空。
6. 确认回溯与死亡冻结期间，光点仍使用非暂停时间生成和淡出。

### 性能验证

1. 确认发射累积器与 `EmitParams` 不在稳定运行时产生明显 GC 峰值。
2. 多个回溯免疫对象同时显示时，Console 无异常，粒子数量受现有最大数量保护。

## 预期文件变更

| 文件 | 变更 |
| --- | --- |
| `Assets/Common/Scripts/Rewind/IgnoreTimeRewindVisual.cs` | 收紧参与范围的 Renderer、改为按 Renderer 精确采样与 EmitParams 发射、处理范围变更清理。 |
| `Assets/KnowledgeChecks/Checks/KC043_IgnoreTimeRewindParticleVisual/Editor/KC043IgnoreTimeRewindParticleVisualBuilder.cs` | 新增范围隔离和分离 Renderer 回归样本。 |
| `Assets/KnowledgeChecks/Checks/KC043_IgnoreTimeRewindParticleVisual/Scenes/KC043_IgnoreTimeRewindParticleVisual.unity` | 由 Builder 重建后的回归教学场景。 |
| `Assets/KnowledgeChecks/Checks/KC043_IgnoreTimeRewindParticleVisual/README.md` | 补充新样本、范围规则和验证方式。 |
