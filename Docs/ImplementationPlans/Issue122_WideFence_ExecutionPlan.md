# Issue #122：超宽 Fence 执行计划（2–80 单位）

## 对应 Issue

- [#122 feat: 新增支持 80 单位宽度的超宽 Fence 预制体](https://github.com/yaowen2014/BraidReplica/issues/122)

## 背景与目标

现有 `Assets/Common/Prefabs/Environment/Fence.prefab` 使用
`VariableWidthFence`：以 `Fence_Full` 作为主体，从右侧运行时裁切，并在需要时显示
`Fence_Long_RightEdge`。

本次新增独立的超宽 Fence 系统，满足：

1. 宽度支持所有整数档位 `2~80`；
2. 左侧通过多个完整 `Fence_Full` 段拼接，右侧由裁切 TailFence 收尾；
3. 完整段之间、完整段与 TailFence 之间具有可配置的水平重叠，以消除视觉接缝；
4. TailFence 复用当前 `Fence.prefab` 与 `VariableWidthFence`，不在超宽脚本中重复实现裁切和右封边；
5. 父级 WideFence 的碰撞体严格覆盖最终可见范围；
6. 不改变已有 `Fence.prefab` 的 `6~13` 档视觉、右封边位置、攀爬和碰撞行为。

## 已完成的基础调整

`VariableWidthFence` 已完成以下调整：

1. `WidthUnits` 的最小值由 `6` 扩展为 `2`，最大值仍为 `13`；
2. `RightEdge` 仍在 `widthUnits <= 12` 时显示，`13` 档隐藏；
3. 右封边位置使用从 6 到 12 的非限制线性插值：

```text
t = (widthUnits - 6) / 6
rightEdgePosition = LerpUnclamped(width6RightEdgePosition, width12RightEdgePosition, t)
```

因此：

- `6~12` 保持已有校准位置不变；
- `2~5` 会按同一“每个 width unit 的位移”继续向左外推；
- 现有 prefab 参数下，`widthUnits = 2` 时主体裁切宽度约为 `104 px`，高于
  `minBodyWidthPixels = 16`，可以安全生成。

## 宽度拆分规则

### 定义

```text
W = WideFence.widthUnits             // 目标逻辑宽度，范围 2~80
F = fullSegmentWidthUnits = 12       // 每个左侧完整段的逻辑有效贡献
N = fullSegmentCount                 // 左侧完整段数量
T = tailWidthUnits                   // TailFence 的宽度，范围 2~13
```

### 计算公式

```text
N = floor((W - 2) / 12)
T = W - N * 12
```

该公式保证 `T` 恒处于 `2~13`，覆盖所有 `2~80` 的整数宽度，不存在宽度空档。

| 目标宽度 W | 完整段 N | TailFence 宽度 T |
| ---: | ---: | ---: |
| 2 | 0 | 2 |
| 13 | 0 | 13 |
| 14 | 1 | 2 |
| 20 | 1 | 8 |
| 25 | 1 | 13 |
| 26 | 2 | 2 |
| 80 | 6 | 8 |

`fullSegmentWidthUnits = 12` 是关卡设计使用的逻辑有效贡献，不是原始图片未经重叠时的
Unity 世界宽度。实际拼接位置须以 SpriteRenderer 的真实可视边界和重叠配置决定。

## Prefab 结构

新增 `Assets/Common/Prefabs/Environment/WideFence.prefab`：

```text
WideFence
├── BoxCollider2D
├── ClimbableZone
├── VariableWidthWideFence
└── VisualRoot
    ├── FullSegments
    │   ├── FullSegment_1
    │   ├── FullSegment_2
    │   └── ...
    └── TailFence (嵌套 Fence.prefab 实例)
        └── VisualRoot
            ├── FullFence
            └── RightEdge
```

说明：

1. `FullSegments` 中的每个子节点使用未裁切的 `Fence_Full`；
2. `TailFence` 是当前 `Fence.prefab` 的嵌套实例，复用其 `VariableWidthFence`；
3. TailFence 内部的 `BoxCollider2D` 和 `ClimbableZone` 禁用，WideFence 根节点是唯一有效的
   碰撞和攀爬区域；
4. TailFence 是预置并复用的子实例，重建时不可销毁；
5. 仅 `FullSegments` 下的动态完整段需要在重建前清理；
6. 所有可视内容位于父级 `VisualRoot` 下，以便统一计算最终边界。

## 新增组件：VariableWidthWideFence

新增：

1. `Assets/Common/Scripts/Environment/VariableWidthWideFence.cs`
2. `Assets/Common/Scripts/Environment/VariableWidthWideFence.cs.meta`
3. `Assets/Common/Prefabs/Environment/WideFence.prefab`
4. `Assets/Common/Prefabs/Environment/WideFence.prefab.meta`

组件沿用 `VariableWidthFence` 的 `ExecuteAlways`、编辑器延迟重建和实际视觉边界计算理念。

### Inspector 配置

| 字段 | 用途 | 默认值 / 约束 |
| --- | --- | --- |
| `widthUnits` | WideFence 的目标逻辑宽度 | `2~80`，默认 20 |
| `fullSegmentWidthUnits` | 一个完整左段的逻辑有效贡献 | 12 |
| `horizontalOverlapWorldUnits` | 相邻可视段的世界坐标重叠量 | Inspector 校准 |
| `fullSprite` | 左侧段使用的 `Fence_Full` | 图集对应 Sprite |
| `tailFence` | 预置的嵌套 `Fence.prefab` 实例 | 必填 |
| `heightUnits` | 目标高度，同步给 TailFence | 复用当前 Fence 语义 |
| `sortingLayerName` / `sortingOrder` | 左侧完整段的排序 | 与 TailFence 一致 |
| `autoUpdateCollider` | 是否按实际视觉更新根碰撞体 | 开启 |

`VariableWidthWideFence` 不持有 Tail 的裁切像素、右封边 Sprite 或右封边位置配置；这些都由
嵌套 TailFence 自己的 `VariableWidthFence` 负责。

## 重建与拼接流程

`Rebuild()` 应按以下顺序执行：

1. 解析 `VisualRoot`、`FullSegments`、嵌套 TailFence、`BoxCollider2D`、`ClimbableZone` 和
   `fullSprite`；
2. Clamp `widthUnits` 至 `2~80`，并确认 `fullSegmentWidthUnits` 为 12；
3. 使用宽度拆分公式计算 `N` 与 `T`；
4. 设置 TailFence 的 `VariableWidthFence.WidthUnits = T`，并同步 `HeightUnits`；
5. 仅清理上次生成的 `FullSegments` 子节点；不销毁 TailFence，也不干预其运行时生成的 Sprite；
6. 创建 `N` 个完整 `Fence_Full` 段，统一同步 Sorting、颜色、材质、翻转、Mask、缩放和旋转；
7. 基于每个段的真实 Renderer 可视边界定位：
   - 每个后续完整段的可视左边缘 = 前一段的可视右边缘 - `horizontalOverlapWorldUnits`；
   - TailFence 的可视左边缘 = 最后完整段的可视右边缘 - `horizontalOverlapWorldUnits`；
   - 当 `N = 0` 时，TailFence 作为唯一可视段定位；
8. TailFence 的根 Transform 位置必须根据其最终可视边界反算，不能假设其根节点、
   `VisualRoot` 或 Sprite pivot 就是可视左边缘；
9. 收集父级 `VisualRoot` 下所有启用的 `SpriteRenderer`，转换到 WideFence 根节点局部空间后合并边界；
10. 用合并边界更新父级唯一 `BoxCollider2D.size` 与 `BoxCollider2D.offset`。

## TailFence 行为边界

TailFence 的宽度为 `2~13`，直接使用当前 `VariableWidthFence`：

```text
cropWidthPixels = (13 - tailWidthUnits) * cropWidthPerUnitPixels
                  + fixedCropBorderWidth
```

TailFence 继续拥有如下行为：

1. 高度裁切；
2. 运行时生成主体与 RightEdge Sprite；
3. `2~12` 显示 RightEdge；
4. `2~5` 按 6→12 的校准位移向左外推 RightEdge；
5. `6~12` 保持既有 RightEdge 校准；
6. `13` 隐藏 RightEdge；
7. 自身生成 Sprite 的创建与销毁。

因此超宽组件只负责编排，Tail 的裁切与右侧收尾实现始终来自当前 Fence 系统。

## 验证计划

### TailFence 单体

- [ ] 分别验证 `widthUnits = 2、5、6、12、13`；
- [ ] 2–5 档 RightEdge 每降低 1 档均按既有位移向左移动；
- [ ] 6、12、13 档与当前单独放置的 `Fence.prefab` 显示、RightEdge 和碰撞体结果一致；
- [ ] 2 档主体未触及最小裁切宽度，RightEdge 与主体没有脱节。

### WideFence 组合

- [ ] 验证宽度 `2、13、14、20、25、26、80` 均可生成；
- [ ] 验证对应的完整段数与 Tail 宽度符合宽度拆分表；
- [ ] 调整 `horizontalOverlapWorldUnits` 后，完整段之间、完整段与 TailFence 之间都会重建；
- [ ] 默认校准值下，所有接缝不存在空隙、双重竖边、重复像素或闪缝；
- [ ] 颜色、材质、Sorting、Flip 和高度在所有段保持一致；
- [ ] 父级 `BoxCollider2D` 恰好覆盖所有最终可见内容；
- [ ] 反复调整宽度、启用/禁用 prefab 后，没有残留完整段节点或重复运行时资源；
- [ ] 回归现有 `Fence.prefab` 的 6–13 档，确认未发生视觉或行为变化。

## 非目标

1. 不更换 `FenceSprite.png` 图集；
2. 不批量替换场景中的现有 Fence；
3. 不在 `VariableWidthWideFence` 中复制 `VariableWidthFence` 的裁切和 RightEdge 算法；
4. 不让嵌套 TailFence 产生独立的碰撞或攀爬触发区域。
