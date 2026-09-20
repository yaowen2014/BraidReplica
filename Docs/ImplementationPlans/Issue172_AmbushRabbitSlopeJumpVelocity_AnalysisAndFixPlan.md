# Issue #172：AmbushRabbit 斜坡跳跃状态、Grounded 调试与速度异常分析

> 状态：已实施。  
> 关联：Issue #172（头顶调试信息）、`Issue171_AmbushRabbitLandingHoverFix_ExecutionPlan.md`（斜坡悬浮风险）。

## 问题现象

AmbushRabbit 在斜坡上移动时，头顶调试信息可能持续显示：

```text
State: HorizontalJump
Grounded: True
Velocity X: <绝对值持续增大>
```

预期的游戏表现是：兔子真正落到斜坡后应离开 `HorizontalJump`，进入地面静止状态；此时不应继续受重力沿坡加速，水平速度应收敛为 `0`。

## 当前实现与诊断结论

### 两种不同的“着地”语义

`AmbushRabbitEnemy` 中目前存在两种不同的地面判定：

| 判定 | 实现 | 表示的语义 |
| --- | --- | --- |
| `HasGroundSupport()` | `Collider2D.Cast(Vector2.down, ..., groundCheckDistance)` | 短距离内下方存在可站立表面；可能尚未真实接触。 |
| `IsGrounded()` | `Rigidbody2D.GetContacts()`，并校验接触点位于碰撞体底部附近 | 已存在满足条件的实体碰撞接触。 |

为满足 Issue #172 的斜坡静止调试需求，`IsGroundedForDebug` 当前复用了 `HasGroundSupport()`。因此头顶 `Grounded: True` 目前的准确含义是“下方有地面支撑”，**不是**“刚体已真实落地”。

### 速度持续增大的因果链

1. `HorizontalJump`、`SmallHorizontalJump` 和 `AttackJump` 均通过 `CanExitJumpStateOnLanding()` 决定是否退出跳跃。
2. 该方法要求已经离地过一次、`IsGrounded()` 为真，且 `linearVelocity.y >= landingMinVerticalSpeed`。
3. 在斜坡上，向下 Cast 可能已命中地面（调试显示 `Grounded: True`），但刚体尚未产生符合底部容差的实体接触，所以 `IsGrounded()` 仍为 `False`。
4. 跳跃状态因此不会切回 `ActiveIdle`；`ApplyGroundedStationaryGravityState()` 也不会在 `HorizontalJump` 中关闭重力。
5. 重力在斜坡切向分量的作用下把刚体持续推向下坡，故 `Velocity X` 的绝对值不断变大。

## 关键风险：不能仅把 HasGroundSupport 当作“已落地”

一个表面上最小的改法是：在 `hasLeftGroundSinceJumpStart` 为真后，只要 `HasGroundSupport()` 为真就退出 Jump，并立即切到静止状态。

该方案能让本次调试显示与速度表现快速一致，但**不建议直接实施**。`HasGroundSupport()` 的 Cast 距离当前为 `0.12`，可在兔子仍与坡面有可见间隙时命中。若此时进入静止状态，现有防滑逻辑会关闭重力并清空速度，兔子可能停在半空；这正是 Issue #171 所记录的“落地悬浮”风险。

因此，`Grounded: True => Velocity = 0` 只能在 `Grounded` 表示“真实实体接触”时成立，不能把“附近有支撑”直接等同于“已落地”。

## 推荐修复目标

1. 明确区分“附近有可站立支撑”和“已真实落地”。
2. 兔子只有在真实接触坡面后才退出 Jump、停止速度并关闭静止状态下的重力。
3. 头顶调试信息应能同时说明两类数据，避免再次因命名混淆误判状态。
4. 保持 `hasLeftGroundSinceJumpStart`，避免起跳初期因仍在 Cast 范围内而被提前判定落地。

## 推荐执行计划

### 1. 修正调试字段的语义

将现有单一 `Grounded` 拆为两项：

```text
Grounded: <真实实体接触>
Ground support: <向下 Cast 支撑>
```

具体调整：

1. `Grounded` 重新使用 `IsGrounded()`，仅表示真实落地。
2. 新增只读调试字段，例如 `HasGroundSupportForDebug`，返回 `HasGroundSupport()`。
3. `AmbushRabbitDebugDisplay` 同时显示两项；未来排查斜坡、边缘和跳跃问题时可直接区分“接近地面”与“已经接触”。

### 2. 让静止防滑只建立在真实接触上

调整 `ApplyGroundedStationaryGravityState()`：

1. 静止状态范围仍为 `ActiveIdle`、`AttackWindup` 与 `AttackRecovery`。
2. 关闭重力与清空速度的前提改为 `IsGroundedStationaryState() && IsGrounded()`。
3. 失去真实接触时恢复 `activeGravityScale`，让物理系统继续使刚体贴向坡面。

这一步避免 `HasGroundSupport()` 在空隙中命中时提前冻结刚体。

### 3. 保持 Jump 的真实落地退出条件

`CanExitJumpStateOnLanding()` 继续使用：

1. `hasLeftGroundSinceJumpStart`；
2. `IsGrounded()`；

不再使用垂直速度门槛。斜坡上的真实接触仍可能具有负的 Y 速度；该门槛会让 Jump 状态在已经落地后无法退出。`IsGrounded()` 已限制为底部的真实实体接触，因此可单独作为退出条件，不会将下方 Cast 命中误判为落地。

### 4. 补充可观测信息与回归验证

在 KC055 或 KC038 验证场景中观察：

1. `State`；
2. `Grounded`（实体接触）；
3. `Ground support`（Cast）；
4. `Velocity X`、`Velocity Y`；
5. `gravityScale`；
6. 关键接触点位置和法线（仅开发构建日志或临时诊断）。

验证矩阵：

| 场景 | 预期 |
| --- | --- |
| 斜坡下落接近表面、尚未接触 | `Ground support=True`，`Grounded=False`，保持 Jump 与正常重力。 |
| 斜坡真实落地 | `Grounded=True`，Jump 退出，进入地面状态；速度归零且静止防滑生效。 |
| 平地跳跃落地 | 与斜坡真实落地一致，不提前退出。 |
| 起跳初期 | 即使仍有支撑 Cast，也因尚未离地过而不退出 Jump。 |
| AttackJump | 真实落地后进入 `AttackRecovery`，不提前进入后摇。 |
| 离开平台边缘 | 两项均为 `False`，恢复重力并正常下落。 |

## 预计改动范围

1. `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs`
2. `Assets/Common/Scripts/Characters/AmbushRabbitDebugDisplay.cs`
3. 必要时：`Assets/KnowledgeChecks/Checks/KC055_SlopeStaticObjectValidation/` 下的诊断脚本与场景。

不应修改：

1. `GroundConnectivity2D` 的公共语义；
2. 玩家与其他敌人的接地逻辑；
3. 跳跃初速度、攻击冷却或时间回溯快照结构。

## 实施记录

已完成以下改动：

1. `IsGroundedForDebug` 改为返回 `IsGrounded()`；
2. 新增 `HasGroundSupportForDebug`，返回 `HasGroundSupport()`；
3. 头顶调试标签同时显示 `Grounded` 与 `Ground support`；
4. `ApplyGroundedStationaryGravityState()` 只在静止状态且存在真实实体接触时关闭重力并归零速度；
5. `CanExitJumpStateOnLanding()` 现在在已离地过一次且 `IsGrounded()` 为真时退出，不再检查垂直速度；`hasLeftGroundSinceJumpStart` 保持不变。

后续修正：移除了 `landingMinVerticalSpeed` 序列化字段，以及 Prefab 与 KC038 构建器中对应的废弃配置。该门槛会在斜坡真实接触时因负的切向 Y 速度阻止 Jump 退出。

运行时验证覆盖：

1. 距地面有间隙但 Cast 命中：`Ground support=True`、`Grounded=False`，重力保持开启；
2. 真实接触：两项均为 `True`，重力为 `0` 且速度归零；
3. 空中：两项均为 `False`，Jump 状态与重力保持正常。

## 完成标准

1. 调试信息不再将“附近有支撑”误称为“已落地”。
2. 兔子在斜坡真实落地后不再停留在 `HorizontalJump`，不会继续沿坡加速。
3. 兔子在尚未接触斜坡时不会被提前冻结或悬浮。
4. 平地、大跳、小跳、攻击跳跃、边缘离地及时间回溯行为均无回归。
