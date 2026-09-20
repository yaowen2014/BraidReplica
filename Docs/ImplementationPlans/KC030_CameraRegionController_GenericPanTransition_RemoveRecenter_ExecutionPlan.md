# KC030：统一左右区域切换为恒定速度 PanToRegion 执行计划

## 目标

将 KC030 的区域切换统一为“动态目标 + 恒定速度”的泛化平移模型。

- 从左向右切换时，保留现有 `PanToRegionLeft` 的恒定速度行为；
- 从右向左切换时，不再进入 `RecenterToPlayer` 和 `SmoothDamp` 分支；
- 两个方向均进入新的通用 `PanToRegion` 状态，并使用 MainCamera Inspector 可配置的统一速度；
- 目标仍每帧按照当前区域和当前玩家 X 更新。

## 设计依据

当前实现按方向分叉：

| 切换方向 | 当前状态 | 平滑方式 |
| --- | --- | --- |
| 左 → 右，`AlignRegionLeft` | `PanToRegionLeft` | `MoveTowards` 恒定速度 |
| 右 → 左，`ExitToLeftRule = RecenterPlayer` | `RecenterToPlayer` | `SmoothDamp` |

这会造成同一套相机系统在两个方向上的运动手感不同。统一为泛化平移后：

```text
每帧目标 = ComputeClampedFollowX(currentRegion, playerX)
每帧位移 = MoveTowards(currentCameraX, targetCameraX, speed * deltaTime)
```

左 → 右进入 B 时，B 的延后切入点仍为 `x = -5`，此刻 `ComputeClampedFollowX` 正好返回 B 的最小合法相机中心，因此不改变既有入场构图。

## 范围

涉及：

- `Assets/Common/Scripts/Camera/CameraRegionController.cs`
- `Assets/Common/Scripts/Camera/CameraRegionControllerState.cs`
- `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Scripts/CameraRegionControllerDebugUI.cs`
- `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Editor/KC030CameraRegionControllerBuilder.cs`
- `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Scenes/KC030_CameraRegionController.unity`

不改变：

- 区域边界、重叠选择优先级与 B 区 `-5` 进入 / `< -10` 退出滞回；
- `enterFromLeftActivationOffset`、`enterFromLeftPlayerOffset` 的数据配置；
- 普通 `CenterFollow` 与 `BoundedFollow` 的边界跟随规则；
- `CurrentTransitionTargetX` 调试数据的语义。

## 状态模型迁移

将枚举中的：

```csharp
PanToRegionLeft
RecenterToPlayer
```

替换为：

```csharp
PanToRegion
```

`PanToRegion` 表示任意方向的区域切换平移，不再带有“从左进入”的方向含义。

删除以下专用实现：

- `BeginPanToRegionLeft` / `UpdatePanToRegionLeft` / `CompletePanToRegionLeft`；
- `BeginRecenterToPlayer` / `UpdateRecenterToPlayer` / `CompleteRecenterToPlayer`；
- 仅为 `RecenterToPlayer` 保留的 `SmoothDamp` 分支及其状态切换。

新增通用实现：

```csharp
BeginPanToRegion();
UpdatePanToRegion(playerX, playerDeltaX);
CompletePanToRegion(currentX);
```

## 速度字段迁移

当前字段：

```csharp
panToRegionLeftSpeed
```

应更名为：

```csharp
[FormerlySerializedAs("panToRegionLeftSpeed")]
[SerializeField, Min(0.01f)]
private float panTransitionSpeed = 10f;
```

要求：

1. 引入 `UnityEngine.Serialization` 的 `FormerlySerializedAs`，保留已保存场景中现有速度值；
2. Inspector 显示为 `Pan Transition Speed`，单位为世界单位/秒；
3. `OnValidate` 继续限制最小值为 `0.01`；
4. 构建器改为写入 `panTransitionSpeed = 10f`。

## 过渡启动规则

保留现有方向和规则判定，但把启动动作统一改为 `BeginPanToRegion`：

| 场景 | 原启动动作 | 新启动动作 |
| --- | --- | --- |
| 左 → 右，当前区域 `EnterFromLeftRule = AlignRegionLeft` | `BeginPanToRegionLeft` | `BeginPanToRegion` |
| 右 → 左，前一区域 `ExitToLeftRule = RecenterPlayer` | `BeginRecenterToPlayer` | `BeginPanToRegion` |
| 右 → 左，当前区域 `EnterFromRightRule = RecenterPlayer` | `BeginRecenterToPlayer` | `BeginPanToRegion` |

未配置上述过渡规则的区域切换维持既有普通跟随行为。

## 通用平移模型

`UpdatePanToRegion` 每帧执行：

```csharp
transitionTargetX = ComputeClampedFollowX(currentRegion, playerX);
nextX = Mathf.MoveTowards(
    transform.position.x,
    transitionTargetX,
    panTransitionSpeed * Time.deltaTime);
nextX = ClampCameraToTransitionRange(nextX);
```

完成条件维持以下语义：

1. 玩家当前帧 X 位移接近零；
2. 相机已接近最新 `transitionTargetX`；
3. 保持当前平滑后的相机位置，派生为 `CenterFollow` 或 `BoundedFollow`，不发生位置跳变。

若玩家持续移动或切入其他区域，则保留 `PanToRegion` 并在下一帧使用最新区域和玩家位置重算目标。

## 调试 UI

更新 `CameraRegionControllerDebugUI`：

- 状态文本自然显示 `PanToRegion`；
- 目标竖线的显示条件由 `PanToRegionLeft` 改为 `PanToRegion`；
- 右 → 左切换时也显示 `CurrentTransitionTargetX` 及离屏方向标记；
- 进入普通跟随状态后仍自动隐藏目标竖线。

## 验收标准

1. 项目无 C# 编译错误，KC030 场景可重建和运行。
2. MainCamera Inspector 显示 `Pan Transition Speed`，且旧场景的速度值可无损迁移。
3. A → B 在 `x = -5` 进入 `PanToRegion`，并按配置速度移动。
4. B → A 越过 `< -10` 后进入 `PanToRegion`，不再出现 `RecenterToPlayer` 或 `SmoothDamp` 式减速。
5. 在两个方向上，相机单帧移动距离不超过 `panTransitionSpeed * Time.deltaTime`，且持续移动时目标每帧更新。
6. 切换结束后相机连续进入 `CenterFollow` 或 `BoundedFollow`，不跳变。
7. 调试 UI 在两个方向的 `PanToRegion` 中均展示目标竖线和目标 X；离开该状态后隐藏。
8. B 区 `-5` 进入、`< -10` 退出和其他区域的普通边界跟随保持原样。

## 验证方式

1. 将 `Pan Transition Speed` 分别设为低值（如 `2`）和高值（如 `10`），确认两个方向均按对应速度移动。
2. 从 A 向右进入 B，在 `x = -5` 检查状态、目标竖线和速度。
3. 在 B 中向左越过 `x = -10`，检查状态直接为 `PanToRegion`，目标跟随 A 区的 `ComputeClampedFollowX`。
4. 在两个方向的平移期间持续改变玩家 X，确认目标标记随之更新。
5. 停止玩家，确认相机抵达目标后连续进入普通跟随状态。
