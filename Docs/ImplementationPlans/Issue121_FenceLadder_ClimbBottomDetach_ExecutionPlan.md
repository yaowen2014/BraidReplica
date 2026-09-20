# Issue #121：Fence / Ladder 下边界退出攀爬执行计划

GitHub Issue：[Issue #121](https://github.com/yaowen2014/BraidReplica/issues/121)

## 目标

玩家向下攀爬并到达 `Fence` 或 `Ladder` 的 `ClimbableZone` 下边界时：

- 若下方没有实体地板，也必须退出攀爬状态并自然下落。
- 若下方有实体地板，维持现有的退出与落地行为。
- 攀爬区域内的上下移动、跳离与侧向脱离行为不回归。

## 根因分析（更新）

`Fence` 与 `Ladder` 都通过 `ClimbableZone` 和 `PlayerController` 的同一套攀爬逻辑运行，问题不在两个 Prefab 的单独配置。

相关代码位于 `Assets/Common/Scripts/Characters/PlayerController.cs`：

1. `FixedUpdate()` 在玩家攀爬时先调用 `TryDetachFromClimbAtBottom()`，该方法负责判断本物理帧是否应脱离攀爬。
2. `ConstrainClimbVelocityToZoneBounds()` 仍独立处理下边界：接近 `activeClimbZone.GetBottomY()` 时，会将下行速度改为“剩余距离 / `Time.fixedDeltaTime`”，并在边界处吸附玩家。
3. 两套逻辑没有共用同一个下边界越界判定。只要某个物理帧先进入速度约束分支而未退出，玩家就会以被缩小的速度继续攀爬。

因此当前表现为：

- 接近 Fence/Ladder 下边界时，攀爬速度先按剩余距离降低；
- 玩家会出现一段“缓慢向下爬、但仍未退出攀爬”的状态；
- 在速度归零或后续帧命中退出条件前，攀爬分支持续将 `body.gravityScale` 设为 `0`。

根本问题是“退出攀爬”和“限制下行速度”分别决定下边界行为，造成先减速、后退出的竞争路径。

## 修复方案

### 1. 建立唯一的下边界越界判定

在 `PlayerController` 中新增或提取一个内部辅助判定，统一使用：

- 当前玩家 `ClimbBounds.min.y`；
- 当前 `ClimbableZone.GetBottomY()`；
- 实际请求的下行攀爬速度；
- `Time.fixedDeltaTime`；
- 小范围浮点容差。

该判定的语义是“本物理帧是否会到达或越过攀爬区下边界”，而不是等玩家被慢速吸附后再判断。

### 2. 在约束速度前立即退出

修改 `TryDetachFromClimbAtBottom()`：

- 保留当前“按下且下方为实体攀爬阻挡面”时的退出路径；
- 下方无实体地板时，只要统一判定显示本帧会到达/越过攀爬区下边界，立即退出；
- 该判断必须发生在 `ConstrainClimbVelocityToZoneBounds()` 之前。

目标：玩家接近下边界时保持正常攀爬速度，在应离开时直接切换为下落，而非先减速。

### 3. 移除下边界的慢速吸附分支

修改 `ConstrainClimbVelocityToZoneBounds()`：

- 保留上边界的速度限制和吸附逻辑；
- 移除有限下边界的“剩余距离 / 物理帧时长”降速与 `SnapPlayerBottomToY()` 处理；
- 下行越界由步骤 1、2 的统一退出判定独占处理。

目标：彻底消除下边界附近的慢速攀爬路径，避免未来改动再次让速度约束抢先于状态退出生效。

### 4. 复用现有无方向退出流程

底部离开不应产生横向弹力。继续复用：

- `QueueClimbDetach(0)`
- `ApplyQueuedClimbDetach()`
- `StopClimbing()`

这样会统一恢复重力、清理 active zone、恢复单向平台碰撞，并把横向速度设为零；随后正常空中物理接管下落。

### 5. 保留现有边界与其他退出语义

不修改：

- `ClimbableZone.GetBottomY()` 与 Collider 边界定义；
- `ConstrainClimbVelocityToZoneBounds()` 的上边界约束；
- 跳离攀爬区的逻辑；
- `Fence` 的横向边界脱离逻辑；
- `Ladder` 的横向输入退出逻辑；
- 进入攀爬和 partial-overlap 水平对齐逻辑。

## 实施步骤

1. 在 `PlayerController` 增加统一的下边界越界辅助判定及所需容差。
2. 调整 `TryDetachFromClimbAtBottom()`，使其在施加/约束攀爬速度前，根据实体支撑面或下边界越界结果直接退出。
3. 删除 `ConstrainClimbVelocityToZoneBounds()` 的下行慢速吸附逻辑，仅保留上边界约束。
4. 在现有 Prefab/场景状态下验证，不重新构建 KC 场景。

## 验证清单

1. `Fence` 下方无地板：接近下边界前保持正常攀爬速度；到达下边界后立即退出攀爬，重力恢复并自然下落。
2. `Ladder` 下方无地板：接近下边界前保持正常攀爬速度；到达下边界后立即退出攀爬，重力恢复并自然下落。
3. 两类攀爬区内：未到下边界前可稳定上下攀爬，不提前减速或退出。
4. 下边界有实体地板：退出后正常落地，不穿透地面。
5. Fence 的左右侧进入与主动侧向离开不回归。
6. Ladder 的横向退出、跳离以及单向平台向下穿越不回归。
7. 脚本可正常编译，且 `git diff --check` 通过。

## 预计改动范围

- `Assets/Common/Scripts/Characters/PlayerController.cs`
- `Docs/ImplementationPlans/Issue121_FenceLadder_ClimbBottomDetach_ExecutionPlan.md`

不修改 Fence、Ladder 或 ClimbableZone 的 Prefab 配置，也不重新构建 KC 场景。
