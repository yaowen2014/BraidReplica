# 时间回溯状态字段盘点与精简审查

## 目的与范围

本文用于审查当前时间回溯快照是否保存了足够且不过量的状态。

盘点范围是所有实际实现 `IRewindEntityStateChannel` 的业务/框架通道，以及由 `[RewindState]` 自动生成的通道。只有 `WriteFullState`（或生成代码）实际写入的值才列入表格；Inspector 配置、组件引用、临时缓存和纯派生值不计入。

每个 `RewindEntity` 可以同时拥有多个通道。例如一个动态角色通常同时包含：业务状态、`RewindTransformStateChannel`、`RewindRigidbody2DStateChannel` 和（若存在）`RewindAnimatorStateChannel`。

审查结论标记：

- **保留**：删除后无法从同一帧的其他权威状态可靠恢复，或会改变行为。
- **暂保留**：看似可推导，但依赖恢复顺序、物理接触或视觉规则；需先做专项验证。
- **候选**：存在明确的重复来源；只有完成所述重构和测试后才可删除。

## 业务状态通道

| 类 / 通道 | 字段名 | 类型 | 用途 | 精简判断 |
| --- | --- | --- | --- | --- |
| `PlayerController` | `playerDrivenHorizontalVelocity` | `float` | 玩家输入产生的水平驱动速度。 | **保留**；刚体速度不能区分输入驱动、平台携带和碰撞后的速度。 |
|  | `isDead` | `bool` | 玩家死亡状态。 | **保留**。 |
|  | `isClimbing` | `bool` | 是否处于攀爬状态。 | **保留**；刚体状态无法表达。 |
|  | `activeClimbZoneId` | `int` | 当前攀爬区域的场景内标识。 | **保留**；用于恢复后重新绑定区域。 |
|  | `climbReattachCooldownRemaining` | `float` | 脱离攀爬后再次附着的剩余冷却。 | **保留**。 |
|  | `isGrounded` | `bool` | 当前落地语义状态。 | **暂保留**；恢复期间不运行物理，不能立即由接触结果重建。 |
|  | `hasObservedAirborneDescent` | `bool` | 离地后是否已观察到下落。 | **保留**；影响落地判定。 |
|  | `maxFallSpeedSinceUngrounded` | `float` | 本次离地以来的最大下落速度。 | **保留**；用于落地效果/判定，不能由恢复瞬间速度替代。 |
| `PlayerKeyState` | `hasRewindableKey` | `bool` | 玩家是否持有可回溯钥匙。 | **保留**。 |
| `EnemyKeyState` | `heldRewindableKeyEntityId` | `long`（`EntityId`） | 敌人持有的可回溯钥匙实体。 | **保留**；实体关系在恢复后重新解析。 |
| `AmbushRabbitEnemy` | `currentState` | `State` 枚举 | 伏击兔 AI 当前状态。 | **保留**。 |
|  | `stateElapsed` | `float` | 当前 AI 状态已持续时间。 | **保留**。 |
|  | `attackCooldownRemaining` | `float` | 攻击冷却剩余时间。 | **保留**。 |
|  | `groundedDecisionLockRemaining` | `float` | 落地决策锁定剩余时间。 | **保留**。 |
|  | `facingDirection` | `FacingDirection` 枚举 | 敌人朝向。 | **保留**；既影响逻辑也影响视觉。 |
|  | `hasLeftGroundSinceJumpStart` | `bool` | 本次起跳后是否已离地。 | **保留**。 |
|  | `groundJumpAnimationReplayVersion` | `int` | 强制重播起跳动画的版本号。 | **暂保留**；若改为由状态迁移统一驱动，可进一步评估。 |
| `PipePlantEnemy` | `currentPhase` | `Phase` 枚举 | 管道花当前阶段。 | **保留**。 |
|  | `phaseElapsed` | `float` | 当前阶段已持续时间。 | **保留**。 |
| `EnemyPatrol` | `facingDirection` | `HorizontalDirection` 枚举 | 巡逻敌人的朝向。 | **保留**。 |
|  | `isPresentInTimeline` | `bool` | 敌人是否仍在业务时间线中。 | **暂保留**；场景敌人用它表达“已飞出画面但对象尚未销毁”，不能直接等同全局实体生命周期。 |
|  | `isDead` | `bool` | 敌人是否死亡。 | **保留**。 |
|  | `isGroundedForAnimation` | `bool` | 动画使用的落地语义。 | **暂保留**；恢复时无物理模拟，直接重算会产生一帧错误动画。 |
|  | `deathFlightActive` | `bool` | 死亡击飞是否仍在进行。 | **暂保留**；目前决定刚体是否继续模拟。 |
|  | `deathVisualActive` | `bool` | 死亡视觉是否仍显示。 | **候选**；现有流程中可能由 `isDead`、`deathFlightActive` 与 `isPresentInTimeline` 推导，需穷举死亡边界后确认。 |
|  | `isCannonEjecting` | `bool` | 是否正处于炮管弹射阶段。 | **保留**。 |
|  | `isBehindBarrelVisual` | `bool` | 是否仍处于炮管视觉后方。 | **候选**；可由刚体位置、`ejectionStartPosition`、`ejectionDirection`、`ejectionDistance` 与视觉阈值重算。 |
|  | `ejectionElapsedTime` | `float` | 炮管弹射已进行时间。 | **保留**。 |
|  | `ejectionStartPosition` | `Vector2` | 弹射起点。 | **保留**。 |
|  | `ejectionDirection` | `Vector2` | 弹射方向。 | **保留**。 |
|  | `ejectionDistance` | `float` | 弹射距离。 | **保留**。 |
|  | `ejectionDuration` | `float` | 弹射持续时间。 | **保留**。 |
|  | `ejectionVisualClearanceDistance` | `float` | 离开炮管视觉遮挡所需距离。 | **保留**；也是推导视觉状态的依据。 |
|  | `ejectionInitialSpeed` | `float` | 弹射结束后发射速度。 | **保留**。 |
| `CannonProjectile` | `trajectoryAnchorPosition` | `Vector2` | 炮弹弹道锚点位置。 | **保留**。 |
|  | `trajectoryAnchorFrameId` | `long` | 建立弹道锚点的时间帧。 | **保留**。 |
|  | `moveDirection` | `Vector2` | 飞行方向。 | **保留**；出膛期刚体速度可为零。 |
|  | `moveSpeed` | `float` | 当前飞行速度。 | **暂保留**；它也是配置的运行时副本，若保证永不动态修改可改为只读配置。 |
|  | `lifecycleOriginPosition` | `Vector2` | 用于最大飞行距离判断的起点。 | **保留**。 |
|  | `maxTravelDistance` | `float` | 最大飞行距离。 | **暂保留**；若全程等于生成配置，能从重建配方恢复。 |
|  | `isCannonEjecting` | `bool` | 是否正在出膛。 | **保留**。 |
|  | `isBehindBarrelVisual` | `bool` | 是否仍在炮管视觉后方。 | **候选**；与巡逻敌人的同名字段一样，可由位置和出膛参数推导。 |
|  | `ejectionStartPosition` | `Vector2` | 出膛动画起点。 | **保留**。 |
|  | `ejectionStartFrameId` | `long` | 出膛开始帧。 | **保留**。 |
|  | `ejectionDirection` | `Vector2` | 出膛方向。 | **保留**。 |
|  | `ejectionDistance`、`ejectionDuration`、`ejectionVisualClearanceDistance` | `float` | 出膛距离、持续时间和视觉避让距离。 | **保留**。 |
|  | `ownerEntityId` | `long`（`EntityId`） | 创建炮弹的实体引用。 | **保留**。 |
| `ProjectileCannonSpawner` | `cycleElapsedTime` | `float` | 发射周期进度。 | **保留**。 |
|  | `hasFiredAtLeastOnce` | `bool` | 是否至少已发射一次。 | **保留**；首发延迟与循环逻辑需要。 |
|  | `spawnedProjectileSequence` | `long` | 生成炮弹的逻辑序号。 | **保留**；用于稳定的运行时实体身份。 |
|  | `activeTimelineProjectileSequence` | `long` | 当前时间线分支对应的序号。 | **保留**。 |
| `CannonSpawner` | `spawnTimer` | `float` | 敌人炮台生成计时。 | **保留**。 |
|  | `isPreparingToFire` | `bool` | 是否处于开火预备状态。 | **暂保留**；理论上可由计时推导，实际还驱动引线视觉，需验证边界帧。 |
|  | `spawnedEnemyTotalCount` | `int` | 已生成敌人总数。 | **保留**；用于生成上限，不能由当前存活对象数量代替。 |
| `CloudPlatformCannonSpawner` | `spawnTimer`、`isPreparingToFire` | `float`、`bool` | 云平台炮台的发射进度与预备状态。 | **暂保留**；与 `CannonSpawner` 同样需以视觉边界帧验证后才可合并。 |
| `CloudPlatform` | `generationElapsedSeconds` | `float` | 生成动画进度。 | **保留**。 |
|  | `solidObstacleFadeElapsedSeconds` | `float` | 碰到实体障碍物后的淡出进度。 | **保留**。 |
|  | `isSpawnedInTimeline` | `bool` | 生成器对平台的业务存在门控。 | **候选**；运行时生成的平台可考虑统一改用全局生命周期，但场景内平台需另设语义。 |
|  | `isLifecyclePresent` | `bool` | 平台自身生命周期状态。 | **暂保留**；目前既支持场景对象失效，也支持运行时对象销毁。 |
|  | `isFadingOutOnSolidObstacle` | `bool` | 是否处于障碍物淡出过程。 | **保留**。 |
|  | `moveDirection` | `Vector2` | 移动方向。 | **暂保留**；若速度/方向永远由配置决定可推导，否则应保存。 |
| `SolidMovingPlatform` | `currentDirection` | `MovementDirection` 枚举 | 当前移动方向。 | **保留**；静止时仍需知道后续应向哪边移动。 |
|  | `currentVelocity` | `Vector2` | 当前平台速度。 | **候选**；若严格等于方向 × 配置速度，可在恢复后重算；需验证折返/暂停帧。 |
|  | `isMoving` | `bool` | 是否正在移动。 | **暂保留**；不能单凭速度安全地区分暂停与初始化。 |
| `CloudPlatformV2Visual` | `facing` | `Facing` 枚举 | 云平台视觉朝向。 | **保留**。 |
|  | 每个 Emitter 的 `NextSpawnIn`、`RandomState` | `float`、`uint` | 三组云气的下一次生成时间与确定性随机状态。 | **保留**；保证倒带后粒子序列一致。 |
|  | 每个云气块的 `Active`、`SpriteIndex`、`LocalPosition` | `bool`、`int`、`Vector2` | 云气块是否存在、图块选择、位置。 | **保留**；视觉状态无法从单一时间可靠重建。 |
|  | 每个云气块的 `RelativeOpposingSpeed`、`Age`、`Lifetime`、`Scale` | `float` | 云气块运动与生命周期。 | **保留**。 |
| `LeverSwitch2D` | `currentDirection`、`hasBeenUsed` | `LeverDirection` 枚举、`bool` | 撬杆方向及是否已经触发。 | **保留**。 |
| `KeyPickup` | `isCollected` | `bool` | 钥匙是否已被收集。 | **保留**。 |
|  | `enemyHolderEntityId` | `long`（`EntityId`） | 当前持有钥匙的敌人。 | **保留**。 |
| `UsedKeyDrop` | `isDropped` | `bool` | 已使用钥匙是否已掉落。 | **保留**。 |
| `KeyDoor` | `isOpen` | `bool` | 门是否已开启。 | **保留**。 |
|  | `panelLocalY` | `float` | 门板在开门过程中的局部 Y 坐标。 | **保留**；支持停在动画中间的精确倒带。 |
| `EnemyClearUnlockDoor` | `IsUnlocked` | `bool` | 清敌门是否解锁。 | **保留**。 |
|  | `RemainingAliveEnemyCount`、`DeadEnemyCount` | `int` | 敌人的存活/死亡计数。 | **暂保留**；可由敌人状态扫描重建，但恢复顺序与运行时生成实体会使其不稳定。 |
|  | `panelRenderer.transform.localPosition.y` | `float` | 门板当前位置。 | **保留**；门板是子物体，不由根 Transform 通道覆盖。 |
| `ParallaxLayer` | `hasCapturedState`、`hasActivatedParallax`、`activationCameraDeltaX` | `bool`、`bool`、`float` | 视差层初始化、激活及激活时相机位移。 | **保留**。 |
| `BackgroundMusicRewindPlayer` | `cumulativePlaybackSeconds`、`wasPlayingAtCurrentHistoryPoint` | `float`、`bool` | BGM 时间线位置与该帧播放状态。 | **保留**；分支后不能只依据全局时间推算。 |

## 框架状态与实体生命周期

| 类 / 通道 | 字段名 | 类型 | 用途 | 精简判断 |
| --- | --- | --- | --- | --- |
| `RewindTransformStateChannel` | `localPosition`、`localRotation`、`localScale` | `Vector3`、`Quaternion`、`Vector3` | 通用 Transform 的局部变换。 | **保留**；但与刚体通道的位置/旋转有重叠，见下方首要审查项。 |
| `RewindRigidbody2DStateChannel` | `position`、`rotation` | `Vector2`、`float` | 刚体世界空间状态。 | **保留**。 |
|  | `linearVelocity`、`angularVelocity` | `Vector2`、`float` | 刚体速度状态。 | **保留**。 |
|  | `gravityScale`、`constraints` | `float`、`RigidbodyConstraints2D` | 刚体物理配置中的运行时可变部分。 | **保留**。 |
| `RewindAnimatorStateChannel` | `fullPathHash`、`normalizedTime`、`restoredNormalSpeed` | `int`、`float`、`float` | Animator 状态节点、播放进度、正常时间播放速度。 | **保留**。 |
|  | `parameterCount`；每个参数的 `nameHash`、`type`、`value` | `int`；`int`、枚举、`float/int/bool` | 所有可序列化 Animator 参数。 | **保留**；Trigger 不在该序列化范围内。 |
| `RewindEntity` / 全局时间线 | `EntityId`、`IsExist`、`RebuildRecipe` | `long`、`bool`、`RebuildRecipe` | 标识实体、记录该帧是否存在，并在需要时重建运行时对象。 | **保留**。 |
| `RewindEntityLifecycleChange` | `FrameId`、`EntityId`、`Kind` | `long`、`long`、`RewindEntityLifecycleKind` | 创建、销毁、停用等生命周期事件。 | **保留**。 |

## 首要精简机会与建议顺序

当前最值得优先验证的不是简单删掉 `bool`，而是处理**跨通道重复**。建议按以下顺序做独立小改动，每一步都跑倒带、分支、运行时创建/销毁和物理碰撞验证：

1. **Transform 与 Rigidbody2D 的位置/旋转重复**
   - 同一刚体根节点同时有这两个通道时，`Transform.localPosition/localRotation` 与 `Rigidbody2D.position/rotation` 都会写入快照。
   - 这可能是体积收益最大的候选，但父子层级、局部/世界坐标和恢复顺序会影响正确性。
   - 可行方向：为带 `Rigidbody2D` 的根节点建立“刚体负责位置与旋转、Transform 只保存缩放”的专用通道版本；不要直接删 Transform 通道。

2. **炮管视觉层级布尔值**
   - `EnemyPatrol.isBehindBarrelVisual` 与 `CannonProjectile.isBehindBarrelVisual` 都可望由位置及出膛参数推导。
   - 先将恢复后逻辑改为重算该值，并添加“恰好越过 `ejectionVisualClearanceDistance`”的前后帧测试；通过后再移除快照字段。

3. **`SolidMovingPlatform.currentVelocity`**
   - 若速度始终严格等于 `currentDirection × moveSpeed`，可改为恢复后派生。
   - 若存在减速、阻挡、暂停或脚本临时改速，必须保留。

4. **运行时生成物的双重生命周期语义**
   - `CloudPlatform.isSpawnedInTimeline`、`isLifecyclePresent` 与全局 `IsExist` 有潜在重叠。
   - 先区分“对象存在”与“对象存在但不提供支撑面”的业务需求；只有统一生命周期模型后才可删字段。场景内对象不能直接套用运行时对象的规则。

## 不建议为节省字节而删除的状态

- AI 阶段、阶段计时、冷却、关系 `EntityId`、生成序列和实体生命周期。
- 正在进行中的开门、生成、淡出、出膛等动画/过程进度。
- 云气视觉的随机状态与逐块状态；它们改为从时间重放会显著提高恢复复杂度，并容易在分支后漂移。
- 玩家攀爬、落地与下落语义；倒带恢复时物理世界被冻结，无法安全依赖即时碰撞查询补全。

## 结论

现有字段总体以“可精确恢复”为优先，**没有发现可以不经重构就安全删除的关键业务状态**。如果目标是显著缩小快照，优先处理刚体与 Transform 的重复位置/旋转；如果目标是减少字段数量，则先验证炮管视觉状态和移动平台速度这两类明确候选。其余字段建议保持现状。
