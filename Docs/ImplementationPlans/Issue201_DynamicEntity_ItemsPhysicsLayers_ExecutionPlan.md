# Issue #201：Player / Enemy / Items 物理分层执行计划

对应 GitHub Issue：[Issue #201](https://github.com/yaowen2014/BraidReplica/issues/201)。

## 目标

以项目级碰撞层规则替代 `KeyPickup` 与 `UsedKeyDrop` 在运行时扫描对象、逐对调用 `Physics2D.IgnoreCollision(...)` 的实现。

完成后，钥匙类物品应只与静态场景几何发生实体碰撞，从而能掉落、停留并被门等实体阻挡；玩家、敌人和炮弹等动态实体则不应被物品实体 Collider 阻挡或推动。钥匙的拾取 Trigger 必须继续可用。

## 当前实现与问题

`Key.prefab` 同时包含：

1. 一个非 Trigger 的实体 Collider，用于掉落及与地面接触。
2. 一个 Trigger Collider，用于 `KeyPickup.OnTriggerEnter2D/OnTriggerStay2D` 拾取。

当前 [KeyPickup.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/KeyPickup.cs:1) 会枚举 `PlayerController`、`EnemyPatrol`、`AmbushRabbitEnemy` 和 `CannonProjectile`，对钥匙实体 Collider 与它们的主体 Collider 成对设置 `Physics2D.IgnoreCollision`。 [UsedKeyDrop.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/UsedKeyDrop.cs:1) 也维护了类似的玩家/巡逻敌人忽略列表。

这种按实例维护的方式存在以下成本：

1. 需要不断覆盖生成、销毁、启用、禁用和回溯恢复后的对象。
2. Key 与 UsedKey 的规则不能由 Physics 2D 设置面板直接看出。
3. 每个新增动态类型都需要改两个脚本及其回溯关联规则。

## Layer 合约

使用以下 layer 合约：

| Layer | 承载对象 | 实体碰撞职责 |
| --- | --- | --- |
| `Player` | Player 主体 Rigidbody2D 与实体 Collider | 与敌人、静态环境的常规实体接触 |
| `Enemy` | PatrolEnemy、AmbushRabbitEnemy、CannonProjectile | 敌对角色与敌对投射物；与 Player、静态环境的常规接触 |
| `Items` | Key、UsedKey 的实体 Collider | 仅与静态环境接触，以便掉落和停留 |
| `Default` | 静态场景环境 | 等价于本计划中的静态环境；承托或阻挡 Player、Enemy、Items |

保留既有 `PlayerClimbBounds`，不将 Player 的攀爬辅助 Trigger 迁入 `Player`。`Enemy` 沿用项目既有 layer 名称，明确表示敌对角色及其投射物，避免无收益地迁移已有 `LayerMask.NameToLayer("Enemy")` 与相关构建脚本。

### 碰撞关系

| 关系 | 目标行为 |
| --- | --- |
| `Player × Enemy` | 保留实体碰撞，维持现有踩踏、敌人伤害的 `OnCollisionEnter2D` 链路。 |
| `Enemy × Enemy` | 沿用当前规则：不产生实体碰撞。 |
| `Items × Items` | 不产生实体碰撞；物品只应与静态环境发生实体接触。 |
| `Items` 实体 Collider × `Player` / `Enemy` | 不产生实体碰撞。 |
| `Items` 实体 Collider × 静态环境 | 保留实体碰撞。 |
| Key 拾取 Trigger × `Player` / `Enemy` | 保留 Trigger 回调，以支持玩家和敌人拾取。 |

本计划正式约定：`Default` 完全等价于静态环境。`SolidTerrain`、`CloudPlatform`、`Door` 等会实际承托或阻挡物品的 Collider 均继续使用 `Default`。

因此，未来新增的动态 Collider 不得继续留在 `Default`：应迁入 `Player`、`Enemy`，或显式配置 Collider Override；否则 Items 会按静态环境规则与其产生实体碰撞。

## 关键技术决策

### 矩阵不能单独区分实体碰撞与 Trigger

Physics 2D 的 Layer Collision Matrix 同时决定普通碰撞和 Trigger 接触。若直接关闭 `Items × Player` 或 `Items × Enemy`，Key 的拾取 Trigger 也无法收到 Player/Enemy 的 `OnTriggerEnter2D`。

本计划采用以下组合，而非关闭该矩阵项：

1. 保持 `Items × Player` 与 `Items × Enemy` 在矩阵中可接触。
2. 仅在 Key 的**非 Trigger 实体 Collider**上设置 `excludeLayers = Player | Enemy`。
3. Key 的 Trigger Collider 不设置该排除项。
4. UsedKey 只有实体 Collider，因此同样以其 `excludeLayers` 排除 `Player | Enemy`。

这使拾取 Trigger 与实体 Collider 可在同一物品对象上拥有不同的接触规则，无需为每一类对象增加独立 layer，也无需拆分为子对象。不要改用 `Rigidbody2D.excludeLayers`：它会影响该刚体上的全部 Collider，从而同时排除拾取 Trigger。

### CannonProjectile 对 Enemy 的 Trigger 例外

`Enemy × Enemy` 在全局矩阵中保持忽略，用于避免 PatrolEnemy、AmbushRabbitEnemy 等敌对实体彼此发生实体阻挡。`CannonProjectile` 则依赖 Trigger 接触完成两项既有玩法：

1. 炮弹命中 Enemy 后调用 `enemy.Die()`。
2. 两枚炮弹接触后双方失效。

因此，CannonProjectile 迁入 `Enemy` 后，其**Trigger Collider**必须设置 `includeLayers = Enemy`。该 Collider Override 仅为炮弹恢复与 Enemy layer 的接触回调；敌方角色的实体 Collider 仍按 `Enemy × Enemy` 保持互相忽略。不要在 CannonProjectile 的 Rigidbody2D 上设置该 include override，以免影响未来附加的非 Trigger Collider。

## 实施范围

### 1. 建立 layer 与矩阵配置

修改 [ProjectSettings/TagManager.asset](/mnt/f/UnityProjects/Unity2DDemo/ProjectSettings/TagManager.asset:1) 和 [ProjectSettings/Physics2DSettings.asset](/mnt/f/UnityProjects/Unity2DDemo/ProjectSettings/Physics2DSettings.asset:1)：

1. 添加 `Player` 与 `Items`，保留并继续使用既有 `Enemy` layer。
2. 配置 `Player × Enemy` 为可碰撞，维持现有角色交互。
3. 保持 `Enemy × Enemy` 为忽略；将 `Items × Items` 配置为忽略。
4. 令 `Player`、`Enemy` 和 `Items` 均可与 `Default`（静态环境）接触。
5. 保持 `Items × Player`、`Items × Enemy` 可接触，交由实体 Collider 的 `excludeLayers` 过滤实体接触。
6. 保留 `PlayerClimbBounds` 与所有 gameplay layer 的隔离规则。

### 2. 迁移 prefab 与 Collider 规则

修改下列 prefab，并审计其带 Collider 的子对象是否有显式 layer override：

1. `Assets/Common/Prefabs/Characters/Player.prefab`
2. `Assets/Common/Prefabs/Characters/PatrolEnemy.prefab`
3. `Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab`
4. `Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab`
5. `Assets/Common/Prefabs/Interactables/Key.prefab`
6. `Assets/Common/Prefabs/Interactables/UsedKey.prefab`

具体动作：

1. 将 Player 的主体 Rigidbody2D/实体 Collider 所在对象设为 `Player`。
2. 将 PatrolEnemy、AmbushRabbitEnemy、CannonProjectile 的主体 Rigidbody2D/Collider 所在对象设为 `Enemy`。
3. 保持 Player 的 `ClimbBounds` 子对象在 `PlayerClimbBounds`。
4. 将 Key 与 UsedKey 的实体 Collider 所在对象设为 `Items`。
5. 为 Key、UsedKey 的实体 Collider 增加 `Player | Enemy` 到 `excludeLayers`。
6. 确认 Key 的拾取 Trigger 不排除 `Player` 或 `Enemy`，且仍是 Trigger。
7. 为 CannonProjectile 的 Trigger Collider 增加 `Enemy` 到 `includeLayers`，以保留炮弹命中 Enemy 与炮弹互撞的 Trigger 回调。

### 3. 移除 Key/UsedKey 的成对碰撞维护

在 [KeyPickup.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/KeyPickup.cs:1)：

1. 删除 `ignoredDynamicColliders`。
2. 删除 `SynchronizeNormalTimeCollisionIgnores()`、`RefreshIgnoredDynamicColliders()` 与 `RestoreIgnoredDynamicCollisions()`。
3. 删除仅为上述逻辑服务的 `Update()`、`OnDisable()` 调用点及 `AddColliders<T>()`。
4. 移除 `IRewindPhysicsIgnoreRelationProvider`、`IRewindPhysicsIgnoreColliderFilter` 与相关 `CollectIgnoredEntityIds()` / `ShouldIgnoreRewindPhysicsCollision()` 实现。
5. 保留状态恢复、Collider 启用状态同步、拾取 Trigger、持钥关系和可视化逻辑。

在 [UsedKeyDrop.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/UsedKeyDrop.cs:1)：

1. 删除 `ignoredCharacterColliders`。
2. 删除 `RefreshIgnoredCharacterColliders()`、`RestoreIgnoredCharacterCollisions()` 与其更新/生命周期调用点。
3. 删除 `DropAt(...)` 中传入的角色 Collider 的成对忽略用途；如其参数仅剩该用途，则同步简化调用方签名。
4. 移除 `IRewindPhysicsIgnoreRelationProvider` 与 `CollectIgnoredEntityIds()`。
5. 保留掉落位置、物理启用状态、可视化和回溯状态恢复。

不修改 `CannonProjectile` 自己的 owner 忽略逻辑，除非审计证明该逻辑依赖即将删除的 Key/UsedKey 配对。

### 4. 迁移显式 layer 代码与场景覆盖

1. 搜索 `m_Layer: 0`、`m_Layer: 6` 与 layer 名称查询，迁移 Player、CannonProjectile、Key、UsedKey 及其场景实例的显式 override；保留 Enemy 语义的既有引用。
2. 审计所有场景中上述 prefab 的 layer override，避免 Player/Items 实例保留旧 `Default`，或敌对投射物保留旧 `Default`。
3. 不改变无 Collider 的纯视觉子对象，除非其 layer 会影响相关 Collider 或查询行为。
4. 确认地形、云平台和门的 Collider 均保留在 `Default`，并对 Items 仍可碰撞。
5. 搜索所有仍在 `Default` 的动态 Collider；迁入 `Player`/`Enemy` 或显式配置 Collider Override，避免它们被 Items 当作静态环境碰撞。

### 5. 保留 Player–Enemy 命中玩法

`Player × Enemy` 必须保持为可碰撞。现有 `PlayerController.OnCollisionEnter2D(...)` 依赖该接触完成踩踏判定、敌人死亡、反弹和玩家受伤；本次仅迁移 layer，不改造或替换这条玩法链路。

## 测试计划

### 自动化测试

新增或更新编辑器/运行时测试，覆盖：

1. `Player`、`Enemy`、`Items` layer 存在，且矩阵关系符合本计划：`Default` 作为静态环境、`Player × Enemy` 可碰撞、`Enemy × Enemy` 与 `Items × Items` 被忽略。
2. 各 prefab 的实体 Collider 和 Trigger Collider 使用正确 layer / `excludeLayers`；Player `ClimbBounds` 保持隔离。
3. Key 实体 Collider 以 `excludeLayers = Player | Enemy` 排除动态对象；Key Trigger 仍能被 Player 和 Enemy 触发。
4. UsedKey 与 Player/Enemy 不互相阻挡，但能落在地形、云平台和门等静态 Collider 上。
5. `KeyPickup` 与 `UsedKeyDrop` 不再建立任何运行时成对 `Physics2D.IgnoreCollision`。
6. 时间回溯恢复后，Key 的实体 Collider 和 Trigger Collider 均恢复正确状态，且玩家仍可再次拾取。
7. Player 与 Enemy 的实体 Collision、踩踏和受伤链路保持现有行为。
8. CannonProjectile 的 Trigger Collider 以 `includeLayers = Enemy` 覆盖 `Enemy × Enemy` 忽略规则；炮弹命中 Enemy 后敌人死亡，两枚炮弹相撞后双方失效。

更新 [KC062GlobalFrameDiagnostics.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/KnowledgeChecks/Checks/KC062_TimeRewindAuthoritativeWorldState/Scripts/KC062GlobalFrameDiagnostics.cs:263) 中“Key 实体 Collider 与 Player 存在 IgnoreCollision 配对”的既有断言：改为验证 layer / Collider override 合约，且仍确认 Trigger 没有被排除。

### 场景回归

1. **KC036_EnemyKeyPickupDrop**：地面敌人、空中敌人拾钥；持钥敌人死亡掉钥；玩家与敌人再次拾取。
2. **KC055_SlopeStaticObjectValidation**：Key、UsedKey 能在坡面和静态物体上稳定停留，不被 Patrol/Rabbit 推动。
3. **KC062_TimeRewindAuthoritativeWorldState**：回溯到拾取前后，钥匙可见性、Collider 状态、触发拾取和实体过滤均正确。
4. **KC029_CannonProjectileHazard** 或等价场景：炮弹穿过 Key/UsedKey，不被物品实体 Collider 改变轨迹或提前销毁；炮弹命中 Enemy 与炮弹互撞均保持原有行为。

## 完成标准

1. Key 与 UsedKey 能稳定落在静态场景支持面上。
2. Player、PatrolEnemy、AmbushRabbitEnemy、CannonProjectile 不会被 Key 或 UsedKey 的实体 Collider 阻挡、推动或被视作巡逻障碍。
3. Player 与 Enemy 仍能通过 Key Trigger 正确拾取钥匙。
4. 不再由 KeyPickup 或 UsedKeyDrop 扫描动态 Collider 或维护成对 `Physics2D.IgnoreCollision`。
5. 新增/更新测试、相关 Knowledge Check 和 Unity 编译全部通过。
6. Player–Enemy 的实体碰撞、踩踏与受伤玩法在 layer 迁移后保持正常。
7. CannonProjectile 迁入 Enemy 后仍能命中 Enemy，且炮弹互撞仍会使双方失效。

## 交付物

1. Layer 与 Physics 2D 矩阵配置。
2. 更新后的六个 prefab 及必要的场景/构建脚本迁移。
3. 精简后的 `KeyPickup`、`UsedKeyDrop`；Player–Enemy 命中实现不在本 Issue 的修改范围内。
4. 更新后的自动化测试与 Knowledge Check 验证结果。
5. 本文档，作为 Issue #201 的实施与回归依据。
