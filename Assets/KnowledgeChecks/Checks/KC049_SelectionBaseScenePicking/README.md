# KC049 — SelectionBase Scene Picking

## 知识点

`[SelectionBase]` 将挂有组件的 GameObject 标记为 Unity Scene View 的点击选择基准。它解决编辑器中“点击子视觉或子 Collider 后，应该回选哪个根节点”的问题。

本项目另提供 Editor-only 的 `Root Box Select`：它为由多个动态子视觉组成的 Ladder、Fence、Moving Platform、One-way Platform 与 Lever 提供根级矩形框选。该工具合并子 `SpriteRenderer` 与 `Collider2D` 的边界，并直接选择组件根节点；不改变游戏运行时的物理、交互或动画行为。

## 构建与验证

1. 在 Unity 菜单运行 `Tools/KC049/Build Or Rebuild SelectionBase Scene`。
2. 打开 `Scenes/KC049_SelectionBaseScenePicking.unity`。
3. 运行 `Tools/KC049/Validate SelectionBase Scene`，检查特性和教学场景结构。

## 操作步骤

1. 在 Scene View 的 Overlays 菜单中显示 `Root Box Select`，并确认其 `Enabled` 开关已开启；也可通过 `Tools/Environment/Root Box Select` 切换。
2. 点击 `Control_CompositeWithoutSelectionBase` 的 `Control_ClickableChild`，确认选中的是子节点。
3. 点击 Ladder、Fence、WideFence、One-way Platform、水平/垂直 Moving Platform 与两种 Lever 的可见子对象或 Collider，确认选中对应根节点。
4. 拖拽框选每个目标，确认 Selection 只保留目标根节点；Ladder 与 One-way Platform 即使只命中局部视觉，也必须选中完整组件根节点。
5. 调整 Ladder 高度、Fence/One-way Platform 宽度或重建 Moving Platform 后，重复第 3、4 步。
6. 关闭 `Root Box Select`，确认拖拽框选恢复 Unity 原生行为。

## 预期与后续

点击回选根节点由 `SelectionBase` 负责；根级矩形框选由启用后的 `Root Box Select` 负责。工具关闭时，不会拦截 Unity 原生框选。
