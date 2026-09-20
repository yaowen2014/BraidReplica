# 时间回溯：全局关键快照与集中式声明状态执行计划

## 1. 目标与范围

本计划落实 GitHub Issue [#200](https://github.com/yaowen2014/BraidReplica/issues/200)：将当前组件私有时间线和逐步双向恢复的时间回溯系统，重构为由 `TimeRewindManager` 统一编排的全局关键快照、绝对差分与实体生命周期系统。

本次目标：

1. 以逻辑 GameObject 为单位分配稳定 `EntityId`，不再以每个 `IRewindable` 组件作为历史身份单位。
2. 默认每 120 个 `FixedUpdate` 物理帧生成一个全局关键快照。
3. 普通帧只记录相对所属关键快照发生变化的目标字段值；恢复任意帧只依赖“所属关键快照 + 目标帧差分 + 生命周期区间”。
4. 统一处理运行时实体的创建、销毁、回收、重建和未来分支截断。
5. 业务对象默认只声明权威字段，不再实现回溯专用的捕获、步进和恢复函数。
6. 将 Transform、Rigidbody2D、Animator、Physics2D 等 Unity 状态收敛为框架标准状态通道。
7. 建立一个覆盖全部回溯参与对象的 KnowledgeChecks 验证场景及可检查历史数据的调试工具。

本计划以功能正确性为唯一验收重点。Profiler、GC Alloc、内存预算、压力发射和长期性能数据的验证全部延期，由需求方在系统功能完成后手动进行。本次不会将性能结果作为实现完成条件。

## 2. 最终架构

### 2.1 唯一游戏层入口

游戏代码只面对一个 `TimeRewindManager`：

```text
TimeRewindManager
├── 帧号、输入、速度、冻结、UI、IgnoreTimeRewind、未来分支控制
├── CaptureFrame(frameId)
└── RestoreFrame(targetFrameId)
    ├── RewindHistoryStore
    ├── RewindEntityRegistry
    ├── Entity Factory Registry
    ├── Generated State Serializers
    └── Restore Pipeline
```

`TimeRewindManager` 是唯一编排者，不意味着将所有实现塞入一个巨型 MonoBehaviour。`RewindHistoryStore`、实体注册表、工厂注册表和序列化器是 Manager 持有的内部服务；普通玩法对象不得直接操作历史页、恢复游标或分支数据。

### 2.2 实体与状态通道

一个可独立存在、消失或重建的逻辑 GameObject 对应一个 `EntityId`：

```text
EntityId = 42（Enemy GameObject）
├── Transform 状态通道
├── Rigidbody2D 状态通道
├── Animator 状态通道
├── EnemyPatrol 业务状态通道
└── EnemyKeyState 业务状态通道
```

同一逻辑实体上的所有组件共享该 ID。每个字段或 Unity 状态只能由一个权威通道写入和恢复，禁止多个组件重复记录位置、速度、动画或业务状态。

场景固定实体在地图时间线开始前绑定 `EntityId`；运行时创建实体在逻辑出生时获得新的、单调递增且不复用的 `EntityId`。对象池可复用 GameObject 实例，但不得复用历史 `EntityId`。

### 2.3 历史数据模型

每个全局关键快照段包含：

```text
关键快照段
├── KeyframeFrameId
├── 托管 GameObjectRef 表
├── 实体条目
│   ├── EntityId
│   ├── IsExist 基线
│   ├── RebuildRecipe
│   └── 所有状态通道的完整基线状态
├── 生命周期存在区间
└── FrameId → 稀疏绝对差分
```

实体条目的 `RebuildRecipe` 至少包含 `FactoryKey`、Prefab 或场景绑定键、生成器 `EntityId`、父级信息、生成序号和工厂初始化参数。`GameObjectRef` 是易失的托管引用，不写入二进制状态页，也不能充当重建来源。

普通帧中未变化的字段不写记录；变化字段写入字段掩码与目标值。恢复目标帧时，先取关键快照完整基线，再只覆盖目标帧差分中的字段，不扫描或回放中间差分链。

生命周期以 `Created`、`Destroyed`、`Deactivated` 的存在区间为权威。`Reclaimed` 和未来分支截断是内部历史维护行为，不属于可回放的游戏生命周期事件。

### 2.4 声明式业务状态与派生状态

业务组件的长期目标是只声明权威字段：

```csharp
[RewindState]
public partial class KeyDoor : MonoBehaviour
{
    [RewindField] private bool isOpen;
    [RewindField] private float openProgress;
}
```

框架使用 Editor 代码生成或 C# Source Generator 生成强类型完整状态编码、关键帧基线差分、字段掩码和反序列化代码；禁止在正式运行时通过反射扫描字段。

跨实体关系使用 `EntityId` 描述：

```csharp
[RewindEntityRef] private long ownerEntityId;
```

业务状态划分为：

| 状态层 | 示例 | 回溯处理 |
| --- | --- | --- |
| 权威业务状态 | `isOpen`、开门进度、死亡状态、`HasKey` | Manager 序列化与反序列化。 |
| 派生业务状态 | Collider、Renderer、门板位置、可交互性 | 不写快照；由正常每帧纯同步逻辑重算。 |
| Unity/引擎状态 | Transform、Rigidbody2D、Animator、碰撞忽略 | Manager 的标准状态通道或统一 API 适配器恢复。 |

业务组件不实现回溯专用恢复钩子。它只保留正常玩法中的权威状态推进与纯派生同步。派生同步必须幂等、无随机数、无一次性事件、无创建对象、无音效；碰撞相关同步放在 `FixedUpdate` 且位于正常玩法推进的 early-return 之前，视觉同步放在 `Update` 或 `LateUpdate`，确保分别在下一次物理模拟与渲染前生效。

## 3. 固定恢复流程

`TimeRewindManager.RestoreFrame(targetFrameId)` 必须按如下顺序执行：

```text
1. 冻结受控物理与玩法推进
2. 依据目标帧 IsExist 创建、销毁或冻结全部运行时实体
3. 恢复 Transform、Rigidbody2D、Animator 等框架状态通道
4. 恢复声明式业务字段
5. 解析 EntityId 关系：持有者、发射者、生成物、父级等
6. 重建框架级派生关系：Physics2D.IgnoreCollision、引擎缓存、标准视觉/物理通道
7. 同一帧中，业务组件执行正常的纯派生状态同步
8. 离开回溯时解除冻结并恢复正常玩法推进
```

第 2 步必须先于关系解析。第 6 步必须在所有实体与 Collider 已就绪后执行。回溯期间受控刚体必须保持冻结；正常时间的物理参与状态根据权威语义状态推导，而不是在回溯中写回历史 `Rigidbody2D.simulated`。

## 4. 分阶段实施

### 阶段 0：契约与兼容基线

1. 定义 `RewindEntity`、`EntityId`、`IsExist`、`RebuildRecipe`、关键快照段、帧差分和生命周期存在区间的数据契约。
2. 明确字段唯一权威来源，列出当前组件级 `ObjectId` 关系的迁移清单。
3. 保留旧 `IRewindable` 和 `IRewindRestorePriority` 作为兼容适配层，禁止新功能继续以组件私有历史作为最终模型。

验收：新旧路径可短期并存；新模型以逻辑实体而非组件作为身份与生命周期单位。

### 阶段 1：全局历史存储与直接恢复

1. 重写 `RewindHistoryStore`：实现全局关键快照段、托管引用表、相对关键帧的绝对稀疏差分、生命周期区间、窗口裁剪、未来分支截断和基础调试统计。
2. 将 `TimeRewindManager` 的核心路径改为 `CaptureFrame` / `RestoreFrame`。
3. 移除恢复对组件 `StepBackward` / `StepForward` 与相邻差分链的依赖。
4. 将关键快照间隔暴露为 `[SerializeField, Min(1)] int keyframeIntervalFrames = 120`。

验收：随机选择窗口内任意帧，可直接由关键快照和该帧差分恢复；结果与逐帧倒退、逐帧正向回放相同。

### 阶段 2：实体生命周期、工厂与重建

1. 实现全局 `EntityId -> GameObject` 运行时实例索引。
2. 实现 `FactoryKey -> IRewindEntityFactory` 工厂注册表与 `RebuildRecipe`。
3. 支持场景固定实体绑定、运行时实体创建、销毁、停用、对象池复用、失效实例重建和未来分支清理。
4. 优先迁移 `ProjectileCannonSpawner` 与 `CannonProjectile`。

验收：炮弹在创建前不存在、创建帧出现、失效后不参与显示/碰撞/逻辑；原实例被销毁后，回溯到存在帧仍可由工厂重建。

### 阶段 3：框架标准状态通道

1. 实现 Transform 状态通道。
2. 实现 Rigidbody2D 状态通道与统一物理冻结/恢复策略。
3. 实现 Animator 状态通道。
4. 实现 EntityId 引用解析与 `Physics2D.IgnoreCollision` 的集中重建。
5. 将 `RewindableTransform`、`RewindableRigidbody2D`、`RewindableAnimator` 从私有时间线迁移为框架通道。

验收：玩家、敌人、平台与炮弹在回溯期间没有物理抢写；恢复目标帧后，下一次物理模拟和渲染均使用正确状态。

### 阶段 4：声明式业务状态生成

1. 定义 `[RewindState]`、`[RewindField]`、`[RewindEntityRef]`。
2. 实现 Editor 生成代码或 Source Generator；运行时仅执行生成的强类型字段访问和编码代码。
3. 迁移简单业务对象，删除其 `CaptureSnapshot`、`StepBackward`、`StepForward` 与 `ApplySnapshot`。
4. 复核每个对象的权威字段与派生字段，移除重复快照字段。

验收：门、开关和简单状态对象不再实现回溯专用方法；Collider、Renderer、视觉和交互状态由正常每帧同步逻辑重建。

### 阶段 5：业务对象全量迁移

按依赖顺序迁移：

1. 玩家、巡逻敌人、伏击兔、食人花；
2. `KeyPickup`、`EnemyKeyState`、`PlayerKeyState`、`KeyDoor`、`UsedKeyDrop`；
3. `LeverSwitch2D`、`SolidMovingPlatform`、`CloudPlatform`、`EnemyClearUnlockDoor`；
4. `CannonSpawner`、`CloudPlatformCannonSpawner` 及其生成物；
5. 视差、背景音乐和其他表现通道；
6. `IgnoreTimeRewind` 及其生成物继承规则。

生成器不再通过“运行时列表前 N 个对象存在”表达历史事实。每个生成物独立拥有 `EntityId`、`IsExist`、`RebuildRecipe` 和生命周期区间。

验收：所有现有回溯参与者使用统一实体快照、差分与生命周期管理；不再存在组件级 ObjectId 关系或组件私有历史缓冲。

### 阶段 6：移除旧架构与功能回归

1. 删除 `RewindStateTimeline<T>` 的组件私有游标、双向差分和连续段恢复机制。
2. 删除旧 `IRewindable` 的组件级历史身份模型。
3. 更新编辑器测试、场景验证和调试器，覆盖完整新模型。

验收：旧架构不存在于运行时核心路径；所有功能正确性测试与 KC062 场景回归通过。

## 5. KnowledgeChecks 验证场景

### 5.1 场景选择

新建 `KC062_TimeRewindAuthoritativeWorldState`，不扩展 `KC002_TimeRewind`。

原因：KC002 的设计目标是验证旧架构下的刚体回放跳动问题，场景与文档包含组件级快照和旧调试假设。新的权威世界状态验证场景应独立承载完整实体生命周期、关系、重建与直接恢复测试，避免兼容历史测试目标污染新架构。

目录：

```text
Assets/KnowledgeChecks/Checks/KC062_TimeRewindAuthoritativeWorldState/
├── Editor/KC062TimeRewindAuthoritativeWorldStateBuilder.cs
├── Scenes/KC062_TimeRewindAuthoritativeWorldState.unity
├── Scripts/
├── Prefabs/                         // 仅存该场景独有的辅助对象
└── README.md
```

场景由 Editor Builder 可重复构建，避免手工场景配置漂移。

### 5.2 验证站点

| 站点 | 覆盖对象与规则 |
| --- | --- |
| 基础状态 | 玩家移动、跳跃、攀爬、死亡，以及 Transform、Rigidbody2D、Animator。 |
| 机关与持有关系 | 普通钥匙、敌人持钥匙、钥匙门、`UsedKeyDrop`、敌人清空门。 |
| 敌人与平台 | 巡逻敌人、伏击兔、食人花、拉杆、移动平台、云平台。 |
| 动态生命周期 | 炮弹、敌人大炮、云平台大炮；创建、销毁、回溯重建与未来分支截断。 |
| 豁免规则 | `IgnoreTimeRewind` 实体及其生成物在回溯时持续正向运行。 |
| 表现通道 | 视差与背景音乐；按其明确选择的恢复边界验证。 |

每个站点同时提供：

1. 固定帧驱动的确定性演示流程，用于制造已知创建帧、销毁帧、持有关系和状态变化；
2. 人工交互路径，用于实际操作、任意速度回溯和分支创建；
3. 可记录断言点，用于直接恢复与逐帧回放结果比对。

## 6. Time Rewind Debugger

### 6.1 调试数据访问原则

调试器通过 Manager/Store 暴露的只读查询 API 读取历史；不得向调试 UI 暴露可修改的历史页、托管引用表或生命周期索引。

对于当前仍存在的对象，Unity Editor 中选中 GameObject 即自动解析对应 `EntityId`。对于已销毁或尚未出生的对象，调试器必须提供历史实体列表，可直接按 `EntityId` 选择，不能依赖场景 GameObject 选中。

### 6.2 Editor 调试窗口

新增 `Time Rewind Debugger` Editor Window，至少展示：

- 当前时间线帧、检查帧、所属关键快照帧与段内偏移；
- 实体名称、`EntityId`、运行时实例、目标帧 `IsExist`、创建/销毁帧；
- `RebuildRecipe`、工厂键、生成器 ID、父级、生成序号和重建参数；
- 各状态通道的关键快照完整基线；
- 目标帧差分的字段掩码、字段值与是否继承基线；
- 合并基线和差分后的目标帧最终字段值；
- `EntityId` 引用字段及其当前解析结果；
- 生命周期事件、未来分支截断信息；
- 原始负载长度，以及可展开的只读十六进制视图。

### 6.3 运行时轻量调试面板

KC062 提供运行时调试面板：

- 点击场景对象选中并显示名称、`EntityId`、存在状态、关键帧/差分来源；
- 显示当前回溯帧、回溯速度与当前关键快照段；
- 提供快捷键切换调试面板、实体标记与轨迹显示；
- 允许从历史实体列表查看已销毁实体；
- 提供只读状态，不允许通过面板改写历史或业务字段。

调试器的目的不是性能监控，而是快速区分“快照未写入”“生命周期错误”“差分覆盖错误”“关系未解析”“实例未重建”五类功能问题。

## 7. 功能正确性测试

### 7.1 编辑器单元测试

覆盖：

1. 关键快照严格按 120 帧及配置帧数产生；
2. 未变化实体和字段不写状态记录；
3. 多字段差分正确继承关键快照未变化字段；
4. 任意目标帧仅凭关键快照与该帧差分恢复；
5. 创建前不存在、创建帧存在、销毁后不存在；
6. 同帧创建销毁、连续创建、对象池复用和 `GameObjectRef` 失效后的工厂重建；
7. 中段回溯后创建新分支，旧未来实体、记录、引用和生成器账本被清理；
8. 关键快照段淘汰后没有悬空差分、悬空引用或失效重建描述；
9. 直接恢复、逐帧倒退恢复和逐帧正向回放恢复得到同一权威状态；
10. EntityId 引用、关系解析和 IgnoreTimeRewind 继承规则正确。

### 7.2 场景回归

在 KC062 中验证：

- 玩家和全部敌人状态机、物理与动画；
- 钥匙、门、持有关系、掉落物；
- 平台、云平台、拉杆和关卡门；
- 炮弹、敌人大炮、云平台大炮的完整生成/失效/重建流程；
- `IgnoreTimeRewind` 实体及继承生成物；
- 任意回溯速度、暂停回溯、正向浏览历史、从中间帧创建新分支；
- 已销毁实体的历史检查与实例重建。

### 7.3 明确延期的验证

以下项目不在本计划实施过程中执行，也不作为验收门槛：

- Unity Profiler 分析；
- Development Player 性能采样；
- 每帧 GC Alloc 预算；
- 历史页内存预算；
- 高频炮弹生成压力测试；
- 长时间运行后的性能与内存稳定性结论。

实现应避免明显的运行时反射和临时分配设计，但具体性能结论由功能完成后的人工验证负责。

## 7.5 当前实施状态（2026-09-16）

剩余工作、依赖顺序与验收标准见：[TimeRewind_GlobalKeyframeCentralizedRemainingWorkPlan.md](TimeRewind_GlobalKeyframeCentralizedRemainingWorkPlan.md)。

已完成并通过编辑器回归验证：

- 全局关键快照、直接目标帧恢复、实体注册表、运行时工厂和框架状态通道；
- 炮弹、敌人大炮、云平台大炮及其生成物的实体生命周期恢复；
- 玩家、敌人、钥匙/门/拉杆、移动平台、云平台、清敌门、视差、背景音乐和云气粒子视觉的业务状态通道迁移；
- 统一的恢复后派生状态同步与时间控制边界通知；
- 业务脚本已不再实现 `IRewindable` 或持有 `RewindStateTimeline` / `RewindBuffer`；
- `TimeRewindManagerGlobalTimelineTests` 当前为 14 项通过、0 项失败。
- 已创建并完成 `KC062_TimeRewindAuthoritativeWorldState` 的 F10 固定帧 Play Mode 回归（直接恢复、真实生命周期物化、全局通道解析校验与未来分支截断）。

尚未完成：

- 在 KC062 与 Play Mode 回归覆盖完成后，删除框架兼容层中的 `IRewindable`、`RewindStateTimeline<T>`、`RewindBuffer<T>` 以及 Manager 的旧注册路径；
- 完成计划第 9 节定义的直接恢复与逐帧回放等价性、场景级功能验收。

## 8. 主要修改范围

核心重构文件：

- `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`
- `Assets/Common/Scripts/Rewind/RewindHistoryStore.cs`
- `Assets/Common/Scripts/Rewind/RewindStateEncoding.cs`
- `Assets/Common/Scripts/Rewind/IRewindable.cs`
- `Assets/Common/Scripts/Rewind/RewindableTransform.cs`
- `Assets/Common/Scripts/Rewind/RewindableRigidbody2D.cs`
- `Assets/Common/Scripts/Rewind/RewindableAnimator.cs`

优先业务迁移文件：

- `Assets/Common/Scripts/Devices/ProjectileCannonSpawner.cs`
- `Assets/Common/Scripts/Projectiles/CannonProjectile.cs`
- `Assets/Common/Scripts/Devices/CannonSpawner.cs`
- `Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`
- `Assets/Common/Scripts/Environment/CloudPlatform.cs`
- `Assets/Common/Scripts/Characters/PlayerController.cs`
- `Assets/Common/Scripts/Characters/EnemyPatrol.cs`
- `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs`
- `Assets/Common/Scripts/Characters/PipePlantEnemy.cs`
- `Assets/Common/Scripts/Characters/EnemyKeyState.cs`
- `Assets/Common/Scripts/Characters/PlayerKeyState.cs`
- `Assets/Common/Scripts/Interactables/KeyPickup.cs`
- `Assets/Common/Scripts/Interactables/KeyDoor.cs`
- `Assets/Common/Scripts/Interactables/UsedKeyDrop.cs`
- `Assets/Common/Scripts/Devices/LeverSwitch2D.cs`
- `Assets/Common/Scripts/Environment/SolidMovingPlatform.cs`
- `Assets/Common/Scripts/Interactables/EnemyClearUnlockDoor.cs`

验证与调试新增范围：

- `Assets/Common/Tests/Editor/Rewind/`
- `Assets/KnowledgeChecks/Checks/KC062_TimeRewindAuthoritativeWorldState/`
- 新的 Editor `Time Rewind Debugger` 窗口及其只读调试查询 API。

## 9. 完成定义

完成本计划时必须同时满足：

1. 全局关键快照按配置物理帧间隔生成，普通帧只记录相对基线的稀疏变化与生命周期变化。
2. 任意目标帧可直接恢复，且与逐帧倒退/前进恢复一致。
3. 所有可回溯对象以统一实体快照、差分、`EntityId`、`IsExist` 与 `RebuildRecipe` 管理。
4. 运行时生成物可正确出现、消失、回溯重建和分支清理，不产生幽灵可见性、碰撞或逻辑参与。
5. 业务对象不再实现回溯专用的捕获、步进和恢复函数；派生状态由正常每帧逻辑重建。
6. KC062 覆盖全部回溯对象类别，并能在 Editor 和运行时查看选中实体的历史基线、差分、最终状态和生命周期信息。
7. 全部编辑器单元测试与 KC062 功能回归通过。
8. 性能验证明确不属于本次完成定义，留待功能完成后人工执行。
