# EnemyPatrol 接入 RewindableRigidbody2D 重构计划

- 对应 Issue：[ #89：重构 EnemyPatrol 回溯：接入 RewindableRigidbody2D 并移除重复刚体快照 ](https://github.com/yaowen2014/BraidReplica/issues/89)
- 状态：已实施（核心运行时验证已完成）

## 目标

让 `PatrolEnemy.prefab` 使用 `RewindableRigidbody2D` 统一回溯基础刚体状态，并从 `EnemyPatrol` 自身快照中移除重复字段：

```text
Position
Rotation
LinearVelocity
AngularVelocity
GravityScale
Simulated
```

`EnemyPatrol` 继续只负责敌人玩法状态：朝向、出生/存在性、死亡、死亡击飞、死亡表现和地面动画状态。

## 当前职责与冲突

### 当前职责重叠

`EnemyPatrol.Snapshot` 当前自行保存位置、旋转、线速度、角速度、重力和刚体模拟状态。`RewindableRigidbody2D` 也会保存位置、旋转、线速度、角速度、`Simulated` 和 `Active`。

若只给敌人直接添加通用组件，两个 `IRewindable` 会在同一回溯帧重复恢复刚体状态，产生职责重叠。

### `Simulated` 恢复风险复核

`RewindableRigidbody2D.OnRewindEnd()` 当前会直接执行：

```csharp
body.simulated = rewindEndSimulatedState;
```

最初的担忧是：回溯到炮台生成敌人之前时，运行时创建的敌人没有该目标 `FrameId` 的通用刚体快照；`RewindableRigidbody2D` 可能保留出生后的 `Simulated = true`，并在松开回溯时写回刚体。

复核后的结论是：**该出生前场景在当前实现中不构成实际物理推进 Bug。** `CannonSpawner.OnRewindEnd()` 会销毁所有当前时间线中尚未出生的旧未来敌人。虽然 Play Mode 的 `Destroy()` 是延迟销毁，通用组件在同一轮 `OnRewindEnd()` 中仍可能执行，但对象会在下一次 `FixedUpdate` 前真正销毁，不会多参与一次物理模拟。

但无条件恢复 `Simulated` 仍存在一条真实风险：玩家死亡冻结已经生效时，玩家可以开始并结束回溯；若结束时玩家仍死亡，`TimeRewindManager.IsDeathFreezeActive` 仍为 `true`。此时 `EnemyPatrol` 原有逻辑会遵守：

```csharp
manager.ShouldAdvanceWorldSimulation(this)
```

而当前 `RewindableRigidbody2D.OnRewindEnd()` 不检查该条件，可能把刚体重新设为模拟中，导致刚体在世界冻结期间继续受物理引擎推进。

因此，本次不需要为敌人单独禁止通用组件恢复 `Simulated`；应修正通用组件，使其恢复刚体模拟时也遵守全局时间控制门控。完成该修正后，在当前出生、死亡离场和冻结业务下，通用组件的 `Simulated` 恢复不会与 `EnemyPatrol` 产生功能性冲突。

### 明确结论

**未修改的 `RewindableRigidbody2D` 存在恢复风险，但风险不在“回溯到敌人出生前”场景，而在“死亡冻结仍生效时结束回溯”的场景。** 前者会销毁旧未来敌人，不会产生实际物理推进；后者会让通用组件绕过全局冻结门控重新启用刚体。

在 `RewindableRigidbody2D.OnRewindEnd()` 增加全局时间控制门控后，当前 `EnemyPatrol` 的 `Simulated` 业务逻辑与通用组件恢复逻辑兼容，不需要再为敌人专门设计 `Simulated` 的恢复策略。

### `Active` 恢复冲突

`RewindableRigidbody2D` 会保存并恢复 `gameObject.activeSelf`；但当前敌人模型不通过 `SetActive(false)` 表示出生前或离场，而是保留对象，再由：

```text
isSpawnedInTimeline
isPresentInTimeline
```

控制碰撞、渲染和物理。

`Active` 当前不在 `EnemyPatrol.Snapshot` 中，且当前敌人业务不会运行时调用 `SetActive(false)`。因此通用组件记录到的 Active 状态在已出生的历史帧中始终为 `true`；出生前没有该组件快照，松开回溯时旧未来敌人会被炮台销毁。当前不存在 Active 恢复冲突。

不过，未来若改用对象池、用 `SetActive(false)` 表示出生前或离场，必须重新审查 Active 恢复与注册/注销行为，不能再把它当作无业务语义的通用字段。

## GravityScale 结论

`EnemyPatrol` 在初始化时将 Rigidbody2D 的 Prefab 配置读入 `defaultGravityScale`。当前运行时只会在炮台发射和敌人死亡击飞时，将 `body.gravityScale` 设回这一默认值；没有将它改为其他值的玩法路径。

因此：

1. `GravityScale` 是常量配置，不是逐帧时间线状态。
2. 不应保存在 `EnemyPatrol.Snapshot`。
3. 不应为了此次迁移而加入 `RewindableRigidbody2D` 快照。
4. 玩法状态恢复、发射和死亡时应确保使用 `defaultGravityScale`。

若未来加入重力区、漂浮、悬空或其他动态重力机制，应保存具有业务语义的状态，并由该状态计算重力；不要直接回到泛化的 `GravityScale` 快照。

## 实施步骤

### 1. 修正通用刚体回溯的全局时间控制门控

修改 `RewindableRigidbody2D.OnRewindEnd()`：恢复 `rewindEndSimulatedState` 时，同时检查 `TimeRewindManager.ShouldAdvanceWorldSimulation(this)`。

```csharp
body.simulated = rewindEndSimulatedState &&
    (manager == null || manager.ShouldAdvanceWorldSimulation(this));
```

这是一项通用修正：既保持玩家等普通对象的当前快照语义，也确保任何挂载该组件的对象不会在死亡冻结期间重新参与物理模拟。

对 `PatrolEnemy`，通用组件继续负责恢复：

```text
Position
Rotation
LinearVelocity
AngularVelocity
Simulated
Active
```

回溯期间，它仍应暂停刚体，避免物理引擎在历史帧恢复间隙推进对象。

### 2. 绑定 Prefab 并迁移基础刚体状态

1. 在 `Assets/Common/Prefabs/Characters/PatrolEnemy.prefab` 上添加 `RewindableRigidbody2D`。
2. 从 `EnemyPatrol.Snapshot`、`CaptureSnapshot()` 和 `ApplySnapshot()` 中删除重复的基础刚体字段。
3. 保留 `EnemyPatrol` 快照中的玩法状态，不在本次扩展移除其他字段。

`Active` 无需从 `EnemyPatrol` 删除，因为该快照当前没有此字段。

### 3. 收口 EnemyPatrol 生命周期刷新

删除 `rewindEndSimulatedState`，并保留/收口敌人生命周期组件刷新方法。该方法在出生门控、死亡和离场等业务状态改变时计算：

```csharp
shouldSimulate =
    IsPresentInTimeline
    && (!IsDead || IsDeathFlightActive)
    && (manager == null || manager.ShouldAdvanceWorldSimulation(this));
```

同一方法还应按现有业务规则刷新：

```csharp
bodyCollider.enabled = IsPresentInTimeline && !IsDead;
spriteRenderer.enabled = IsPresentInTimeline && (!IsDead || IsDeathVisualActive);
body.simulated = shouldSimulate;
```

在以下位置统一调用：

1. `CannonSpawner` 通过 `SetSpawnedInTimeline()` 改变出生门控后。
2. `EnemyPatrol` 恢复玩法快照后。
3. 敌人死亡后。
4. 死亡敌人飞出屏幕并离场后。
5. 开始回溯时；结束回溯后的基础刚体模拟状态由 `RewindableRigidbody2D` 按快照和全局时间控制门控恢复。

这样 Collider 和精灵只由生命周期状态计算；`Simulated` 的历史值只由通用刚体组件恢复，敌人业务状态变更仍可在正常流程中重新计算物理资格。

### 4. 固化重力默认值

1. 保留 `defaultGravityScale` 作为 Prefab 初始配置缓存。
2. 从 `EnemyPatrol` 快照恢复流程中移除 `GravityScale`。
3. 在玩法状态恢复时将 `body.gravityScale` 恢复为 `defaultGravityScale`，确保不存在残留的外部修改。
4. 保持 `Launch()` 和 `Die()` 对默认重力的现有赋值语义。

## 恢复顺序要求

当前 `TimeRewindManager` 会先恢复实现 `IRewindRestorePriority` 且优先级为负的结构性对象。`CannonSpawner` 的优先级为 `-100`，因此会先恢复当前帧的生成数量，并调用 `SetSpawnedInTimeline()`。

随后恢复 `RewindableRigidbody2D` 和 `EnemyPatrol`：

1. 通用组件恢复基础物理状态，但在回溯期间保持刚体暂停。
2. `EnemyPatrol` 恢复玩法状态，并根据炮台已恢复的出生门控刷新组件状态。
3. 回溯结束时，`RewindableRigidbody2D` 按其快照恢复模拟状态，并遵守全局时间控制门控；当前时间线出生前的旧未来敌人由 `CannonSpawner` 销毁。

在当前业务状态下，两个组件对持久存在敌人的 `Simulated` 结论一致；出生前对象会被销毁，因此不依赖 `OnRewindEnd()` 调用顺序获得正确的游戏结果。

## 验收标准

### 基础回溯

1. 场景中初始存在的巡逻敌人回溯与历史正放后，位置、旋转、线速度、角速度和朝向准确恢复。
2. `EnemyPatrol` 不再重复保存上述基础刚体字段，也不再保存 `GravityScale` 或 `Simulated`。
3. `GravityScale` 在所有当前敌人状态中保持 Prefab 默认值。

### 动态生成与 Issue #88 回归

1. 回溯到敌人出生前：GameObject 可保留，但敌人不可见、无碰撞、不参与物理。
2. 历史正放到出生帧：敌人以正确位置、速度和朝向出现。
3. 多次生成后回溯到第一个敌人出生前：后续敌人不会显示、碰撞或错误推进到未来状态。

### 死亡生命周期

1. 敌人死亡后：Collider 关闭，精灵显示，刚体继续模拟死亡击飞。
2. 敌人飞出相机范围：精灵与 Collider 关闭，刚体停止模拟。
3. 回溯到死亡击飞阶段再结束回溯：敌人继续按恢复后的速度和位置飞行。
4. 回溯到离场前后：存在性、视觉和物理状态正确切换。
5. 玩家死亡冻结已生效时进入并退出回溯：敌人刚体不会在冻结期间重新参与物理模拟。

### 回归范围

1. 玩家已有的 `RewindableRigidbody2D` 行为保持不变。
2. `CannonSpawner` 的 `FrameId` 出生门控和 Issue #88 修复不回归。
3. 项目编译通过，相关 Play Mode 验证无异常或重复注册。
