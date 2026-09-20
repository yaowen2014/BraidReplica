# Root Box Select 抢占 Transform 手柄输入修复计划

## 问题概述

在 Unity Scene View 中，选中场景物体后，Move、Rotate、Scale 工具的手柄无法拖拽，导致对象无法通过场景视图移动、旋转或缩放。

经排查，问题不属于对象锁定、Play Mode、编译状态或 Unity 全局工具禁用：编辑器处于 Edit Mode，`Tools.current` 正常，且 `Tools.hidden` 为 `false`。

根因是编辑器扩展 `Root Box Select` 在启用时抢占了所有 Scene View 左键鼠标事件，阻断了 Unity Transform 工具手柄的事件处理。

## 根因

相关实现：`Assets/Common/Scripts/Environment/Editor/EnvironmentRootBoxSelection.cs`。

`EnvironmentRootBoxSelection.OnSceneGui` 当前行为如下：

1. 在 `EventType.Layout` 阶段通过 `HandleUtility.AddDefaultControl(controlId)` 注册默认控制权；
2. 对任意左键 `MouseDown` 创建框选拖拽状态并执行 `Event.Use()`；
3. 对该状态下的 `MouseDrag` 与 `MouseUp` 同样执行 `Event.Use()`。

这段逻辑没有确认鼠标是否正命中 Unity 的 Move、Rotate、Scale 手柄或其他编辑器控制项。因此，只要 `Root Box Select` 启用，Transform 工具就收不到完成拖拽所需的鼠标事件。

该工具的 EditorPrefs 默认值为 `true`，因此新环境或尚未保存该偏好的环境会默认触发此问题。

## 临时恢复办法

在完成代码修复前，可通过以下任一方式恢复原生 Transform 编辑：

1. Unity 菜单选择 `Tools > Environment > Root Box Select`，取消勾选；
2. 在 Scene View 的 `Root Box Select` Overlay 中关闭 `Enabled`。

关闭后，Unity 原生点击、框选与 Transform 手柄编辑均恢复；代价是环境对象的根级框选功能暂不可用。

## 修复目标

在保留环境对象根级框选的前提下，确保 Unity 自带的 Move、Rotate、Scale 手柄及其他优先级更高的 Scene View 控件始终能够接收输入。

## 实施方案

### 1. 仅在本工具获得控制权时开始框选

在 `OnSceneGui` 的 `MouseDown` 分支中，检查该扩展注册的 `controlId` 是否为 `HandleUtility.nearestControl`。

- 若最近控制项不是本工具的 `controlId`，立即返回；
- 不创建 `dragState`，也不调用 `Event.Use()`；
- 让 Unity Transform 手柄、EditorTool 或其他 Scene View 控件按原生流程处理事件。

只有本工具确实取得默认控制权时，才开始记录框选起点并消费事件。

### 2. 将后续拖拽绑定到已取得控制权的手势

继续仅在 `dragState.IsFor(sceneView)` 为真时处理 `MouseDrag`、`MouseUp` 与选框重绘。

这能保证：

- 本工具发起的空白区域点击或拖拽，继续执行根级点击/框选；
- Transform 手柄发起的拖拽从未建立 `dragState`，后续事件不会被本工具截获；
- 不同 Scene View 之间不会共享或误用拖拽状态。

### 3. 保持原有功能边界

不修改以下逻辑：

- `ResolveRoot` 对 Ladder、Fence、WideFence、One-way Platform、Moving Platform、SolidObstacle、Lever 等复合对象的根节点归并；未匹配对象保留 Unity 原生选择结果；
- `FindRootsInRectangle` 对原生矩形拾取结果的保留，以及对白名单复合对象的边界命中补充；
- Ctrl/Cmd 切换选择、Shift 加选语义；
- `SelectionBase` 对普通点击的根节点选择行为；
- 运行时脚本、Prefab、场景序列化数据。

## 验证计划

### 自动/代码检查

1. 编译 Editor 代码，确认无 API 或命名空间错误；
2. 确认 Transform 手柄命中时不会创建 `dragState` 或调用 `Event.Use()`；
3. 确认本工具获得 `nearestControl` 时，原有根级框选路径仍会执行。

### 手工 Scene View 回归

在当前 World3 场景和 `KC049_SelectionBaseScenePicking` 场景中验证：

1. 启用 `Root Box Select`；
2. 选择普通场景对象，分别用 Move、Rotate、Scale 手柄编辑，确认变换可生效；
3. 选择 Ladder、Fence、WideFence、One-way Platform、水平/垂直 Moving Platform、Lever，重复验证三种 Transform 工具；
4. 在空白位置拖拽框选上述环境对象，确认结果只包含对应的根节点；
5. 对环境对象子视觉点击，确认仍能选中预期根节点；
6. 验证 Shift 加选与 Ctrl/Cmd 切换选择；
7. 关闭 `Root Box Select`，确认 Unity 原生框选与对象编辑行为不受影响；
8. 进入 Play Mode 并返回 Edit Mode，确认编辑器功能不引入运行时回归。

## 完成标准

- `Root Box Select` 启用时，任何可编辑对象均可通过 Scene View 的 Move、Rotate、Scale 手柄变换；
- 环境对象根级框选仍然可用且只选择根节点；
- 本工具不再消费属于 Transform 手柄或其他 Scene View 控件的输入事件；
- 不引入运行时代码、Prefab 或场景数据变更。
