# Issue #195：玩家落回下坡后 Grounded 未恢复

- GitHub Issue：[Issue #195](https://github.com/yaowen2014/BraidReplica/issues/195)
- 对应场景：`Assets/KnowledgeChecks/Checks/KC057_PlayerOneWayPlatformGrounding/Scenes/KC057_PlayerOneWayPlatformGrounding.unity`
- 记录日期：2026-09-09
- 状态：待确认实施

## 问题描述

玩家从下坡向右移动时起跳，并在空中及落地后持续按住右方向。玩家落回下坡斜面后，`PlayerController.IsGrounded` 偶发保持为 `False`；预期应在有效落地后恢复为 `True`。

复现起点可重置为 `(-5.52, -0.82)`。该问题不是每次都出现，但多次相同输入下可复现。

## 已观察到的复现结果

相同输入下存在两种结果：

1. 正常结果：角色首次落回坡面时，`IsGrounded` 恢复为 `True`；之后连续 30 个物理帧保持为 `True`，并沿坡面按切线方向移动。
2. 异常结果：角色落向坡面后没有重新进入 Grounded；此时垂直速度已处于下落方向，随后重力继续作用，角色会沿坡继续滑动并最终离开斜坡范围。

因此，问题是空中到坡面的 Grounded 状态重获不稳定，而不是角色从未进入下落阶段。

## 原因分析

`PlayerController.FixedUpdate` 的地面状态转换有两个关键分支：

```csharp
var hasBottomGroundContact = GroundConnectivity2D.HasBottomGroundContact(...);
var hasToleratedContinuousGroundSupport = wasGrounded &&
    GroundConnectivity2D.HasContinuousGroundSupport(...);

var grounded = startedJump
    ? false
    : wasGrounded
        ? hasBottomGroundContact || hasToleratedContinuousGroundSupport
        : hasBottomGroundContact &&
          (body.linearVelocity.y <= GroundingVerticalVelocityTolerance || hasObservedAirborneDescent);
```

当角色处于空中（`wasGrounded == false`）时，重新落地只能通过 `HasBottomGroundContact`；已处于地面的角色才允许使用 `HasContinuousGroundSupport` 的连续支撑容差。

`HasBottomGroundContact` 依赖 `Rigidbody2D.GetContacts` 返回的接触点，并要求接触法线可行走、接触点位于胶囊碰撞体脚底允许范围内。胶囊体落到下坡时，接触创建的时机、接触点位置及法线会随物理帧而变化；偶发情况下该接触未生成或未通过“脚底接触点”筛选，导致 `hasBottomGroundContact == false`。

因为空中重新落地没有使用脚底附近的向下 Cast 作为兜底，控制器不会恢复 `IsGrounded`。而 `IsGrounded == false` 时，角色继续受默认重力影响，问题被放大为沿坡滑离、最终掉出斜坡。

`hasObservedAirborneDescent` 不是本问题的主要阻塞因素：异常样本中的垂直速度已经为下落方向，满足现有的下落语义。修复不应简单移除该门槛，否则会破坏单向平台从下方穿越时不得提前 Grounded 的约束。

## 修复方案

### 1. 建立确定性回归覆盖

在 KC057 中补充下坡右跳场景或 PlayMode 回归：

1. 将玩家重置到 `(-5.52, -0.82)` 并等待其稳定接地。
2. 按住右方向后起跳，空中持续按右；落地后继续按右。
3. 以与 `SafetyGround` 的有效物理接触或近脚底向下检测确认“已落回坡面”。
4. 断言该时刻起连续 30～60 个物理帧 `PlayerController.IsGrounded == true`。

失败日志应同时记录接触体、接触点、法线、`HasBottomGroundContact`、向下 Cast 结果、垂直速度与 `IsGrounded`，避免仅用玩家位置误判为已落在坡面。

### 2. 为空中落地增加严格的支撑兜底

扩展 `GroundConnectivity2D` 的落地支撑检测：

1. 保持现有 `HasBottomGroundContact` 为优先判断，避免改变稳定接触时的行为。
2. 仅当角色由空中进入下落落地阶段时，若接触点判断暂时失败，则从脚底附近向下执行短距离 Cast。
3. Cast 命中必须同时满足：非 Trigger、可行走法线、命中距离位于很小的脚底支撑容差内。
4. 该兜底不能接受角色上升期间或从单向平台下方穿越期间的命中。

支撑距离应基于现有接触偏移/脚底容差校准，而非直接放宽为完整的 `groundCheckDistance`，以免角色在实际悬空时过早进入 Grounded。

### 3. 接入状态机但保持既有语义

在 `PlayerController` 的 `wasGrounded == false` 分支中使用新的“落地有效支撑”结果；已有 `wasGrounded == true` 时，继续沿用当前的直接接触与连续支撑逻辑。

保留以下现有规则：

- 起跳当帧保持非 Grounded；
- 仅下落或已观测下落后才允许空中重新落地；
- 落地后沿坡面的切线速度投影逻辑不变；
- 单向平台的由下向上穿越不得被视为落地。

## 验收与防回归

1. KC057 下坡右跳回归稳定通过，落坡后连续 30～60 帧为 Grounded。
2. 平地、上坡与普通下坡移动仍稳定 Grounded。
3. 玩家离开坡边且脚底不再有有效近距离支撑时，`IsGrounded` 能正确变为 `False`。
4. 单向平台：从下方上穿期间保持 `False`，下落至顶面后恢复 `True`。
5. 运行已有 `GroundConnectivity2D` 与玩家碰撞相关测试，确认无回归。

## 实施顺序

1. 先添加/完善可重复的 KC057 回归与诊断日志。
2. 基于失败帧的 Cast 距离与接触数据确定最小支撑容差。
3. 实现空中落地的短距离 Cast 兜底并接入 `PlayerController`。
4. 补充自动化测试，运行场景和相关测试集。
5. 验证通过后，在 Issue #195 回填修复说明和验证结果。
