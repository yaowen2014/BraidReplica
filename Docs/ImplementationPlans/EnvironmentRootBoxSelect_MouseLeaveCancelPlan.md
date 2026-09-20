# Root Box Select 离开 Scene View 后残留选择框修复计划

## 问题描述

在 Unity 编辑器中使用 Root Box Select 框选对象时，如果鼠标拖拽到 Scene View 可视范围外再松开左键，选择框会停留在 Scene View 中而不消失。

预期行为：无论鼠标在 Scene View 内还是外部释放，框选操作结束后选择框都必须消失，编辑器不能保留悬挂的拖拽状态。

## 根因

相关实现位于 `Assets/Common/Scripts/Environment/Editor/EnvironmentRootBoxSelection.cs`。

当前状态机在左键按下时把自己的 `controlId` 写入 `GUIUtility.hotControl`，并保存 `dragState`；之后只在同一个 Scene View 收到 `EventType.MouseUp` 时调用 `FinishSelection`，清空 `hotControl` 和 `dragState`。

当鼠标带着左键离开 Scene View 并在外部释放时，`MouseUp` 不会回传给原始 Scene View。因此：

1. `GUIUtility.hotControl` 仍由 Root Box Select 持有；
2. `dragState` 仍被标记为拖拽中；
3. 后续 `EventType.Repaint` 继续进入 `DrawSelectionRectangle`，使旧选择框一直可见。

`EventType.Ignore` 可在 GUI 手势被取消时提供收尾机会。`EventType.MouseLeaveWindow` 也可作为补充信号，但 Unity 仅在没有按住鼠标键时发送它，不能单独覆盖本问题。因此还需要在 Editor 更新中检查鼠标当前悬停的窗口。

## 修复目标

- 鼠标离开 Scene View 或当前 GUI 手势被取消时，立即清理 Root Box Select 自己持有的拖拽状态；
- 正常在 Scene View 内释放时，保持现有框选、点击、Shift 加选和 Ctrl/Cmd 切换选择语义；
- 不抢占 Transform 手柄或其他优先级更高的 Scene View 控件；
- 不引入运行时代码、Prefab 或场景数据变更。

## 实施步骤

### 1. 提取统一的取消方法

新增私有取消方法，接收当前 `SceneView` 与本工具的 `controlId`。

仅当该 `controlId` 确实等于 `GUIUtility.hotControl`、且 `dragState` 属于当前 Scene View 时：

1. 将 `GUIUtility.hotControl` 置零；
2. 将 `dragState` 重置为默认值；
3. 调用 `sceneView.Repaint()` 清除已经绘制的选择框。

该守卫确保不会清理 Unity Transform 工具或其他编辑器控件持有的控制权。

### 2. 补齐离窗与取消事件处理

在 `OnSceneGui` 的事件分派中，为以下事件调用取消方法：

- `EventType.MouseLeaveWindow`；
- `EventType.Ignore`。

离开 Scene View 时取消本次框选，不调用 `FinishSelection`，也不按最后一个窗口内坐标应用部分选择结果。这样避免鼠标仍处于拖拽状态或外部释放时意外修改选择集。

### 3. 在 Editor 更新中检测离开 Scene View

在拖拽状态中保存发起拖拽的 `SceneView` 与本工具取得的 `controlId`，并订阅 `EditorApplication.update`。

每次更新时：

1. 若不存在本工具发起的拖拽，直接返回；
2. 若 `EditorWindow.mouseOverWindow` 仍是发起拖拽的 Scene View，继续等待正常 `MouseUp`；
3. 若鼠标已悬停到其他编辑器窗口或 Unity 窗口外，调用统一取消方法。

这条路径在鼠标仍按下时就取消选择框，因此外部的 `MouseUp` 无需回传给 Scene View。

### 4. 保持已有完成路径

保留 `MouseUp` 分支作为唯一的成功完成路径：它继续依据完整矩形调用 `FindRootsInRectangle` 并通过 `ApplySelection` 更新选择集。

保留 `!Enabled`、Alt 操作、Transform 手柄控制权优先级，以及现有点击碰撞体回退逻辑。

## 验证计划

### 自动/代码验证

1. 编译 Editor 代码；
2. 构造本工具持有的拖拽状态，验证取消方法会将 `GUIUtility.hotControl` 归零并清空 `dragState`，同时不会清理其他控件的控制权；
3. 模拟鼠标悬停窗口从发起拖拽的 Scene View 切换到其他窗口，验证 Editor 更新路径触发相同清理；
4. 模拟 `Ignore`，验证结果相同。

### 手工 Scene View 回归

1. 在 KC051 或 KC049 中执行普通框选并在 Scene View 内松开，确认选择结果正确且选择框消失；
2. 执行框选后拖出 Scene View 再松开，确认选择框立即消失且选择集保持不变；
3. 重复验证 Shift 加选与 Ctrl/Cmd 切换选择；
4. 验证单击 SolidTerrain2D 和框选 SolidTerrain2D 仍可选中；
5. 验证 Move、Rotate、Scale 手柄仍能正常操作；
6. 进入 Play Mode，确认该 Editor-only 功能不影响运行时。

## 完成标准

- 任何鼠标离窗、外部释放或 GUI 取消路径都不会遗留选择框；
- 正常框选的选择结果与修复前一致；
- 选择、Transform 工具和运行时行为均无回归。
