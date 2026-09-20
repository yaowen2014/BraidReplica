# 时间回溯：权威世界状态恢复分类分析

## 1. 文档目的

本文讨论“回溯到目标帧后，只要正确设置游戏世界状态，游戏即可从该帧正常继续运行”这一目标的实现边界。

结论是：目标合理，但“字段”必须理解为完整的、可重建的世界状态，不能仅理解为单个 `MonoBehaviour` 的普通 C# 字段。

本文列出所有需要显式决策的状态类别，供后续逐项讨论和确定回溯范围。

关联文档：

- `TimeRewind_GlobalKeyframeDeltaLifecycle_ExecutionPlan.md`
- `TimeRewind_ExistingArchitectureRetentionAnalysis.md`

## 2. 总体原则

回溯恢复不应依赖从当前状态逐帧播放旧历史。恢复器应将世界直接置为目标物理帧的权威状态，然后让正常游戏模拟继续运行。

目标恢复流程：

```text
1. 创建或重建目标帧应存在的 GameObject
2. 建立 parent、EntityId 引用和组件关系
3. 冻结受控物理与脚本更新
4. 设置全部权威状态
5. 重建派生缓存、碰撞关系与视觉
6. 解除冻结，游戏从目标帧正常继续运行
```

“只设置状态”不意味着所有状态都必须逐字段序列化。每类状态应明确属于以下一种策略：

- 序列化并直接设置；
- 序列化权威输入，再重建派生状态；
- 由工厂或 Unity API 重建；
- 明确不参与回溯。

## 3. 状态分类总表

| # | 状态类别 | 为什么普通字段赋值不够 | 需要恢复的权威状态 | 推荐策略 |
| ---: | --- | --- | --- | --- |
| 1 | 实体存在性 | 对象可能已 `Destroy`，没有实例可供写字段。 | `IsExist`、`EntityId`、`RebuildRecipe`、Prefab/工厂参数。 | 工厂重建或对象池借出。 |
| 2 | GameObject 激活与组件启用 | `SetActive` 会触发 `OnEnable`/`OnDisable`；组件启用状态彼此独立。 | GameObject active、Renderer/Collider/脚本 enabled、恢复保护标记。 | 结构恢复阶段统一应用。 |
| 3 | Transform 与层级 | 仅设置世界坐标会遗漏 parent、本地坐标、缩放和同级排序。 | parent EntityId、sibling index、local position/rotation/scale。 | Transform 通用状态通道。 |
| 4 | 跨对象引用 | 目标对象可能被重建，旧 C# 引用失效。 | EntityId 引用：持有者、目标、生成器、父级、连接体等。 | 结构恢复阶段解析 EntityId。 |
| 5 | Rigidbody2D 物理状态 | Transform 不能恢复动量、重力、约束或物理模拟状态。 | position、rotation、线速度、角速度、gravity、constraints、simulated。 | Rigidbody2D 通用状态通道与物理冻结。 |
| 6 | Collider、Joint 与碰撞关系 | Trigger、碰撞器、Joint、碰撞忽略关系会改变下一物理帧结果。 | collider enabled、isTrigger、Joint 参数、connected EntityId、IgnoreCollision 关系。 | 物理结构恢复阶段重建。 |
| 7 | Animator 与动画状态机 | 仅恢复普通字段或参数不保证处于正确状态机节点和播放时间。 | layer state hash、normalized time、速度、参数；必要时的 Animator API 调用。 | Animator 通用状态通道。 |
| 8 | 脚本状态机、计时器、协程 | Coroutine 程序计数器不能可靠序列化；计时误差影响下一帧逻辑。 | 状态枚举、阶段起止帧、冷却结束帧、逻辑计时器。 | 显式可恢复状态机；不恢复协程内部位置。 |
| 9 | 随机数与生成顺序 | 恢复后随机序列变化会导致后续生成物和行为不同。 | 随机种子/状态、生成序号、生成器周期状态。 | 记录随机状态或改用确定性随机流。 |
| 10 | 业务规则与集合 | 背包、钥匙关系、门条件、敌人计数常分布于集合或管理器。 | 集合成员 EntityId、计数、规则状态、所有权关系。 | 作为实体/世界状态通道记录。 |
| 11 | 缓存与派生状态 | 部分缓存不应保存，但不重建会使下一帧错误。 | 用于计算缓存的权威输入。 | 恢复后调用统一重建/刷新步骤。 |
| 12 | 渲染、音频、粒子 | Sprite、材质、排序、音频时间和粒子池未必能从逻辑字段自动推出。 | 需要精确回放的表现状态。 | 精确记录、确定性重播或明确忽略。 |
| 13 | 全局状态与静态状态 | 生成账本、关卡规则、死亡冻结、相机、单例缓存未必归属普通实体。 | 世界规则、全局计时器、生成账本、随机流。 | 作为世界实体/系统状态通道。 |
| 14 | 外部与不可控状态 | 第三方插件、Timeline、网络、异步加载、物理接触缓存不一定能完整序列化。 | 明确支持的最小权威状态。 | 适配器、确定性重建，或排除在回溯范围外。 |

## 4. 各类别的讨论边界

### 4.1 实体存在性与重建

适用对象：炮弹、运行时敌人、云平台、`UsedKeyDrop`、临时平台和掉落物。

必须决定：

1. 目标帧实体是否存在。
2. 当前 `GameObjectRef` 失效时，采用哪个 Prefab、对象池或场景绑定方式重建。
3. 实体的父级、生成器、生成序号和初始化参数是什么。

权威信息为 `EntityId`、`IsExist`、`RebuildRecipe` 和创建/销毁存在区间，而不是已失效的 Unity 对象引用。

### 4.2 激活与组件启用

`GameObject.SetActive()` 会触发 Unity 生命周期回调。恢复时若缺少“正在恢复”的全局保护状态，`OnEnable`、`OnDisable` 或业务初始化可能错误地产生新注册、音效、生成物或状态覆盖。

需要区分：

- 逻辑实体是否存在；
- GameObject 是否 active；
- Renderer、Collider、Rigidbody2D、行为脚本是否启用；
- 对象是否因回溯而临时冻结。

这些值不应由任意组件自行恢复，应由结构恢复阶段统一排序设置。

### 4.3 Transform 与层级

一个正确 Transform 状态至少需要考虑：

- parent EntityId；
- sibling index；
- local position、local rotation、local scale；
- 使用 world 还是 local 坐标作为权威表示；
- parent 尚未存在时的延迟绑定。

角色持钥匙、炮口生成物、门板、平台视觉和 UI 附属物均可能依赖层级关系。

### 4.4 跨实体引用

任何直接 `GameObject`、`Component` 或 `MonoBehaviour` 引用都可能在目标对象重建后失效。

可回溯关系应记录为 `EntityId`，例如：

- 玩家或敌人持有哪把钥匙；
- 钥匙当前由哪个敌人持有；
- 炮弹由哪个炮台生成；
- Joint 连接到哪个刚体；
- 平台、父级和目标对象的关系。

结构恢复阶段先保证引用对象存在，再将 EntityId 解析为 GameObject/组件引用。

### 4.5 Rigidbody2D 物理状态

下一物理帧的行为不仅取决于位置，还取决于：

- position、rotation；
- linear velocity、angular velocity；
- gravity scale、constraints；
- body type、simulated；
- Collider 和 Joint 状态；
- 回溯期间的物理冻结。

物理接触缓存、求解器 warm-start 数据通常不值得或无法完整保存。恢复策略应是：先关闭受控物理，写入权威刚体和碰撞状态，必要时同步 Transform，然后恢复正常物理模拟。若某类玩法对接触缓存极度敏感，应另外验证恢复后首个物理帧的稳定性。

### 4.6 Collider、Joint 与碰撞关系

需要审查：

- Collider enabled、isTrigger、offset、size 等运行时变化；
- `Physics2D.IgnoreCollision` 和 Layer 碰撞关系；
- Joint 的 enabled、参数和 connected body EntityId；
- 运行时创建、销毁或切换的碰撞器。

这些不是纯表现状态；遗漏会导致幽灵碰撞、重复伤害、无法站立或错误约束。

### 4.7 Animator 与动画状态机

要精确恢复动画，至少需要决定：

- 每个 Layer 的 state hash 与 normalized time；
- Animator speed；
- Float、Int、Bool 参数；
- Trigger 的语义；
- 是否允许恢复后由逻辑状态重选动画，而非像素级还原。

Animator 的内部状态必须通过公开 API 设置；不应依赖反射直接写 Unity 内部字段。

### 4.8 脚本状态机、计时器与协程

协程的程序计数器、`Invoke` 队列和闭包局部变量不适合作为回溯状态。

业务逻辑应改写为显式状态机，记录：

- 当前阶段枚举；
- 阶段开始/结束 FrameId；
- 冷却、无敌、输入缓冲和宽限期的结束 FrameId；
- 已完成次数、等待条件和目标 EntityId。

恢复后由状态机根据这些权威字段继续驱动，而不是试图跳回旧协程执行位置。

### 4.9 随机数与生成顺序

任何恢复后仍会调用随机数的系统都需要决定随机性来源：

- 全局随机流；
- 每个生成器独立随机流；
- 每个实体基于 `EntityId` 和 FrameId 的确定性随机函数。

应记录随机状态、seed 或可推导的生成序号。否则恢复后炮弹、敌人、掉落物、云片和 AI 行为可能偏离历史。

### 4.10 业务集合与世界规则

下列状态常被遗漏，因为它们不明显属于单一可见 GameObject：

- 玩家背包、钥匙持有关系；
- 已死亡/已清除敌人集合；
- 门的解锁条件和剩余敌人数；
- 生成器账本、生成数量上限和生成顺序；
- 关卡规则、检查点和任务状态。

这些应归入对应实体的业务状态通道，或归入专门的“世界实体”状态通道。

### 4.11 缓存与派生状态

不是所有运行时字段都应保存。以下类型通常应通过权威数据重建：

- 查找缓存的组件引用；
- 空间索引、临时列表和排序缓存；
- 可由状态枚举和帧号推导的动画进度；
- 可由 parent、位置和配置重新计算的边界；
- 仅用于本帧优化的临时变量。

每个系统应提供明确的“恢复后重建缓存”步骤，避免把缓存当作权威状态序列化。

### 4.12 渲染、音频与粒子

需要针对每种表现确定精度等级：

| 表现类型 | 可选策略 |
| --- | --- |
| 玩法相关 Sprite/Renderer | 作为权威状态或从业务状态确定性推导。 |
| 排序、颜色、材质属性 | 精确记录，或以状态机确定性重建。 |
| Animator | 使用 Animator 状态通道恢复。 |
| 背景音乐 | 记录播放进度，或允许恢复时重置/淡入。 |
| 粒子、烟雾、光束 | 精确状态记录、确定性重播，或标记为 `IgnoreTimeRewind`。 |

若视觉或音频不影响玩法，可以明确选择近似恢复或不回溯，但必须写入规则，避免不一致预期。

### 4.13 全局与静态状态

可回溯状态不一定附着于场景物件。必须审查：

- `TimeRewindManager` 的时间线和死亡冻结状态；
- 全局生成器账本和随机流；
- 场景规则管理器；
- 静态缓存和 Singleton 中存放的玩法数据；
- 摄像机、关卡流程和 UI 中实际影响玩法的状态。

建议将影响玩法的全局状态建模为一个或多个“世界实体”状态通道，而不是散落在 static 字段中。

### 4.14 外部与不可控状态

以下系统必须显式决定支持边界：

- 第三方插件内部状态；
- Unity Timeline、Playable 和第三方 Tween；
- 网络同步状态；
- 异步资源加载和 Addressables 请求；
- Unity 物理接触缓存和求解器内部状态；
- 平台、系统或硬件输入状态。

每项只能选择以下之一：提供适配器、使用确定性重建、记录最小权威状态，或明确排除在回溯范围之外。

## 5. 当前项目的优先讨论顺序

建议按玩法风险和现有实现复杂度讨论：

1. 实体存在性与重建：炮弹、生成敌人、云平台、`UsedKeyDrop`。
2. 跨实体关系：玩家/敌人持钥匙、生成器与生成物、父级和平台关系。
3. Rigidbody2D、Collider 与碰撞关系：玩家、敌人、钥匙、平台、炮弹。
4. 脚本状态机与计时器：`PlayerController`、`EnemyPatrol`、各类 CannonSpawner。
5. Animator、视觉、音频和粒子：明确精确恢复、确定性重建或 Ignore 的边界。
6. 全局状态、生成账本与随机数。

## 6. 讨论完成标准

每一种系统或对象类型在进入实现前，都应回答：

1. 它的权威状态是什么？
2. 哪些值需要序列化，哪些值可由权威状态重建？
3. 是否引用其他实体？如是，引用是否以 `EntityId` 保存？
4. 实例失效后，是否可由 `RebuildRecipe` 重建？
5. 恢复后是否需要刷新物理、缓存、视觉或监听关系？
6. 哪些状态明确不参与回溯，理由是什么？
7. 恢复后推进一个 `FixedUpdate` 是否仍得到正确玩法结果？

当以上问题都有明确答案时，系统才能满足“恢复状态后即可正常运行”的目标。

## 附录 A：实体存在性——场景固定实体与运行时生成实体

### A.1 地图生命周期边界

本项目将一张地图从加载到切换地图视为一条独立的回溯时间线。

玩家、门、拉杆、预放置平台等场景固定实体在地图加载后不会被业务逻辑动态 `Destroy`；地图切换时，整条时间线及其历史状态一并清空，并为新地图重新注册实体。

在此前提下，拥有 `EntityId` 的实体可分为两类：

| 类别 | 示例 | EntityId 分配时机 | 是否需要重建工厂 |
| --- | --- | --- | --- |
| 场景固定实体 | 玩家、门、拉杆、预放置平台、预放置敌人、钥匙 | 地图加载、首个关键快照前 | 不需要；始终绑定原场景实例。 |
| 运行时生成实体 | 炮弹、炮台生成敌人、炮台生成云平台、`UsedKeyDrop`、临时掉落物 | 逻辑创建帧 | 需要；由 Prefab/对象池工厂重建。 |

关系如下：

```text
所有拥有 EntityId 的实体
├── 场景固定实体
└── 运行时生成实体
    └── 会发生 IsExist: false → true 的子集
```

### A.2 `IsExist` 的严格语义

`IsExist` 表示逻辑实体是否已经进入、并仍属于本地图的游戏世界；它不等同于任意 Renderer、Collider、脚本或 GameObject 的启用状态。

场景固定实体通常在首个关键快照开始即为 `IsExist = true`，直到地图切换前都不改变。

因此，门打开、钥匙被拾取、敌人死亡、拉杆被使用等情况，不应默认写为 `IsExist = false`。只要原场景 GameObject 仍存在，它们应通过业务状态恢复：

```text
钥匙被拾取：
EntityId 仍存在
IsExist = true
IsCollected = true
Renderer.enabled = false
Collider.enabled = false
HolderEntityId = 玩家或敌人

门打开：
EntityId 仍存在
IsExist = true
IsOpen = true
Collider.enabled = false
```

回溯到这些状态变化之前，只需恢复业务字段、碰撞和显示，不需要创建新实体。

### A.3 `IsExist: false → true` 的适用范围

只有运行时生成实体通常会从 `IsExist = false` 转为 `true`。例如炮弹、生成敌人或云平台在创建帧进入时间线。

恢复规则：

```text
场景固定实体：
始终绑定地图内已有 GameObject
→ 只恢复状态

运行时生成实体，目标帧 IsExist = false：
→ 不存在、隐藏或不参与逻辑

运行时生成实体，目标帧 IsExist = true 且实例有效：
→ 恢复状态

运行时生成实体，目标帧 IsExist = true 且实例失效：
→ 工厂重建 → 恢复状态
```

用于运行时实体的工厂必须是无副作用的恢复工厂：不得播放音效、生成特效、修改生成账本、发送玩法事件或推进逻辑计时器。工厂只负责得到组件齐全的实例，快照状态才是目标帧的权威来源。

### A.4 实现约束

1. 场景固定实体在地图生命周期内禁止由业务代码调用 `Destroy`。若发生，应视为业务实现错误，而不是由回溯系统兜底重建。
2. 场景固定实体即使暂时 `SetActive(false)`，也不得分配新 `EntityId`；恢复时仍绑定同一场景实例。
3. 运行时对象每次逻辑出生都分配新的 `EntityId`；对象池仅复用实例，不复用 EntityId。
4. 地图切换必须清空当前地图全部历史、运行时实体索引、对象池占用和 `nextEntityId` 时间线状态，再为新地图开始新的回溯时间线。
5. 固定实体与运行时实体的身份类型应在地图初始化或工厂注册时明确，不能依据当前 `activeSelf` 或 Renderer 状态临时猜测。

## 附录 B：当前跨实体关系清单

本附录从当前项目中检查到的 `IRewindable` 实现中筛选关系。只有同时满足以下条件的关系才列入：

1. 源组件指向另一个可独立存在的 GameObject/逻辑实体；
2. 目标实体可能运行时出生、销毁或重建，且该关系会影响目标帧的玩法、碰撞、存在性或恢复后的后续模拟。

因此，场景加载后始终存在的固定物件之间的 Inspector 引用、`Transform`、`Rigidbody2D`、`Animator` 对同一 GameObject 或 Prefab 子节点的引用均不列入；前者可保持场景引用，后者随实体本身重建。纯查询缓存也不作为权威关系。

| 源组件 | 指向的独立实体 | 当前关系与恢复方式 | 为什么影响回溯恢复 | 当前缺口 / 推荐权威表达 |
| --- | --- | --- | --- | --- |
| `EnemyKeyState` | `KeyPickup` | 快照保存 `HeldRewindableKeyObjectId`，从 `HistoryStore` 反查 `KeyPickup`。 | 敌人死亡、掉落以及持钥匙视觉依赖“持有哪一个钥匙对象”。 | 这是当前“钥匙所有权转移”模型的权威引用；若改为“拾取时销毁 A、死亡时生成 B”的库存模型，应改存 `HasKey`/`KeyKind`，不再保存对象 ID。 |
| `KeyPickup` | `EnemyKeyState` | 快照保存 `EnemyHolderObjectId`，恢复时反查敌人持有者。 | 决定钥匙已拾取时的归属、显示、碰撞及敌人掉落关系。 | 与上一行形成双向关系；结构恢复必须在两端实例均可解析后统一校验，避免只恢复单边。 |
| `CannonSpawner` | 其生成的 `EnemyPatrol` | 运行时 `spawnedEnemies` 保留实例；快照只保存 `SpawnedEnemyTotalCount`，以“列表前 N 个存在”调用 `SetSpawnedInTimeline`。 | 决定哪些敌人在目标帧已出生，且为各敌人的自身快照提供可恢复实例。 | 这是生成顺序账本，不是身份列表。对象真销毁、列表中间缺项或需要重建时会失效；应以生成实体 `EntityId` 和目标帧 `IsExist` 集合替代。 |
| `CloudPlatformCannonSpawner` | 其生成的 `CloudPlatform` | 运行时 `spawnedPlatforms` 保留实例；快照保存 `SpawnedPlatformCount`，同样以“前 N 个存在”设置 `SetTimelinePresence`。 | 云平台自身能恢复位置/速度/生命周期；Spawner 额外决定它在该帧是否已经出生。 | 与 `CannonSpawner` 相同的顺序账本限制。最终应由云平台自己的 `EntityId`、出生帧和 `IsExist` 负责存在性，Spawner 只保存发射周期。 |
| `ProjectileCannonSpawner` | 其生成的 `CannonProjectile` | `projectileLedger` 保存逻辑 ID、出生帧、序号和实例；快照以发射序号恢复目标帧的投射物存在性。 | 炮弹是运行时实体，存在性与创建顺序会影响碰撞和后续历史。 | 已比前两者接近生命周期账本，但仍由 Spawner 私有列表持有实例。应将逻辑 ID 升级/对齐为全局稳定 `EntityId`，并由工厂支持缺失实例重建。 |
| `CannonProjectile` | 发射者根节点（`ownerRoot`） | 初始化或炮管发射时注入 `ownerRoot`；用于忽略发射者碰撞及命中判定。该引用未写入自身快照。 | 若炮弹被重建或发射者层级改变，缺失所有者会导致炮弹立刻撞到炮台或错误命中。 | 保存 `OwnerEntityId`（必要时加子节点路径/碰撞组），重建后先解析所有者，再重建忽略碰撞关系。 |
| `EnemyClearUnlockDoor` | `EnemyPatrol` 集合 | 使用 Inspector `trackedEnemies`，或每次以 `FindObjectsByType` 收集场景敌人；门快照保存的是聚合开门状态。 | 目标帧“是否清完敌人”决定门是否开放。 | 动态生成/重建敌人时，场景搜索并非目标帧的权威集合。应记录关卡规则定义的敌人集合/筛选规则，并按 `EntityId` 与 `IsExist` 在结构恢复后计算或保存聚合结果。 |
| `KeyDoor` | `UsedKeyDrop` | 门在 `Awake` 创建并持有单个 `usedKeyDropInstance`，开门时让其掉落；该关联本身未写入门快照。 | 已使用钥匙的掉落状态、碰撞忽略和回溯边界会影响门附近的物理与表现。 | 当前依赖门生命周期内该固定实例持续存在。若门或掉落物可重建，应保存 `UsedKeyDropEntityId` 或将掉落物纳入独立的运行时实体账本。 |
| `KeyPickup`、`UsedKeyDrop` | 玩家、敌人、炮弹等的 Collider 集合 | 恢复后扫描角色/敌人/投射物并调用 `Physics2D.IgnoreCollision`；不保存逐一的对象 ID。 | 忽略碰撞集合会决定刚恢复后是否发生错误碰撞、立即拾取或自碰撞。 | 这是从业务规则导出的派生关系，可不逐项快照；但必须在所有实体存在性与 Collider 状态恢复后统一重建，不能依赖旧的 Unity 物理忽略缓存。 |

### B.1 明确不属于本表的实现

- `PlayerKeyState` 当前只保存普通钥匙/不受回溯钥匙的库存布尔状态，不指向具体 `KeyPickup`，因此不构成跨实体引用。若规则变更为玩家可丢回原始钥匙、持有多把带属性钥匙，需新增 `KeyPickupEntityId` 或钥匙库存列表。
- `PlayerController → ClimbableZone`、`LeverSwitch2D → SolidMovingPlatform` 与 `PlatformRider2D → IMovingSupportSurface2D` 在当前地图生命周期内都指向场景固定对象；这些关系仍影响正常玩法，但不需要为动态实体重建保存关系表。`PlatformRider2D` 的支持面缓存会在时间控制后由物理探测重算。
- `AmbushRabbitEnemy`、`EnemyPatrol`、`PipePlantEnemy`、`SolidMovingPlatform`、`CloudPlatform` 等组件对自身的 Renderer、Collider、Rigidbody2D、Animator 和 Prefab 子节点引用属于实体内部状态，不是跨实体关系。
- `RewindableTransform`、`RewindableRigidbody2D`、`RewindableAnimator` 仅记录所在实体的通用通道；它们不会单独建立实体间关系。

### B.2 结构恢复顺序

上述关系要求恢复流程至少分为以下阶段，避免单个组件在目标对象尚未存在时过早解析引用：

```text
1. 依据目标帧 IsExist 创建、销毁或冻结全部运行时实体
2. 应用各实体自身的权威快照（但暂不执行跨实体副作用）
3. 以 EntityId/场景稳定 ID 解析持有者、生成物、所有者和关卡集合
4. 重建派生关系：IgnoreCollision、平台骑乘缓存、视觉挂接等
5. 解除时间控制冻结，恢复正常物理和脚本推进
```

当前 `HistoryStore` 的 ObjectId 主要服务于存活 `IRewindable` 实例的快照寻址，不能替代跨地图生命周期、可重建实体所需的稳定 `EntityId`。
