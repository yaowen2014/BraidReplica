# KC030：修正 PanToRegionLeft 的动态目标跟随执行计划

## 目标

修正 `Region_B_EntryRoom` 的 `PanToRegionLeft` 动态目标计算：当玩家已经越过 B 区的最小合法相机中心时，`TargetCameraX` 必须与玩家 X 相同（并仍受 B 区右边界限制），不得继续保持入场构图偏移。

本计划修正并取代 `KC030_CameraRegionController_DelayedBEntry_RemoveLeftEdgeLock_ExecutionPlan.md` 中 `PanToRegionLeft` 的下列动态目标公式：

```text
playerX - enterFromLeftPlayerOffset + halfViewWidth
```

该公式只应作为“从左侧进入时”的初始构图推导，不应在整个平移期间持续使用。

## 问题原因

当前 `CameraRegionController.UpdatePanToRegionLeft` 每帧按下式更新目标：

```text
TargetCameraX = playerX - enterFromLeftPlayerOffset + halfViewWidth
```

KC030 的 B 区配置为：

```text
leftBound                  = -10
enterFromLeftPlayerOffset  = 5
halfViewWidth              ≈ 8.89
```

因此，B 区平移期间会得到：

```text
TargetCameraX ≈ playerX - 5 + 8.89
              ≈ playerX + 3.89
```

这就是调试 UI 中 `TargetCameraX` 比玩家 X 大约 `3.8` 的原因。

`enterFromLeftPlayerOffset` 的职责是让玩家在 `x = -5` 切入 B 时推导出 B 的最小合法相机中心；它不是普通跟随阶段的持续偏移。

## 正确目标模型

定义：

```text
H       = halfViewWidth
minX    = Region_B.LeftBound + H
maxX    = Region_B.RightBound - H
```

`PanToRegionLeft` 的每帧目标应统一使用 B 区的普通边界跟随模型：

```text
desiredCameraX = Clamp(playerX, minX, maxX)
```

因此：

| 玩家 X | 目标相机 X |
| --- | --- |
| `x = -5`（B 区切入点） | `minX` |
| `x <= minX` | `minX` |
| `minX < x < maxX` | `x` |
| `x >= maxX` | `maxX` |

这保留了 B 区从左入场时的边界构图，同时保证玩家越过最小合法相机中心后，目标立即回归普通的玩家中心跟随。

## 实现范围

仅修改：

- `Assets/Common/Scripts/Camera/CameraRegionController.cs`

不修改：

- B 区的 `leftBound`、`rightBound`、`enterFromLeftActivationOffset`、`enterFromLeftPlayerOffset` 配置；
- `SmoothDamp` 平滑策略、状态完成条件或区域选择滞回；
- `CameraRegionControllerDebugUI` 的显示逻辑（它会自然读取修正后的 `CurrentTransitionTargetX`）。

## 实现步骤

1. 保留 `BeginPanToRegionLeft` 的初始目标计算，以保证玩家在 `x = -5` 进入 B 时初始目标仍为 B 的最小合法相机中心。
2. 修改 `UpdatePanToRegionLeft(float playerX, float playerDeltaX)`：

   ```csharp
   transitionTargetX = ComputeClampedFollowX(currentRegion, playerX);
   ```

   取代当前基于 `ComputeRegionEntryCameraX(...)` 的持续目标计算。
3. 将该 `transitionTargetX` 继续交给既有 `UpdateDynamicTransition(...)`；不改变 `SmoothDamp` 的速度、持续条件或过渡范围逻辑。
4. 使用 KC030 构建器重建场景（脚本本身不要求序列化配置改动，但重建用于行为验证）。

## 验收标准

1. 项目无 C# 编译错误。
2. B 区在 `x = -5` 切入时，状态仍为 `PanToRegionLeft`，且 `TargetCameraX == minX`。
3. 当玩家仍在 B 区且 `playerX <= minX` 时，`TargetCameraX` 保持 `minX`。
4. 当 `minX < playerX < maxX` 时，`TargetCameraX == playerX`，不再存在约 `+3.8` 的偏移。
5. 当玩家到达 B 区右边界的相机限制区时，`TargetCameraX == maxX`。
6. 调试 UI 的目标竖线与标签显示修正后的 `TargetCameraX`；离开 `PanToRegionLeft` 后仍自动隐藏。
7. A → B 的 `-5` 进入门槛、B → A 的 `< -10` 退出规则与 `RecenterToPlayer` 行为不变。

## 验证点

在当前正交相机配置下，`H ≈ 8.89`，B 区的预期值约为：

```text
minX = -10 + 8.89 = -1.11
maxX =  15 - 8.89 =  6.11
```

建议依次检查：

1. `playerX = -5`：目标约为 `-1.11`。
2. `playerX = -2`：目标仍约为 `-1.11`。
3. `playerX = 0`：目标为 `0`。
4. `playerX = 5`：目标为 `5`。
5. `playerX = 7`：目标约为 `6.11`。
