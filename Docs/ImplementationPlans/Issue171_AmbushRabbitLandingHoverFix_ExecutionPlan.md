# Issue #171：AmbushRabbit 跳跃落地悬浮修复计划

## 问题现象

AmbushRabbit 在以下跳跃落地后可能出现“飘逸”或悬浮在坡面上方的表现：

1. 大跳：`HorizontalJump`
2. 小跳：`SmallHorizontalJump`
3. 攻击跳跃：`AttackJump`

预期是：兔子应在真实接触坡面后稳定贴地；若离开实体支撑面，应立即恢复重力并正常下落。

## 根因分析

Issue #171 为兔子加入了静止接地防滑逻辑。当前 `ApplyGroundedStationaryGravityState()` 在每个 `FixedUpdate` 中：

1. 使用 `HasGroundSupport()` 判断是否应防滑；
2. 判断成功时将 `Rigidbody2D.gravityScale` 设为 `0`；
3. 同时持续将线速度和角速度设为 `0`。

`HasGroundSupport()` 内部使用向下的 `Collider2D.Cast`，其探测距离是 `groundCheckDistance`（当前为 `0.12`）。该结果只说明“下方附近有可站立地面”，并不等同于“兔子的实体碰撞体正与坡面接触”。

跳跃落地的接触解算、坡面法线以及边缘过渡可能造成短暂的实体接触松开；但 Cast 仍会命中下方坡面。此时防滑逻辑过早关闭重力并反复清空速度，使刚体无法重新贴向坡面，表现为悬浮。

Player 的斜坡方案不会直接复用：Player 仅在确认底部实体接触时关闭重力，且其输入、攀爬、平台补偿和斜坡速度控制属于专用逻辑。AmbushRabbit 只需要借鉴“真实接触才允许防滑”的原则。

## 修复目标

1. 仅在兔子与可站立地面存在真实实体接触时启用静止防滑。
2. 防滑逻辑不得在落地收敛阶段持续覆盖物理解算速度。
3. 静止时仍不沿坡下滑；离开支撑面、跳跃和死亡时仍恢复正常重力。
4. 保持时间回溯时的状态、重力与速度一致性。

## 详细执行步骤

### 1. 收紧防滑接地判定

修改 `AmbushRabbitEnemy.ApplyGroundedStationaryGravityState()`：

1. 将防滑条件从 `IsGroundedStationaryState() && HasGroundSupport()` 改为 `IsGroundedStationaryState() && IsGrounded()`。
2. 复用 `IsGrounded()` 的实体接触判定：只接受非 Trigger、非角色对象、位于 Collider 底部容差范围内且法线满足地面条件的接触点。
3. 当不再存在真实接触时，立即将重力恢复为 `activeGravityScale`。

`HasGroundSupport()` 保留给跳跃离地状态与一般决策使用；它不再作为关闭重力的依据。

### 2. 不再由防滑逻辑持续清空速度

从 `ApplyGroundedStationaryGravityState()` 移除每帧：

```csharp
body.linearVelocity = Vector2.zero;
body.angularVelocity = 0f;
```

理由：

1. 大跳/小跳落地路径已经调用 `StopHorizontalMotion()` 或在状态切换时重置速度。
2. 攻击跳跃进入 `AttackRecovery` 时已经使用 `resetVelocity: true`。
3. 让物理接触解算完成最后的贴地收敛，避免防滑逻辑在接触松开时将速度强制归零。

### 3. 保持正确的状态范围

防滑仍仅允许在以下静止地面状态运行：

1. `ActiveIdle`
2. `AttackWindup`
3. `AttackRecovery`

以下状态必须恢复并保持 `activeGravityScale`：

1. `HorizontalJump`
2. `SmallHorizontalJump`
3. `AttackJump`
4. `Dead`
5. 任何失去真实地面接触的情况

### 4. 扩展 KC055 验证

更新 `KC055_SlopeStaticObjectValidation`：

1. 自动或可重复触发大跳、小跳与攻击跳跃。
2. 在落地前后记录：当前状态、`gravityScale`、线速度、真实接触结果、Collider 底部位置以及距下方坡面的距离。
3. 在坡面中段和斜坡/平台边缘分别验证。
4. 保留现有 Key、UsedKey 与 PatrolEnemy 的防滑检查，避免本次修复破坏 Issue #171 的其他目标。

## 验证与回归检查

1. 大跳、小跳和攻击跳跃均可正常落地，不出现可见悬浮或离地静止。
2. 落地后的静止状态仍不沿坡下滑。
3. 将兔子移出坡面支撑后，`gravityScale` 当帧或下一物理帧恢复为 `activeGravityScale`，并开始正常下落。
4. `AttackJump` 起跳时仍保留攻击初速度与正常重力。
5. `Die()` 的死亡抛射仍保留原有重力和初始速度。
6. 时间回溯停在静止接地、跳跃中段、攻击恢复阶段时，位置、速度、重力和状态与历史帧一致。
7. 运行 KC055 并完成 Unity 编译检查及范围限定的 `git diff --check`。

## 预计改动文件

1. `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs`
2. `Assets/KnowledgeChecks/Checks/KC055_SlopeStaticObjectValidation/Scripts/KC055SlopeStaticObjectDiagnostics.cs`
3. `Assets/KnowledgeChecks/Checks/KC055_SlopeStaticObjectValidation/Editor/KC055SlopeStaticObjectBuilder.cs`
4. `Assets/KnowledgeChecks/Checks/KC055_SlopeStaticObjectValidation/Scenes/KC055_SlopeStaticObjectValidation.unity`

## 完成标准

1. 三类兔子跳跃在平面、坡面及边缘落地后均不会悬浮。
2. 兔子处于真实静止接地状态时仍不会沿坡滑落。
3. 空中、离地、攻击跳跃、死亡与时间回溯行为不回归。
