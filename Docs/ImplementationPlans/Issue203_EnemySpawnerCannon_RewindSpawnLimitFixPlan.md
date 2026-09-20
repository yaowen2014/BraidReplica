# Issue #203：EnemySpawnerCannon 回溯后未释放生成名额

关联 Issue：[#203](https://github.com/yaowen2014/BraidReplica/issues/203)

## 背景与复现

目标场景：`Assets/Scenes/Main/World2/Levels/World2-LeapOfFaith.unity`。

`EnemySpawnerCannon` 的 `maxSpawnedEnemyCount` 配置为 `1`。炮台发射一名巡逻敌人后，回溯到该敌人出生之前并恢复正常时间，炮台停止倒计时，也不再生成敌人。

预期是：目标帧早于敌人出生时，当前生成敌人数应为 `0`；炮台从目标帧保存的 `spawnTimer` 继续倒计时，并在周期到期后再次发射。

## 根因

`TimeRewindManager` 的生命周期恢复会将目标帧中不存在的运行时敌人交还给工厂。回溯浏览期间，`CannonSpawner.Release` 将敌人的 GameObject 设为非激活状态，以便时间轴仍可向前恢复该实例；此时尚不能直接销毁。

问题发生在 `CannonSpawner` 将 `spawnedEnemies` 作为普通的 `GameObject` 引用缓存，而非可回溯的权威状态：

1. `spawnedEnemies` 不会随目标回溯帧恢复；回到敌人出生前时，列表仍保留该敌人的引用。
2. 该列表没有表达“当前目标帧由炮台拥有的敌人是谁”，导致配额统计依赖不可靠的对象可见性与组件缓存。
3. 被生命周期系统隐藏的敌人不会应用目标帧的业务状态通道，因此可能仍保留 `IsPresentInTimeline == true`。
4. 当上限为 `1` 时，隐藏敌人仍可能被计入活跃数，`HasReachedSpawnLimit()` 持续返回 true，`AdvanceShotCycle()` 不再累加 `spawnTimer`。
5. 确认新分支后，已被舍弃未来的 inactive 炮台敌人也没有基于权威目标状态的可靠清理依据。

## 修复范围

仅修改 `Assets/Common/Scripts/Devices/CannonSpawner.cs` 及相应编辑器测试。无需改动场景配置、`EnemyPatrol` 的业务状态格式，或全局时间线序列化格式。

### 1. 将生成敌人集合改为可回溯的 EntityId 状态

以 `List<long> spawnedEnemyEntityIds` 替换 `List<EnemyPatrol> spawnedEnemies`，作为炮台“当前时间线中由本炮台生成且仍归属本炮台的敌人集合”的权威状态。

- 在 `WriteFullState` 中写入集合长度与每个 `EntityId`；在 `ApplyFullState` 中恢复该集合。
- 将 `CannonSpawner` 状态通道版本从 v1 升级为 v2。
- 在敌人注册并取得稳定 `EntityId` 后才追加该 ID。
- 敌人死亡、被正常销毁或不再属于当前时间线时，从当前有效集合剔除。
- 回溯到敌人出生前的帧时，恢复出的集合为空；炮台的当前生成数因此为 0。

不在回溯状态中保存 `GameObject` 或组件引用。需要访问实例时，通过 `TimeRewindManager.EntityRegistry` 按 `EntityId` 解析；解析失败、inactive、死亡或已不在当前时间线的实体均不占用生成配额。短期解析缓存可以存在，但不具有权威性且不写入回溯帧。

### 2. 以 EntityId 集合统计生成配额

修改 `CountActiveSpawnedEnemies()` 与 `HasReachedSpawnLimit()`，以恢复后的 `spawnedEnemyEntityIds` 集合为输入，而非持有的 GameObject 引用列表。

每个 ID 仅在实体可解析、`activeSelf == true`、未死亡、且仍存在于当前时间线时计数。全局生命周期恢复会先完成创建、激活或隐藏，随后炮台再解析 ID，因此不会把目标帧之前不存在的敌人计入配额。

### 3. 回溯结束后销毁被舍弃未来的运行时敌人

回溯期间保持 inactive 实例，支持玩家在时间轴上重新向前跨过敌人出生帧并恢复同一 `EntityId`。

当时间回溯结束并确定开始新分支时：

1. 找出由当前炮台工厂创建、但不在已恢复 `spawnedEnemyEntityIds` 集合中的 inactive 实体。
2. 从运行时索引/缓存中移除这些实体。
3. 对这些实体执行 `Destroy`，使其触发注册表注销。

只清理该炮台拥有且属于被舍弃未来的运行时敌人；不得销毁当前目标帧需要的 active 实体、其他生成器拥有的实体，或场景原生根对象。

### 4. 保持倒计时状态恢复

不改变 `CannonSpawner.WriteFullState` / `ApplyFullState` 的 `spawnTimer`、`isPreparingToFire` 与累计生成序号存储。配额统计修复后，恢复正常时间的下一次 `FixedUpdate` 会自然沿用目标帧的 `spawnTimer` 继续推进。

## 回归测试

在 `Assets/Common/Tests/Editor/Rewind/TimeRewindManagerGlobalTimelineTests.cs` 或职责更贴近的 `CannonSpawner` 编辑器测试中增加覆盖：

1. 创建一个 `CannonSpawner`，设置最大生成数为 `1`，并生成一名敌人。
2. 捕获敌人出生后的帧，再恢复到出生前帧。
3. 验证恢复后的 `spawnedEnemyEntityIds` 集合为空，当前生成数为 0，生成上限解除。
4. 验证回溯浏览期间，向前跨过出生帧时敌人以原 `EntityId` 恢复，不会重复生成。
5. 调用结束回溯的边界处理，验证 inactive 且不在恢复集合中的未来敌人被销毁并从注册表移除。
6. 验证炮台从恢复的 `spawnTimer` 继续推进，并可在周期结束后重新发射；活跃敌人数不超过上限。

## 手工验证

在 `World2-LeapOfFaith`：

1. 等待 `EnemySpawnerCannon` 发射一名敌人。
2. 在敌人仍存在时回溯到它出生之前。
3. 松开回溯并观察炮台火药引线与倒计时。
4. 确认旧敌人不再占用配额，炮台按恢复后的周期再次发射。
5. 重复一次回溯/恢复，确认不会累计隐藏对象或产生多于上限的敌人。

## 验收标准

- 单敌人上限下，回溯到敌人出生前会恢复空的 `spawnedEnemyEntityIds` 集合，当前生成敌人数为 0。
- 恢复正常时间后，炮台持续并完成目标帧的剩余倒计时。
- 新分支上，inactive 且属于被舍弃未来的炮台敌人被销毁；炮台可再次发射一名敌人，且不会超过配置上限。
- 回溯浏览期间向前跨过敌人出生帧时，敌人以原 `EntityId` 可逆恢复。
- 编辑器回归测试和场景手工验证均通过。
