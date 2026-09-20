# VariableWidthOneWayPlatform VisualRoot 对齐修正执行计划

## 对应问题

当前 [`Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab) 还存在两类整体对齐问题：

1. `VisualRoot` 的整体水平位置相对 prefab 根节点偏左，没有以 prefab 的 `X=0` 为视觉中心
2. `VisualRoot` 的整体顶部没有和 `EdgeCollider2D` 的站立顶边对齐

本次目标不是再调整单段之间的拼接关系，而是修正 `VisualRoot` 整体变换，使其在 prefab 坐标系下居中且顶边对齐。

## 本次执行目标

1. 让 `VisualRoot` 下所有子图组成的最终视觉包围盒相对 prefab `X=0` 水平居中
2. 让 `VisualRoot` 下最终视觉包围盒的顶部与 `EdgeCollider2D` 顶边对齐
3. 保持当前已经确认的顶部拼接、水平重叠和中段随机逻辑不变

## 问题分析

### 1. 当前水平偏左的原因

当前 `VariableWidthOneWayPlatform` 的横向生成逻辑已经可以正确生成：

1. `Left`
2. `Middle_*`
3. `Right`

并且相邻段之间已经引入了固定重叠量 `segmentOverlapX = 1.49`。

但现阶段生成流程只保证了“段与段之间如何摆放”，没有在段全部生成完成后，再把整组视觉结果回收到 prefab 的中心坐标。因此：

1. 子图之间的相对位置是对的
2. `VisualRoot` 整体相对根节点的位置仍可能偏左或偏右

### 2. 当前顶部未对齐的原因

当前逻辑已经做到：

1. `Left / Middle_* / Right` 彼此顶部对齐

但这个“顶部对齐”只发生在 `VisualRoot` 的局部空间中，并没有保证 `VisualRoot` 整体的最终顶部与 `EdgeCollider2D` 的站立顶边重合。因此：

1. 子图内部对齐已经成立
2. 整组视觉相对碰撞体仍可能整体偏上或偏下

## 实现范围

### 本次包含

1. 修正 `VisualRoot` 的整体 `localPosition.x`
2. 修正 `VisualRoot` 的整体 `localPosition.y`
3. 在 `Rebuild()` 后基于最终视觉结果回算 `VisualRoot` 对齐
4. 更新 prefab 默认结果并做静态验证

### 本次不包含

1. 不改 `segmentOverlapX`
2. 不改 `Left / Middle_* / Right` 的内部拼接顺序
3. 不改 `width / skinIndex / randomSeed`
4. 不改 `EdgeCollider2D` 生成规则
5. 不重做单向平台碰撞交互

## 详细执行步骤

### 1. 统计最终视觉包围盒

目标：在平台段全部生成完成后，拿到 `VisualRoot` 下实际视觉结果的左右边界和顶部边界。

执行内容：

1. 在 `RebuildVisualsAndCollider()` 完成全部段生成后
2. 遍历 `VisualRoot` 下所有 `SpriteRenderer`
3. 基于每个子图的 `localPosition` 和 `sprite.bounds`
4. 计算整个视觉结果的：
   1. `minX`
   2. `maxX`
   3. `maxY`

产出：

1. 一组代表最终视觉真实包围盒的边界值

### 2. 修正 VisualRoot 的水平居中

目标：让整组视觉结果围绕 prefab 根节点的 `X=0` 对称分布。

执行内容：

1. 根据最终视觉包围盒计算水平中心：
   1. `centerX = (minX + maxX) * 0.5f`
2. 将 `VisualRoot.localPosition.x` 调整为抵消该中心偏移
3. 确保调整后视觉结果的中心线落在 prefab 根节点 `X=0`

产出：

1. `VisualRoot` 整体水平居中

### 3. 修正 VisualRoot 的顶部对齐

目标：让最终视觉顶部与 `EdgeCollider2D` 的站立顶边重合。

执行内容：

1. 以当前平台碰撞顶边高度 `surfaceY` 为目标站立顶边
2. 根据最终视觉包围盒的顶部 `maxY`
3. 计算需要施加到 `VisualRoot.localPosition.y` 的整体偏移
4. 调整后使最终视觉顶部严格对齐到 `surfaceY`

产出：

1. `VisualRoot` 顶部和 `EdgeCollider2D` 顶边对齐

### 4. 保持内部拼接规则不变

目标：避免这次调整影响已经确认过的子图相对关系。

执行内容：

1. 保持当前的顶部拼接逻辑
2. 保持当前的 `segmentOverlapX = 1.49`
3. 保持当前的中段随机规则
4. 只移动 `VisualRoot` 整体，不重新定义各段间距规则

产出：

1. 只修整体对齐，不破坏内部布局

### 5. 回写 prefab 并验证

目标：让 prefab 默认结果直接符合新规则。

执行内容：

1. 更新 [`Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs`](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs)
2. 回写 [`Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab)
3. 验证以下场景：
   1. 当前默认宽度下 `VisualRoot` 水平居中
   2. 当前默认宽度下 `VisualRoot` 顶部与 `surfaceY` 对齐
   3. 改变 `width` 后仍保持成立
   4. 切换不同 `skinIndex` 后仍保持成立

产出：

1. 默认 prefab 对齐正确
2. 动态重建后的结果也对齐正确

## 预计改动文件

1. [`Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs`](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs)
2. [`Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab)

## 验证标准

1. `VisualRoot` 视觉中心对齐 prefab 根节点 `X=0`
2. `VisualRoot` 视觉顶部对齐 `EdgeCollider2D` 顶边
3. `Left / Middle_* / Right` 的顶部对齐关系保持不变
4. `segmentOverlapX = 1.49` 的拼接结果保持不变
5. 更改宽度和皮肤后仍不出现整体偏左或顶边错位

## 风险与注意事项

1. 如果直接移动单个子图而不是 `VisualRoot` 整体，容易破坏当前已经确认过的拼接效果
2. 计算视觉包围盒时必须基于真实 sprite bounds 和子图局部位置，不能只使用段数或理论宽度估算
3. 顶边对齐应以 `surfaceY` 为准，不应额外再推导新的碰撞高度口径
