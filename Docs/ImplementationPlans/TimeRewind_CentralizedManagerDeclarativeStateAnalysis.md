# 时间回溯：集中式 Manager 与声明式状态分析

## 1. 讨论目标

目标是在改造后的架构中，让 `TimeRewindManager` 成为时间回溯的唯一对外入口和全局编排者，统一管理：

- 回溯帧号、输入、速度、冻结、UI 与未来分支截断；
- 动态实体的存在性、重建和回收；
- 每帧状态的捕获、关键快照、差分、序列化和反序列化；
- 跨实体关系和恢复后派生状态的恢复顺序。

同时最大限度减少业务对象的回溯样板代码。理想情况下，绝大多数业务组件只声明哪些字段属于权威回溯状态，而不再手写：

```csharp
CaptureSnapshot();
StepBackward();
StepForward();
ApplySnapshot(...);
```

本文件是独立讨论材料。现有模块的保留与迁移结论见 [TimeRewind_ExistingArchitectureRetentionAnalysis.md](TimeRewind_ExistingArchitectureRetentionAnalysis.md)。

## 2. 结论

该目标可行，且应作为改造后的默认架构。

但“只用一个 `TimeRewindManager`”应理解为：游戏代码只面对一个时间回溯子系统入口和编排者；不应理解为将存储、编码、实体工厂和恢复逻辑塞入一个巨型 MonoBehaviour 类。

推荐原则：

```text
对外：一个 TimeRewindManager
对内：职责明确的 HistoryStore、EntityRegistry、状态通道和生成序列化器
对象侧：声明权威字段；派生状态沿用正常每帧同步；复杂 Unity 状态使用框架标准通道
```

正确目标是“业务对象不实现回溯专用恢复函数”。普通对象只声明权威字段；Unity API、生命周期和跨实体关系由框架通道处理；业务派生状态由其原本的正常每帧同步逻辑重算，而不是增加恢复钩子。

## 3. 推荐总体结构

```text
TimeRewindManager
├── 全局帧号、回溯输入、速度、冻结、UI、Ignore 规则、分支截断
├── CaptureFrame(frameId)
└── RestoreFrame(targetFrameId)
    ├── RewindHistoryStore
    │   └── 全局关键快照、相对基线差分、分页、裁剪、统计
    ├── RewindEntityRegistry
    │   └── EntityId、运行时实例索引、IsExist、RebuildRecipe、工厂/对象池
    ├── Generated State Serializers
    │   └── 字段读写、位掩码、二进制编码、版本号
    └── Restore Pipeline
        └── 结构恢复、字段恢复、关系解析、派生状态同步、解冻
```

`TimeRewindManager` 仍是唯一的游戏层控制点：它决定何时捕获、恢复哪一帧、世界何时冻结、未来历史何时截断。

`RewindHistoryStore`、`RewindEntityRegistry` 等是 Manager 持有的内部服务，不应由普通游戏对象直接操作历史页或恢复游标。

## 4. 实体与状态通道

一个逻辑 GameObject 对应一个 `EntityId`，而不是每个 `IRewindable` 组件各拥有一个 ID。

```text
EntityId = 42（Enemy GameObject）
├── Transform 状态通道            // 框架提供
├── Rigidbody2D 状态通道          // 框架提供
├── Animator 状态通道             // 框架提供
├── EnemyPatrol 业务状态通道      // 生成或手写
└── EnemyKeyState 业务状态通道    // 生成或手写
```

这样业务组件不需要重复记录 Transform、刚体和 Animator 状态；每个字段或 Unity 状态只能有一个权威写入和恢复来源。

当前的 `IRewindable` 方法型接口可以在最终架构中删除，或仅作为迁移期兼容适配层。更合适的长期概念是：

- `RewindEntity`：挂在逻辑 GameObject 上，持有/绑定稳定 `EntityId`、场景固定实体标识或 `RebuildRecipe`；
- `[RewindState]`：声明某组件参与该实体的状态通道；
- `[RewindField]`：声明权威业务字段；
- `[RewindEntityRef]`：声明保存为 `EntityId` 的跨实体关系；
- 业务组件不实现回溯专用接口；它只保留正常运行所需的权威状态更新和派生状态同步。

## 5. 声明式业务对象

普通业务状态应尽量只写字段声明，例如：

```csharp
[RewindState]
public partial class KeyDoor : MonoBehaviour
{
    [RewindField] private bool isOpen;
    [RewindField] private float panelLocalY;
}
```

框架生成的强类型代码负责：

1. 关键快照写入完整字段状态；
2. 普通帧与所属全局关键快照的基线比较；
3. 使用字段位掩码只写入变化字段；
4. 恢复时读取基线，再覆盖目标帧差分；
5. 执行直接字段访问，不使用运行时反射。

推荐使用 Editor 生成代码或 C# Source Generator。运行时反射扫描 Attribute 在 Unity/IL2CPP 下会带来性能、GC 和裁剪风险，不应作为正式方案。

关系字段的写法应明确区分“C# 引用”和“可回溯引用”：

```csharp
[RewindEntityRef] private long ownerEntityId;
```

恢复时先保存 ID，待目标帧实体全部到位后再通过 `EntityId -> GameObject` 索引解析组件引用。不要序列化或长期保留旧 C# 实例引用。

## 6. 不能只靠普通字段赋值的边界

以下情况仍应由框架通道、生命周期系统或标准适配器处理：

| 类别 | 不能只写普通字段的原因 | 推荐归属 |
| --- | --- | --- |
| `Transform` | 位置、旋转、缩放、父级和激活状态需要统一恢复顺序。 | 框架 Transform 状态通道。 |
| `Rigidbody2D` | 速度、物理冻结与 Collider 状态必须通过 Unity API 协调。 | 框架 Rigidbody2D 状态通道和统一物理参与策略。 |
| `Animator` | 状态机、参数、层权重和播放时间需要 Animator API 恢复。 | 框架 Animator 状态通道。 |
| `IsExist` 生命周期 | 创建、销毁、对象池借出和 `SetActive` 不是字段赋值。 | `EntityId`、`IsExist`、`RebuildRecipe` 和实体工厂。 |
| 跨实体关系 | 目标实例在字段写入时可能尚不存在。 | `EntityId` 字段 + 结构恢复阶段解析。 |
| Unity 派生状态 | Collider、Renderer、可交互性等通常由多个字段共同决定。 | 由业务组件既有的纯同步逻辑在每帧重算；不保存为快照，也不新增回溯钩子。 |
| 特殊运行时对象 | 炮弹、第三方状态机、复杂粒子等可能有额外初始化语义。 | 标准适配器或手写状态通道。 |

这不是对象侧回溯逻辑回流。业务类只维护正常玩法所需的“权威状态 → 派生状态”纯同步；时间回溯只改变权威状态，下一次同步自然得到正确派生状态。不可自动化的 Unity API 副作用收敛到 Manager 的标准通道和适配器中。

## 7. 派生状态同步，而非恢复钩子

业务状态必须明确拆分为三层：

| 层 | 示例 | 回溯处理 |
| --- | --- | --- |
| 权威业务状态 | `isOpen`、开门进度、敌人死亡状态、`HasKey` | 由 Manager 序列化和反序列化。 |
| 派生业务状态 | `Collider.enabled`、Renderer 显示、门板位置、可交互性 | 不存快照；由正常每帧纯同步逻辑从权威状态重算。 |
| Unity/引擎状态 | Transform、Rigidbody2D、Animator、Physics2D 忽略碰撞 | 不交给业务类；由 Manager 的标准状态通道/API 统一恢复或重建。 |

这意味着不再推荐 `IAfterRewindRestore` 一类接口。若某个对象需要这种接口，通常说明它的状态没有正确拆分为权威状态与派生状态，或其需求应升级为 Manager 的通用适配器。

`KeyDoor` 是典型例子。它的权威字段应是 `isOpen` 与开门进度（或门板位置，二者只选一个作为权威来源）；Collider 和视觉位置不应额外存快照，也不需要回溯钩子：

```csharp
[RewindState]
public partial class KeyDoor : MonoBehaviour
{
    [RewindField] private bool isOpen;
    [RewindField] private float openProgress;

    private void FixedUpdate()
    {
        SyncPhysicsState(); // blockingCollider.enabled = !isOpen

        if (!ShouldAdvanceNormalGameplay())
            return;

        AdvanceDoorLogic();
    }

    private void Update()
    {
        SyncVisualState(); // 门板位置由 openProgress 推导
    }

    private void SyncPhysicsState()
    {
        blockingCollider.enabled = !isOpen;
    }
}
```

`SyncPhysicsState()` 必须在“是否允许正常推进”的 early-return 之前执行，且必须是幂等、无事件、无随机数、无创建对象、无音效的纯同步。这样 Manager 写回目标帧权威字段后，同一个物理帧内 Collider 已正确；`Update()` 会在渲染前同步门板视觉。

这条规则不意味着任意延后一帧都安全。正确时机是“目标帧恢复完成后、下一次物理模拟和渲染发生前”。碰撞相关派生状态应在 `FixedUpdate` 中同步；纯视觉派生状态可在 `Update` 或 `LateUpdate` 中同步。

## 8. 固定的恢复阶段

恢复不应再由每个组件各自 `StepBackward()` 或 `StepForward()`，而应由 `TimeRewindManager.RestoreFrame(targetFrameId)` 执行固定阶段：

```text
1. 冻结世界物理与脚本推进
2. 按目标帧 IsExist 创建、销毁或冻结全部运行时实体
3. 恢复框架通道：Transform、Rigidbody2D、Animator
4. 恢复声明式业务字段
5. 解析 EntityId 关系：持有者、发射者、生成物、父级等
6. 由 Manager 重建框架级派生关系：`Physics2D.IgnoreCollision`、引擎缓存和标准视觉/物理通道
7. 同一帧中，业务组件照常执行其纯派生状态同步；同步必须在正常玩法推进的 early-return 之前
8. 解除冻结，恢复正常物理和脚本推进
```

其中第 2 步必须先于关系解析；否则重建的钥匙、炮弹、云平台等实体尚不存在，旧引用会解析失败。第 6 步必须发生在所有 Collider 和实体存在性已经恢复之后；第 7 步则以既有正常逻辑同步每个业务对象的可见和可碰撞状态，而不调用回溯专用接口。

## 9. 当前项目中的具体含义

| 当前对象/问题 | 集中式改造后的处理 |
| --- | --- |
| `RewindableTransform`、`RewindableRigidbody2D`、`RewindableAnimator` | 迁移为框架自动挂接或注册的通用状态通道，不再各自维护组件私有时间线。 |
| `Rigidbody2D.simulated` | 回溯期间由 Manager 统一强制为 `false`；正常时间时由实体语义状态或物理参与策略推导，避免业务组件保存并反复写入原始运行时值。 |
| `EnemyKeyState` / `KeyPickup` | 若保留“所有权转移”玩法，字段保存 `EntityId`；若采用“拾取销毁 A、死亡生成 B”玩法，敌人只保存 `HasKey` 与 `KeyKind`，生命周期由 Manager 恢复。 |
| `CannonSpawner`、`CloudPlatformCannonSpawner` | 不再以“运行时列表前 N 个存在”作为回溯事实；每个生成物独立拥有 `EntityId`、出生信息和 `IsExist`。Spawner 仅保存发射周期和必要规则字段。 |
| `CannonProjectile` | 声明 `OwnerEntityId`；恢复后统一重建与所有者的忽略碰撞关系。 |
| `KeyPickup`、`UsedKeyDrop` | 忽略碰撞集合由第 6 步的规则重建，不依赖旧 Unity Physics2D 缓存。 |
| `AmbushRabbitEnemy` 等有 `OnEnable` 默认状态的对象 | 工厂重建需使用恢复模式：阻止默认玩法初始化覆盖快照，先恢复字段，再进行派生状态同步。 |

## 10. 实施建议与迁移边界

建议按下列顺序实施：

1. 保留现有 `TimeRewindManager` 的输入、冻结、速度、UI、Ignore 和帧游标职责。
2. 重写 `RewindHistoryStore` 为全局关键快照段与相对基线差分模型。
3. 引入 `RewindEntity`、全局 `EntityId`、`IsExist` 和 `RebuildRecipe`；取消“每个组件一个 ObjectId”。
4. 定义 `[RewindState]`、`[RewindField]`、`[RewindEntityRef]` 与代码生成管线。
5. 先迁移 Transform、Rigidbody2D、Animator 三个通用通道。
6. 用炮弹及其生成器验证运行时实体的重建、所有者引用和分支截断。
7. 迁移玩家、敌人、钥匙、门、平台等业务字段，并逐步删除旧的 `CaptureSnapshot`、`StepBackward`、`StepForward` 和 `ApplySnapshot`。
8. 最后移除旧的 `RewindStateTimeline<T>` 游标式双向差分和兼容接口。

迁移期间，旧 `IRewindable` 可以作为适配层存在，但不能继续作为 `EntityId` 分配、生命周期判定或最终恢复编排的依据。

## 11. 最终判断

将时间回溯统一收敛到一个 `TimeRewindManager` 子系统是可行且值得做的。它能消除当前对象级时间线、恢复游标和手写快照的大量重复代码，并使动态实体重建与跨对象关系拥有统一恢复顺序。

但需要接受以下边界：

- “声明式字段”是默认开发体验，不是对 Unity 生命周期和物理副作用的否认；
- Manager 统一编排，不等于 Manager 单类包办一切；
- 对象侧不保留回溯专用恢复钩子；它只保留正常玩法中的权威状态更新与纯派生状态同步；
- 生命周期、EntityId、关系解析和 Unity 通用状态通道必须先成为框架能力，业务对象才能真正简化。

## 附录 A：`FixedUpdate`、`Update` 与 `LateUpdate`

### A.1 基本区别

| 回调 | 调用节奏 | 典型职责 |
| --- | --- | --- |
| `FixedUpdate` | 按 `Time.fixedDeltaTime` 的固定模拟步长执行；单个渲染帧可执行 0 次、1 次或多次。 | 物理相关状态、`Rigidbody2D` 速度/力、Collider 与物理参与状态。 |
| `Update` | 每个渲染帧执行一次；时间间隔随帧率变化。 | 输入、普通玩法逻辑、UI、非物理业务状态与视觉同步。 |
| `LateUpdate` | 同一渲染帧中，在所有 `Update` 完成后执行。 | 依赖其他对象本帧最终状态的逻辑，例如摄像机跟随和最终视觉修正。 |

典型顺序为：

```text
零次或多次 FixedUpdate
→ Update
→ LateUpdate
→ 渲染
```

### A.2 时间回溯中的放置原则

```text
FixedUpdate：Collider、Rigidbody2D、物理参与状态等必须在物理模拟前正确的内容
Update：Sprite、门板位置、动画参数、UI 等视觉或非物理派生状态
LateUpdate：摄像机、依赖其他对象本帧最终位置的视觉跟随
```

`FixedUpdate` 不是“每个渲染帧一次”；它以 `Time.fixedDeltaTime` 为目标模拟步长。渲染卡顿时，Unity 可能在一个渲染帧中连续执行多个 `FixedUpdate` 以追赶模拟时间；卡顿特别严重时，追赶还会受 `Time.maximumDeltaTime` 限制。因此，固定的是每一个物理模拟步长，而不是其在真实时间中的绝对准时触发。
