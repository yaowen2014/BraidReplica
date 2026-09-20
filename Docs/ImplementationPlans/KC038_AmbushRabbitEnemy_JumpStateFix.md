# KC038 Ambush Rabbit Enemy Jump State Fix

## 目标

修复 `AmbushRabbitEnemy` 在激活后明明仍与玩家存在水平距离，却持续在 `ActiveIdle` 和 `HorizontalJump` 之间来回切换的问题。

本次修复目标是：

1. 让伏击兔在发起水平跳后，保持 `HorizontalJump` 状态直到真正落地
2. 避免起跳初期因仍处于地面检测范围内而被过早判定为“已落地”
3. 同步修复 `AttackJump` 使用同类退出条件带来的潜在问题
4. 保持时间回溯前后跳跃阶段语义一致

## 问题现象

当前运行中可观察到：

1. 伏击兔进入激活状态后，已经决定朝玩家执行 `HorizontalJump`
2. 但角色并不会稳定保持跳跃推进
3. 而是反复出现：
   `ActiveIdle -> HorizontalJump -> ActiveIdle -> HorizontalJump`
4. 因此视觉上像是在原地抖动切状态，而不是持续向玩家逼近

## 根因分析

### 1. Jump 状态退出条件过早

当前 `HorizontalJump` 和 `SmallHorizontalJump` 的退出条件为：

1. `stateElapsed >= 0.05f`
2. `IsGrounded() == true`

对应代码位于：

1. [AmbushRabbitEnemy.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs:225)

### 2. IsGrounded 只是短距离向下检测

当前 `IsGrounded()` 最终调用：

1. [GroundConnectivity2D.IsGrounded(...)](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/GroundConnectivity2D.cs:9)

该实现本质上是：

1. 让 `Collider2D` 向下做一个短距离 cast
2. 若短距离内仍命中地面法线朝上的碰撞体，则认为接地

### 3. 起跳初期仍可能被判定为 Grounded

在 `LaunchGroundJump(...)` 中，伏击兔虽然已经写入向上的跳跃速度：

1. [AmbushRabbitEnemy.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs:497)

但在起跳后的前几帧：

1. 身体底部通常仍位于 `groundCheckDistance` 的检测范围内
2. 因此 `IsGrounded()` 仍可能返回 `true`
3. 一旦 `stateElapsed` 超过 `0.05f`，就会被误判为“已经落地”

### 4. 状态机会被立即拉回 Idle

一旦误判成立：

1. `HorizontalJump` 会立刻切回 `ActiveIdle`
2. `ActiveIdle` 在接地状态下又会立刻重新执行移动决策
3. 条件仍满足时，就再次发起 `HorizontalJump`

于是形成：

1. `ActiveIdle -> HorizontalJump -> ActiveIdle -> HorizontalJump`

问题本质不是“距离判断错了”，而是“跳跃结束判定没有区分起跳初期的伪接地”和真正落地。

### 5. AttackJump 存在同类风险

当前 `AttackJump` 也使用了同样结构的退出条件：

1. [AmbushRabbitEnemy.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs:241)

因此：

1. 即使当前攻击链路尚未明显暴露问题
2. 它也存在起跳后被过早判定落地、提前进入 `AttackRecovery` 的同类风险

## 修复原则

本次修复采用最小改动方案，不重做整套状态机，只补齐“跳跃是否真正离地过”的语义。

原则如下：

1. 进入跳跃态后，不能仅凭“当前还检测到地面”来认定跳跃已经结束
2. 必须先确认这次跳跃已经真正离地一次
3. 只有在“离地过一次”之后再次接地，才能算真正落地
4. 为避免上升沿误判，落地判定还应结合竖直速度方向
5. 新增的跳跃阶段状态必须进入回溯快照

## 修复方案

### 1. 新增“本次跳跃是否已经离地过”的状态位

建议新增一个布尔状态，例如：

1. `hasLeftGroundSinceJumpStart`

语义：

1. `false` 表示当前跳跃还未确认真正离地
2. `true` 表示当前跳跃已经离地过一次，之后允许进入落地判定

### 2. 进入跳跃态时重置该状态

在以下状态入口中重置该值为 `false`：

1. `HorizontalJump`
2. `SmallHorizontalJump`
3. `AttackJump`

要求：

1. 每次新发起跳跃，都重新开始一次“离地 -> 落地”的生命周期

### 3. 在 Jump 态中先记录“已离地”

在 `HorizontalJump` / `SmallHorizontalJump` / `AttackJump` 的更新逻辑中：

1. 若当前 `!IsGrounded()`
2. 则将 `hasLeftGroundSinceJumpStart = true`

目的：

1. 只要角色真正脱离地面检测范围一次，就标记这次跳跃已经进入空中阶段

### 4. 落地退出条件改为“离地后再次接地”

建议把当前：

1. `stateElapsed >= 0.05f && IsGrounded()`

改为：

1. `hasLeftGroundSinceJumpStart`
2. `IsGrounded()`
3. `body.linearVelocity.y <= 0.01f`

说明：

1. `hasLeftGroundSinceJumpStart` 用来避免起跳初期伪接地误判
2. `IsGrounded()` 用来确认当前确实再次接触地面
3. `body.linearVelocity.y <= 0.01f` 用来避免仍处于上升期时提前结束跳跃

### 5. 同步修复 AttackJump

本次不能只修普通水平跳，`AttackJump` 必须同步改为同样口径。

原因：

1. 否则攻击大跳仍会保留相同缺陷
2. 后续可能出现“攻击前摇结束刚起跳就进入后摇”的异常

### 6. 将新增状态纳入回溯快照

需要把 `hasLeftGroundSinceJumpStart` 写入：

1. `Snapshot`
2. `CaptureSnapshot()`
3. `ApplySnapshot(...)`

原因：

1. 如果回溯时只恢复位置和当前状态，而不恢复该布尔值
2. 那么回溯到跳跃中途后，状态机的落地判断语义会与历史时刻不一致

## 影响范围

本次修复预计影响：

1. `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs`

理论上不应影响：

1. `EnemyPatrol`
2. `PlayerController`
3. `DeadlySurface`
4. `KC038` builder 生成的动画资源与场景结构

## 验证计划

### 1. HorizontalJump 验证

在 `KC038_AmbushRabbitEnemy` 场景中验证：

1. `Rabbit_HorizontalJump` 发起跳跃后，不再立刻切回 `ActiveIdle`
2. 会持续保持 `HorizontalJump` 直到真正落地
3. 落地后才回到 `ActiveIdle`
4. 然后根据玩家位置发起下一次合理决策

### 2. SmallHorizontalJump 验证

验证：

1. `Rabbit_IdleAndSmallJump` 在满足小跳条件时，会持续保持 `SmallHorizontalJump`
2. 不会在起跳初期来回闪回 `ActiveIdle`

### 3. AttackJump 验证

验证：

1. `Rabbit_Attack` 在前摇结束后进入 `AttackJump`
2. 不会刚起跳就被提前切进 `AttackRecovery`
3. 只有真正落地后才进入后摇

### 4. 回溯验证

验证：

1. 回溯到普通跳跃空中阶段时，伏击兔仍保持对应 jump 状态
2. 回溯到攻击跳跃空中阶段时，伏击兔仍保持 `AttackJump`
3. 不会出现回溯后立即错误判定落地的问题

## 建议执行顺序

1. 在 `AmbushRabbitEnemy` 中新增 `hasLeftGroundSinceJumpStart`
2. 改造 `HorizontalJump` / `SmallHorizontalJump` / `AttackJump` 的状态推进逻辑
3. 把新增状态写入回溯快照
4. 重新运行 `KC038AmbushRabbitEnemyBuilder.BuildOrRebuild()`
5. 在 `KC038` 场景中手动验证普通跳跃、攻击跳跃和回溯链路
