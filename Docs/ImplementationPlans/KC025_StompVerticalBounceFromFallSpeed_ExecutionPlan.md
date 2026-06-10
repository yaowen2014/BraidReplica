# KC025 Stomp Vertical Bounce From Fall Speed Execution Plan

## 目标

修复玩家从高处下落踩中敌人后反弹速度过小的问题，确保踩踏反弹不再使用碰撞解算后已被压扁的 `Rigidbody2D.linearVelocity.y`，而是使用玩家本次离地阶段内累计得到的有效最大下落速度。

本次修复的直接目标是让以下规则真正成立：

`NewVerticalVelocity = Max(minimumStompVerticalSpeed, -CurrentVelocity.y)`

其中 `CurrentVelocity.y` 在工程实现上不再直接读取碰撞回调时刻的刚体速度，而是近似为“本次离地阶段中累计记录到的最大下落速度所对应的负向垂直速度”。

## 问题判断

当前问题的根因判断为：

1. `PlayerController` 已把固定踩踏反弹改成“最小反弹速度”和“当前下落速度反向值”取大值。
2. 但当前实现是在 `OnCollisionEnter2D()` 中调用 `BounceAfterStomp()`，并在其中直接读取 `body.linearVelocity.y`。
3. Unity 在碰撞回调触发时，刚体速度通常已经经过本次接触解算，因此该值不再代表玩家撞上敌人前的真实下落速度。
4. 当前日志已经证明这一点：`问题相关.log` 中记录的 `velocity.y` 仅为 `-0.03678798`，而不是高处落下时应有的明显负值。
5. 结果就是高处踩头场景也会退化成 `minimumStompVerticalSpeed`，看起来像“反弹太小”。
6. 同一个时机问题还影响踩踏判定本身，因为 `IsStompCollision()` 也在用碰撞回调里的 `body.linearVelocity.y` 判断玩家是否处于向下运动。

## 修复原则

1. 踩踏反弹必须使用同一份稳定的离地阶段下落速度缓存，避免继续读取碰撞回调中的解算后速度。
2. 保留当前 PRD 规定的公式，不改 `minimumStompVerticalSpeed` 的配置语义。
3. 不改敌人死亡逻辑、不改水平速度、不扩大到跳跃/重力系统整体重做。
4. 主线逻辑和知识关卡中的重复实现应保持一致，避免验证场景行为分叉。
5. 本次优先修正取值时机，不通过单纯调大配置值掩盖问题。
6. 本次接受一个工程近似：缓存“离地后的最大下落速度”，而不是严格求解“踩踏瞬间的真实撞击前速度”。

## 建议实现方案

### 1. 在玩家侧显式表达 Airborne，并缓存本次离地阶段的最大下落速度

修改：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`

建议新增一个对外只读状态接口和一个内部缓存字段：

1. 建议新增只读属性 `IsAirborne`
2. 若确实需要对外暴露 `IsJumping`，建议仅将其作为 `IsAirborne` 的语义别名，并明确注释“包含走出平台、脱离梯子等非主动起跳离地场景”
3. 建议新增一个内部字段，例如 `maxFallSpeedSinceUngrounded`

建议做法：

1. `IsAirborne` 的判断源应来自玩法层的地面/攀爬状态，而不是动画状态；建议语义为 `!grounded && !isClimbing`
2. 这里的 `grounded` 不建议直接复用 `IsGrounded()` 的简单 `Cast` 结果，而应优先使用 `FixedUpdate()` 内已经算出的连续地面支撑结果，避免边缘场景抖动
3. 在每个有效 `FixedUpdate()` 中，当玩家处于 `IsAirborne` 且 `velocity.y < 0f` 时，执行：
   `maxFallSpeedSinceUngrounded = Mathf.Max(maxFallSpeedSinceUngrounded, -velocity.y)`
4. 当玩家重新落地、开始攀爬、成功踩踏、死亡、开始回溯或结束回溯时，清零该缓存
5. 不再在 `BounceAfterStomp()` 中直接读取碰撞回调时刻的 `body.linearVelocity.y`

说明：

1. 该缓存的目标是规避“碰撞回调读到的是解算后速度”这一核心问题。
2. 该缓存记录的是“本次离地阶段的历史最大下落速度”，不是严格意义上的“踩踏瞬间当前垂直速度”。
3. 第一版修复优先采用这个工程近似，不直接把 `collision.relativeVelocity` 作为主逻辑来源，以保持实现简单且便于在主线与知识关卡中统一。

### 2. 让踩踏判定与反弹消费同一套 Airborne 语义和下落缓存

修改：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`

建议调整为：

1. `IsStompCollision()` 不再依赖碰撞回调中的 `body.linearVelocity.y` 作为主要运动依据，优先使用几何判定，并以 `IsAirborne` 作为状态门槛
2. `BounceAfterStomp()` 直接使用当前缓存的 `maxFallSpeedSinceUngrounded` 计算反弹速度：
   `Mathf.Max(minimumStompVerticalSpeed, maxFallSpeedSinceUngrounded)`
3. 踩踏反弹完成后立即清零 `maxFallSpeedSinceUngrounded`，避免把上一段离地历史带入下一次跳跃或下落

这样做的原因是：

1. 可以保证玩家是否处于空中与踩踏后如何取反弹值，使用的是同一套玩法状态语义。
2. 可以避免 `BounceAfterStomp()` 在碰撞回调里再次读取已经被物理解算修改过的 `body.linearVelocity.y`。
3. 由于缓存的是正向“下落速度幅值”，反弹公式可以直接与 `minimumStompVerticalSpeed` 取大值，逻辑更直观。

### 3. 保持 `minimumStompVerticalSpeed` 语义不变

本次不建议修改：

1. `minimumStompVerticalSpeed` 的字段名
2. `Player.prefab` 中当前最小反弹数值
3. 踩踏接触阈值，例如 `playerBottom + 0.2f`、`enemyCollider.bounds.max.y - 0.15f`

原因：

1. 当前暴露的问题不是配置过小，而是读取速度的时机错误。
2. 继续调配置只能掩盖症状，不能满足 PRD 对“高速下落时反弹更强”的要求。

### 4. 同步修复重复实现

需要同步检查并按同一原则修复：

1. `Assets/KnowledgeChecks/Checks/KC001_MarioPrototype/Scripts/KC001PlayerController.cs`
2. `Assets/KnowledgeChecks/Checks/KC002_TimeRewind/Scripts/KC002StompEnemy.cs`

建议策略：

1. `KC001PlayerController` 直接复用与 `PlayerController` 相同的 `IsAirborne` / `maxFallSpeedSinceUngrounded` 思路，保持独立验证场景行为一致。
2. `KC002StompEnemy` 因为踩踏处理写在敌人侧，建议优先读取玩家 `PlayerController` 暴露的只读状态和缓存值，例如 `IsAirborne` 与 `MaxFallSpeedSinceUngrounded`，而不是继续直接使用碰撞回调时刻的 `playerBody.linearVelocity.y`。
3. 若某个非标准验证对象没有 `PlayerController`，可加一个防御性 fallback，避免空引用，但 fallback 不应成为主路径。

## 预计改动文件

本次计划预计涉及：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`
2. `Assets/KnowledgeChecks/Checks/KC001_MarioPrototype/Scripts/KC001PlayerController.cs`
3. `Assets/KnowledgeChecks/Checks/KC002_TimeRewind/Scripts/KC002StompEnemy.cs`

本次预计不需要修改：

1. `Assets/Common/Prefabs/Characters/Player.prefab`
2. `Assets/Common/Prefabs/Characters/Enemy.prefab`
3. 关卡场景中的踩踏参数配置

## 执行步骤

### 1. 收敛主线 PlayerController 的速度采样来源

先修：

1. 在 `PlayerController` 中补一个基于玩法状态的 `IsAirborne` 只读接口
2. 在 `FixedUpdate()` 中维护 `maxFallSpeedSinceUngrounded`
3. 在踩踏、落地、攀爬、死亡、回溯状态切换时做缓存重置
4. 将 `BounceAfterStomp()` 切到使用该缓存

目标：

1. 让主线玩家踩头时不再依赖碰撞回调中的解算后速度。
2. 让“空中状态”的玩法语义和动画语义脱钩，避免把 Animator 的 `Jump` 状态当作逻辑真源。

### 2. 把同样的修复原则同步到 KC001

原因：

1. `KC001PlayerController` 仍保留了一套独立踩踏实现。
2. 若只修主线，不修 `KC001`，知识关卡会继续表现出与主线不一致的反弹手感。

### 3. 让 KC002 改为读取玩家侧采样值

原因：

1. `KC002StompEnemy` 当前在敌人侧直接读取 `playerBody.linearVelocity.y`，仍然会重复主线同样的问题。
2. `KC002_TimeRewind` 场景使用的是通用 `Player` prefab，因此可以把 `PlayerController` 作为主读取入口。

### 4. 清理临时调试日志

当前 `PlayerController` 中的 `BounceAfterStomp()` 已插入临时 `Debug.Log`。

建议：

1. 修复完成并验证通过后移除该临时日志。
2. 如仍需保留调试能力，应改成显式开关控制，而不是默认常驻输出。

## 验证方案

至少覆盖以下场景：

1. 低速下落踩中敌人，确认反弹速度仍为 `minimumStompVerticalSpeed`
2. 明显高于最小值的高速下落踩中敌人，确认反弹速度高于最小值，并接近本次离地阶段缓存到的最大下落速度
3. 玩家从平台边缘直接走出并下落踩中敌人，确认即使不是主动按跳跃键，也能正确累计下落缓存并得到预期反弹
4. 玩家从梯子脱离后进入下落再踩中敌人，确认 `IsAirborne` 与缓存重置逻辑正确
5. 接近静止或边缘接触时踩中敌人，确认不会出现向下反弹或异常负值
6. 在 `KC002_TimeRewind` 场景中重复踩踏并触发时间回溯，确认修复没有破坏回溯前后状态
7. 确认非踩踏碰撞仍然会触发玩家死亡，不会把侧撞误判成踩头

## 风险与注意事项

1. 若只在碰撞回调中读取 `Rigidbody2D.linearVelocity.y`，问题会继续存在，不能作为可接受修复。
2. 本次缓存值本质上是“本次离地阶段的历史最大下落速度”，不是精确的“踩踏瞬间当前垂直速度”；在未来出现空中弹簧、风场、二次改速等非单调竖直速度系统时，存在过冲风险。
3. `IsJumping` 这个名字容易误导；若业务上必须暴露该名称，需要在代码和文档里明确它的真实语义是 `IsAirborne`。
4. 若验证发现这种工程近似仍与体感目标存在稳定偏差，再考虑升级为更专门的“撞击前速度采集”方案；但第一步不建议直接把逻辑切到 `collision.relativeVelocity`，以免主线语义和知识关卡实现再次分叉。
5. `KC002StompEnemy` 位于敌人侧，接线方式比主线和 `KC001` 更脆弱，实现时需要显式处理“拿不到玩家控制器”的防御分支。

## 边界说明

1. 本次不新增新的空中连击、得分、特效或音效逻辑。
2. 本次不修改敌人 AI、敌人移动方式或敌人死亡表现。
3. 本次不重做玩家跳跃曲线、重力参数或最大下落速度。
4. 本次不通过提高 `minimumStompVerticalSpeed` 数值来替代真正的根因修复。
