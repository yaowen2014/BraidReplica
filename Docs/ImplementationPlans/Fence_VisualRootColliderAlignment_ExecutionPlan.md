# Fence VisualRoot 与 BoxCollider2D 对齐执行计划

## 对应问题

当前 [`Assets/Common/Prefabs/Environment/Fence.prefab`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Environment/Fence.prefab) 还存在两类结构性问题：

1. 可视内容仍然直接挂在 prefab 根节点下，`Visual` 和 `RightEdge` 没有统一的可视根节点
2. `BoxCollider2D` 的尺寸计算仍然基于主体宽度和右封边的近似推算，没有严格贴合屏幕中实际显示出来的 `Visual + RightEdge`

本次目标不是重做宽度裁切公式，而是让 `Fence` 的可视结构与碰撞体边界口径统一。

## 本次执行目标

1. 新增 `VisualRoot` 作为 `Fence` 的统一可视根节点
2. 将原 `Visual` 节点改名为 `FullFence`
3. 将 `FullFence` 与 `RightEdge` 都挂到 `VisualRoot` 下
4. 基于 `VisualRoot` 下实际显示的 `SpriteRenderer` 包围盒重建 `BoxCollider2D`
5. 保证 `VisualRoot` 最终可视包围盒的下边缘与 `BoxCollider2D` 下边缘对齐
6. 保持当前已经校准好的 `WidthUnits`、右侧裁切和 `RightEdge` 插值逻辑不变

## 问题分析

### 1. 当前结构的问题

现在 `Fence.prefab` 的层级仍然是：

1. `Fence`
2. `Visual`
3. `RightEdge`

这种结构的问题是：

1. 可视内容没有统一根节点，不利于后续整体对齐
2. `BoxCollider2D` 只能依赖脚本做近似宽度计算，无法直接以完整视觉结果为基准

### 2. 当前碰撞盒计算的问题

现有 `VariableWidthFence` 的碰撞盒更新流程主要做的是：

1. 用裁切后的主体宽度推算主体右边界
2. 如果显示 `RightEdge`，再把它的理论右侧范围合并进去
3. 只更新 `BoxCollider2D` 的宽度和 `offset.x`

这个口径的问题是：

1. 它没有基于 `SpriteRenderer` 的真实可见边界
2. 它没有统一校正高度与 `offset.y`
3. 当主体 sprite、`RightEdge` 位置或 pivot 发生变化时，碰撞盒很容易偏离真实显示结果

## 实现范围

### 本次包含

1. 新增 `VisualRoot`
2. 将 `Visual` 重命名为 `FullFence`
3. 将 `FullFence` 和 `RightEdge` 重挂到 `VisualRoot`
4. 更新 `VariableWidthFence` 的引用查找逻辑以适配新结构
5. 基于 `VisualRoot` 下实际启用中的 `SpriteRenderer` 重新计算 `BoxCollider2D.size`
6. 基于同一组真实边界重新计算 `BoxCollider2D.offset`

### 本次不包含

1. 不修改 `WidthUnits` 的取值规则
2. 不修改 `CropWidthPerUnitPixels`
3. 不修改 `FixedCropBorderWidth`
4. 不修改 `width6RightEdgePosition / width12RightEdgePosition` 的插值规则
5. 不重做 `RightEdge` 的显示条件

## 详细执行步骤

### 1. 调整 prefab 层级

执行内容：

1. 在 `Fence` 根节点下新增 `VisualRoot`
2. 将原 `Visual` 节点改名为 `FullFence`
3. 将 `FullFence` 与 `RightEdge` 都移动到 `VisualRoot` 下
4. 保持它们当前已经校准好的局部位置不变

产出：

1. `Fence -> VisualRoot -> FullFence / RightEdge`

### 2. 更新脚本引用与兼容逻辑

执行内容：

1. 为 `VariableWidthFence` 增加对 `VisualRoot` 的引用
2. 将主体节点查找从 `Visual` 调整为 `FullFence`
3. 保留对旧名称 `Visual` 的兼容查找，避免旧 prefab 或场景实例失效
4. 如果发现 `FullFence` 或 `RightEdge` 仍在根节点下，自动重挂到 `VisualRoot`

产出：

1. 新旧结构都能被脚本正确识别
2. 保存 prefab 时不会因为旧的自动查找路径导致引用回退

### 3. 保持现有动态宽度逻辑

执行内容：

1. 保留当前运行时主体 sprite 裁切逻辑
2. 保留 `WidthUnits = 13` 时隐藏 `RightEdge`
3. 保留 `WidthUnits = 6~12` 时 `RightEdge` 的插值定位

产出：

1. 这次调整只影响结构和碰撞盒口径，不影响你已经校准好的宽度系统

### 4. 基于真实视觉结果计算包围盒

执行内容：

1. 在 `Rebuild()` 完成主体裁切和 `RightEdge` 显隐/定位后
2. 遍历 `VisualRoot` 下所有启用中的 `SpriteRenderer`
3. 读取每个 renderer 的真实局部包围盒
4. 将这些包围盒统一换算到 `Fence` 根节点局部空间
5. 合并成一组最终可视边界

产出：

1. 一组严格代表实际显示结果的最终视觉包围盒

### 5. 用最终视觉包围盒重建 BoxCollider2D

执行内容：

1. 将 `BoxCollider2D.size.x` 设置为最终视觉包围盒宽度
2. 将 `BoxCollider2D.size.y` 设置为最终视觉包围盒高度
3. 将 `BoxCollider2D.offset.x` 设置为最终视觉包围盒中心 `x`
4. 将 `BoxCollider2D.offset.y` 设置为最终视觉包围盒中心 `y`

产出：

1. `BoxCollider2D` 的宽高和偏移都与最终视觉结果一致

### 6. 保证底边对齐

执行内容：

1. 使用同一组最终视觉包围盒同时驱动 collider 的 `size` 与 `offset`
2. 这样 collider 的下边缘会天然等于视觉包围盒下边缘
3. 不再单独依赖手写高度或近似偏移做底边对齐

产出：

1. `VisualRoot` 的最终可视下边缘与 `BoxCollider2D` 下边缘重合

## 预计改动文件

1. [`Assets/Common/Scripts/Environment/VariableWidthFence.cs`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Environment/VariableWidthFence.cs)
2. [`Assets/Common/Prefabs/Environment/Fence.prefab`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Environment/Fence.prefab)

## 验证标准

1. prefab 层级变为 `Fence -> VisualRoot -> FullFence / RightEdge`
2. `WidthUnits = 13` 时只显示主体，`RightEdge` 不显示
3. `WidthUnits = 6~12` 时 `RightEdge` 显示且位置逻辑保持现状
4. `BoxCollider2D` 的宽高等于当前 `FullFence + RightEdge` 的真实可视范围
5. `BoxCollider2D` 的下边缘与最终视觉下边缘重合

## 风险与注意事项

1. 计算碰撞盒时必须基于启用中的 `SpriteRenderer` 真实边界，不能继续依赖理论宽度推算
2. 旧场景里如果还保留原始 `Visual` 命名，脚本需要兼容迁移，不能直接假定所有实例都已经手动改名
3. 这次不改你已经校准过的宽度参数，避免把碰撞盒调整和宽度校准耦合在一起
