# Player Climb Zone Grounded Attach Regression Fix Execution Plan

## 背景

在 issue #70 的实现后，地面状态下的攀爬进入逻辑出现了回归：

- 当玩家的碰撞盒已经被 `ClimbableZone` 完整覆盖或已经满足现有攀爬附着条件时
- 按 `W` / `S` 没有进入攀爬状态
- 而是继续表现为水平移动 / 对齐辅助

这与原有设计不符。

## 当前现象

复现场景：

- 玩家处于地面状态
- 玩家 Collider 与栅栏 / 梯子的 `ClimbableZone` 已经充分重叠
- 从现有 `FindBestCurrentClimbZone()` 语义来看，玩家已经满足进入攀爬的条件
- 此时按 `W` / `S`

当前错误表现：

- 没有进入 `BeginClimbing()`
- `W` / `S` 仍然被当作水平对齐输入处理
- 玩家继续左右移动，表现为“明明已经进入可攀爬区域，但仍然不开始攀爬”

## 根因分析

问题来自 `PlayerController` 中新增的“地面附着前必须先精确水平对齐”的判定。

### 相关代码位置

- `Assets/Common/Scripts/Characters/PlayerController.cs`
  - `UpdateClimbState()`
  - `UpdateClimbAlignmentAssist()`
  - `NeedsGroundClimbAlignmentBeforeAttach()`
  - `FindBestCurrentClimbZone()`

### 原有系统语义

原本只要 `FindBestCurrentClimbZone()` 返回非空，就意味着：

- `zone.ShouldAutoAttach(horizontalInput, verticalInput)` 为真
- `zone.MeetsAutoAttachCoverage(playerBounds)` 为真
- `zone.IsWithinAttachSnapRangeX(playerBounds)` 为真

也就是说，原系统已经把“是否允许进入攀爬”定义清楚了。

对于 `CenterOfZone` 类型的攀爬区，允许附着并不等于“玩家 X 必须已经完全等于 `GetClimbAlignmentTargetX()`”。
它只要求玩家在允许附着的横向范围之内。

### 回归原因

issue #70 的实现里新增了 `NeedsGroundClimbAlignmentBeforeAttach()`，使用了如下更严格的条件：

- 只要 `targetX != currentX`
- 就认为还需要继续水平对齐
- 从而阻止 `BeginClimbing()`

这个条件错误地把：

- “允许开始攀爬”

和

- “已经精确对齐到目标 X”

混成了一件事。

结果是：

- 玩家明明已经满足原有附着条件
- 但因为还没完全走到 `GetClimbAlignmentTargetX()`
- 就被继续卡在 alignment assist 流程里
- 导致 `W` / `S` 继续变成水平移动

## 资源配置核对

已核对当前 prefab 配置：

- `Assets/Common/Prefabs/Environment/Ladder.prefab`
  - `horizontalAlignmentMode: 1`
- `Assets/Common/Prefabs/Environment/VariableHeightLadder.prefab`
  - `horizontalAlignmentMode: 1`
- `Assets/Common/Prefabs/Environment/Fence.prefab`
  - `horizontalAlignmentMode: 0`

其中：

- `1` 对应 `CenterOfZone`
- `0` 对应 `ClampInsideZone`

因此这次回归最明显影响的是 `CenterOfZone` 类型攀爬区，但修复方案应统一覆盖 ladder / fence 两类场景。

## 修复目标

恢复以下正确语义：

- 当玩家已经满足 `FindBestCurrentClimbZone()` 的附着条件时，按 `W` / `S` 应立即进入攀爬
- 只有在“部分重叠但尚未满足附着条件”时，才使用 alignment assist 将 `W` / `S` 转为水平移动

## 修复方案

### 1. 移除错误的“精确 X 对齐后才能附着”限制

处理方式：

- 删除或重写 `NeedsGroundClimbAlignmentBeforeAttach()`
- 不再用 `GetClimbAlignmentTargetX()` 与当前 `body.position.x` 是否完全一致，作为阻止进入攀爬的条件

目标：

- 避免把“可附着”错误收紧为“必须精确到目标 X”

### 2. 恢复 `candidateZone != null` 的直接附着语义

处理方式：

- 在 `UpdateClimbState()` 中
- 只要 `FindBestCurrentClimbZone()` 返回非空
- 就允许进入 `BeginClimbing()`

目标：

- 恢复原有的攀爬附着判定结果
- 不再因为额外的地面对齐条件阻断攀爬

### 3. 将 alignment assist 严格限定为 partial overlap 场景

处理方式：

- `UpdateClimbAlignmentAssist()` 只服务于 `FindBestPartialClimbZone()` 这种“尚未满足附着条件，但经过水平移动后可以改善覆盖率”的情况
- 对已经满足 `FindBestCurrentClimbZone()` 的 zone，不再继续保留 assist

目标：

- 保留 issue #70 需要的连续水平对齐能力
- 避免 assist 抢占已经应该进入攀爬的 `W` / `S` 输入

### 4. 保留原有 `SnapHorizontallyIntoClimbZone()` 作为附着后的兜底对齐

处理方式：

- 不修改 `BeginClimbing()` 中的 `SnapHorizontallyIntoClimbZone()`
- 但不再让它前面的“地面附着前精确对齐门槛”阻止进入攀爬

目标：

- 保持现有攀爬进入后的最终位置修正机制
- 同时恢复正确的附着时机

## 预期结果

修复后应满足：

- 玩家 Collider 已经完整或充分进入攀爬区时，按 `W` / `S` 会立即进入攀爬
- 玩家仅部分进入攀爬区时，按 `W` / `S` 会继续以正常地面速度水平对齐
- 一旦达到原有附着条件，玩家即可进入攀爬
- 不影响空中进入攀爬区的现有行为

## 验收标准

- 玩家在梯子 / 栅栏 `ClimbableZone` 内已满足附着条件时，按 `W` / `S` 立即进入攀爬
- 玩家仅部分进入攀爬区时，按 `W` / `S` 不会瞬移，而是持续水平移动到更合适的位置
- 到达可附着条件后，`W` / `S` 可正常触发攀爬
- 不影响 issue #70 想保留的 partial overlap 对齐行为
- 不影响空中附着攀爬的现有逻辑
- 不引入新的脚本编译错误

## 实施范围

本次修复预计只涉及：

- `Assets/Common/Scripts/Characters/PlayerController.cs`

不需要修改 prefab 或 `ClimbableZone` 资源配置。
