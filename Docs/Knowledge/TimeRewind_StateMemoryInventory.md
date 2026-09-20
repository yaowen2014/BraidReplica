# TimeRewind 状态与每帧内存清单

> 代码审计范围：`Assets/Common/Scripts` 中直接实现 `IRewindable` 的 23 个组件。本文以当前代码为准，记录的是**回溯历史数据**，不是 GameObject、纹理、网格、物理对象或 C# 组件本体的内存。
>
> 审计日期：2026-09-13。`ParallaxLayer` 是正确的组件名（不是 `ParallelLayer`）。

## 结论先行

绝大多数组件已使用 `RewindStateTimeline<T>` + 全局 `RewindHistoryStore`。它们并非每帧都保存完整快照：首次、周期关键帧或状态变化时才写入 payload；连续不变的一段只写一个 1 B 标记。

例外是 `CloudPlatformV2Visual`。它使用旧的 `RewindBuffer<Snapshot>`，每个捕获帧都会创建并保留三份 `PieceState[]`；默认三个 emitter 各 5 个云片时，约为 **608 B/物理帧**（64 位运行时的估算，不含数组页的少量摊销）。它是当前最需要优先关注的回溯内存来源之一。

## 计量口径

### 编码规则

`RewindStateWriter` 没有对齐、压缩或位打包：

| 写入 API | 占用 |
| --- | ---: |
| `WriteBool` / `WriteByte` | 1 B |
| `WriteInt32` / `WriteSingle` | 4 B |
| `WriteInt64` | 8 B |
| `WriteVector2` | 8 B |
| `WriteVector3` | 12 B |
| `WriteQuaternion` | 16 B |

表中的 `S` 为写入一份完整状态的 payload；`K` 为关键帧 payload；`D` 为状态发生变化时的 Difference payload。除特别说明外，`K = 2S`，因为关键帧会写入「前状态 + 后状态」，支持倒放和正放直接取值。

| 术语 | 含义 |
| --- | --- |
| `K` | 关键帧间隔；绝大多数是 300 个物理帧，`PlayerKeyState` / `EnemyKeyState` 是 600，`RewindableRigidbody2D` 是 120。默认 `fixedDeltaTime=0.02` 时，300 帧约 6 秒。 |
| `D` | Difference 的 payload。`范围`表示使用掩码，只写改变的字段。 |
| `Continuous` | 进入连续不变状态时只写 1 B；之后持续不变的帧不写 payload、也不写状态记录，直到状态变化或下一个关键帧。 |

### 从 payload 到实际保留内存

`RewindHistoryStore` 的 `RetainedPayloadBytes` 只统计下表的 payload。实际托管内存还包括：

- 每个已写入的 `StateRecord` 约 **40 B**（64 位运行时对该 struct/List 槽位的估算）；
- payload 按 16 KB page 分配，`ReservedPayloadBytes` 可能大于实际 payload；
- participant 元数据、字典、List 容量和生命周期事件；生命周期事件在 64 位运行时通常约 24 B/条；
- `CloudPlatformV2Visual` 不走该 Store，见后文。

因此，用于预算时应分别算：

```text
Payload(frame) = Σ 所有参与者本帧写入的 K / D / Continuous payload
StoreIndex(frame) ≈ 40 B × 本帧新写入的 StateRecord 数量
Retained ≈ 历史窗口内上述两者之和，再加 page/集合/生命周期开销
```

对于状态在整个区间都不变、关键帧间隔为 `K` 的组件，长期平均 payload 近似为 `(完整关键帧 payload + 1 B Continuous) / K`。这不能用于持续变化的计时器、位置或动画。

## 回溯状态变量总表

这是唯一的状态变量陈列表。每行的「内存大小」是该变量在**一份完整状态 `S`** 中的编码 payload，不含关键帧/差分中前后各写一次的倍数，也不含 `StateRecord` 索引。`必需`代表按当前玩法要精确回放就必须保留；「可移除」均有明确前提，不代表可无条件删除。

| 组件 | 状态变量 | 用途 | 内存大小 | 备注 |
| --- | --- | --- | ---: | --- |
| `BackgroundMusicRewindPlayer` | `CumulativePlaybackSeconds: float` | 记录跨循环累计播放时间；回放时映射到正向/反向音频片段的正确采样位置。 | 4 B | **必需**，否则倒回时只能从头播或产生音频跳变。若音乐不要求可逆播放，可移除整个组件。 |
| 同上 | `WasPlaying: bool` | 区分该历史时刻应播放还是停止，避免倒回时把已停止的 BGM 恢复为播放。 | 1 B | **必需**，除非业务规定 BGM 永远播放。 |
| `ParallaxLayer` | `LocalPosition: Vector3` | 保存图层已应用的局部偏移，使倒回时背景与前景/相机处于同一历史相位。 | 12 B | 对视觉连续性**必需**；若可由历史相机位置和纯函数重新计算，可改为不存。 |
| 同上 | `HasCapturedState: bool` | 标识初始局部位置是否已锁定，防止回放前再次把已移动位置误当初始值。 | 1 B | 当前初始化流程**必需**；若初始值改为序列化常量或由场景加载确定，可移除。 |
| 同上 | `HasActivatedParallax: bool` | 记录近视口激活模式是否已跨过激活门槛，保证倒放会回到未激活状态。 | 1 B | 该模式下**必需**；只使用 Immediate 模式时可移除。 |
| 同上 | `ActivationCameraDeltaX: float` | 保存首次激活时的相机横向基准，用于之后计算视差偏移而不改变相位。 | 4 B | 近视口激活模式下**必需**；若以激活帧号/相机历史推导，可替换而非直接删除。 |
| `PlayerController` | `IsDead: bool` | 决定玩家是否进入死亡表现、输入/碰撞限制及复活前状态。 | 1 B | **必需**；删除会导致跨越死亡事件回放错误。 |
| 同上 | `ColliderEnabled: bool` | 恢复玩家身体碰撞器启用状态，避免死亡或特殊状态下产生错误阻挡/触发。 | 1 B | **必需**，除非严格由 `IsDead` 与其他状态唯一推导。 |
| 同上 | `SpriteVisible: bool` | 恢复死亡/隐藏时精灵是否可见。 | 1 B | 仅视觉一致性需要；允许视觉重建或完全由 `IsDead` 推导时可移除。 |
| 同上 | `PlayerDrivenHorizontalVelocity: float` | 保存玩家输入控制的横向速度分量，回放结束后物理能从正确动量继续。 | 4 B | **必需**；不能仅用 Rigidbody 速度替代，因为它区分玩家驱动与外力。 |
| 同上 | `IsClimbing: bool` | 决定攀爬运动、重力和输入解释。 | 1 B | **必需**；删除会使回放后攀爬/落地模式错位。 |
| 同上 | `ActiveClimbZoneId: int` | 标识当前绑定的攀爬区域，恢复时重新建立正确的区域引用。 | 4 B | 攀爬时**必需**；若只允许单一攀爬区或可用位置唯一查找，可改为条件存储。 |
| 同上 | `IsGrounded: bool` | 保存接地判定的历史结果，影响跳跃、落地动画和坡面逻辑。 | 1 B | **必需**，物理接触在恢复瞬间不保证可立即重算一致。 |
| 同上 | `HasObservedAirborneDescent: bool` | 记录离地后是否已观察到下落，用于正确触发落地逻辑。 | 1 B | 对当前落地状态机**必需**；重构为可由速度/接地事件推导后可移除。 |
| 同上 | `MaxFallSpeedSinceUngrounded: float` | 保存离地以来的最大下落速度，用于分级落地、反弹或音效判定。 | 4 B | 有对应玩法时**必需**；若取消基于落速的分级效果可移除。 |
| 同上 | `ClimbReattachCooldownRemaining: float` | 防止刚离开攀爬区后在历史帧中立即错误重新附着。 | 4 B | **必需**，除非改为记录离开帧号并由帧差推导。 |
| `RewindableRigidbody2D` | `Position: Vector3` | 恢复刚体和 Transform 的世界位置。 | 12 B | **必需**；若同物体已有权威组件（如炮弹轨迹）可避免同时挂载本组件，不能简单双存。 |
| 同上 | `Rotation: Quaternion` | 恢复物体朝向和碰撞体方向。 | 16 B | 旋转影响玩法时**必需**；纯 2D 且永远不旋转的对象可移除或改为角度 float。 |
| 同上 | `LinearVelocity: Vector2` | 恢复下一物理步的线速度。 | 8 B | **必需**；仅恢复位置会导致松开回溯后运动断裂。 |
| 同上 | `AngularVelocity: float` | 恢复下一物理步的角速度。 | 4 B | 有旋转刚体时**必需**；冻结旋转的对象可移除。 |
| 同上 | `GravityScale: float` | 恢复攀爬、飞行等期间改写过的刚体重力倍率。 | 4 B | 当前可变时**必需**；项目若保证永远等于 prefab 配置可移除。 |
| 同上 | `Simulated: bool` | 恢复刚体是否参与 2D 物理模拟。 | 1 B | **必需**，不能仅用 `Active` 推导。 |
| 同上 | `Active: bool` | 恢复 GameObject 的激活状态。 | 1 B | 对以失活表达生命周期的对象**必需**；使用独立生命周期系统时可移除。 |
| `EnemyPatrol` | `LinearVelocity: Vector2` | 恢复巡逻、反弹、死亡飞行后的线速度。 | 8 B | **必需**。 |
| 同上 | `AngularVelocity: float` | 恢复死亡或物理交互期间的角速度。 | 4 B | 有角运动时**必需**；明确锁定旋转时可移除。 |
| 同上 | `GravityScale: float` | 恢复正常巡逻与死亡飞行等状态使用的重力倍率。 | 4 B | 当前状态机可修改时**必需**；固定重力时可移除。 |
| 同上 | `Simulated: bool` | 控制刚体在死亡、回放或生命周期切换时是否参与物理。 | 1 B | **必需**。 |
| 同上 | `FacingDirection: byte` | 决定巡逻移动和精灵朝向。源码特意以 byte 写入。 | 1 B | **必需**；可由速度推导仅在静止时会丢失朝向。 |
| 同上 | `IsPresentInTimeline: bool` | 表示该敌人在本时间线帧是否存在/可见。 | 1 B | **必需**；与生成器的存在性门控配合。 |
| 同上 | `IsDead: bool` | 恢复死亡逻辑分支。 | 1 B | **必需**。 |
| 同上 | `IsGroundedForAnimation: bool` | 保持落地/空中动画判定的历史连续性。 | 1 B | 视觉为主但会影响动画状态；允许动画重算时可移除。 |
| 同上 | `IsDeathFlightActive: bool` | 区分死亡后仍在物理飞行和已结束飞行。 | 1 B | **必需**，否则死亡回放阶段错误。 |
| 同上 | `IsDeathVisualActive: bool` | 控制死亡残留视觉是否仍显示。 | 1 B | 视觉一致性需要；若视觉完全由死亡帧号推导可移除。 |
| 同上 | `ColliderEnabled: bool` | 恢复敌人身体碰撞器。 | 1 B | **必需**。 |
| 同上 | `SpriteVisible: bool` | 恢复敌人精灵显示。 | 1 B | 视觉字段；可由存在性/死亡状态统一推导时移除。 |
| 同上 | `IsCannonEjecting: bool` | 标识是否仍处于炮管推出阶段。 | 1 B | **必需**，控制碰撞、运动和排序。 |
| 同上 | `IsBehindBarrelVisual: bool` | 标识推出阶段是否应位于炮管视觉后方。 | 1 B | 纯视觉；可由弹出进度与阈值推导。 |
| 同上 | `EjectionElapsedTime: float` | 保存推出动画已过时间，决定当前位置和推出阶段。 | 4 B | 当前实现**必需**；改存起始帧号可由帧差推导并减少持续变化。 |
| 同上 | `EjectionStartPosition: Vector2` | 推出插值的起点。 | 8 B | **必需**，除非炮口位置在历史中可唯一恢复。 |
| 同上 | `EjectionDirection: Vector2` | 推出方向；同时影响朝向。 | 8 B | **必需**，除非由生成器和朝向唯一推导。 |
| 同上 | `EjectionDistance: float` | 推出行程长度。 | 4 B | 通常是配置常量；若出生后绝不改动，可不进 Snapshot。 |
| 同上 | `EjectionDuration: float` | 推出持续时间。 | 4 B | 通常是配置常量；若出生后绝不改动，可不进 Snapshot。 |
| 同上 | `EjectionVisualClearanceDistance: float` | 决定何时切换炮管前后排序。 | 4 B | 通常是配置常量；可由配置读取，前提是运行中不改。 |
| 同上 | `EjectionInitialSpeed: float` | 推出完成后接入巡逻移动的初始速度。 | 4 B | 若与配置速度永远相同可移除；存在运行时发射倍率时应保留。 |
| `AmbushRabbitEnemy` | `Position: Vector3` | 恢复伏击兔的精确位置。 | 12 B | **必需**。 |
| 同上 | `Rotation: Quaternion` | 恢复刚体/视觉朝向。 | 16 B | 若 2D 始终无旋转可移除；当前完整物理恢复中建议保留。 |
| 同上 | `LinearVelocity: Vector2` | 恢复跳跃、攻击和落地后的动量。 | 8 B | **必需**。 |
| 同上 | `AngularVelocity: float` | 恢复物理角速度。 | 4 B | 冻结旋转时可移除。 |
| 同上 | `GravityScale: float` | 恢复跳跃/攻击状态调整的重力。 | 4 B | **必需**，除非所有状态固定重力。 |
| 同上 | `Constraints: int` | 恢复刚体约束位；可能控制旋转或轴向冻结。 | 4 B | 约束会变时**必需**；全程固定可改读 prefab。 |
| 同上 | `CurrentState: int` | 伏击、激活、跳跃、攻击、死亡等 AI 状态机的权威状态。 | 4 B | **必需**。 |
| 同上 | `StateElapsed: float` | 当前 AI 状态已持续时间，用于阶段转换。 | 4 B | **必需**；可改为状态起始帧号以便推导。 |
| 同上 | `AttackCooldownRemaining: float` | 防止恢复后重复攻击或过早攻击。 | 4 B | **必需**；可改为冷却结束帧号。 |
| 同上 | `GroundedDecisionLockRemaining: float` | 短时间锁定接地决策，避免斜坡/落地重复切换。 | 4 B | 当前稳定性逻辑**必需**；可改为结束帧号。 |
| 同上 | `FacingDirection: int` | 记录静止时也能保持的朝向。 | 4 B | **必需**；可压缩为 byte（节省 3 B）。 |
| 同上 | `HasLeftGroundSinceJumpStart: bool` | 保证跳跃起跳后只在真实离地/落地序列中触发相关逻辑。 | 1 B | 当前跳跃状态机**必需**。 |
| 同上 | `GroundJumpAnimationReplayVersion: int` | 使回放后的落地/跳跃动画触发次数与历史一致。 | 4 B | 视觉事件一致性需要；允许动画状态重建时可移除。 |
| 同上 | `ColliderEnabled: bool` | 恢复身体碰撞。 | 1 B | **必需**。 |
| 同上 | `DetectionEnabled: bool` | 控制敌人是否能感知/攻击目标。 | 1 B | **必需**，除非完全由 `CurrentState` 推导。 |
| 同上 | `SpriteVisible: bool` | 控制隐藏、死亡等视觉。 | 1 B | 视觉字段；能由 `CurrentState` 完整推导时可移除。 |
| 同上 | `Simulated: bool` | 恢复刚体物理开关。 | 1 B | **必需**。 |
| `PipePlantEnemy` | `CurrentPhase: int` | Hidden/Emerging/Exposed/Retracting 状态机的权威阶段。 | 4 B | **必需**。 |
| 同上 | `PhaseElapsed: float` | 阶段内计时，决定何时切换及植物位置。 | 4 B | **必需**；可用阶段起始帧号替代。 |
| 同上 | `PlantLocalPosition: Vector3` | 恢复伸缩过程的精确局部位置。 | 12 B | 当前实现**必需**；若位置严格由 phase+time 计算，可移除。 |
| 同上 | `RendererEnabled: bool` | 控制植物可见性。 | 1 B | 可由 `CurrentPhase` 推导时可移除。 |
| 同上 | `KillZoneEnabled: bool` | 控制伤害触发器。 | 1 B | **必需**，除非与阶段完全一一对应。 |
| `PlayerKeyState` | `HasRewindableKey: bool` | 恢复玩家是否携带可被时间回溯影响的钥匙。 | 1 B | **必需**；它不记录免疫钥匙，属于当前业务规则。 |
| `EnemyKeyState` | `HeldRewindableKeyObjectId: long` | 通过全局对象 ID 重建敌人与所持可回溯钥匙的关系。 | 8 B | **必需**；可用更紧凑的对象 ID（如 int）仅在全局容量有保证时可改。 |
| `CannonSpawner` | `SpawnTimer: float` | 发射周期已过时间，决定下一次生成敌人的准确时刻。 | 4 B | **必需**；可改存下一发帧号。它通常每帧变化，是内存热点。 |
| 同上 | `IsPreparingToFire: bool` | 表示已进入预热/导火线表现而尚未发射。 | 1 B | **必需**，除非可完全由 `SpawnTimer` 和固定阈值推导。 |
| 同上 | `SpawnedEnemyTotalCount: int` | 保持生成序号/总数及上限控制一致。 | 4 B | 有上限或按序号恢复对象时**必需**；无限生成且无序号依赖可移除。 |
| `CloudPlatformCannonSpawner` | `SpawnTimer: float` | 云平台发射周期计时。 | 4 B | **必需**；可改存目标帧号。 |
| 同上 | `IsPreparingToFire: bool` | 记录炮口预热状态。 | 1 B | 若可由计时器阈值推导可移除。 |
| 同上 | `SpawnedPlatformCount: int` | 保持已生成云平台数与回放一致。 | 4 B | 用于生成账本/数量限制时**必需**。 |
| `ProjectileCannonSpawner` | `CycleElapsedTime: float` | 炮弹周期计时；决定本帧是否生成新炮弹。 | 4 B | **必需**；可改为周期起始帧号，减少浮点漂移但仍需状态。 |
| 同上 | `HasFiredAtLeastOnce: bool` | 区分尚未首次发射和已进入循环的发射逻辑。 | 1 B | 依赖首发特殊规则时**必需**；无首发差异可移除。 |
| 同上 | `SpawnedProjectileSequence: long` | 生成账本的稳定序号，用来让历史炮弹实例与逻辑实体匹配。 | 8 B | **必需**；若最大序号可控，可压缩为 int。 |
| `CannonProjectile` | `TrajectoryAnchorPosition: Vector2` | 匀速飞行轨迹的锚点位置；当前位置由它、方向、速度与帧号推导。 | 8 B | **必需**，也是避免逐帧存位置的核心。 |
| 同上 | `TrajectoryAnchorFrameId: long` | 标识锚点对应的全局物理帧。 | 8 B | **必需**；若历史窗口/全局帧号可限制在 int，可压缩。 |
| 同上 | `Direction: Vector2` | 飞行方向，决定推导位置、旋转和速度。 | 8 B | **必需**；若方向只有左右两种，可压缩为 1 B 枚举。 |
| 同上 | `Speed: float` | 飞行速度，决定推导位置与恢复后的速度。 | 4 B | **必需**；若所有炮弹恒定速度，可读配置。 |
| 同上 | `LifecycleOriginPosition: Vector2` | 计算最大飞行距离时的生命周期起点。 | 8 B | 有距离销毁时**必需**；若与轨迹锚点始终相同可合并。 |
| 同上 | `MaxTravelDistance: float` | 发射后允许的最大飞行距离。 | 4 B | 通常是发射配置；运行时不变时可不写入 Snapshot。 |
| 同上 | `IsSpawnedInTimeline: bool` | 记录该炮弹在自身时间线中是否已生成。 | 1 B | **必需**，与生成器账本的结构存在性共同作用。 |
| 同上 | `IsLifecyclePresent: bool` | 记录命中/超距后是否仍存活。 | 1 B | **必需**。 |
| 同上 | `Simulated: bool` | 恢复结束回放时刚体是否应参与物理。 | 1 B | **必需**。 |
| 同上 | `IsCannonEjecting: bool` | 标识炮管推出阶段，期间碰撞和物理被禁用。 | 1 B | **必需**。 |
| 同上 | `IsBehindBarrelVisual: bool` | 标识炮弹是否仍应绘制在炮管后方。 | 1 B | 纯视觉；可由推出进度和 clearance 推导。 |
| 同上 | `LifecycleEndedFrameId: long` | 记录生命周期结束的历史帧，用于存在性恢复。 | 8 B | 有结构性生命周期回放时**必需**；若 Store 生命周期事件成为唯一权威，可去重。 |
| 同上 | `EjectionStartPosition: Vector2` | 炮管推出插值起点。 | 8 B | **必需**，除非能回查炮口历史位置。 |
| 同上 | `EjectionStartFrameId: long` | 推出开始帧；由帧差计算推出耗时。 | 8 B | **必需**，已优于每帧存 elapsed 时间。 |
| 同上 | `EjectionDirection: Vector2` | 推出方向。 | 8 B | 若恒等于 `Direction`，可移除并复用它；需验证所有发射配置。 |
| 同上 | `EjectionDistance: float` | 推出总距离。 | 4 B | 通常为不可变配置，可不进 Snapshot。 |
| 同上 | `EjectionDuration: float` | 推出总时长。 | 4 B | 通常为不可变配置，可不进 Snapshot。 |
| 同上 | `EjectionVisualClearanceDistance: float` | 切换炮管前后视觉的阈值。 | 4 B | 通常为不可变配置，可不进 Snapshot。 |
| `CloudPlatform` | `Position: Vector3` | 恢复云平台的世界位置。 | 12 B | **必需**；若改用轨迹锚点推导可显著优化。 |
| 同上 | `Rotation: Quaternion` | 恢复平台朝向。 | 16 B | 若平台永远不旋转可移除；目前是最大单字段。 |
| 同上 | `LinearVelocity: Vector2` | 恢复平台移动动量。 | 8 B | 当前刚体驱动时**必需**；恒速轨迹可推导。 |
| 同上 | `AngularVelocity: float` | 恢复角速度。 | 4 B | 平台锁旋转时可移除。 |
| 同上 | `GenerationElapsedSeconds: float` | 控制生成长度/可见范围的进度。 | 4 B | **必需**；可改存生成起始帧号。 |
| 同上 | `SolidObstacleFadeElapsedSeconds: float` | 控制命中实体障碍后的淡出进度。 | 4 B | **必需**；可改存淡出起始帧号。 |
| 同上 | `IsLifecyclePresent: bool` | 记录平台是否仍存活。 | 1 B | **必需**。 |
| 同上 | `IsFadingOutOnSolidObstacle: bool` | 区分正常飞行与障碍淡出阶段。 | 1 B | **必需**，除非由淡出起始帧号是否有效推导。 |
| 同上 | `Simulated: bool` | 恢复刚体模拟开关。 | 1 B | **必需**。 |
| `CloudPlatformV2Visual` | `EmitterSnapshot.NextSpawnIn: float`（Middle/Bottom/Ambient 各一份） | 每个云气发射器距下一次生成的剩余时间。 | 4 B × 3 | 保证粒子出生时刻一致；若纯视觉允许重置可移除整个视觉回放。 |
| 同上 | `EmitterSnapshot.RandomState: uint`（各一份） | 每个 emitter 的确定性随机数状态，决定后续精灵、位置、速度和寿命序列。 | 4 B × 3 | 要精确继续模拟则**必需**；可用初始 seed + 从关键帧重演替代。 |
| 同上 | `PieceState.Active: bool`（每个云片槽） | 表示对象池槽位是否正在显示/模拟。 | 约 1 B/槽 | 视觉一致性需要；若不回放动态云气可移除。 |
| 同上 | `PieceState.SpriteIndex: int`（每个槽） | 选择 emitter 精灵数组中的具体云片。 | 4 B/槽 | 保证视觉一致；可压缩为 byte/ushort，取决于精灵数量。 |
| 同上 | `PieceState.LocalPosition: Vector2`（每个槽） | 保存动态云片在平台局部空间中的位置。 | 8 B/槽 | 动态视觉精确回放**必需**；也可用确定性重演替代存储。 |
| 同上 | `PieceState.RelativeOpposingSpeed: float`（每个槽） | 保存云片相对平台反向漂移速度。 | 4 B/槽 | 用于继续正确推进；可由随机参数和出生信息重建。 |
| 同上 | `PieceState.Age: float`（每个槽） | 云片已存活时长，决定淡出/销毁时刻。 | 4 B/槽 | 可由出生帧号推导，属于明显的可优化字段。 |
| 同上 | `PieceState.Lifetime: float`（每个槽） | 此云片的随机总寿命。 | 4 B/槽 | 可从随机种子/出生事件重演，直接存储有代价。 |
| 同上 | `PieceState.Scale: float`（每个槽） | 云片随机缩放，恢复视觉大小。 | 4 B/槽 | 纯视觉；可从随机种子重演或接受变化。 |
| `SolidMovingPlatform` | `Position: Vector2` | 恢复平台位置。 | 8 B | **必需**；若移动轨迹可由锚点+帧推导可替换。 |
| 同上 | `CurrentDirection: int` | 记录平台当前移动方向及折返状态。 | 4 B | **必需**；可压缩为 byte。 |
| 同上 | `CurrentVelocity: Vector2` | 记录脚本计算的支持面速度，供载具/角色继承。 | 8 B | 当前支持面逻辑**必需**；若由方向+配置速度推导可移除。 |
| 同上 | `BodyLinearVelocity: Vector2` | 恢复 Rigidbody 实际线速度。 | 8 B | **必需**，除非保证等于 `CurrentVelocity`。 |
| 同上 | `BodyAngularVelocity: float` | 恢复刚体角速度。 | 4 B | 平台冻结旋转时可移除。 |
| 同上 | `IsMoving: bool` | 区分暂停与运动状态。 | 1 B | 若由速度是否为零完全推导可移除。 |
| 同上 | `BodySimulated: bool` | 恢复刚体模拟开关。 | 1 B | **必需**。 |
| 同上 | `ColliderEnabled: bool` | 恢复平台碰撞。 | 1 B | **必需**。 |
| `LeverSwitch2D` | `CurrentDirection: int` | 恢复手柄方向和所绑定平台的目标方向。 | 4 B | **必需**；可压缩为 byte。 |
| 同上 | `HasBeenUsed: bool` | OneShot 模式下阻止重复使用。 | 1 B | OneShot 时**必需**；仅 Toggle 模式可移除。 |
| `KeyDoor` | `IsOpen: bool` | 决定门的逻辑开闭和是否接受钥匙交互。 | 1 B | **必需**。 |
| 同上 | `ColliderEnabled: bool` | 恢复门的实际阻挡碰撞。 | 1 B | 面板动画中不一定能由 `IsOpen` 直接推导，建议保留。 |
| 同上 | `PanelLocalY: float` | 恢复开门动画中面板的精确中间位置。 | 4 B | 视觉/碰撞同步需要；可由动画起始帧和状态推导。 |
| `EnemyClearUnlockDoor` | `IsUnlocked: bool` | 表示敌人清空条件是否已满足。 | 1 B | **必需**。 |
| 同上 | `ColliderEnabled: bool` | 恢复门的阻挡状态。 | 1 B | **必需**。 |
| 同上 | `RemainingAliveEnemyCount: int` | 恢复门 UI/条件所见的存活敌人数。 | 4 B | 若每次恢复后可从敌人集合确定性统计，可移除。 |
| 同上 | `DeadEnemyCount: int` | 恢复门 UI/条件所见的死亡敌人数。 | 4 B | 与存活数可能冗余；若总数固定，可由总数减存活数推导。 |
| 同上 | `PanelLocalY: float` | 恢复开门面板的中间动画位置。 | 4 B | 可由开锁帧号/动画进度推导。 |
| `KeyPickup` | `IsCollected: bool` | 标识钥匙是否已被玩家/敌人持有或消失。 | 1 B | **必需**。 |
| 同上 | `PhysicsColliderEnabled: bool` | 恢复用于地面碰撞的实体 Collider。 | 1 B | **必需**，除非完全由持有状态推导。 |
| 同上 | `PickupTriggerEnabled: bool` | 恢复可拾取触发器。 | 1 B | **必需**，防止已持有钥匙重复拾取。 |
| 同上 | `SpriteVisible: bool` | 恢复钥匙图像显示。 | 1 B | 可由 `IsCollected` / 持有者关系推导。 |
| 同上 | `Position: Vector3` | 恢复掉落钥匙的世界位置。 | 12 B | 自由物理阶段**必需**。 |
| 同上 | `Rotation: Quaternion` | 恢复掉落钥匙旋转。 | 16 B | 若钥匙不旋转可移除；当前最大单字段。 |
| 同上 | `LinearVelocity: Vector2` | 恢复掉落后的物理速度。 | 8 B | **必需**。 |
| 同上 | `AngularVelocity: float` | 恢复旋转速度。 | 4 B | 锁定旋转时可移除。 |
| 同上 | `BodySimulated: bool` | 恢复刚体模拟开关。 | 1 B | **必需**。 |
| 同上 | `EnemyHolderObjectId: long` | 重建钥匙被哪个敌人持有的引用关系。 | 8 B | 关系恢复**必需**；可压缩为 int ID。 |
| `UsedKeyDrop` | `IsDropped: bool` | 标识门消耗后的钥匙碎片是否已在世界中掉落。 | 1 B | **必需**。 |
| 同上 | `Position: Vector3` | 恢复掉落物位置。 | 12 B | **必需**。 |
| 同上 | `Rotation: Quaternion` | 恢复掉落物旋转。 | 16 B | 无旋转表现时可移除。 |
| 同上 | `LinearVelocity: Vector2` | 恢复掉落物线速度。 | 8 B | **必需**。 |
| 同上 | `AngularVelocity: float` | 恢复掉落物角速度。 | 4 B | 锁定旋转时可移除。 |
| 同上 | `ColliderEnabled: bool` | 恢复掉落物碰撞。 | 1 B | **必需**。 |
| 同上 | `SpriteVisible: bool` | 恢复掉落物显示。 | 1 B | 可由 `IsDropped` 推导。 |
| 同上 | `Simulated: bool` | 恢复掉落物刚体模拟。 | 1 B | **必需**。 |
| `RewindableTransform` | `Position: Vector3` | 恢复通用对象世界位置。 | 12 B | **必需**，但不要与同一对象更具体的权威组件重复挂载。 |
| 同上 | `Rotation: Quaternion` | 恢复通用对象旋转。 | 16 B | 不旋转的 2D 对象可移除/压缩。 |
| 同上 | `Scale: Vector3` | 恢复运行时缩放、拉伸动画或大小变化。 | 12 B | 仅静态缩放对象可移除。 |
| 同上 | `Active: bool` | 恢复对象失活/激活状态。 | 1 B | 以 `SetActive` 表达生命周期时**必需**；有独立生命周期账本时可去重。 |
| `RewindableAnimator` | `StateHash: int` | 恢复 Animator layer 当前状态机节点。 | 4 B | **必需**，否则只能从默认状态重播。 |
| 同上 | `NormalizedTime: float` | 恢复当前动画片段的精确时间相位。 | 4 B | 视觉精确回放**必需**；允许动画跳帧时可移除。 |
| 同上 | `Speed: float` | 恢复 Animator 当前播放倍率。 | 4 B | 播放速度运行时可变时**必需**；固定为 1 时可移除。 |
| 同上 | Float 参数值（每个受控参数） | 恢复状态机条件、Blend Tree 或视觉参数。 | 4 B/参数 | 仅保存会影响回放结果的参数；未参与逻辑/视觉的参数不应注册。 |
| 同上 | Int 参数值（每个受控参数） | 恢复离散动画状态、变体或计数条件。 | 4 B/参数 | 同上；可审查是否能从主状态机状态推导。 |
| 同上 | Bool 参数值（每个受控参数） | 恢复开关类动画条件。 | 1 B/参数 | 同上；Trigger/其他类型当前不写入。 |

`ParallaxBackgroundSystem` 本身不实现 `IRewindable`；实际记录的是它管理的每个 `ParallaxLayer`。`PlayerController` 带有 `[RequireComponent(typeof(RewindableRigidbody2D))]`，两者都启用时必须叠加计算，不能重复把两者都当作同一份状态。

关键帧会写入完整状态的前后两份；默认 Difference 是否全量、是否带 mask、关键帧间隔及每帧总量的计算，见后续「Difference 掩码」和「计算一个关卡」章节。

## Difference 掩码的精确上限

以下组件没有在 Difference 中重复写入所有字段；这对于实际每帧预算很关键。

| 组件 | 变化块 | payload（含本记录的 mask） |
| --- | --- | ---: |
| `CannonSpawner` | 仅 `SpawnTimer` | 1 + 8 = **9 B** |
|  | 仅 `IsPreparingToFire` | 1 + 2 = **3 B** |
|  | 仅 `SpawnedEnemyTotalCount` | 1 + 8 = **9 B** |
|  | 三者都变 | **19 B** |
| `KeyDoor` | 仅 `PanelLocalY` | 1 + 8 = **9 B** |
|  | 两个 bool + 位移都变 | 1 + 2 + 2 + 8 = **13 B** |
| `RewindableRigidbody2D` | mask 本身 | **1 B** |
|  | Position / Rotation / Velocity / float / bool 的前后对 | 分别 24 / 32 / 16 / 8 / 2 B |
|  | 全部字段变化 | **93 B** |
| `EnemyPatrol` | 动力学块 / 生命周期块 / 弹出块 | 38 / 12 / 76 B，另加 1 B mask |
|  | 全部块变化 | **127 B** |

`KeyDoor` 的总上限是 **13 B**，其中包含 1 B Difference 掩码。

## `CloudPlatformV2Visual`：逐帧数组快照（非编码 Store）

该组件不是 `RewindStateTimeline<T>`。它在每次 `CaptureSnapshot()` 时调用 `CaptureEmitter` 三次，并为每个 emitter 新建 `PieceState[]`：

```text
PieceState = Active(bool) + SpriteIndex(int) + LocalPosition(Vector2)
           + RelativeOpposingSpeed(float) + Age(float) + Lifetime(float) + Scale(float)
```

`PieceState` 的逻辑字段是 29 B；在常见 64 位 CLR struct 对齐下为 **32 B/元素**。每个 emitter 还保存：

```text
NextSpawnIn (4 B) + RandomState (4 B) + PieceState[] 引用 (8 B)
```

若三个 emitter 的容量分别为 `M`、`B`、`A`，则每帧的近似保留量是：

```text
TimelineSample（FrameId + 三个 EmitterSnapshot）     ≈ 56 B
三份 PieceState 数组内容                             ≈ 32 × (M + B + A) B
三份数组对象头（64 位常见估算）                       ≈ 24 × 3 B
合计                                                  ≈ 128 + 32 × (M + B + A) B / 帧
```

默认配置为每个 emitter `maxAliveCount = 5`，即 `M+B+A=15`：

```text
128 + 32 × 15 = 608 B / 物理帧
600 秒 × 50 Hz = 30,000 帧
约 17.4 MiB / 一个 CloudPlatformV2Visual 的完整窗口
```

这是近似的托管对象布局，不含 `RewindBuffer` 的 page 数组和 GC 对齐；但数量级可靠。该组件也会在每帧捕获时产生 3 个新数组，因而同时是 GC 压力来源。

## 计算一个关卡的实际预算

先对每个**实际启用的组件实例**填数量，而不是按 GameObject 数量填。一个 GameObject 可同时有 `PlayerController`、`RewindableRigidbody2D` 和 `RewindableAnimator`，它们各自都是一个参与者。

建议把关卡分成三类相加：

```text
1. 持续变化对象
   数量 × 每帧 Difference payload × 历史帧数

2. 长时间静止对象
   数量 × ((关键帧 payload + 1 B Continuous) / 关键帧间隔) × 历史帧数

3. 事件对象
   按真实事件次数 × Difference payload；例如门开关、钥匙拾取、生成/销毁
```

然后为每一个写入记录额外加约 40 B Store 索引。持续变化对象基本每帧一条记录；静止对象只有初始记录、周期关键帧及对应的连续标记。

### 已知例子：稳定飞行的一颗炮弹

`CannonProjectile` 的 `S=89 B`、关键帧为 178 B、间隔 300。其轨迹锚点、方向和速度不变时：每个 300 帧区间约写一个 178 B 关键帧和一个 1 B Continuous 标记。

在 600 秒、50 Hz、30,000 帧窗口内，约为：

```text
payload: 100 × (178 + 1) = 17,900 B
StateRecord 索引：约 200 × 40 = 8,000 B
合计：约 25.9 KB，另加 page / lifecycle / participant 开销
```

若炮弹状态每帧都改变且使用当前全量 Difference，则是约 `30,000 × (178 + 40)`，即约 6.24 MiB；当前的轨迹推导避免了这类开销。

## 审计注意事项

- `TimeRewindManager` 在正常 `FixedUpdate` 中捕获；这里的「帧」是**物理帧**，不是渲染帧。
- `BufferCapacity = ceil(rewindDurationSeconds / Time.fixedDeltaTime)`。当前 `TimeRewindManager.prefab` 配置 `rewindDurationSeconds: 600`；若 `fixedDeltaTime = 0.02`，上限是 30,000 帧。
- 组件禁用/注销、运行时生成/销毁还会写入 `LifecycleEvent`，本文未把它摊入某种对象的每帧大小。
- `IgnoreTimeRewind` 使对象不参与对应的世界时间控制；是否注册并记录仍应以运行时 `TimeRewindManager` 的实际注册列表为准。
- 要获得某关卡的最终精确数值，运行时读取 `TimeRewindManager.HistoryStore.CurrentStatistics`：`RetainedPayloadBytes`、`ReservedPayloadBytes`、`StateRecordCount` 和 `LifecycleEventCount`，并与本表按实例数量的预测对照。
