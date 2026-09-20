# Issue #185：简化玩家 IsGrounded 与 Airborne 状态切换逻辑——执行计划（修订版）

关联 Issue：[#185 简化玩家 IsGrounded 与 Airborne 状态切换逻辑](https://github.com/yaowen2014/BraidReplica/issues/185)

## 目标

将 `PlayerController` 的地面判定收敛为单一、可解释的状态机，确保移动、动画、攀爬与调试显示对 Grounded 的结论一致。

最终公开状态为：

```text
IsGrounded = isGrounded
IsAirborne = !isClimbing && !isGrounded
```

`isGrounded` 是唯一的游戏性地面状态来源；动画和其他系统不得再独立通过 Collider Cast 推断 Grounded。

## 状态切换契约

### Grounded → Airborne

满足任一条件时切换：

1. 成功执行跳跃（不是单纯按下空格键）。
2. 当前帧既不存在严格脚底支撑，也不满足原有的连续地面高度容差支撑。

连续地面高度容差仅用于维持已经处于 Grounded 的玩家：当脚底临时离开地面、但原 `HasContinuousGroundSupport(...)` 仍能确认前方连接地面在容差范围内时，玩家继续保持 Grounded。只有该容差也不成立时，才进入 Airborne。

### Airborne → Grounded

必须存在严格的脚底支撑，且玩家并非仍处于本次离地后的上升阶段：

```text
hasBottomGroundContact
&& (velocity.y <= VerticalVelocityTolerance
    || hasObservedAirborneDescent)
```

`hasObservedAirborneDescent` 表示本次空中过程已观察到 `velocity.y <= VerticalVelocityTolerance`。它一旦置为 `true`，会保持到成功落地或状态重置。

该最小历史状态用于处理斜坡落地：玩家已下落，但碰撞响应把速度投影为沿上坡的正 Y 切向速度时，仍能凭严格脚底接触重新进入 Grounded。

Airborne → Grounded **不得**使用连续地面高度容差。空中玩家必须先取得实际的严格脚底接触，不能在地面上方凭前方探测、台阶容差或上一帧状态提前落地。

## 严格脚底支撑定义

`hasBottomGroundContact` 必须同时满足：

- 接触对象有效且未被忽略；
- 接触法线朝向玩家上方，且满足最大可行走坡角；
- 接触点位于玩家碰撞体底边容差内；
- 触发器和非支撑性接触不计入。

这保证从下方穿越单向平台时，即使玩家身体与 EdgeCollider 重叠，也不会错误进入 Grounded。

## 删除与保留的状态

### 删除

| 项目 | 当前职责 | 删除理由与替代方案 |
| --- | --- | --- |
| `hadGroundMovementSupportLastFrame` | 连续支撑、斜坡续接、离地速度修正 | 用状态转换开始时的 `wasGrounded = isGrounded` 取代，不再维护重复的上一帧字段。 |
| `isFollowingSlope` | 识别上坡正 Y 是否属于斜坡跟随 | 斜坡速度只在当前 `isGrounded` 为真时计算，不再依赖历史斜坡标记。 |
| `ClearSlopeFollowState()` 及其调用 | 清除 `isFollowingSlope` | `isFollowingSlope` 删除后不再需要。 |
| `isContinuingSlopeAscent` | 为既有斜坡跟随放行正 Y Grounded | 由 Grounded 状态持续性和当前严格脚底支撑取代。 |
| `canReceiveGroundMovementSupport` | 将速度、连续支撑和斜坡例外混合为放行条件 | 改为显式 Grounded / Airborne 状态转换。 |
| `PlayerController` 私有的 Cast 型 `IsGrounded()` | 攀爬入口的第二套地面推断 | 改为读取唯一的 `isGrounded`，防止两个系统得出不同结论。 |

保留 `PlayerController` 对 `GroundConnectivity2D.HasContinuousGroundSupport(...)` 的调用，但严格限定它只能用于 Grounded 状态的保持。该工具方法仍被 `KC001PlayerController` 和 `EnemyPatrol` 使用。

### 保留

| 状态 | 职责 |
| --- | --- |
| `isGrounded`（由现有 `hasGroundMovementSupport` 迁移/重命名） | 唯一的游戏性地面状态。 |
| `hasObservedAirborneDescent` | 本次空中过程已进入下降阶段的最小历史状态；须支持回溯。 |
| `groundCheckDistance`、`verticalConnectivityTolerance`、`verticalConnectivityProbeInset` | 已 Grounded 时的连续地面高度容差与离散台阶移动参数；不用于 Airborne 落地。 |
| `hasObservedLandingGroundState`、`wasGroundedForLanding` | 仅服务落地音效，不参与 Grounded 判定。 |
| `groundStepTraversalCount` | 离散台阶移动的统计/验证，不参与状态转换。 |

## 实施步骤

1. **建立单一状态 API**
   - 将 `hasGroundMovementSupport` 迁移为 `isGrounded`，并提供唯一的 `IsGrounded` 公开入口。
   - 使 `IsAirborne`、动画、攀爬入口、重力、移动速度和调试显示都从该状态读取。

2. **实现下降观察锁存**
   - 仅在当前处于 Airborne 时，若 `velocity.y <= VerticalVelocityTolerance`，置 `hasObservedAirborneDescent = true`。
   - 成功起跳、成功落地、死亡/重生、组件启停和进入攀爬时清除。
   - 写入并恢复回溯 `Snapshot`。

3. **重写状态转换并保留 Grounded 容差保持**
   - 在状态计算开始时记录 `wasGrounded = isGrounded`。
   - Grounded 分支：成功跳跃时立刻置 Airborne；否则先检查 `hasBottomGroundContact`，不成立时再检查 `HasContinuousGroundSupport(...)`。两者均不成立才置 Airborne。
   - Airborne 分支：仅在“严格脚底支撑 + 当前未上升或已观察下降”时置 Grounded；禁止调用连续支撑作为落地条件。
   - 移除斜坡历史与多层速度放行分支，但保留连续支撑这一项 Grounded 保持条件。

   状态转换的目标结构如下：

   ```csharp
   var wasGrounded = isGrounded;
   var hasStrictBottomSupport = hasBottomGroundContact;
   var hasToleratedContinuousSupport =
       wasGrounded && GroundConnectivity2D.HasContinuousGroundSupport(...);

   if (startedJump)
   {
       isGrounded = false;
   }
   else if (wasGrounded)
   {
       isGrounded = hasStrictBottomSupport || hasToleratedContinuousSupport;
   }
   else
   {
       isGrounded = hasStrictBottomSupport &&
           (velocity.y <= VerticalVelocityTolerance || hasObservedAirborneDescent);
   }
   ```

4. **简化斜坡移动**
   - 仅当最终 `isGrounded == true` 且取得可行走地面法线时，计算斜坡切向 Y 速度。
   - 不再保存或检查 `isFollowingSlope`。

5. **消除重复 Grounded 推断**
   - 移除 `PlayerController` 内部仅供攀爬使用的下射线 `IsGrounded()`。
   - 攀爬入口改为读取单一 `isGrounded` 状态。
   - 保持 `PlayerAnimationValidationDriver` 始终读取 `PlayerController.IsGrounded`。

6. **整理回归面与注释**
   - 删除已失效的重置逻辑、快照字段和说明。
   - 将 `GroundConnectivity2D` 保持为接触与连续连接查询工具；明确其连续连接结果只服务 Grounded 保持，不服务 Airborne 落地。

## 验证计划

在 `KC057_PlayerOneWayPlatformGrounding` 验证：

1. 静止和普通上坡：严格脚底接触存在时持续 Grounded。
2. 按住 D + 跳跃：起跳帧立即 Airborne；上升期间保持 Airborne。
3. 从下方穿越单向平台：玩家身体部分越过 EdgeCollider、脚底仍低于平台时保持 Airborne。
4. 跳跃后落回斜坡：已观察下降后，首次严格脚底接触即恢复 Grounded；随后上坡保持 Grounded，即使切向 `velocity.y > 0`。
5. 原高度容差范围内的小缝、台阶或连接地形：已 Grounded 的玩家继续保持 Grounded。
6. 超出原高度容差的边缘：连续支撑失效的当前帧进入 Airborne。
7. Airborne 玩家接近地面但脚底尚未实际接触时，不能凭连续支撑或高度容差提前 Grounded。
8. 攀爬入口、落地动画、重力切换、回溯恢复均读取同一个 Grounded 状态。
9. 运行项目编译检查与 `git diff --check`。

## 非目标

- 不改变 `GroundConnectivity2D.HasContinuousGroundSupport` 的其他调用方，也不改变 Player 原有的 Grounded 高度容差体验。
- 不改变单向平台的 Collider/Effector 配置或 KC057 场景布局。
- 不把 coyote time、跳跃缓冲等输入容错混入 `IsGrounded`；它们应作为独立的动作授权机制。
