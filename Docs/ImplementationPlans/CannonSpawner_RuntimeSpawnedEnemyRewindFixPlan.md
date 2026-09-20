# CannonSpawner 运行时生成敌人时间回溯错位修复计划（FrameId 版）

## 关联问题

- GitHub Issue：[ #88 时间回溯后正放：EnemySpawnCannon 敌人状态错乱/第二个敌人缺失](https://github.com/yaowen2014/BraidReplica/issues/88)

## 结论摘要

本问题的根因是：当前回溯系统只有“每个对象自己的第几条快照”，没有“这条快照属于全局时间线的哪一帧”。

运行时生成的敌人 A、B 在出生后才开始录制局部快照。回溯到它们出生前，再正放历史时，系统仍会持续推进它们的局部游标；因此到达敌人应出生的全局时刻时，敌人已恢复到数秒后的局部状态。

本计划将回溯系统调整为：

1. `TimeRewindManager` 维护唯一的全局逻辑 `FrameId`。
2. 每一条组件快照都关联其录制时的 `FrameId`。
3. 回溯和历史正放会先确定唯一的目标 `FrameId`；现有 `StepBackward/StepForward` 作为兼容入口，但其内部会恢复该精确目标帧，而非再按局部游标移动一格。
4. 某个运行时对象在目标 `FrameId` 没有快照，表示它在该帧不存在；对象所有者负责保持其隐藏状态。

这样，A 即使在第 5 秒才出生，也只会在对应的 `FrameId` 出现，不会在全局第 0～5 秒的历史正放期间提前消费第 5 秒之后的状态。

## 问题复现

1. 配置 `EnemySpawnCannon` 最大生成敌人数为 `1`。
2. 炮台生成敌人 A，玩家踩头杀死 A。
3. 炮台生成敌人 B，玩家踩头杀死 B。
4. 按住 `Shift` 回溯至 A 生成之前。
5. 保持按住 `Shift`，按两次 `W`，使时间正向回放已有历史。

实际结果：

1. 到达 A 应被踩头的时刻时，A 的位置明显晚于历史应有位置，且可能在被踩头前已播放死亡动画。
2. 从 B 应出生至被杀死的整个时间段，B 都没有出现。

预期结果：

1. A、B 在各自原始出生帧出现。
2. 它们的位置、物理状态、存活/死亡状态和动画与原始时间线一致。

## 现有实现与根因

### 当前快照模型

当前 `TimeRewindManager` 在每个正常物理帧调用所有已注册 `IRewindable` 的 `CaptureSnapshot()`；回溯和历史正放时，则统一调用 `StepBackward()` 或 `StepForward()`。

每个组件拥有独立的 `RewindBuffer<T>`。该缓冲区当前只记录状态列表及本地游标：

```text
敌人 A 的局部缓冲区

[A 的出生后状态] [A 移动后状态] [A 的死亡状态]
        ^
    仅知道这是第 0 条快照
```

它没有记录“第 0 条快照对应全局游戏的哪一个物理帧”。

### 错位过程

假设固定物理步长为 `0.02s`：

```text
全局时间线：  0 秒 -------------------- 5 秒 -------------------- 10 秒
全局 FrameId： 0                         250                      500
敌人 A：                                  A0 -> A1 -> A2 ...
```

1. A 在全局约第 5 秒出生，第一条局部快照 `A0` 实际对应全局第 250 帧。
2. 玩家回溯至全局第 0 帧时，`CannonSpawner` 依据生成数量隐藏 A；但 A 仍保留其局部缓冲区和注册关系。
3. 历史从第 0 帧正放至第 250 帧期间，管理器仍对 A 调用 `StepForward()`。
4. A 虽然不可见，却从 `A0` 持续读到更后的 `A1`、`A2`……状态。
5. 全局到达第 250 帧、炮台重新显示 A 时，A 已处于接近全局第 10 秒的状态，因而出现位置偏移、死亡动画提前或已离场。

B 的生成时间更晚，局部状态被提前推进得更多，可能在应出生时已是死亡/离场状态，表现为完全不出现。

### 不只是 Sprite 可见性问题

`CannonSpawner.SetSpawnedInTimeline(...)` 能控制敌人的 Sprite、Collider 和 Rigidbody2D 是否参与当前时间线，但不会让下列独立局部缓冲区自动对齐：

1. `EnemyPatrol`：位置、速度、死亡和生命周期状态。
2. `RewindableAnimator`：动画状态、播放进度和参数。
3. `EnemyKeyState`：敌人持有普通可回溯钥匙时的状态。

所以仅在出生前隐藏对象并不能修复问题。

### 已排除原因

复现期间一直按住 `Shift`，不会触发 `CannonSpawner.OnRewindEnd()`。因此，B 的缺失不是 `DiscardHiddenFutureEnemies()` 在此时提前销毁 B 所致。

最大生成敌人数为 `1` 也不是根因；它只是保证 B 在 A 死亡后才生成，从而稳定暴露“多个不同出生时刻的动态对象未对齐”问题。

## 目标架构：全局逻辑 FrameId

### FrameId 的定义

`FrameId` 是由 `TimeRewindManager` 唯一分配的、单调递增的 `long` 整数，表示“一次被录制到时间线的新物理状态”。

它不是：

1. `Time.frameCount`：后者是 Unity 渲染帧计数，不等于固定物理帧。
2. `Time.fixedTime`：后者是浮点时间，比较和分支处理都不如整数标识稳定。
3. 每个对象自己维护的帧号：全局同步是本方案的核心。

### 全局时间线与 FrameId

`TimeRewindManager` 保存有序的可回放 FrameId 序列及当前游标：

```text
[1000] [1001] [1002] [1003] [1004]
                       ^
                 当前时间线游标
```

正常游戏录制一帧时：

1. 管理器分配新的 `FrameId`。
2. 所有参与回溯的组件使用同一个 `FrameId` 录制状态。
3. 管理器将该 ID 追加至全局时间线，并将游标移至末端。

回溯或历史正放时：

1. 管理器仅移动全局时间线游标。
2. 取得目标 `FrameId`。
3. 所有组件按该 `FrameId` 查询并恢复状态。

组件不再根据“自己已被调用了多少次 `StepForward()`”决定该显示什么状态。

### 组件快照结构

业务快照结构不需要在每个字段中重复写入时间戳。时间关联应由 `RewindBuffer<T>` 的条目统一承载：

```csharp
private struct TimelineSample<T>
{
    public long FrameId;
    public T State;
}
```

例如敌人的业务状态仍然只是位置、速度、死亡状态等；`FrameId` 由缓冲区包装，而不是加到每个 `EnemyPatrol.Snapshot`、`RewindableAnimator.Snapshot` 中。

### 动态对象的存在语义

假设 A 在 `FrameId = 1250` 出生：

```text
目标 FrameId < 1250：A 没有快照，A 不存在于当前时间线
目标 FrameId = 1250：恢复 A 的第一条快照，A 出现
目标 FrameId > 1250：恢复该帧的精确状态
```

对象的“没有该帧快照”并非异常，而是其出生前不存在的正常表达。`CannonSpawner` 仍拥有生成物生命周期：它依据自身在目标帧的生成数量决定哪些敌人可存在，然后敌人只在存在且拥有目标帧快照时恢复内部状态。

### 从过去形成新分支

玩家在历史中松开 `Shift` 后，当前帧之后的旧未来必须被丢弃。

建议保持 `FrameId` 全局唯一且只增不减：

1. 时间线游标后的旧 FrameId 从全局序列中删除。
2. 所有 `RewindBuffer` 丢弃这些旧未来 FrameId 的快照。
3. `CannonSpawner` 删除隐藏的未来生成敌人。
4. 后续正常物理帧分配新的、更大的 FrameId 并追加到当前分支。

FrameId 的数值之间允许出现间隔；回放顺序以管理器维护的有序时间线序列为准，而不是以 `FrameId + 1` 推导下一帧。

## 实施计划

### 1. 改造 RewindBuffer 为 FrameId 索引的时间线样本缓冲区

修改 `Assets/Common/Scripts/Rewind/RewindBuffer.cs`：

1. 将内部项从 `T` 改为 `TimelineSample<T>`。
2. 保留现有 `Push(in T item)` 调用面，改由 `TimeRewindManager` 在本次采样前写入共享的 `RewindTimelineFrameContext.CaptureFrameId`；`Push` 自动将该 ID 与状态保存为一个样本。
3. `TryStepBackward` 与 `TryStepForward` 保留现有组件兼容接口，但会按 `RewindTimelineFrameContext.RestoreFrameId` 精确查询样本。
4. 目标 FrameId 缺失时返回 `false` 并重置局部游标；这是运行时对象在出生前不存在的正常语义。
5. 保持容量上限；缓冲区满时淘汰最早保留的时间线样本。

不再将 `CurrentIndex`、`TryStepBackward()`、`TryStepForward()` 作为组件恢复历史状态的核心 API。若暂时保留，必须明确仅供过渡期使用，不得用于动态对象的最终恢复路径。

### 2. 让 TimeRewindManager 管理 FrameId 时间线

修改 `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`：

1. 新增全局 `nextFrameId`、当前时间线 `List<long>` 和当前游标。
2. 正常录制时，向所有组件广播同一个新 `FrameId`。
3. 回溯或历史正放时，先移动全局游标，再向所有组件广播目标 `FrameId`。
4. 从过去恢复正常游戏时，截断全局未来序列，并通知每个组件清理对应未来样本。
5. 容量滚动时，管理器和组件缓冲区使用同一时间线保留窗口，保证过期规则一致。

为避免一次性修改全部 21 个 `IRewindable` 的公共方法签名，首版实现采用兼容适配：`TimeRewindManager` 在调用既有 `CaptureSnapshot()` 前写入采样 FrameId，在调用既有 `StepBackward()` / `StepForward()` 前写入恢复目标 FrameId。所有使用 `RewindBuffer<T>` 的组件因此自动切换为按目标帧恢复。

后续若需要让不使用 `RewindBuffer<T>` 的新组件也能直接表达 FrameId 语义，可再将 `IRewindable` 演进为显式接收 `frameId` 的接口；这不是修复 Issue #88 的必要前置条件。

### 3. 明确结构性恢复优先于生成物恢复

恢复一个目标 FrameId 时，需要先恢复决定对象存在性的生成器，再恢复生成物自身状态：

1. `CannonSpawner` 恢复生成计数、计时器和引线状态，并先调用 `SetSpawnedInTimeline(...)`。
2. `EnemyPatrol` 查询该 FrameId 的快照；若敌人当前不在时间线或没有该帧样本，则保持隐藏和停止模拟。
3. `RewindableAnimator` 与 `EnemyKeyState` 同样仅在该敌人存在且拥有目标帧样本时恢复。

实现方式可以是为 `IRewindable` 增加恢复优先级，或在管理器中显式分为“生成器/结构状态”和“普通对象状态”两个恢复阶段。不得继续依赖注册先后顺序这一隐式约束。

### 4. 让现有全部 RewindBuffer 使用者自动采用 FrameId

FrameId 是全局回溯协议，不能只让敌人使用新语义，而其余组件继续按局部游标恢复。首版通过改造通用 `RewindBuffer<T>` 达成：所有已使用该缓冲区的 `IRewindable` 无需逐个修改快照字段或方法签名，都会自动按目标 FrameId 读取状态。

覆盖范围包含：

1. 玩家及其 Rigidbody、Animator、钥匙状态。
2. `CannonSpawner`、`CloudPlatformCannonSpawner`、`ProjectileCannonSpawner`。
3. `EnemyPatrol`、`AmbushRabbitEnemy`、`PipePlantEnemy`、`CannonProjectile`、`CloudPlatform`。
4. 门、平台、拉杆、钥匙、BGM 以及其他当前使用 `RewindBuffer<T>` 的组件。

本次 Issue 的直接回归重点仍为 `CannonSpawner`、`EnemyPatrol`、`RewindableAnimator` 和 `EnemyKeyState`；通用缓冲区改造同时避免炮弹、云平台、对象池复用或禁用后重启对象重现同类错位。

### 5. 保持 IgnoreTimeRewind 与未来对象清理语义

保留现有规则：

1. 带 `IgnoreTimeRewind` 的组件不录制、不恢复、不截断快照，并在其他对象回溯期间按既有规则继续运行。
2. `CannonSpawner` 在从过去恢复正常模拟时清理隐藏的未来敌人。
3. 新分支中重新生成的敌人仅从其新出生 FrameId 开始保存样本。

## 验证计划

### FrameId 一致性验证

1. 在同一正常物理帧打印或断言玩家、炮台、已存在敌人的最近样本 FrameId 相同。
2. 在 A、B 的出生帧记录其第一个 FrameId。
3. 回溯并正放到 A/B 的出生帧前一帧时，断言它们没有目标 FrameId 样本且保持隐藏。
4. 正放到出生帧时，断言对象恢复第一条样本，而非第二条或更后的样本。

### Issue #88 核心回归

1. 配置 `EnemySpawnCannon.maxSpawnedEnemyCount = 1`。
2. 依照 Issue #88 生成并杀死 A、B，回溯到 A 出生前，再保持 Shift 正放历史。
3. 验证 A 在原始出生点出现；被踩头前保持存活动画；踩头时才进入死亡动画。
4. 验证 B 在原始出生点出现，直至被踩头和正常离场前均可见。
5. 正放到历史末端时，逐项对比玩家、炮台、A、B 的位置、存在状态、死亡状态和动画状态是否与原始时间线一致。

### 分支与容量回归

1. 在 A 出生前松开 `Shift`，确认 A/B 的旧未来样本与未来对象均被清理；继续正常游戏时形成新分支。
2. 在 A 出生后、B 出生前松开 `Shift`，确认仅 B 作为未来对象被清理。
3. 填满 10 秒回溯容量后，确认最旧 FrameId 被全局时间线和所有本地缓冲区一致淘汰。
4. 再次生成动态敌人并重复回溯/正放，确认对象池或残留对象不会复用旧分支快照。

### 现有功能回归

1. 玩家、门、拉杆、移动平台、钥匙和 BGM 能按 FrameId 正确回溯及历史正放。
2. 炮弹、云平台等运行时生成物能在出生前保持不存在，并在出生帧精确出现。
3. 带 `IgnoreTimeRewind` 的生成器及其生成物保持既有不可回溯语义。

## 影响范围与非目标

预计修改范围：

1. `Assets/Common/Scripts/Rewind/IRewindable.cs`（新增恢复优先级扩展接口）。
2. `Assets/Common/Scripts/Rewind/RewindBuffer.cs`（FrameId 样本与兼容适配）。
3. `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`（全局 FrameId 时间线与两阶段恢复）。
4. 三种生成器脚本（恢复优先级，并将生成计时收敛至 `FixedUpdate`）。

本次不做：

1. 不改用 Unity 场景整体序列化或每帧完整场景复制。
2. 不改变炮台发射节奏、最大同时存活敌人限制或引线视觉设计。
3. 不改变 `IgnoreTimeRewind` 的现有玩法语义。
4. 不以 Unity 的渲染帧计数或浮点秒数作为回溯状态的唯一时间键。

## 实施风险

该方案改造了全局时间线和通用缓冲区，但保留既有 `IRewindable` 方法签名，因此比逐个迁移 21 个组件的风险更低；相应地，它仍能从根源解决所有使用 `RewindBuffer<T>` 的运行时生成对象历史对齐问题。

实施顺序为：先完成 `RewindBuffer` 和 `TimeRewindManager` 的协议适配，再为生成器添加恢复优先级并将其计时收敛到固定模拟步，最后进行完整回归。不要让同一个缓冲区同时采用旧的相对游标恢复和新的 FrameId 恢复。
