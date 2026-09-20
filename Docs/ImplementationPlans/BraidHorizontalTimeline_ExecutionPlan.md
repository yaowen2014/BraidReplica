# PositionDriven Horizontal Timeline Execution Plan

## 目标

基于当前“水平位移驱动时间轴”PRD，为项目新增一套仅服务于特定关卡机制的 PositionDriven 时间系统。

本次实现目标不是扩展现有 `Shift` 时间回溯系统，也不是把两者融合成同一条运行时回放链路，而是在保留现有 `TimeRewindManager` 独立性的前提下，新增一套单独的“玩家水平位移变化量映射世界时间推进量”的专项玩法系统，使：

1. 玩家向右位移时，受 PositionDriven 影响的对象按位移量对应的时间增量向前推进
2. 玩家向左位移时，受 PositionDriven 影响的对象按位移量对应的时间增量向后回放
3. 玩家水平位置不变时，受 PositionDriven 影响的对象稳定暂停
4. 玩家在同样真实时间内位移越大，世界对象对应推进或回退量越大
5. 玩家自身仍按普通角色逻辑运动，不被 PositionDriven 冻结
6. 按下 `Shift` 时，现有显式回溯系统优先接管
7. `Shift` 结束后，PositionDriven 从回溯后的当前世界状态重新建立自己的局部历史

## 本次调整后的核心原则

根据最新 PRD 口径，本次执行计划建立在以下原则上：

1. PositionDriven 的核心语义不是“方向门控”，而是“位移量缩放时间步长”
2. 新写一套独立的 `PositionDrivenTimelineManager`
3. `PositionDriven` 和 `TimeRewind` 不共享 rewindables 注册集合
4. `PositionDriven` 和 `TimeRewind` 不共享 rewind buffer
5. `Shift` 回溯仍然只使用现有 `TimeRewindManager` 的历史
6. PositionDriven 左移或右移改写对象状态后，现有 `TimeRewindManager` 仍会把该结果继续记录为新的 `Shift` 历史状态
7. PositionDriven 只属于部分关卡的特殊机制，不应污染现有全局回溯系统的职责模型

## 需求语义澄清

### 1. 本次不是简单的 Forward / Paused / Backward 三态门控

此前的错误口径是：

1. 玩家右移，世界正常跑一帧
2. 玩家停下，世界暂停
3. 玩家左移，世界回退一帧

这个口径不满足最新 PRD。

因为 PRD 现在明确要求：

1. 在相同真实时间内，玩家右移 2 个世界单位时，世界推进量应大于右移 1 个世界单位
2. 在相同真实时间内，玩家左移 2 个世界单位时，世界回退量应大于左移 1 个世界单位

结论：

1. PositionDriven 必须计算一个“带符号的世界时间增量”
2. 这个增量需要由玩家实际水平位移量换算而来
3. 世界对象前进或回退多少，不能只取决于方向，必须取决于位移量大小

### 2. PositionDriven 的正确语义

本次应改为：

1. 玩家水平位移 `deltaX` 映射为世界时间增量 `timelineDelta`
2. `timelineDelta > 0` 时，世界向前推进对应的时间量
3. `timelineDelta < 0` 时，世界向后回放对应的时间量
4. `timelineDelta` 绝对值越大，本帧世界需要推进或回退的时间量越大
5. `timelineDelta` 近似 0 时，世界暂停

## 当前代码现状

### 1. 现有 Shift 回溯系统职责清晰

当前项目已经具备一套完整的显式时间回溯系统：

1. 全局回溯管理器：`Assets/Common/Scripts/Rewind/TimeRewindManager.cs`
2. 回溯接口：`Assets/Common/Scripts/Rewind/IRewindable.cs`
3. 回溯缓冲：`Assets/Common/Scripts/Rewind/RewindBuffer.cs`

现状特点：

1. `TimeRewindManager` 维护单一 `rewindables` 集合
2. 普通时间下统一对注册对象执行 `CaptureSnapshot()`
3. `Shift` 期间统一执行 `StepBackward()` / `StepForward()`
4. `ShouldAdvanceWorldSimulation(Component)` 目前是全局布尔语义
5. 当前实现天然适合“全局显式回溯”，不适合直接承载“位移量缩放的局部对象时间推进”

### 2. 已有对象确实已经接入 Shift 回溯

当前可直接观察到的 `IRewindable` 对象包括：

1. `PlayerController`
2. `EnemyPatrol`
3. `KeyPickup`
4. `KeyDoor`
5. `CloudPlatform`
6. `CloudPlatformCannonSpawner`
7. `ProjectileCannonSpawner`
8. `CannonProjectile`

这些对象当前的回溯 buffer 都默认只服务 `TimeRewindManager`。

### 3. 当前对象更新方式决定了实现必须升级

这次需求与上一版门控方案的最大差异在于：

1. 仅靠“允许对象正常跑一帧或禁止对象正常跑一帧”无法表达位移量缩放时间步长
2. 如果玩家右移更快，世界对象必须在同一真实时间内推进更多
3. 这意味着 PositionDriven 不能只在对象外层做一个 `ShouldSimulateNormally()` 门卫
4. PositionDriven 必须掌控受影响对象每一帧到底推进多少“世界时间”

结论：

1. 首版实现必须把 PositionDriven 接入对象改造成“可由管理器按时间步长驱动”
2. 仅依赖对象原有 `FixedUpdate()` 跑一次是不够的

## 调整后的架构决策

### 1. 保留现有 TimeRewindManager 原样负责 Shift

本次不把 PositionDriven 的状态模型塞入 `TimeRewindManager`。

`TimeRewindManager` 继续只负责：

1. 维护全局 `Shift` 回溯对象集合
2. 在普通时间下记录 `Shift` 历史
3. 在 `Shift` 按下时统一执行显式回放
4. 提供现有 `IsRewindingFor()`、`IsTimeControlActive`、`ShouldAdvanceWorldSimulation()` 等语义给原有对象使用

目标：

1. 不破坏主线回溯功能
2. 不把 PositionDriven 的关卡特例扩散成全项目底层时间模型重构

### 2. 新增独立 PositionDrivenTimelineManager

本次新增一套独立管理器：

1. `PositionDrivenTimelineManager`

它只负责：

1. 维护 PositionDriven 专用 rewindables 集合
2. 维护 PositionDriven 专用历史缓冲
3. 读取玩家实际水平位移
4. 把位移量换算成带符号的世界时间增量
5. 把该时间增量拆成若干个可执行的 forward/backward substep
6. 在 `Shift` 激活时彻底停用自己的推进与回放
7. 在 `Shift` 结束后重建 PositionDriven 自己的历史基线

### 3. 两套系统不共享 rewindables

本次明确拆分为两套注册体系：

1. `TimeRewindManager.Register(IRewindable rewindable)`
2. `PositionDrivenTimelineManager.Register(IPositionDrivenRewindable rewindable)`

好处：

1. PositionDriven 只接入明确需要参与该机制的对象
2. 不会误伤项目里其他只支持 `Shift` 的回溯对象
3. 有利于后续按关卡启用或禁用该机制

### 4. 两套系统不共享 buffer

这是这次调整后的硬要求。

实现口径：

1. 现有 `IRewindable` 对象保留自己的 `Shift` buffer
2. 参与 PositionDriven 的对象额外维护第二个 PositionDriven buffer
3. 两个 buffer 分别服务不同管理器

结论：

1. `Shift` 历史和 PositionDriven 历史是两条独立的运行时记录
2. PositionDriven 回退时只消费 PositionDriven buffer
3. `Shift` 回退时只消费 `TimeRewindManager` 的 buffer

## PositionDriven 的时间模型

### 1. 使用“玩家位移量 -> 世界时间增量”的换算

本次不再使用简单的方向枚举驱动对象。

新增一个明确换算口径，例如：

1. `timelineSecondsPerWorldUnit`
2. 或 `timelineStepsPerWorldUnit`

含义：

1. 玩家每向右移动 1 个世界单位，世界对象对应向前推进多少 PositionDriven 时间
2. 玩家每向左移动 1 个世界单位，世界对象对应向后回退多少 PositionDriven 时间

推荐优先使用“时间秒数”语义：

1. `timelineDeltaSeconds = playerDeltaX * timelineSecondsPerWorldUnit`

这样更容易和对象中的现有计时逻辑对应。

### 2. 使用 accumulator 保留小数位移误差

玩家每个物理步的位移量通常不是恰好对应整数个世界时间步。

因此管理器必须维护：

1. `timelineDeltaAccumulatorSeconds`

用途：

1. 把每一帧由玩家位移换算出的世界时间增量累积起来
2. 只有当累计量足够形成一个 PositionDriven substep 时才真正执行
3. 避免因浮点舍入导致长时间运行后误差飘移

### 3. 使用固定 substep 执行 forward / backward

为了让历史记录和回放粒度稳定，推荐 PositionDriven 采用固定 substep，例如：

1. `positionDrivenSubstepSeconds = Time.fixedDeltaTime`

或允许更细：

1. `positionDrivenSubstepSeconds = Time.fixedDeltaTime * 0.5f`

执行规则：

1. 若 accumulator 累积为正且绝对值达到一个 substep，则执行一次 forward substep
2. 若 accumulator 累积为负且绝对值达到一个 substep，则执行一次 backward substep
3. 若绝对值不足一个 substep，则本帧不推进世界

### 4. 同一真实时间内可执行多个世界时间步

这是本次区别于旧方案的核心。

如果玩家在单个物理步中位移更大，则：

1. accumulator 增长更快
2. 该帧可能执行多个 forward substep
3. 或在左移时执行多个 backward substep

示例：

1. 若 `timelineSecondsPerWorldUnit = 0.1`
2. 玩家本帧右移 `1.0` 单位，则 `timelineDeltaSeconds = +0.1`
3. 玩家本帧右移 `2.0` 单位，则 `timelineDeltaSeconds = +0.2`
4. 在相同 `positionDrivenSubstepSeconds` 下，后者会比前者执行更多 forward substep

这才满足 PRD 对“位移量缩放时间步长”的要求。

## PositionDriven 的执行语义

### 1. Forward 不是“正常跑一帧”，而是“按时间增量推进若干 substep”

这一步必须明确。

旧方案中的错误点是：

1. 玩家右移时只允许对象照常跑一次自己的 `FixedUpdate()`

这无法表达“右移更多，推进更多”。

本次改为：

1. 管理器根据 accumulator 决定本帧要执行多少个 forward substep
2. 每个 substep 都以固定 `substepSeconds` 驱动受影响对象向前推进
3. 每个 forward substep 结束后都记录一次 PositionDriven 快照

### 2. Backward 不是“回退一帧”，而是“按时间增量消费若干历史 substep”

本次改为：

1. 管理器根据 accumulator 决定本帧要执行多少个 backward substep
2. 每个 backward substep 都从 PositionDriven buffer 消费一步历史
3. 一个物理步内可以执行多个 backward substep

### 3. Paused 语义

当玩家水平位移换算出的 `timelineDeltaSeconds` 近似 0 且 accumulator 不足一个 substep 时：

1. 受影响对象不前进
2. 不回退
3. 不记录新的 PositionDriven 快照

说明：

1. 原地跳跃、垂直下落、静止站立、贴墙滑落等情况都应落在这一类

## 对象驱动方式调整

### 1. 不能继续依赖对象各自“每帧自然跑一次”

对于 PositionDriven 受影响对象，本次必须引入“管理器驱动 forward substep”的能力。

原因：

1. 如果对象仍然只在自己的 `FixedUpdate()` 中自然跑一次
2. 那么玩家快慢不同只会影响“是否运行”，不会影响“运行多少”
3. 这与 PRD 冲突

### 2. 受影响对象需要暴露 PositionDriven 专用 forward tick

建议新增接口：

1. `CapturePositionDrivenSnapshot()`
2. `StepPositionDrivenBackward()`
3. `ResetPositionDrivenHistoryToCurrentState()`
4. `SimulatePositionDrivenForward(float deltaSeconds)`

必要时还可增加：

1. `bool CanStepPositionDrivenBackward`

含义：

1. `SimulatePositionDrivenForward(deltaSeconds)` 不是普通 `FixedUpdate()`
2. 它表示“在 PositionDriven 时间轴上，向前推进 `deltaSeconds` 世界时间”
3. 受影响对象在 PositionDriven 模式中应尽量使用这个入口推进逻辑

### 3. 现有对象需要把“正常模拟逻辑”提炼成可传入 delta 的方法

以 `EnemyPatrol` 为例，本次不应该只抽一个无参 `SimulateEnemyNormally()`。

而应改为类似：

1. `SimulateForwardStep(float deltaSeconds)`

这样当玩家本帧位移更大时，管理器可以在同一物理步内：

1. 连续调用多次 `SimulateForwardStep(substepSeconds)`
2. 或在单次调用中传入更大的有效 `deltaSeconds`

首版建议采用“固定 substep 多次调用”的方式，而不是“单次传入放大的 deltaSeconds”。

原因：

1. 多次固定 substep 更有利于快照粒度稳定
2. 更适合 backward 时逐步消费历史
3. 更容易控制生成器、寿命计时器、离散状态对象的行为一致性

### 4. PositionDriven 接入对象在模式启用时不应继续自驱动

这一步是实现层面的重要变化。

建议口径：

1. 对未接入 PositionDriven 的对象，继续沿用原有 `Update()` / `FixedUpdate()` 自驱动逻辑
2. 对已接入且当前启用了 PositionDriven 的对象，原有自驱动逻辑应在对应场景中让位给管理器驱动

否则会出现：

1. 对象自己自然跑一遍
2. 管理器又额外补跑若干 forward substep
3. 结果时间推进量被重复计算

## PositionDriven 与 Shift 的关系

### 1. Shift 优先级最高

实现要求：

1. 只要 `TimeRewindManager` 进入 `isRewinding`
2. `PositionDrivenTimelineManager` 立即停止自己的 forward / backward 执行
3. 受 PositionDriven 影响的对象此时完全服从现有 `Shift` 回溯系统

### 2. Shift 期间 PositionDriven 不记录历史

在 `Shift` 生效时：

1. PositionDriven 不 `CapturePositionDrivenSnapshot()`
2. PositionDriven 不 `StepPositionDrivenBackward()`
3. PositionDriven 不执行 `SimulatePositionDrivenForward()`

原因：

1. 此时对象状态正在被另一套系统改写
2. 如果继续写 PositionDriven 本地历史，会把两套时间语义混在一起

### 3. Shift 结束后必须重建 PositionDriven 历史

这是本次方案里的硬规则。

原因：

1. `Shift` 结束后，对象已经被拉回到 `TimeRewindManager` 某个历史点
2. 原先 PositionDriven buffer 中记录的局部历史基线已经不再与当前世界一致
3. 如果继续沿用旧 PositionDriven buffer，会导致后续按位移量回放到错误状态

因此实现上必须：

1. 检测 `Shift` 从激活到结束的状态切换
2. 清空参与对象的 PositionDriven 本地历史
3. 从 `Shift` 结束后的当前状态开始重新建立 PositionDriven 历史
4. 清空或重置 PositionDriven 的 accumulator，避免旧位移残量污染新基线

## 实现范围

### 本次包含

1. 新增独立 `PositionDrivenTimelineManager`
2. 新增独立 `IPositionDrivenRewindable`
3. 新增玩家位移采样器 `PositionDrivenTimeDriver`
4. 新增显式接入标记 `PositionDrivenTimeAffected`
5. 引入“位移量 -> 世界时间增量”的配置与 accumulator
6. 为首版验证对象补齐第二套 PositionDriven buffer
7. 为首版验证对象补齐 PositionDriven 专用 forward tick 入口
8. 建立 `Shift` 接管与结束后的 PositionDriven 历史重建逻辑
9. 新建独立 `KC030` 验证场景与 builder

### 本次不包含

1. 重构现有 `TimeRewindManager` 状态机
2. 把 PositionDriven 合并进现有 `IRewindable` 主链路
3. 让玩家自身参与 PositionDriven 回放
4. 自动兼容所有历史遗留对象
5. 为 `Collectible` 和 `SolidMovingPlatform` 补齐回放系统
6. 音频倒放
7. 时间轴 UI

## 文件规划

### 1. 建议新增脚本

建议新增：

1. `Assets/Common/Scripts/Rewind/IPositionDrivenRewindable.cs`
2. `Assets/Common/Scripts/Rewind/PositionDrivenTimelineManager.cs`
3. `Assets/Common/Scripts/Rewind/PositionDrivenTimeAffected.cs`
4. `Assets/Common/Scripts/Rewind/PositionDrivenTimeDriver.cs`

职责建议：

1. `IPositionDrivenRewindable`
   - 提供 PositionDriven 专用的快照记录、回退、清空历史、forward tick 接口
2. `PositionDrivenTimelineManager`
   - 维护 PositionDriven 对象注册表
   - 管理 accumulator
   - 把位移量换算成 world timeline delta
   - 执行多次 forward/backward substep
3. `PositionDrivenTimeAffected`
   - 作为显式玩法接入标记
4. `PositionDrivenTimeDriver`
   - 采样玩家上一物理步实际水平位移

### 2. 需要修改的现有脚本

预计需要修改：

1. `Assets/Common/Scripts/Characters/EnemyPatrol.cs`
2. `Assets/Common/Scripts/Interactables/KeyPickup.cs`
3. `Assets/Common/Scripts/Interactables/KeyDoor.cs`
4. `Assets/Common/Scripts/Environment/CloudPlatform.cs`
5. `Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`
6. `Assets/Common/Scripts/Devices/ProjectileCannonSpawner.cs`
7. `Assets/Common/Scripts/Projectiles/CannonProjectile.cs`
8. `Assets/Common/Scripts/Characters/PlayerController.cs`
   - 仅在挂接 `PositionDrivenTimeDriver` 或暴露玩家引用时做最小改动

修改目标：

1. 接入 `IPositionDrivenRewindable`
2. 增加 PositionDriven 专用 buffer
3. 把现有“正常推进逻辑”提炼成可由 PositionDriven 调用的 forward tick
4. 避免在 PositionDriven 场景下既自驱动又被管理器驱动
5. 复用现有状态采样与状态应用逻辑，避免为两套系统写两份不一致的快照代码

### 3. 新增验证目录

建议新增：

1. `Assets/KnowledgeChecks/Checks/KC030_PositionDrivenHorizontalTimeline/`

至少包含：

1. `Scenes/KC030_PositionDrivenHorizontalTimeline.unity`
2. `Editor/KC030PositionDrivenHorizontalTimelineBuilder.cs`

## 对象接入策略

### 1. 首版只允许显式接入

首版不要自动发现所有可回溯对象。

只允许显式挂 `PositionDrivenTimeAffected` 的对象参与 PositionDriven。

原因：

1. 防止影响现有只支持 `Shift` 的对象
2. 风险可控
3. 更适合按关卡逐步扩展

### 2. 首版接入对象范围

建议首版仅验证：

1. `EnemyPatrol`
2. `KeyPickup`
3. `KeyDoor`
4. `CloudPlatform`
5. `CloudPlatformCannonSpawner`
6. `ProjectileCannonSpawner`
7. `CannonProjectile`

### 3. 暂不纳入的对象

首版继续排除：

1. `Collectible`
2. `SolidMovingPlatform`

原因：

1. 这两个对象当前并不是现成的 `IRewindable + buffer` 回放结构
2. 强行纳入会把需求扩大成额外系统重构

## 详细执行步骤

### 1. 先实现 PositionDrivenTimelineManager 骨架

第一步先建立独立管理器，不动现有 `TimeRewindManager` 主逻辑。

管理器至少需要：

1. PositionDriven rewindables 列表
2. 玩家位移 driver 引用
3. `timelineSecondsPerWorldUnit`
4. `positionDrivenSubstepSeconds`
5. `timelineDeltaAccumulatorSeconds`
6. `maxForwardSubstepsPerFixedStep`
7. `maxBackwardSubstepsPerFixedStep`
8. `Shift` 状态监听
9. 历史清空与重建入口

### 2. 再实现玩家位移采样器

新增 `PositionDrivenTimeDriver`：

1. 在每个 `FixedUpdate` 周期采样玩家位置
2. 计算上一物理步 `deltaX`
3. 只提供真实位移结果，不在 driver 里直接决定对象如何前进或回退

注意：

1. PositionDriven 的真正控制量是 `deltaX`，不是单纯方向枚举
2. 不使用输入值直接代替位移值

### 3. 定义 PositionDriven 专用接口

新增 `IPositionDrivenRewindable`，建议至少包含：

1. `CapturePositionDrivenSnapshot()`
2. `StepPositionDrivenBackward()`
3. `ResetPositionDrivenHistoryToCurrentState()`
4. `SimulatePositionDrivenForward(float deltaSeconds)`

目标：

1. 不挤占现有 `IRewindable` 语义
2. 明确这是第二套独立时间机制接口
3. 允许管理器按位移量缩放的时间步长驱动对象

### 4. 再实现 accumulator 到 substep 的调度逻辑

管理器 `FixedUpdate()` 中的核心调度应改为：

1. 读取玩家 `deltaX`
2. 换算得到 `timelineDeltaSeconds`
3. 累加到 `timelineDeltaAccumulatorSeconds`
4. 当 accumulator 足够大时，循环执行多个 forward 或 backward substep
5. 每次执行后从 accumulator 中扣除一个 `positionDrivenSubstepSeconds`

需要额外限制：

1. 单个物理步最多执行多少 forward substep
2. 单个物理步最多执行多少 backward substep

原因：

1. 防止高速移动导致单帧执行过多 substep，造成卡顿或级联生成

### 5. 先用 EnemyPatrol 验证“位移量驱动时间步长”

第一批只改 `EnemyPatrol`，验证以下几点：

1. `Shift` 仍按旧 buffer 工作
2. 玩家右移更快时，敌人在相同真实时间内推进更多
3. 玩家左移更快时，敌人在相同真实时间内回退更多
4. 玩家静止时，敌人暂停
5. `Shift` 期间 PositionDriven 完全停用
6. `Shift` 结束后 PositionDriven 历史会被清空并从当前状态重建

### 6. 再接入离散状态对象

第二批接入：

1. `KeyPickup`
2. `KeyDoor`

验证重点：

1. 离散状态对象在 forward substep 中能正确进入 PositionDriven 本地历史
2. 左移时能按回退 substep 恢复到较早状态
3. `Shift` 后重建 PositionDriven 历史时不会串错状态

### 7. 再接入平台与生成器链路

第三批接入：

1. `CloudPlatform`
2. `CloudPlatformCannonSpawner`
3. `ProjectileCannonSpawner`
4. `CannonProjectile`

验证重点：

1. 连续运动对象在多个 forward substep 下行为稳定
2. 生成器、寿命计时器、炮弹速度等逻辑会随时间步长增加而推进更多
3. 运行时生成对象能正确注册到 PositionDriven 管理器
4. 对象销毁、禁用、重生时不会污染 PositionDriven 注册表

### 8. 最后搭建 KC030 验证场景

底层链路稳定后，再建：

1. `KC030_PositionDrivenHorizontalTimeline`

不要反过来先堆场景，再返工底层架构。

## 验证场景计划

### 1. 新建 KC030 独立场景

建议新增：

1. `KC030_PositionDrivenHorizontalTimeline`

场景建议拆成五个验证区：

1. 敌人区
   - 右移时敌人前进
   - 左移时敌人倒放
   - 静止时敌人暂停
2. 位移量对比区
   - 在相同真实时间窗口内，验证右移 `2` 单位的推进量大于右移 `1` 单位
   - 验证左移 `2` 单位的回退量大于左移 `1` 单位
3. 原地跳跃区
   - 玩家原地跳跃、下落、贴墙
   - 受影响对象保持暂停
4. 钥匙门区
   - 玩家拿钥匙、开门
   - 左移后对象恢复到旧状态
5. 平台与炮弹区
   - 验证连续运动对象、生成器和投射物链路

### 2. Shift 专项验证

场景中必须额外单独验证：

1. 玩家先通过 PositionDriven 左移回退一段对象历史
2. 然后按下 `Shift`
3. 确认显式回溯从当前世界状态继续向旧 `Shift` 历史回放
4. 松开 `Shift` 后，PositionDriven 不使用旧本地历史
5. PositionDriven 从 `Shift` 结束后的当前状态重新建历史
6. PositionDriven 的 accumulator 也已重置，不会把旧位移残量带入新基线

## 建议验收清单

实现完成后至少确认以下项目：

1. 未接入 PositionDriven 的关卡和对象行为与当前主线一致
2. 未开启 PositionDriven 时，现有 `Shift` 系统行为不变
3. 开启 PositionDriven 时，玩家自身移动、跳跃、重力不被冻结
4. 在相同真实时间内，玩家右移位移更大时，`PositionDrivenTimeAffected` 对象推进量更大
5. 在相同真实时间内，玩家左移位移更大时，`PositionDrivenTimeAffected` 对象回退量更大
6. 玩家水平位移近似 0 时，`PositionDrivenTimeAffected` 对象稳定暂停
7. PositionDriven 的 forward 推进不是固定一帧一推进，而是按 substep 数量推进
8. PositionDriven 的 backward 回退不是固定一帧一回退，而是按 substep 数量回退
9. `Shift` 按下时，PositionDriven 停止介入，显式回溯优先生效
10. `Shift` 期间 PositionDriven 不写历史、不回放、不 forward tick
11. `Shift` 松开后，PositionDriven 会清空旧本地历史，并从当前世界状态重新开始记录
12. `Shift` 松开后，PositionDriven 的 accumulator 会被同步重置
13. 敌人、钥匙、门、云平台、炮弹链路在双系统下无明显错位
14. 场景 builder 可一键重建 `KC030`

## 风险与注意事项

### 1. 三态门控方案已经不满足需求

这是本次必须明确抛弃的旧方案。

风险：

1. 如果仍沿用“右移只跑一帧、左移只退一帧”的方案
2. 则无法满足位移量映射时间推进量的 PRD

### 2. 双 buffer 一致性风险

同一个对象同时维护 `Shift` buffer 和 PositionDriven buffer，会增加状态维护复杂度。

风险：

1. 采样字段不一致会导致两套系统回放结果不同
2. 只修一套快照逻辑会引入隐蔽 bug

控制方式：

1. 尽量抽取统一的“读取当前状态”与“应用状态”私有方法
2. 让两套 buffer 复用同一份快照结构或最小差异结构

### 3. Forward substep 驱动风险

这次新增的最大实现成本在这里。

风险：

1. 若对象仍保留原有自驱动逻辑，又被管理器额外调用 forward tick，会双重推进
2. 若 forward tick 无法正确接收 `deltaSeconds`，对象推进量会与位移量脱节

### 4. 高速移动导致单帧 substep 过多

风险：

1. 玩家高速位移时，可能单个物理步需要执行大量 forward 或 backward substep
2. 导致 CPU 开销、生成器爆发、历史消费过快

控制方式：

1. 增加每帧最大 substep 限制
2. 对超量 accumulator 保留余量，延后到下一帧继续消费
3. 必要时限制 `timelineSecondsPerWorldUnit` 的可配置范围

### 5. Shift 结束后的历史污染风险

如果 `Shift` 结束后不清空 PositionDriven 本地历史和 accumulator：

1. PositionDriven 会从错误基线继续回退或前进
2. 很容易出现对象瞬移、时间步长跳变或状态串线

因此这一步必须当作硬约束实现。

### 6. 执行顺序风险

为了满足“PositionDriven 改写后的结果继续被 Shift 系统记录”，需要明确执行顺序。

风险：

1. 如果 `TimeRewindManager` 先记录快照，再由 PositionDriven 执行多个 substep
2. 那么 `Shift` 历史就不会记录到 PositionDriven 改写后的结果

建议：

1. 让 `PositionDrivenTimelineManager` 的 `FixedUpdate` 执行顺序早于 `TimeRewindManager`
2. 明确先进行 PositionDriven 本帧 substep 处理，再让 `TimeRewindManager` 记录全局 `Shift` 历史

## 建议实施顺序

按以下顺序落地：

1. 先实现 `PositionDrivenTimelineManager`、`IPositionDrivenRewindable`、driver、marker、accumulator
2. 再仅接入 `EnemyPatrol` 验证“位移量 -> 世界时间增量 -> 多 substep 推进/回退”
3. 再接入 `KeyPickup + KeyDoor`
4. 再接入 `CloudPlatform`、生成器和炮弹链路
5. 最后搭建 `KC030` 场景和 builder

这样可以先验证这次新的时间模型是否成立，避免先堆内容再返工底层系统。
