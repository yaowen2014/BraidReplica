# Issue #180：巡逻敌人斜坡及边缘转向抖动修复计划

## 问题现象

巡逻敌人在斜坡、墙体和边缘检测的交界区域，可能在相邻物理帧，甚至同一 `FixedUpdate` 内连续收到相反的转向结果。表现为敌人在小范围内快速左右切换方向、无法稳定继续移动。

已知复现示例：`Assets/Scenes/Main/World2/Levels/World2-Hunt.unity` 中，`Enemy (6)` 爬上 Ground 右侧斜坡、碰到墙体后向左折返并开始下坡时发生抖动。该对象使用共享的 `PatrolEnemy` Prefab，并启用了 `PlatformEdgeBehavior.TurnBack`；本问题应覆盖所有复用相同巡逻逻辑的敌人。

## 根因分析

`EnemyPatrol.FixedUpdate()` 当前按以下顺序处理地面巡逻转向：

1. 检查前方是否为不可行走的陡坡，满足时立即调用 `SetFacingDirection()`。
2. 检查前方墙体；无法跨越时立即调用 `SetFacingDirection()`。
3. 若配置为 `TurnBack`，检查前方是否仍有相连地面；没有时立即调用 `SetFacingDirection()`。

这些步骤都通过 `GetFacingSign()` 读取当前 `facingDirection`。因此，墙体或陡坡步骤一旦在本帧中改变了朝向，后续边缘检测就会改用新朝向重新取样。在墙体紧邻斜坡端点的情况下，敌人可先因碰墙从右转左，又立即因左侧地面探测暂时失败从左转右，导致朝向在同一帧被反转两次；后续帧持续重复时便出现抖动。

问题不应通过单纯增加全局冷却时间掩盖：冷却会延迟真实悬崖或墙体折返，也无法确保所有检测在同一帧基于一致的空间方向作出决策。

KC056 运行验证还确认了第二个触发条件：`HasConnectedGroundAhead()` 原本以 `verticalConnectivityTolerance`（默认 `0.1`）比较脚下与前方采样点的高度差。斜坡的前方采样点位于 Collider 前缘之外，正常的坡面高度变化也可能超过该阈值，从而被误判为“前方无连接地面”。这会在下一物理帧再次触发折返；因此除了单帧决策一致性，还需要把连续、可行走坡面的自然高度差与真实台阶/悬崖区分开。

## 修复目标

1. 每个 `FixedUpdate` 中，巡逻敌人至多执行一次普通地面转向。
2. 陡坡、墙体/台阶和边缘检测必须基于该帧开始时的同一个朝向计算。
3. 保持现有优先级和能力：不可行走陡坡折返、可连接台阶继续通过、不可跨越墙体折返、真实悬崖折返，以及 `WalkOff` 行为。
4. 不改变空中墙体反弹、死亡、炮台发射、时间回溯和移动平台补偿行为。

## 详细执行步骤

### 1. 将地面转向整理为一次决策

修改 `EnemyPatrol.FixedUpdate()` 中 `hasGroundMovementSupport` 分支：

1. 在分支开头缓存 `facingSignAtFrameStart = GetFacingSign()`。
2. 以该缓存方向依次计算“前方陡坡”“前方阻挡”“可跨越连接台阶”和“前方是否有连续地面”。
3. 使用局部 `shouldTurn` 汇总结果，而不是在每个检测分支中立即调用 `SetFacingDirection()`。
4. 保持当前优先级：陡坡优先；墙体命中时先尝试跨越连接台阶；未发生陡坡转向且未跨越台阶时，才检查 `TurnBack` 边缘条件。
5. 全部检测完成后，若 `shouldTurn` 为真，调用一次 `SetFacingDirection(new Vector2(-facingSignAtFrameStart, 0f))`；随后按最终朝向设置移动速度和坡面速度分量。

这样即使同一位置同时满足“碰墙”和“前方无地面”，两个条件也只会共同请求一次向相同目标方向的折返。

### 2. 让方向相关辅助方法接受显式方向

为方向相关的内部辅助方法增加 `int horizontalSign` 参数，并移除其对可变 `facingDirection` 的隐式依赖：

1. `IsForwardSlopeTooSteep(int horizontalSign, ...)`
2. `IsBlockedAhead(int horizontalSign, ...)`
3. `TryTraverseConnectedStepAhead(int horizontalSign)`
4. `HasConnectedGroundAhead(int horizontalSign, ...)`

调用这些方法时统一传入 `facingSignAtFrameStart`。`HasGroundMovementSupport()` 在转向决策前继续依据当前朝向运行，保持原有接地状态的判定时序。

### 3. 识别连续可行走坡面

扩展 `GroundConnectivity2D` 并由 `EnemyPatrol.HasConnectedGroundAhead()` 使用：

1. 保留原有的高度容差判断，以继续阻止平地台阶、悬崖和远处平台被当作连续地面。
2. 当原判断失败时，使用与最大可行走坡角对应的额外向下探测距离检查前方。
3. 仅当命中的前方表面本身为有倾角且可行走的坡面时，才将该自然高度差视为连续；平坦的低处平台不会走此兜底路径。
4. 记录当前和前方支撑 Collider，使同一连续地形 Collider 上的可行走高度变化不会被误判为边缘。

### 4. 增加专用验证关卡

新增 `Assets/KnowledgeChecks/Checks/KC056_EnemyPatrolSlopeTurnBack/`，包含构建器、场景和运行时诊断组件：

1. 创建“上坡 → 墙体 → 下坡”的测试轨道，并放置 `TurnBack` 巡逻敌人。
2. 创建左右镜像轨道，验证两个方向都不会发生抖动。
3. 提供普通平地撞墙折返、真实悬崖 `TurnBack`、以及 `WalkOff` 三个对照案例。
4. 诊断组件记录敌人的朝向变化、位置和进入墙/坡交界区域后的持续位移；在观察窗口内检测到连续反向切换时明确报错。

验证场景应复用 `PatrolEnemy.prefab` 和运行时 `EnemyPatrol`，避免只验证一份脱离实际配置的简化逻辑。

### 5. 在实际关卡中验证

运行 `World2-Hunt`，观察 `Enemy (6)`：

1. 敌人向右上坡并撞到右侧墙体后，只转向一次。
2. 转向后持续向左下坡，能够离开墙和斜坡端点区域。
3. 多次往返运行后不出现方向闪烁、卡死或穿透。

## 验证与回归检查

1. KC056 的左右镜像斜坡案例均不发生连续反向，且敌人能在转向后持续通过下坡区域。
2. KC056 的平地墙体和悬崖 `TurnBack` 案例仍在正确边界折返；`WalkOff` 敌人仍会离开平台。
3. 回归 `KC036_EnemyKeyPickupDrop`，确认 `TurnBack` 和 `WalkOff` 两种配置行为不变。
4. 回归 `KC046_EnemyAirborneWallBounce`，确认空中墙体反弹不受地面巡逻转向重构影响。
5. 在 `World2-Hunt` 验证已知复现对象 `Enemy (6)`。
6. 完成 Unity 编译检查，并运行范围限定的 `git diff --check`。

## 预计改动文件

1. `Assets/Common/Scripts/Characters/EnemyPatrol.cs`
2. `Assets/Common/Scripts/Characters/GroundConnectivity2D.cs`
3. `Assets/KnowledgeChecks/Checks/KC056_EnemyPatrolSlopeTurnBack/Editor/KC056EnemyPatrolSlopeTurnBackBuilder.cs`
4. `Assets/KnowledgeChecks/Checks/KC056_EnemyPatrolSlopeTurnBack/Scripts/KC056EnemyPatrolSlopeTurnBackDiagnostics.cs`
5. `Assets/KnowledgeChecks/Checks/KC056_EnemyPatrolSlopeTurnBack/Scenes/KC056_EnemyPatrolSlopeTurnBack.unity`

## 完成标准

1. 巡逻敌人在斜坡、墙体和边缘相邻区域不会发生原地或小范围的左右抖动。
2. 每个物理帧的普通地面巡逻逻辑最多改变一次朝向。
3. 陡坡、可跨越台阶、不可跨越墙体、悬崖折返和 `WalkOff` 的既有行为保持正确。
4. 空中墙体反弹、死亡、时间回溯、炮台发射和移动平台补偿无回归。
