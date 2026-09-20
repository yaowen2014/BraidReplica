# 时间回溯现有架构：保留与重构分析

## 1. 讨论目的

本文分析现有时间回溯模块在“全局关键快照 + 相对关键快照的绝对差分 + 快照内嵌重建描述”方案下，哪些能力应保留、哪些实现必须重构，以及推荐的渐进迁移顺序。

分析对象：

- `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`
- `Assets/Common/Scripts/Rewind/RewindHistoryStore.cs`
- `Assets/Common/Scripts/Rewind/RewindStateEncoding.cs` 中的 `RewindStateTimeline<T>`

本文不修改运行时代码，也不替代主执行计划：`TimeRewind_GlobalKeyframeDeltaLifecycle_ExecutionPlan.md`。

关联分析：[`TimeRewind_AuthoritativeWorldStateRestorationAnalysis.md`](TimeRewind_AuthoritativeWorldStateRestorationAnalysis.md)，用于讨论“仅反序列化字段不足”的状态分类、恢复边界和逐项决策清单。

## 2. 总结结论

| 模块 | 保留结论 | 原因 |
| --- | --- | --- |
| `TimeRewindManager` | 保留并重构捕获/恢复核心路径 | 它仍是全局时间线、输入、暂停、回溯速度、视觉和 Ignore 语义的正确归属。 |
| `RewindHistoryStore` | 保留类职责与分页存储思路，重写内部数据模型 | 页复用、裁剪、未来分支丢弃和统计有价值；组件 ObjectId 与组件私有状态记录模型不符合新方案。 |
| `RewindStateTimeline<T>` | 不保留当前类的时间线机制；保留 codec、Reader、Writer 等编码基础设施 | 当前依赖组件私有关键帧、相邻帧双向差分和恢复游标，与全局关键快照和直接恢复冲突。 |

没有任何一个模块应原样保留。

## 3. 新方案要求

本分析基于以下已讨论方案：

1. 全局关键快照每 120 个 `FixedUpdate` 帧生成一次。
2. 普通帧状态相对所属关键快照的基线状态记录，而不是相对前一帧记录。
3. 恢复目标帧时，直接使用“关键快照 + 目标帧差分 + 生命周期存在区间”。
4. 不建立独立的历史实体目录。
5. 每个关键快照实体条目内嵌 `EntityId`、`GameObjectRef`、`IsExist`、`RebuildRecipe` 和完整基线状态。
6. 当 `GameObjectRef` 已失效而目标帧要求实体存在时，通过 `RebuildRecipe` 与工厂/对象池重建实例。
7. 一个逻辑 GameObject 只有一个 `EntityId`；其 Transform、刚体、动画和业务组件属于状态通道。

## 4. TimeRewindManager 分析

### 4.1 应保留的职责

`TimeRewindManager` 应继续作为时间回溯的唯一编排器，保留以下职责：

- 全局物理帧 ID、当前时间线位置和回溯窗口；
- Shift 输入、回溯速度档位、倒退与前进控制；
- `IgnoreTimeRewind` 规则；
- 死亡冻结与世界模拟冻结；
- 回溯开始和结束的通知；
- 恢复优先级；
- 回溯 UI、全屏特效、玩家运动检测；
- 从历史中间帧继续正向运行时的未来分支截断。

这些都是游戏层时间控制职责，不属于存储模块或单个状态通道。

### 4.2 必须替换的路径

当前路径：

```text
管理器遍历 List<IRewindable>
→ 每个组件 CaptureSnapshot()
→ 回溯时每个组件 StepBackward()/StepForward()
```

新路径：

```text
管理器收集逻辑实体及其状态通道
→ RewindHistoryStore.CaptureFrame(frameId)
→ RewindHistoryStore.RestoreFrame(targetFrameId)
```

管理器应继续决定“恢复到哪一帧”，但不再要求每个组件自行维护恢复游标或逐帧应用双向差分。

### 4.3 恢复优先级

`IRewindRestorePriority` 的两阶段恢复语义应保留：

1. 先恢复结构状态：实体存在性、工厂重建、生成器、持有关系、父级关系等。
2. 再恢复普通状态：刚体、Transform、动画、视觉和业务状态。

新模型中，该优先级应由全局恢复器调度，而不是依赖每个组件的 `StepBackward()` / `StepForward()`。

### 4.4 建议改造边界

保留：

- 输入、速度、暂停、冻结、UI 和视觉；
- 帧游标和未来分支检测；
- 回溯开始/结束的表现层通知；
- Ignore 语义和恢复排序。

替换：

- `List<IRewindable>` 作为历史捕获单位；
- `CaptureSnapshot()` 的逐组件调用；
- `StepBackward()` / `StepForward()` 的逐组件调用；
- 以组件注册/注销表达逻辑实体生灭的方式。

## 5. RewindHistoryStore 分析

### 5.1 应保留的能力

当前 `RewindHistoryStore` 中下列能力适合复用：

- 分页 `byte[]` 状态负载存储；
- 可复用页池；
- 历史负载字节统计；
- 回溯窗口裁剪；
- 未来分支丢弃；
- 捕获次数、恢复次数和恢复耗时统计；
- 对输入 payload 的长度和边界验证。

这些能力与“实体如何建模”无关，仍适用于新模型。

### 5.2 必须移除或替换的能力

以下现有结构基于“一个 `IRewindable` 组件就是一个历史对象”，不能直接保留：

| 当前结构/行为 | 冲突原因 | 新模型替代 |
| --- | --- | --- |
| `Dictionary<IRewindable, long> objectIds` | ID 分配给组件；新方案要求一个逻辑 GameObject 共享一个 `EntityId`。 | `nextEntityId` 发号器 + 关键快照实体条目。 |
| `Dictionary<long, IRewindable> rewindablesById` | 组件引用不是可重建实体的权威身份。 | 运行时 `EntityId -> GameObject` 实例索引。 |
| `ParticipantMetadata` | 它是独立历史实体目录，与“快照内嵌重建描述”决策冲突。 | 关键快照实体条目的 `GameObjectRef`、`IsExist`、`RebuildRecipe`。 |
| `Registered` / `Unregistered` 生命周期 | 组件启停不等于游戏对象创建、销毁或存在性。 | `Created` / `Destroyed` / `Deactivated` 生命周期区间。 |
| 每组件 `StateRecord` | 同一 GameObject 多组件会取得多个 ObjectId，不能统一恢复。 | 实体条目下的多个状态通道负载。 |
| `TryGetStatePayloadAt()` 反向扫描 | 目标恢复会随记录数增加而退化，也不表达关键快照段。 | 关键快照段索引 + `FrameId -> 稀疏差分` 索引。 |

### 5.3 新 Store 的职责

改造后的 Store 应拥有：

```text
关键快照段
├── 实体条目
│   ├── EntityId
│   ├── GameObjectRef 托管引用
│   ├── IsExist 基线
│   ├── RebuildRecipe
│   └── 全量状态通道负载
├── 生命周期存在区间索引
├── FrameId -> 稀疏状态差分索引
├── 二进制状态页与页池
└── 窗口裁剪、分支截断和统计
```

`GameObjectRef` 不能编码进分页 `byte[]`。它应置于与关键快照段绑定的托管引用表；状态数据仍使用紧凑二进制页。

### 5.4 关系恢复的迁移影响

当前部分关系状态使用 Store 的组件 ObjectId，例如：

- `EnemyKeyState` 保存被持有钥匙的 ObjectId；
- `KeyPickup` 保存敌人持有者的 ObjectId；
- 这些关系通过 `TryGetRewindable()` 解析为组件。

新模型应改为：

1. 保存宿主逻辑 GameObject 的 `EntityId`。
2. 恢复时通过运行时 `EntityId -> GameObject` 索引定位对象。
3. 在该 GameObject 上取得需要的组件，例如 `EnemyKeyState`、`KeyPickup`。

这能使关系状态跨实例重建继续有效。

## 6. RewindStateTimeline<T> 分析

### 6.1 当前机制

当前 `RewindStateTimeline<T>` 为每个组件保存：

- `previousState`；
- `restoreState`；
- `lastKeyframeFrameId`；
- `restoreCursorFrameId`；
- `isInContinuousRun`；
- 组件专属 `KeyframeInterval`。

捕获时，它写入相邻帧的 before/after 双向差分；恢复时，它依赖组件游标，执行一步倒退或一步前进。

### 6.2 与新模型的冲突

| 当前机制 | 与新模型的冲突 |
| --- | --- |
| 每 codec 独立 `KeyframeInterval` | 新方案要求全局每 120 个物理帧统一产生关键快照。 |
| 差分相对 `previousState` | 新方案要求差分相对所属关键快照的基线状态。 |
| before/after 双向差分 | 新方案恢复的是目标状态，不需要组件级反向应用。 |
| `restoreCursorFrameId` | 新方案直接恢复目标帧，不需要组件私有游标。 |
| `Continuous` 标记 | 新方案中完全等于关键快照的字段直接省略；无需维护组件连续段。 |
| `StepBackward()` / `StepForward()` | 新方案由全局 Store 的 `RestoreFrame(targetFrameId)` 直接恢复。 |

因此，`RewindStateTimeline<T>` 的当前类和恢复状态机不应保留。

### 6.3 应保留的编码基础设施

下列能力应从现有文件中抽出并继续使用：

- `IRewindStateCodec<T>` 的类型专用编码思想；
- codec 版本号；
- 状态相等比较；
- 字段位掩码；
- `RewindStateWriter`；
- `RewindStateReader`；
- 既有业务对象的 `Snapshot` 结构和字段编码经验。

建议将 codec 调整为类似：

```csharp
void WriteFullState(in T state, RewindStateWriter writer);
void WriteDeltaFromBaseline(in T baseline, in T current, RewindStateWriter writer);
void ApplyFullState(ref T state, ref RewindStateReader reader);
void ApplyDelta(ref T state, ref RewindStateReader reader);
```

不再传入 `forward` 参数，因为恢复时直接写入目标帧状态。

### 6.4 可替换结构

`RewindStateTimeline<T>` 可由轻量状态通道取代：

```text
RewindStateChannel<T>
├── 采集当前完整状态
├── 保存当前关键快照段的 BaselineState
├── 写入完整状态或相对 BaselineState 的差分
└── 从完整状态 + 目标差分恢复目标状态
```

状态通道不拥有全局帧号、关键帧节奏、对象 ID、生命周期、历史裁剪或恢复游标；这些职责归 `TimeRewindManager` 与 `RewindHistoryStore`。

## 7. 推荐迁移顺序

为避免同时破坏二十多个既有 `IRewindable` 实现，按以下顺序迁移：

1. 保留 `TimeRewindManager` 的输入、冻结、UI、速度、Ignore 和帧游标逻辑。
2. 在 `RewindHistoryStore` 新增关键快照段、实体条目、托管引用表、`RebuildRecipe` 和生命周期区间。
3. 抽出并保留 codec、Reader、Writer；新建全局状态通道接口。
4. 先迁移 `ProjectileCannonSpawner` 与 `CannonProjectile`，验证实例失效后的工厂重建。
5. 迁移 `RewindableTransform`、`RewindableRigidbody2D`、`RewindableAnimator` 为共享 EntityId 的状态通道。
6. 迁移玩家、敌人、门、钥匙、平台和生成器；同时把关系字段从组件 ObjectId 改为 EntityId。
7. 完成全部迁移并通过回归后，删除旧 `RewindStateTimeline<T>` 的游标式恢复，以及 `IRewindable` 的组件 ObjectId 注册模型。

迁移期间可保留 `IRewindable` 作为兼容适配层，但它不能继续充当 EntityId 分配单位。

## 8. 最终结构

```text
TimeRewindManager
    保留：输入、时间速度、冻结、视觉、帧游标、恢复编排
    改造：全局 CaptureFrame / RestoreFrame 调用

RewindHistoryStore
    保留：分页负载、页池、裁剪、分支、统计
    重写：关键快照段、实体条目、差分、生命周期、重建描述

RewindStateTimeline<T>
    保留：codec、Reader、Writer、字段掩码编码经验
    删除：组件私有时间线、局部关键帧、连续段、双向游标恢复
```

## 9. 声明式字段序列化：可行性与边界

### 9.1 结论

建议将“声明需要回溯的字段，由框架自动生成序列化、差分和反序列化”作为默认路径。这样，大多数回溯对象无需手写完整的 codec。

但不能强制所有对象只依赖字段赋值。游戏对象恢复涉及 Unity API 副作用、跨实体引用、生命周期和实例重建，因此必须保留可选的专用恢复钩子或适配器。

推荐分层：

```text
默认：声明字段 → 自动生成完整快照、差分、序列化、反序列化
例外：复杂对象 → 专用恢复钩子、通用 Unity 通道或手写适配器
```

### 9.2 简单状态对象

门、拉杆、生成器计时器等普通业务对象可通过 Attribute 标记回溯字段：

```csharp
[RewindState]
public sealed class KeyDoor : MonoBehaviour
{
    [RewindField] private bool isOpen;
    [RewindField] private float panelLocalY;
}
```

框架或生成代码自动完成：

1. 关键快照写入所有标记字段。
2. 普通帧将字段与当前关键快照基线比较。
3. 仅对变化字段写入位掩码和目标值。
4. 恢复时先读取完整基线，再覆盖目标帧差分字段。

在此示例中，业务类无需手写 `WriteFullState`、`WriteDeltaFromBaseline`、`ApplyFullState` 或 `ApplyDelta`。

### 9.3 仅靠字段不足的情况

| 情况 | 字段声明不足的原因 | 推荐处理 |
| --- | --- | --- |
| `Rigidbody2D` | 位置、速度、`simulated`、插值和物理冻结必须经 Unity API 协调恢复。 | 使用框架提供的 `Rigidbody2D` 通用状态通道。 |
| Transform | 恢复位置、旋转、层级和缩放时需统一处理激活状态和恢复顺序。 | 使用框架提供的 Transform 通用状态通道。 |
| Animator | 状态机、参数和播放时间通常需要调用 Animator API，不能安全地直接写字段。 | 使用 Animator 通用状态通道。 |
| `IsExist` 生命周期 | 创建、销毁、对象池借出和 `SetActive` 不是普通字段赋值。 | 由关键快照实体条目、生命周期区间和 `RebuildRecipe` 统一处理。 |
| 跨实体关系 | 钥匙持有者等关系应存 `EntityId`，恢复后还需解析为当前实例和组件。 | 标记为实体引用字段，并在结构恢复阶段解析。 |
| 派生运行时状态 | 例如门的碰撞器、门板视觉、交互状态依赖多个字段，需要同步。 | 提供恢复后钩子。 |
| 炮弹等运行时生成物 | 需要 Prefab、生成器、父级、对象池及初始化参数。 | 使用关键快照内嵌的 `RebuildRecipe` 和实体工厂。 |

### 9.4 恢复后钩子

允许简单对象仅声明状态字段，并在必要时实现恢复后同步逻辑：

```csharp
[RewindState]
public sealed class KeyDoor : MonoBehaviour
{
    [RewindField] private bool isOpen;
    [RewindField] private float panelLocalY;

    public void OnAfterRewindRestore()
    {
        collider.enabled = !isOpen;
        panel.localPosition = new Vector3(0f, panelLocalY, 0f);
    }
}
```

恢复器必须先完成实体重建、存在性和全部字段覆盖，再调用该钩子；否则门、钥匙等对象可能在关联对象尚未恢复时读取到错误状态。

### 9.5 与 EntityId 状态通道的关系

字段声明不改变“一个逻辑 GameObject 一个 `EntityId`”的规则：

```text
EntityId = 42（Enemy GameObject）
├── TransformRewindChannel       // 框架提供
├── Rigidbody2DRewindChannel     // 框架提供
├── AnimatorRewindChannel        // 框架提供
└── EnemyPatrol                  // 仅声明 AI 专属字段
```

因此，业务类不需要重复声明 Transform、刚体或 Animator 字段；这些通用 Unity 状态由统一通道处理。每一个字段只能有一个权威写入和恢复来源。

### 9.6 生成策略

不建议在运行时通过反射扫描带 Attribute 的字段。Unity 和 IL2CPP 环境下，反射会增加性能、装箱、GC 和裁剪风险。

建议流程：

1. 使用 `[RewindState]` 和 `[RewindField]` 标记字段。
2. 在 Editor 构建阶段或通过 C# Source Generator 生成强类型编码代码。
3. 运行时仅调用生成后的直接字段访问、比较、位掩码和 Writer/Reader 代码。
4. 为不能生成或不适合自动化的对象保留手写适配器入口。

这样可同时获得声明式开发体验、紧凑二进制数据、无运行时反射和低 GC。

### 9.7 最终建议

将编码策略定义为：

| 对象类别 | 默认实现 |
| --- | --- |
| 普通业务字段 | Attribute 声明 + 自动生成编码。 |
| Transform、Rigidbody2D、Animator | 框架提供的通用状态通道。 |
| 生命周期、对象池、工厂重建 | 全局关键快照实体条目和 `RebuildRecipe`。 |
| 关系字段 | Attribute 声明 EntityId 引用 + 结构恢复阶段解析。 |
| 有复杂副作用的业务对象 | 自动字段恢复 + `OnAfterRewindRestore()`。 |
| 无法安全自动恢复的特殊对象 | 手写 codec/适配器。 |

该策略将“每种对象手写完整 codec”降为例外，同时保留玩法正确性、紧凑差分和运行时性能。
