# 时间回溯：回溯实体单向影响免疫实体的碰撞计划

## 状态

已实施并完成自动化回归验证。

## 目标

恢复以下既有玩法语义：当时间正在回溯时，正在被时间线倒放的实体与处于 `IgnoreTimeRewind` 状态的实体发生碰撞，只有免疫实体可按既有业务规则改变状态。

回溯实体只提供当前恢复帧中的碰撞形状和规则，不得因该碰撞修改其自身的状态。普通（非免疫）实体仍完全由时间线恢复控制。

## 问题现象

在时间回溯期间，回溯免疫实体继续存在于当前世界，但与回溯实体接触时不再稳定触发应有的业务结果。

已观察到的实例是回溯炮弹无法击杀免疫敌人；同一机制也应覆盖回溯中的 `PipePlantEnemy` 死亡区域击杀免疫的 `AmbushRabbitEnemy`。

## 根因分析

### 既有业务授权并未拒绝免疫目标

`CannonProjectile.OnTriggerEnter2D` 在识别到敌人后会调用 `ShouldDamageTarget(enemy)`。该方法通过 `TimeRewindManager.ShouldAdvanceWorldSimulation(target)` 判断目标是否允许在当前时刻发生游戏行为。

带有 `IgnoreTimeRewind` 的目标在回溯期间应返回允许，因此问题不在 `enemy.Die()` 或现有的目标授权分支。`DeadlySurface` 也采用相同的目标侧授权逻辑。

### 回溯实体没有稳定地产生 Unity 物理回调

文件：`Assets/Common/Scripts/Projectiles/CannonProjectile.cs`

`CannonProjectile.ApplyRuntimeState()` 在炮弹处于回溯控制时会将其 `Rigidbody2D.simulated` 设为 `false`，以保证炮弹严格由全局时间线恢复位置，而不是由正常物理步进推进。其他由回溯系统冻结的刚体也具有相同限制。

这项冻结对时间线确定性是必要的，但也意味着 Unity 物理系统不会可靠地产生 `OnTriggerEnter2D` 或 `OnCollisionEnter2D`。现有炮弹伤害和 `DeadlySurface` 危险区均依赖这些回调，因此免疫目标与回溯实体重叠时不会进入既有目标状态变更。

### 全局刚体冻结没有排除免疫实体

文件：`Assets/Common/Scripts/Rewind/TimeRewindManager.cs`

`SetGlobalRigidbodyTimeControlState(true)` 会遍历所有 `RewindEntity` 并冻结其 `RewindRigidbody2DStateChannel`，目前没有跳过 `IgnoreTimeRewind` 实体。这与“免疫对象在回溯中继续正常模拟”的语义不一致，也会使免疫敌人的碰撞时机不稳定。

## 设计约束

1. 不得为了恢复触发回调而令回溯实体重新参与常规 `Physics2D` 模拟；否则物理会改写已恢复的时间线位置，破坏可重复的回溯结果。
2. 碰撞方向固定为“回溯实体作为只读源 → `IgnoreTimeRewind` 实体作为可变目标”。
3. 跨时间域碰撞不得修改回溯源的变换、速度、刚体模拟状态、生命周期、动画、生成状态或任何回溯通道数据。
4. 非免疫目标不得因跨时间域碰撞产生新的状态变化。
5. 炮台所属实体与炮弹之间现有的碰撞忽略关系、Layer 碰撞矩阵和 `Physics2D.IgnoreCollision` 关系必须保持有效。
6. 业务效果必须复用现有的目标侧方法，例如 `CommonEnemyBehaviour.Die()` 或 `PlayerController.Die()`；不得复制一套死亡状态机。

## 状态方向矩阵

| 碰撞双方 | 跨时间域补偿 | 允许改变的状态 |
| --- | --- | --- |
| 回溯实体 → 免疫实体 | 是 | 仅免疫目标。 |
| 回溯实体 → 回溯实体 | 否 | 无。两者均由目标帧恢复。 |
| 免疫实体 → 免疫实体 | 否 | 维持正常物理和现有业务逻辑。 |
| 免疫实体 → 回溯实体 | 否 | 无。不得污染回溯源。 |

## 实施步骤

### 1. 修正全局刚体冻结范围

文件：`Assets/Common/Scripts/Rewind/TimeRewindManager.cs`

在 `SetGlobalRigidbodyTimeControlState(bool shouldBeActive)` 遍历实体时，跳过带有 `IgnoreTimeRewind` 的实体。

预期：

1. 免疫敌人的刚体不会在开始回溯时被管理器强制设为 `simulated = false`。
2. 非免疫实体仍在回溯边界被冻结，并继续由全局帧恢复。
3. 回溯结束时只恢复此前由管理器实际冻结过的刚体。

### 2. 建立单向跨时间域碰撞源接口

建议新增文件：`Assets/Common/Scripts/Rewind/IRewindToImmuneCollisionSource.cs`

定义由回溯实体实现的只读碰撞源接口。管理器在完成目标帧恢复后调用该接口，接口只能检查重叠并对免疫目标施加业务效果。

接口上下文至少应提供：

1. 回溯源的有效 `Collider2D`；
2. 当前是否处于时间回溯；
3. 判断候选是否为有效 `IgnoreTimeRewind` 目标的方法；
4. 查询结果是否受 Layer、所有者关系或 `Physics2D.IgnoreCollision` 排除的方法；
5. 本次接触是否为“未接触到接触”的进入事件。

接口不得暴露或调用修改回溯源状态的操作。具体组件只能改变目标侧状态，或播放严格由目标侧拥有的表现。

### 3. 在管理器恢复帧后发现跨时间域碰撞

文件：`Assets/Common/Scripts/Rewind/TimeRewindManager.cs`

在恢复全局帧、重建引用、同步派生状态之后，统一执行碰撞源接口：

1. 仅遍历正在被时间线恢复、未带 `IgnoreTimeRewind` 且激活的实体；
2. 仅调用其实现的单向碰撞源；
3. 每个碰撞源通过 `Collider2D.OverlapCollider` 配合可复用缓冲区查询重叠项；
4. 仅保留根实体带 `IgnoreTimeRewind` 的候选目标；
5. 显式排除源自身、禁用碰撞器、Layer 不可碰撞对及 `Physics2D.IgnoreCollision` 对；
6. 维护跨时间域接触对集合，仅在“不重叠 → 重叠”时派发，离开重叠后移除；
7. 不写入全局历史、不更改源实体的 `RewindEntity`、状态 channel 或刚体状态。

### 4. 将已有危险源接入单向接口

文件：`Assets/Common/Scripts/Projectiles/CannonProjectile.cs`

将 `OnTriggerEnter2D(Collider2D other)` 中的目标侧伤害部分抽取为可复用私有方法，例如 `TryApplyImpactToTarget(Collider2D other, bool requireImmuneTarget)`。

常规物理触发入口保持现有行为。单向接口入口只允许处理免疫目标，并复用：

1. 炮弹自身、炮口喷射阶段、生命周期、所属炮台碰撞忽略检查；
2. 敌人和玩家的识别与 `ShouldDamageTarget` 检查；
3. 目标侧的 `Die()` 调用。

单向接口入口不得调用 `DeactivateLifecycle()`，不得处理障碍物或其他炮弹，也不得改变炮弹的速度、位置、碰撞器或表现状态。

文件：`Assets/Common/Scripts/Environment/DeadlySurface.cs`

将危险区的“查找玩家/敌人 + `ShouldApplyHazardTo` + 目标 `Die()`”抽取为目标侧处理方法，并实现单向碰撞源接口。

单向接口入口不得调用危险源的 `PlayRandomClip()` 或改变其任何表现状态；常规物理触发入口仍维持现有音效行为。这样跨时间域补偿只影响免疫目标，不会在重复恢复帧时反复驱动回溯源的表现。

这会自动覆盖 `PipePlantEnemy` 挂载的死亡区域：回溯中的 PipePlant 只提供当前恢复帧的危险区形状，免疫的 AmbushRabbit 作为目标执行 `Die()`，PipePlant 自身的阶段、位置和状态 channel 完全不变。

不接入会修改源状态的交互。例如钥匙拾取、开门、拉杆、可破坏物、炮弹撞墙及炮弹互撞，均不得通过本机制执行；它们会改变回溯实体自身状态，违反单向约束。

### 5. 补充自动化回归测试

建议文件：

1. `Assets/Common/Tests/Editor/Rewind/TimeRewindManagerGlobalTimelineTests.cs`
2. 新增 `Assets/Common/Tests/Editor/Rewind/RewindToImmuneCollisionTests.cs`
3. 新增或扩展 `Assets/Common/Tests/Editor/Projectiles/CannonProjectileRewindCollisionTests.cs`
4. 新增或扩展 `Assets/Common/Tests/Editor/Environment/DeadlySurfaceRewindCollisionTests.cs`

覆盖以下断言：

1. 开始回溯后，带 `IgnoreTimeRewind` 的实体刚体仍保持 `simulated = true`；普通回溯实体仍被冻结。
2. 回溯炮弹与免疫敌人重叠时，敌人进入死亡状态，炮弹的存在性、位置、速度和生命周期不变。
3. 回溯 `DeadlySurface` / PipePlant 死亡区与免疫 AmbushRabbit 重叠时，兔子进入死亡状态，危险源和 PipePlant 的阶段、位置及状态 channel 不变。
4. 回溯源与非免疫目标重叠时，不产生新的目标死亡或其他状态变化。
5. 所属炮台与其炮弹之间，以及被 `Physics2D.IgnoreCollision` 排除的实体对，均不产生命中。
6. 持续重叠或重复恢复同一帧不会重复执行死亡、掉钥匙、音效或其他一次性效果。
7. 碰撞源不得通过接口修改自身的生命周期、生成状态、刚体速度、位置或动画状态。

## 场景验收

场景：`Assets/Scenes/Main/World3/Levels/World3-TightChannel.unity`

1. 让炮台生成一枚炮弹，并让其飞行路径覆盖一个带 `IgnoreTimeRewind` 的敌人。
2. 在炮弹接近或穿过敌人位置时按住回溯键。
3. 验证免疫敌人保持正常物理模拟并被击杀；炮弹的位置、速度和生命周期仍与对应恢复帧一致。
4. 让回溯中的 PipePlant 死亡区与免疫 AmbushRabbit 重叠，验证仅兔子死亡，PipePlant 状态不变。
5. 验证未带 `IgnoreTimeRewind` 的敌人不会在同一次回溯中产生新的死亡。
6. 松开回溯键后，验证炮弹、敌人、PipePlant 和炮台按裁剪后的时间线继续运行。
7. 验证 Console 没有新增的物化失败、重复死亡、空引用或 Physics2D 警告。

## 预计修改范围

| 文件 | 修改目的 |
| --- | --- |
| `Assets/Common/Scripts/Rewind/TimeRewindManager.cs` | 免疫实体不进入全局刚体冻结。 |
| `Assets/Common/Scripts/Rewind/IRewindToImmuneCollisionSource.cs` | 声明回溯只读源到免疫可变目标的单向碰撞契约。 |
| `Assets/Common/Scripts/Projectiles/CannonProjectile.cs` | 接入单向碰撞源；仅改变免疫命中目标，不改变炮弹。 |
| `Assets/Common/Scripts/Environment/DeadlySurface.cs` | 接入单向碰撞源；覆盖 PipePlant 等危险区对免疫目标的影响。 |
| `Assets/Common/Tests/Editor/Rewind/TimeRewindManagerGlobalTimelineTests.cs` | 覆盖全局冻结对免疫实体的排除。 |
| `Assets/Common/Tests/Editor/Rewind/RewindToImmuneCollisionTests.cs` | 覆盖接触集合、方向过滤与源状态不变。 |
| `Assets/Common/Tests/Editor/Projectiles/CannonProjectileRewindCollisionTests.cs` | 覆盖炮弹对免疫目标的单向规则。 |
| `Assets/Common/Tests/Editor/Environment/DeadlySurfaceRewindCollisionTests.cs` | 覆盖死亡区 / PipePlant 对免疫目标的单向规则。 |

## 非目标

1. 不改变任何实体在正常时间中的飞行、碰撞、销毁或交互规则。
2. 不让回溯实体在回溯时重新接受常规物理速度、重力、碰撞反作用或 Unity 碰撞回调驱动。
3. 不允许跨时间域碰撞修改回溯实体的任何权威或派生状态。
4. 不将钥匙、门、拉杆、拾取物、可破坏物、炮弹撞墙或炮弹互撞等会修改源状态的交互接入该机制。
5. 不改变 `IgnoreTimeRewind` 对历史捕获、生命周期恢复和视觉表现的既有定义。
