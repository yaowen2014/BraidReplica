# Issue #172：AmbushRabbit 陡坡上坡 Jump 状态卡住与回滑修复计划

> 状态：已实施。  
> 前置文档：`Issue172_AmbushRabbitSlopeJumpVelocity_AnalysisAndFixPlan.md`。

## 问题现象

当 AmbushRabbit 在较大坡度上朝上坡方向执行 `HorizontalJump`，在坡面真实接触后可能持续显示：

```text
State: HorizontalJump
Grounded: True
Ground support: True
Velocity X: 从较小正值变为负值，且绝对值持续增大
```

预期为：兔子真实落地后应退出本次 Jump、停止线速度、关闭静止状态下的重力，并稳定留在坡面上。不得因为重力沿坡切向分量而持续向下坡回滑。

## 现有实现

### Jump 生命周期

`AmbushRabbitEnemy` 的普通 Jump 和攻击 Jump 都遵循以下结构：

1. 进入 Jump 时，`EnterState(...)` 将 `hasLeftGroundSinceJumpStart` 重置为 `false`；
2. `UpdateJumpAirborneState()` 在 `HasGroundSupport()` 为 `false` 时才将该标记设为 `true`；
3. `CanExitJumpStateOnLanding()` 要求：
   - `hasLeftGroundSinceJumpStart == true`；
   - `IsGrounded() == true`；
4. `HorizontalJump` / `SmallHorizontalJump` 落地后调用 `ResolveGroundedBehaviour()`；
5. 若玩家仍在跳跃决策范围内，`ResolveGroundedBehaviour()` 会在同一物理帧再次调用 `LaunchGroundJump(...)`。

### 重力抑制范围

`ApplyGroundedStationaryGravityState()` 只会在以下状态且存在真实实体接触时关闭重力并清空速度：

1. `ActiveIdle`；
2. `AttackWindup`；
3. `AttackRecovery`。

`HorizontalJump` 不在该范围内。

## 根因分析

### 1. 用宽松支撑 Cast 判断“已离地”

`hasLeftGroundSinceJumpStart` 当前基于 `HasGroundSupport()` 更新。该方法使用向下 `Collider2D.Cast`，在 `groundCheckDistance`（当前 `0.12`）内命中坡面就会返回 `true`。

陡坡向上跳时，兔子的实体接触可能已经变化，但它始终处于坡面 Cast 范围内。于是：

1. `Grounded=True`：真实接触存在；
2. `Ground support=True`：下方 Cast 也命中；
3. `hasLeftGroundSinceJumpStart=False`：因为 Cast 从未变为 `false`；
4. `CanExitJumpStateOnLanding()` 被生命周期标记阻止，不能退出 `HorizontalJump`。

这解释了“两个地面字段均为 True，但 State 仍是 HorizontalJump”的矛盾组合。

### 2. 落地后同帧重启 Jump

即使某一帧已通过落地条件，普通 Jump 不会先稳定进入 `ActiveIdle`，而是直接运行 `ResolveGroundedBehaviour()`。

当玩家仍位于上坡方向且满足跳跃决策条件时，兔子会在同一物理帧再次进入 `HorizontalJump`，并把 `hasLeftGroundSinceJumpStart` 重置为 `false`。调试面板因此看起来像从未退出 Jump。

### 3. HorizontalJump 中重力继续生效

以上任一情况都会让兔子停留在 `HorizontalJump`。该状态不关闭重力，重力的坡面切向分量会将其拉向下坡：

1. 初始上坡的 `Velocity X` 为正；
2. 速度被重力逐步减小到 `0`；
3. 随后反向为负并持续增大；
4. 形成明显的上坡跳后回滑。

## 修复目标

1. Jump 是否已离地必须以真实实体接触为准，不能用“附近存在支撑”代替。
2. 陡坡上坡跳即使未能形成完整腾空，也必须在回落后退出 Jump，不得永久卡在空中状态。
3. 普通 Jump 落地后至少经过一个短暂稳定期，才能再次进入 AI 地面决策。
4. `Grounded=True` 且处于稳定地面状态时，速度应为 `0` 且不受重力回滑影响。
5. 不改变 `Ground support` 的调试语义；它仍用于表示附近支撑，而非真实接触。

## 执行计划

### 1. 以 IsGrounded 记录真实离地

修改 `UpdateJumpAirborneState()`：

1. 保留 `hasLeftGroundSinceJumpStart`；
2. 将其设为 `true` 的条件从 `!HasGroundSupport()` 改为 `!IsGrounded()`；
3. 保持进入每次 Jump 时重置为 `false`。

效果：正常 Jump 一旦实体接触断开就允许后续落地；仅处于 Cast 范围内不再阻止生命周期推进。

### 2. 为未腾空的陡坡 Jump 提供回退出口

增加一个短暂起跳保护期（建议约 `0.05s`，以常量或明确命名的可配置字段表达）。

在 `CanExitJumpStateOnLanding()` 中，当满足以下条件时也允许退出：

1. `IsGrounded()` 为 `true`；
2. 尚未记录真实离地；
3. 已经过起跳保护期；
4. `body.linearVelocity.y <= 0.01f`，说明本次上升已结束或已开始回落。

该速度条件只服务于“未能离地”的回退路径：它防止刚起跳时因仍有接触而立即退出，同时允许陡坡上被阻挡、最终开始回落的 Jump 正确落地。

### 3. 普通 Jump 落地先稳定，再重新决策

为 `HorizontalJump` 与 `SmallHorizontalJump` 增加短暂的落地决策锁定：

1. 成功落地时，停止速度并明确进入 `ActiveIdle`，不在同一物理帧调用 `ResolveGroundedBehaviour()`；
2. 新增一个独立的落地锁定计时器，例如 `groundedDecisionLockRemaining`；
3. 在锁定期间，`ActiveIdle` 仅保持静止地面状态，不执行新的跳跃决策；
4. 锁定结束后才恢复 `EvaluateActiveGroundedDecision()`；建议初始时长约 `0.10s`，在 KC055/KC038 中校准；
5. 将该计时器纳入 `Snapshot`、`CaptureSnapshot()` 与 `ApplySnapshot(...)`，保证时间回溯一致。

这会让着地至少有一个稳定的物理窗口，避免“退出 Jump 后同帧再次 Jump”。

### 4. 保持 AttackJump 的独立落地链路

`AttackJump` 成功落地后仍直接进入 `AttackRecovery`：

1. 不使用普通 Jump 的 `ActiveIdle` 决策锁定；
2. `AttackRecovery` 已属于静止地面状态，真实接触时会关闭重力并归零速度；
3. 攻击后摇与冷却逻辑保持原有节奏。

### 5. 扩展调试可观测性

临时或常驻增加以下调试字段，便于确认状态机路径：

1. `Has left ground`；
2. `State elapsed`；
3. `Grounded decision lock`；
4. `Velocity Y`。

这些字段与现有 `State`、`Grounded`、`Ground support`、`Velocity X` 一并显示或按现有调试开关提供。

## 验证矩阵

| 场景 | 预期 |
| --- | --- |
| 大坡度、朝上坡方向 HorizontalJump | 真实落地后退出 Jump；速度归零，不持续回滑。 |
| 大坡度、朝下坡方向 HorizontalJump | 正常起跳、落地后稳定，不提前退出。 |
| 平地 HorizontalJump / SmallHorizontalJump | 正常完成离地与落地，不因起跳接触提前退出。 |
| 陡坡上 Jump 未实际腾空 | 保护期后、回落时退出 Jump，不永久卡住。 |
| AttackJump | 真实落地后进入 `AttackRecovery`，不受普通落地锁定影响。 |
| 落地后的玩家仍在跳跃决策范围内 | 先保持锁定期内的静止，再允许下一次决策；不发生同帧重跳。 |
| 时间回溯 | 回到锁定期、空中与落地帧时，计时器、状态、速度与重力一致。 |

## 预计改动范围

1. `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs`
2. `Assets/Common/Scripts/Characters/AmbushRabbitDebugDisplay.cs`
3. `Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab`（若锁定时长配置为序列化字段）
4. `Assets/KnowledgeChecks/Checks/KC038_AmbushRabbitEnemy/Editor/KC038AmbushRabbitEnemyBuilder.cs`（若增加序列化字段）
5. `Assets/KnowledgeChecks/Checks/KC055_SlopeStaticObjectValidation/` 下的诊断脚本、构建器或验证场景。

## 实施记录

已完成以下实现：

1. `hasLeftGroundSinceJumpStart` 改为在 `!IsGrounded()` 时置为 `true`；
2. 从真实底部接触中提取并统一使用坡面法线；
3. 新增 `groundedJumpExitGraceTime = 0.05s`。未腾空 Jump 在保护期结束、仍真实接地且不再沿法线远离地面时可退出；
4. 新增 `groundedDecisionLockDuration = 0.10s` 及可回溯的剩余计时器；
5. 普通 Jump 落地时先进入 `ActiveIdle` 并启动锁定，不再同帧调用地面决策；
6. `AttackJump` 仍直接进入 `AttackRecovery`；
7. 调试标签新增 `Grounded lock` 与 `Velocity Y`，保留 `Has left ground`；
8. Prefab 与 KC038 构建器已同步新参数。

核心运行时验证结果：未腾空但真实接地的 Jump，在保护期前不可退出；保护期后可退出，并进入 `ActiveIdle`、锁定值为 `0.10`、重力为 `0`、线速度为 `0`。

## 完成标准

1. 陡坡上坡方向的兔子不再长期停留在 `HorizontalJump` 且沿坡回滑。
2. 真实落地后可观察到稳定的 `Grounded=True`、速度 `0` 和重力关闭状态。
3. 正常起跳、平地/下坡跳、攻击跳跃与时间回溯均无回归。
4. 调试信息可区分“未实际离地”“正常空中”和“落地锁定”三种 Jump 生命周期阶段。
