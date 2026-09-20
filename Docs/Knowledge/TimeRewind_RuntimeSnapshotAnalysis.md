# TimeRewind 运行时快照实现分析

> 分析范围：`Assets/Common/Scripts` 中当前的 `TimeRewindManager`、`IRewindable` 实现及其运行时快照字段。
>
> 本文描述的是代码现状，不是需求设计。除非特别注明，文中的“每帧”均指 Unity 的**物理帧**（`FixedUpdate`），而非渲染帧。

## 1. 结论摘要

当前 `TimeRewind` 不是把整个场景序列化后整体回滚的系统。它是由 `TimeRewindManager` 维护的全局时间轴，加上各个 `IRewindable` 组件分别维护的强类型快照缓冲区组成的分布式回溯系统。

- 每个已注册且未被 `IgnoreTimeRewind` 排除的 `IRewindable`，都在每个正常物理帧调用一次 `CaptureSnapshot()`。
- 每个组件都拥有独立的 `RewindBuffer<Snapshot>`；没有单一的“场景快照对象”。
- 回溯时，管理器让所有参与组件同时调用 `StepBackward()`；前进历史时则调用 `StepForward()`。
- 当前共发现 21 类实际定义了 `Snapshot` 的可回溯组件。
- 系统会恢复显式写进快照的数据；任何未由某组件保存的运行时状态都不会自动回滚。

## 2. 采样、缓存与回放机制

### 2.1 采样频率与容量

`TimeRewindManager.FixedUpdate()` 负责采样。项目的 `Fixed Timestep` 为 `0.02` 秒，因此正常情况下每秒约采样 50 次。

管理器的 Prefab 配置 `rewindDurationSeconds = 10`。缓冲区容量由下面的逻辑计算：

```csharp
Mathf.CeilToInt(rewindDurationSeconds / Time.fixedDeltaTime)
```

按当前配置，每个已注册组件的缓冲区容量为 `ceil(10 / 0.02) = 500` 条快照。达到上限后，`RewindBuffer<T>` 删除最旧的一条记录。

相关源码：

- `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`
- `Assets/Common/Scripts/Rewind/RewindBuffer.cs`
- `Assets/Common/Prefabs/Systems/TimeRewindManager.prefab`
- `ProjectSettings/TimeManager.asset`

### 2.2 正常时间下的处理顺序

在未回溯、未处于死亡冻结时，管理器会：

1. 若当前处于历史中间位置（此前曾回溯），丢弃全局时间线的未来分支计数。
2. 遍历已注册的 `rewindables`。
3. 跳过带有同物体 `IgnoreTimeRewind` 的组件。
4. 对其余组件调用 `CaptureSnapshot()`。
5. 更新全局时间线帧数和当前位置。

每个具体组件再决定如何创建其 `Snapshot`。因此同一 GameObject 可以同时有多个独立快照：例如玩家的 `PlayerController` 保存角色逻辑状态，`RewindableRigidbody2D` 保存坐标和物理状态，`PlayerKeyState` 保存钥匙状态，`RewindableAnimator` 保存动画状态。

### 2.3 回溯与历史前进

- 默认按住 Left Shift 或 Right Shift 进入回溯，默认速度为 `-1`。
- W/S 可在 `-2 ~ +2` 间修改速度。
- 速度为负时，每个物理帧最多后退 1 或 2 条历史记录；速度为正时在已经缓存的未来历史中前进。
- 到达最旧记录、或前进到最新记录时，速度归零。
- 从过去松开回溯并继续正常运行时，每个 `RewindBuffer<T>.Push()` 都会删除当前位置之后的未来快照；生成器还会清理其隐藏的未来生成物。

快照应用时，各物理组件通常会先保持 `Rigidbody2D.simulated = false`，防止物理引擎在回溯过程重算并覆盖快照；退出回溯后再恢复快照中记录的模拟状态。

### 2.4 生命周期边界

组件通过 `OnEnable` 注册、`OnDisable` 注销。运行中生成的对象只有在生成、启用并注册之后才开始积累历史；回溯到它出生之前时，生成器通过“是否存在于当前时间线”的状态隐藏它，而不是重新销毁/实例化每一帧。

这意味着全局时间线与各组件的局部缓冲区并非严格等长：后生成、禁用过、或曾被排除的组件天然拥有更短或间断的历史。

## 3. 每个物理帧记录的运行时数据

下表中的字段名对应源码中的 `Snapshot` 字段。

### 3.1 通用回溯组件

| 组件 | 每条快照记录 | 恢复语义 |
|---|---|---|
| `RewindableTransform` | `Position`、`Rotation`、`Scale`、`Active` | 恢复世界坐标、世界旋转、本地缩放及 `activeSelf`。 |
| `RewindableRigidbody2D` | `Position`、`Rotation`、`LinearVelocity`、`AngularVelocity`、`Simulated`、`Active` | 恢复 Transform 与刚体速度；回溯期间暂时关闭模拟，结束后恢复 `Simulated`。 |
| `RewindableAnimator` | `StateHash`、`NormalizedTime`、`Speed`、`Parameters[]` | 恢复指定 Layer 的状态和循环内进度；参数数组包含每个 Animator Float / Int / Bool 参数的 hash、类型和值。 |

`RewindableAnimator` 的重要边界：

- 不保存 Trigger 参数。
- 只读取和恢复组件配置的一个 Layer。
- `NormalizedTime` 经 `Mathf.Repeat(..., 1f)` 处理，因此不保留动画已循环了多少次。
- 不保存 Animator 状态过渡的混合进度。

源码：

- `Assets/Common/Scripts/Rewind/RewindableTransform.cs`
- `Assets/Common/Scripts/Rewind/RewindableRigidbody2D.cs`
- `Assets/Common/Scripts/Rewind/RewindableAnimator.cs`

### 3.2 玩家、敌人与钥匙

| 组件 | 每条快照记录 |
|---|---|
| `PlayerController` | `IsDead`、`ColliderEnabled`、`SpriteVisible`、`PlayerDrivenHorizontalVelocity`、`IsClimbing`、`ActiveClimbZone`、`HasGroundMovementSupport`、`HadGroundMovementSupportLastFrame`、`MaxFallSpeedSinceUngrounded`。坐标、旋转和刚体速度由同物体必需组件 `RewindableRigidbody2D` 保存。 |
| `PlayerKeyState` | `HasRewindableKey`，即玩家是否持有普通、可回溯钥匙。 |
| `EnemyPatrol` | `Position`、`Rotation`、`LinearVelocity`、`AngularVelocity`、`GravityScale`、`FacingDirection`、`IsPresentInTimeline`、`IsDead`、`IsGroundedForAnimation`、`IsDeathFlightActive`、`IsDeathVisualActive`、`Simulated`、`ColliderEnabled`、`SpriteVisible`。 |
| `EnemyKeyState` | `HeldRewindableKey`，即敌人持有的普通可回溯 `KeyPickup` 对象引用。 |
| `AmbushRabbitEnemy` | `Position`、`Rotation`、线/角速度、`GravityScale`、`Constraints`、`CurrentState`、`StateElapsed`、`AttackCooldownRemaining`、`FacingDirection`、`HasLeftGroundSinceJumpStart`、`GroundJumpAnimationReplayVersion`、本体 Collider/侦测区/Sprite 开关、`Simulated`。 |
| `PipePlantEnemy` | `CurrentPhase`、`PhaseElapsed`、`PlantLocalPosition`、`RendererEnabled`、`KillZoneEnabled`。 |
| `KeyPickup` | `IsCollected`、物理 Collider 与拾取 Trigger 开关、Sprite 开关、`Position`、`Rotation`、线/角速度、`BodySimulated`、`EnemyHolder` 引用。 |
| `UsedKeyDrop` | `IsDropped`、`Position`、`Rotation`、线/角速度、Collider 开关、Sprite 开关、`Simulated`。 |

钥匙的特殊语义：

- `PlayerKeyState` 不记录 `hasIgnoreTimeRewindKey`。
- `EnemyKeyState` 不记录 `heldIgnoreTimeRewindKey`。
- 因此，带 `IgnoreTimeRewind` 的钥匙持有状态不会随着历史回退而复原；这是有意实现的“不可回溯钥匙”语义。

源码：

- `Assets/Common/Scripts/Characters/PlayerController.cs`
- `Assets/Common/Scripts/Characters/PlayerKeyState.cs`
- `Assets/Common/Scripts/Characters/EnemyPatrol.cs`
- `Assets/Common/Scripts/Characters/EnemyKeyState.cs`
- `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs`
- `Assets/Common/Scripts/Characters/PipePlantEnemy.cs`
- `Assets/Common/Scripts/Interactables/KeyPickup.cs`
- `Assets/Common/Scripts/Interactables/UsedKeyDrop.cs`

### 3.3 机关、平台与门

| 组件 | 每条快照记录 |
|---|---|
| `LeverSwitch2D` | `CurrentDirection`。拨杆的视觉表现和绑定的平台状态据此重新计算。 |
| `SolidMovingPlatform` | `Position`、`CurrentDirection`、`CurrentVelocity`、`BodyLinearVelocity`、`BodyAngularVelocity`、`IsMoving`、`BodySimulated`、`ColliderEnabled`。 |
| `CloudPlatform` | `Position`、`Rotation`、线/角速度、`GenerationElapsedSeconds`、`SolidObstacleFadeElapsedSeconds`、`IsLifecyclePresent`、`IsFadingOutOnSolidObstacle`、`Simulated`。 |
| `KeyDoor` | `IsOpen`、`ColliderEnabled`、`PanelLocalY`。 |
| `EnemyClearUnlockDoor` | `IsUnlocked`、`ColliderEnabled`、`RemainingAliveEnemyCount`、`DeadEnemyCount`、`PanelLocalY`。敌人槽位 UI 在应用快照时由计数重新刷新。 |

源码：

- `Assets/Common/Scripts/Devices/LeverSwitch2D.cs`
- `Assets/Common/Scripts/Environment/SolidMovingPlatform.cs`
- `Assets/Common/Scripts/Environment/CloudPlatform.cs`
- `Assets/Common/Scripts/Interactables/KeyDoor.cs`
- `Assets/Common/Scripts/Interactables/EnemyClearUnlockDoor.cs`

### 3.4 炮台、生成器与生成物

| 组件 | 每条快照记录 |
|---|---|
| `CannonSpawner` | `SpawnTimer`、`IsPreparingToFire`、`SpawnedEnemyTotalCount`。 |
| `CloudPlatformCannonSpawner` | `SpawnTimer`、`IsPreparingToFire`、`SpawnedPlatformCount`。 |
| `ProjectileCannonSpawner` | `CycleElapsedTime`、`HasFiredAtLeastOnce`、`SpawnedProjectileCount`。 |
| `CannonProjectile` | `Position`、`Rotation`、线/角速度、`IsSpawnedInTimeline`、`IsLifecyclePresent`、`Simulated`。 |

生成器保存的是生成进度和数量，而不是每个生成物的完整嵌套快照。具体对象本身（敌人、云平台、炮弹）各自拥有 `IRewindable` 和独立快照。

回溯到生成之前时，生成器根据数量把超出数量的已生成对象设为“不在当前时间线”；不会在每一个回溯帧都重新实例化或 Destroy。退出回溯并从过去形成新分支时，生成器会删除隐藏的未来对象。

炮口烟雾是一个例外：它不进入历史，开始回溯时会直接销毁当前烟雾实例。

源码：

- `Assets/Common/Scripts/Devices/CannonSpawner.cs`
- `Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`
- `Assets/Common/Scripts/Devices/ProjectileCannonSpawner.cs`
- `Assets/Common/Scripts/Projectiles/CannonProjectile.cs`

### 3.5 背景音乐

`BackgroundMusicRewindPlayer` 每条快照仅记录：

- `CumulativePlaybackSeconds`：从 BGM 启动起累计的播放秒数。
- `WasPlaying`：该历史点是否正在播放。

回溯时组件根据历史播放位置寻址反向 BGM；回溯结束时再映射回正向 BGM 的播放时间。普通一次性音效和一般 `AudioSource` 的完整状态不在该机制的通用覆盖范围内。

源码：`Assets/Common/Scripts/Audio/BackgroundMusicRewindPlayer.cs`

## 4. IgnoreTimeRewind 的影响

管理器通过下面的语义判断排除对象：

```csharp
component != null && component.GetComponent<IgnoreTimeRewind>() != null
```

因此，带有 `IgnoreTimeRewind` 的**同一个 GameObject**上的 `IRewindable` 会：

- 不被调用 `CaptureSnapshot()`；
- 不被调用 `StepBackward()` 或 `StepForward()`；
- 不接收 `OnRewindStart()` / `OnRewindEnd()`；
- 在脚本使用 `ShouldAdvanceWorldSimulation(this)` 的前提下，于其他物体回溯期间继续正常运行。

该检查不是向父物体递归查询。生成物和杠杆/平台这类关联对象依靠 `IgnoreTimeRewindInheritanceUtility` 显式补齐标记，而不是隐式父子继承。

相关源码：

- `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`
- `Assets/Common/Scripts/Rewind/IgnoreTimeRewind.cs`
- `Assets/Common/Scripts/Rewind/IgnoreTimeRewindInheritanceUtility.cs`

## 5. 未被自动记录的状态与实现边界

以下状态不会因为某个对象“在场景中”而自动回溯，必须由对应组件显式加入 `Snapshot`：

- 不实现 `IRewindable` 的脚本私有状态、全局/static 状态、随机数状态。
- 未显式保存的 Transform 层级关系、父节点、Sprite、颜色、材质、排序层与渲染参数。
- 未显式保存的 Collider 形状、Layer、Trigger 配置及接触缓存。
- 通用 `RewindableRigidbody2D` 未保存的刚体配置，如质量、阻尼、重力倍率、约束；少数敌人组件因为业务需要额外保存了重力和约束。
- Animator Trigger、其他 Layer、状态过渡混合、循环次数。
- 相机、输入队列、普通粒子、绝大多数一次性音效和 UI 状态。
- 死亡冻结计时器 `PlayerDeathWorldFreezeController.deathElapsedSeconds`。它不是历史状态；控制器会根据回退后 `PlayerController.IsDead` 的当前值重新判断是否应冻结世界。

## 6. 后续维护建议

新增任何会影响玩法结果的运行时字段时，应同时检查以下问题：

1. 该字段是否在回溯后必须与历史一致；若是，加入对应 `Snapshot` 并在 `ApplySnapshot` 恢复。
2. 该对象是否需要 `IRewindable`，还是应继承 `IgnoreTimeRewind` 语义。
3. 若对象由生成器创建，是否需要“出生前不存在 / 分支未来清理”的时间线存在性状态。
4. 物理对象在快照应用时是否应关闭 `Rigidbody2D.simulated`，并在回溯结束后恢复。
5. 视觉、动画、音效是由逻辑状态重建，还是也需要单独快照；不要默认它们会自动随逻辑回退。

