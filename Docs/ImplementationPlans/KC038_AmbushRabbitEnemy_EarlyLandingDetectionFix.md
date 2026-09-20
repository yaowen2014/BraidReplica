# KC038 Ambush Rabbit Enemy Early Landing Detection Fix

## 目标

修复 `AmbushRabbitEnemy` 在跳跃移动过程中，明明主体碰撞盒与地面仍有可见间距，却已经被判定为落地并立即再次起跳的问题。

本次修复目标是：

1. 明确区分 `HasGroundSupport` 和 `IsGrounded` 两层语义
2. 防止伏击兔在下落接近地面时提前退出 Jump 状态
3. 保持现有玩家和巡逻敌人的公共接地语义不被顺带改坏
4. 在需要时补充可快速开关的调试日志，便于校准阈值

## 问题现象

当前运行中可观察到：

1. 伏击兔处于 `HorizontalJump` 或 `SmallHorizontalJump` 下落阶段
2. 视觉上它的主体碰撞盒底部和地面之间仍有明显空隙
3. 但状态机已经认为本次跳跃结束
4. 随后立刻回到地面决策，并触发下一次起跳

最终表现为：

1. 伏击兔会在还没真正接地时连跳
2. 跳跃节奏显得发飘，缺少明确落地感

## 根因分析

### 1. 当前 `IsGrounded()` 实际上更像 `HasGroundSupport()`

`AmbushRabbitEnemy.IsGrounded()` 调用：

1. [AmbushRabbitEnemy.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs:679)

最终进入：

1. [GroundConnectivity2D.IsGrounded(...)](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/GroundConnectivity2D.cs:10)

该实现通过：

1. `Collider2D.Cast(Vector2.down, ..., groundCheckDistance)`
2. 只要在 `groundCheckDistance` 范围内扫到法线朝上的地面
3. 就返回 `true`

因此它表达的是：

1. “脚下短距离范围内已有地面支撑”
2. “角色此刻仍可视为接近地面”

而不是：

1. “碰撞盒已经真实接触地面”

按更符合 gameplay 语义的命名，这个判断更接近：

1. `HasGroundSupport()`

而不是：

1. `IsGrounded()`

### 2. 伏击兔的 `groundCheckDistance` 本身允许提前命中

伏击兔 prefab 当前配置：

1. [AmbushRabbitEnemy.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab:181)

当前值为：

1. `groundCheckDistance = 0.12`

这意味着：

1. 只要兔子脚底往下 `0.12` 单位内有地面
2. 即使视觉上还没贴地
3. `HasGroundSupport()` 语义就已经可能成立

### 3. Jump 退出条件把“接近地面”当成“已经落地”

当前跳跃结束条件位于：

1. [AmbushRabbitEnemy.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs:553)

当前条件是：

1. `hasLeftGroundSinceJumpStart`
2. `IsGrounded()`（现语义实际更像 `HasGroundSupport()`）
3. `body.linearVelocity.y <= 0.01f`

问题在于：

1. 当前 `IsGrounded()` 在“脚下 0.12 内探到地面”时就可能为 `true`
2. `body.linearVelocity.y <= 0.01f` 会放过整个下落阶段，不要求已经接近 0
3. 两者组合后，伏击兔会在仍有下落速度、且尚未真实接地时退出 Jump 状态

### 4. 这不是公共 Ground 工具本身的错误

`GroundConnectivity2D.IsGrounded()` 对玩家和巡逻敌人仍有意义，因为它更偏向“地面支撑感知”。

真正不匹配的是：

1. 伏击兔把这套“支撑感知”直接拿来做“跳跃结束判定”

也就是说，问题更接近“使用场景不对”，不是必须重写整个公共接地系统。

## 修复原则

本次修复遵循以下原则：

1. 不直接改变 `GroundConnectivity2D.IsGrounded()` 的全局语义
2. 只收紧 `AmbushRabbitEnemy` 的 Jump 退出判定
3. 将“接近地面支撑”和“真正已落地”拆成两层语义
4. 优先通过可观测数据确认阈值，而不是盲调数值

## 执行计划

### 1. 在伏击兔内拆分 `HasGroundSupport` 和 `IsGrounded`

在 `AmbushRabbitEnemy` 中建议做以下语义调整：

1. 将当前宽松的 cast 判定收口为 `HasGroundSupport()`
2. 新增更严格的 `IsGrounded()`
3. 新增辅助方法，如 `TryGetGroundHitDistance(...)`

语义建议为：

1. `HasGroundSupport()` 继续基于 `Collider2D.Cast(Vector2.down, ..., groundCheckDistance)`
2. `IsGrounded()` 改为真实落地判定
3. `IsGrounded()` 可以基于更严格的最近地面命中距离，或基于 Collider 的真实接触查询
4. 如果采用真实接触方案，可增加“接触点需位于角色底部附近”的容差字段

这样可以形成稳定分工：

1. `HasGroundSupport()` 负责“附近是否有地面支撑”
2. `IsGrounded()` 负责“是否已经真实落地”

### 2. 收紧 Jump 退出条件

修改：

1. `HorizontalJump`
2. `SmallHorizontalJump`
3. `AttackJump`

对应的跳跃结束条件，不再直接使用：

1. 当前宽松的 `HasGroundSupport()` 语义

改为类似：

1. `hasLeftGroundSinceJumpStart`
2. `IsGrounded()`
3. `body.linearVelocity.y >= landingMinVerticalSpeed`

其中：

1. `landingMinVerticalSpeed` 建议是接近 0 的小负值，而不是任意下落速度都通过
2. 例如 `-0.1f` 或 `-0.2f` 量级，最终以实测为准

### 3. 保留 `HasGroundSupport()` 作为一般支撑感知

以下逻辑原则上继续沿用宽松的支撑感知：

1. `ActiveIdle` 地面决策入口
2. `hasLeftGroundSinceJumpStart` 的离地检测

原因是：

1. 这些逻辑更适合“附近存在地面支撑”的宽松定义
2. 真正需要严格精度的只有“Jump 什么时候结束”

### 4. 增加临时调试日志

为避免阈值靠猜，建议加入一组临时日志或 `#if UNITY_EDITOR` 调试输出，记录：

1. 当前 `currentState`
2. `body.linearVelocity.y`
3. 最近一次地面命中距离
4. `CanExitJumpStateOnLanding()` 成立时的关键数据

日志目标是快速回答两个问题：

1. 提前起跳时最近地面命中距离到底是多少
2. 真正落地时合理阈值应设在什么范围

说明：

1. 这组日志应做成易删或易开关的形式
2. 在确认阈值后移除，避免污染常规运行日志

### 5. 不修改公共 GroundConnectivity2D，除非日志证明必须调整

默认不改：

1. [GroundConnectivity2D.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/GroundConnectivity2D.cs:10)

只有在日志证明公共 cast 行为本身存在明显错误时，才考虑进一步收敛公共工具。

当前更合理的预期是：

1. 公共工具保留
2. 伏击兔本地在命名和语义上拆成 `HasGroundSupport()` 与 `IsGrounded()`

## 影响范围

预计改动文件：

1. `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs`

可能增加或修改的字段：

1. `groundedContactBottomTolerance`
2. `landingMinVerticalSpeed`

默认不影响：

1. `PlayerController`
2. `EnemyPatrol`
3. `GroundConnectivity2D`
4. KC038 场景资源与动画资源

## 验证计划

### 1. 日志验证

先用日志确认：

1. 提前退出 Jump 时的 `velocityY`
2. 提前退出 Jump 时的最近地面命中距离
3. `HasGroundSupport()` 与 `IsGrounded()` 首次成立的相对时机

### 2. HorizontalJump 验证

在 `KC038_AmbushRabbitEnemy` 中验证：

1. 普通水平跳下落接近地面时，不再提前切回地面态
2. 只有 `IsGrounded()` 成立后，才退出 `HorizontalJump`
3. 落地后再进入下一次决策

### 3. SmallHorizontalJump 验证

验证：

1. 小跳追击在下落阶段不再提前退出
2. 视觉上能明显看到“落地后再起跳”

### 4. AttackJump 验证

验证：

1. 攻击大跳不会在尚未接地时提前进入 `AttackRecovery`
2. 后摇只在 `IsGrounded()` 成立后触发

### 5. 回溯验证

验证：

1. 回溯到 Jump 空中阶段时，不会因新阈值逻辑导致异常落地
2. 回溯后恢复推进时，Jump 结束条件仍然稳定

## 建议执行顺序

1. 在 `AmbushRabbitEnemy` 中加入最近地面命中距离的调试能力
2. 用 `KC038` 场景复现并记录提前退出 Jump 时的关键数据
3. 在伏击兔内拆分 `HasGroundSupport()` 与 `IsGrounded()`
4. 收紧 `CanExitJumpStateOnLanding()` 的退出条件
5. 验证普通跳、小跳、攻击跳和回溯链路
6. 删除或关闭临时日志，保留最终阈值配置
