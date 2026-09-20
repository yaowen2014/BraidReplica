# KC025 Stomp Bounce Two-Tier Threshold Execution Plan

## 目标

将玩家踩头敌人后的回弹速度规则，从当前“按下落速度动态决定回弹强度”改成“按速度阈值切换两档固定回弹速度”。

本次执行的直接目标是：

1. 废弃当前基于下落速度取值的动态回弹逻辑
2. 保留第一档基础回弹速度配置
3. 新增一个可在 Inspector 中调整的切档速度阈值
4. 新增一个可在 Inspector 中调整的第二档回弹速度
5. 在主线和知识关卡中统一踩头回弹行为

## 问题判断

当前主线和知识关卡中的踩头回弹逻辑，本质上仍然是按下落速度动态决定回弹强度。

主线 `PlayerController` 中当前逻辑为：

`velocity.y = Mathf.Max(minimumStompVerticalSpeed, maxFallSpeedSinceUngrounded);`

这意味着：

1. 玩家回弹速度会随着下落速度连续变化
2. 不满足“低于阈值用第一档，高于等于阈值用第二档”的需求
3. 当前 `maxFallSpeedSinceUngrounded` 及相关缓存逻辑，已经不再符合新的需求方向

知识关卡中的 `KC001PlayerController` 和 `KC002StompEnemy` 也沿用了相同的旧思路，因此必须同步修改，避免主线与验证场景行为分叉。

## 修复原则

1. 旧的“按下落速度决定踩头回弹强度”的逻辑可以整体废弃
2. 回弹速度改为明确的两档固定值，不再连续跟随当前下落速度变化
3. 第一档回弹速度默认复用当前 `minimumStompVerticalSpeed`
4. 第二档回弹速度新增独立配置
5. 新增一个 Inspector 可配置的切档速度阈值
6. 本次只调整“踩头成功后如何设置回弹速度”，不重做踩头判定、敌人死亡、跳跃、重力或时间回溯系统

## 速度口径约定

为了让实现具有稳定性，本次计划建议固定以下口径：

1. “玩家速度”统一解释为：**踩头判定成立瞬间的玩家垂直速度幅值**
2. 只比较垂直速度，不比较水平速度
3. 只在踩头成功这一时刻取值并切档
4. 两档回弹速度都是固定配置值

建议规则：

1. 当 `Abs(CurrentVerticalVelocity) < stompBounceSpeedThreshold` 时，使用第一档回弹速度
2. 当 `Abs(CurrentVerticalVelocity) >= stompBounceSpeedThreshold` 时，使用第二档回弹速度

说明：

1. 第一版优先使用“垂直速度幅值”口径，以减少歧义
2. 若未来业务确认应只使用“向下速度幅值”，可在后续版本再单独调整文档和代码

## 建议实现方案

### 1. 主线 `PlayerController` 调整为两档配置模型

修改：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`

建议保留：

1. `minimumStompVerticalSpeed` 作为第一档回弹速度

建议新增：

1. `stompBounceSpeedThreshold`
2. `highSpeedStompVerticalSpeed`

建议语义：

1. `minimumStompVerticalSpeed`
   - 第一档回弹速度
2. `stompBounceSpeedThreshold`
   - 用于判断是走第一档还是第二档的速度阈值
3. `highSpeedStompVerticalSpeed`
   - 第二档回弹速度

### 2. 重写主线 `BounceAfterStomp()`

修改：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`

当前逻辑：

1. 使用 `maxFallSpeedSinceUngrounded`
2. 通过 `Mathf.Max(...)` 连续决定回弹强度

新逻辑建议改为：

1. 在踩头成立时读取玩家当前垂直速度
2. 取垂直速度幅值
3. 与 `stompBounceSpeedThreshold` 比较
4. 小于阈值时，设置为 `minimumStompVerticalSpeed`
5. 大于等于阈值时，设置为 `highSpeedStompVerticalSpeed`

也就是说，`BounceAfterStomp()` 不再根据当前速度幅值直接生成一个连续结果，而只负责两档切换。

### 3. 保持踩头判定逻辑基本不变

本次不建议扩大修改范围到踩头判定规则本身。

建议保持：

1. `IsStompCollision()` 仍以现有几何接触判定为主
2. 侧撞仍然导致玩家死亡
3. 本次只改变“踩头后回弹速度如何选择”

这样可以降低回归风险，把改动面控制在踩头成功后的回弹处理。

### 4. 废弃主线中与动态回弹强度相关的旧缓存用途

当前主线有：

1. `maxFallSpeedSinceUngrounded`
2. `ResetAirborneFallSpeedCache()`
3. `UpdateAirborneFallSpeedCache(...)`
4. `MaxFallSpeedSinceUngrounded`

这些逻辑原本是为“按下落速度动态决定回弹”服务。

本次建议：

1. 不再让 `BounceAfterStomp()` 依赖 `maxFallSpeedSinceUngrounded`
2. 若确认该缓存已无其他关键用途，则进一步清理相关逻辑
3. 若短期内仍保留字段和方法，也要确保它们不再影响踩头回弹结果

### 5. 同步修改 `KC001PlayerController`

修改：

1. `Assets/KnowledgeChecks/Checks/KC001_MarioPrototype/Scripts/KC001PlayerController.cs`

原因：

1. `KC001` 当前有一套独立踩头实现
2. 它仍然使用旧的 `Mathf.Max(minimumStompVerticalSpeed, maxFallSpeedSinceUngrounded)` 逻辑
3. 如果不改，主线与知识关卡会表现出两套不同踩头手感

建议：

1. 字段命名尽量与主线保持一致
2. 规则完全同步为“速度阈值分两档”

### 6. 同步修改 `KC002StompEnemy`

修改：

1. `Assets/KnowledgeChecks/Checks/KC002_TimeRewind/Scripts/KC002StompEnemy.cs`

原因：

1. `KC002` 的踩头逻辑写在敌人侧
2. 它当前仍然使用 `fallSpeed` 和 `Mathf.Max(...)` 来决定玩家回弹速度
3. 若不修改，它仍会保留旧规则

建议改法：

1. 读取玩家当前垂直速度
2. 取垂直速度幅值
3. 按阈值切两档
4. 将对应档位速度写回给玩家

同时：

1. 移除或停用它对 `playerController.MaxFallSpeedSinceUngrounded` 的依赖

### 7. 清理临时调试日志

当前主线 `PlayerController` 的 `BounceAfterStomp()` 中仍保留临时日志：

1. `Debug.Log(...)`

建议本次一起移除，避免长期污染运行日志。

## 预计改动文件

本次计划预计涉及：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`
2. `Assets/KnowledgeChecks/Checks/KC001_MarioPrototype/Scripts/KC001PlayerController.cs`
3. `Assets/KnowledgeChecks/Checks/KC002_TimeRewind/Scripts/KC002StompEnemy.cs`

本次预计不需要修改：

1. `EnemyPatrol`
2. 玩家跳跃与重力主逻辑
3. 时间回溯系统主逻辑

## 执行步骤

### 1. 先收敛主线规则

先改主线 `PlayerController`：

1. 新增阈值字段与第二档速度字段
2. 重写 `BounceAfterStomp()`
3. 确保主线已完全脱离旧的动态回弹逻辑

### 2. 再同步 `KC001`

原因：

1. `KC001` 与主线结构相似
2. 同步成本最低
3. 适合作为主线规则的镜像验证

### 3. 最后同步 `KC002`

原因：

1. `KC002` 是敌人侧踩头实现
2. 接线方式不同
3. 需要单独确认其速度读取时机和赋值路径

### 4. 回归清理

最后处理：

1. 临时调试日志
2. 不再使用的旧缓存引用
3. Inspector 字段说明与命名一致性

## 验证方案

至少覆盖以下场景：

1. 玩家以低于阈值的速度踩中敌人
   - 确认使用第一档回弹速度

2. 玩家以高于等于阈值的速度踩中敌人
   - 确认使用第二档回弹速度

3. 调整 Inspector 中的 `stompBounceSpeedThreshold`
   - 确认切档行为随阈值变化

4. 调整 Inspector 中的 `highSpeedStompVerticalSpeed`
   - 确认第二档实际回弹速度变化正确

5. 验证不同速度下不会再出现连续变化的回弹结果
   - 即结果只落在两档固定值中

6. 在 `KC002_TimeRewind` 场景中测试踩头与回溯
   - 确认踩头回弹规则与主线一致
   - 确认回溯不破坏该逻辑

7. 验证非踩头碰撞
   - 玩家侧撞敌人仍然死亡
   - 不会误判成踩头

## 风险与注意事项

1. issue 中“玩家速度”的定义存在解释空间，本计划先固定为“踩头瞬间的垂直速度幅值”
2. 若未来确认应只使用“向下速度幅值”，需单独补文档并同步实现
3. `KC002StompEnemy` 位于敌人侧，结构与主线不同，实现时要额外确认它不会保留旧逻辑
4. 本次不更新旧的 `KC025` 旧 PRD 语义，只先按 issue 落代码；后续建议补新的 PRD 或更新旧文档，避免文档与代码口径冲突

## 结论

本次最合理的执行方式，不是继续修补“按下落速度动态回弹”的公式，而是直接切换为：

1. 一个 Inspector 可调的速度阈值
2. 两档固定回弹速度
3. 主线与知识关卡统一使用同一套分档逻辑

这样可以最直接地满足 issue #28，并避免旧的速度缓存逻辑继续影响踩头手感。
