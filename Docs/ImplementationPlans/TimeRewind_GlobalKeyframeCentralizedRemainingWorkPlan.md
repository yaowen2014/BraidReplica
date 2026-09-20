# Time Rewind 全局关键帧重构：剩余工作计划

关联主计划：[TimeRewind_GlobalKeyframeCentralizedImplementationPlan.md](TimeRewind_GlobalKeyframeCentralizedImplementationPlan.md)

## 当前基线

以下内容已完成：全局关键帧与实体状态通道迁移、运行时工厂和生命周期恢复、直接目标帧恢复、分支截断、KC062 F10 固定帧 Play Mode 探针，以及 15 项 `TimeRewindManagerGlobalTimelineTests` 编辑器回归。

本文件只记录完成主计划前仍需执行的工作；性能分析、GC/内存预算、高频生成压力和长时间稳定性仍明确延期，不是本轮验收门槛。

## 阶段 0：删除前清单与回归保护

目标：在移除兼容层前，明确所有替代接入点和旧测试所保护的行为，避免“代码搜索结果为零”掩盖通道缺失或历史边界回归。

1. 对运行时代码、prefab、场景、Prefab Variant 与场景 Builder 分别建立 `IRewindable`、`RewindStateTimeline<T>`、`RewindBuffer<T>`、`RewindableTransform`、`RewindableRigidbody2D`、`RewindableAnimator` 的引用清单。历史文档可以保留旧术语，不计入运行时残留判定。
2. 为每个将移除的旧测试建立替换映射。全局时间线测试必须继续覆盖：关键帧/差分合并、窗口裁剪、未来分支截断、生命周期、历史页回收、失效实例重建及无悬空重建配方。
3. 对所有将移除的 `Rewindable*` 组件，逐项标明其替代者、初始化时机和验证方式；尤其区分根 Animator 的状态通道与嵌套 Animator 的回溯播放控制。
4. 先提供可复用的只读目标帧状态摘要查询，供阶段 3 和阶段 4 的自动化断言使用；完整调试 UI 仍在阶段 5 完成。

验收：清单覆盖所有可加载资源与 Builder 入口；每项旧能力都有对应的全局模型测试；不存在“删除组件后才发现没有通道初始化入口”的未决项。

## 阶段 1：移除旧 `IRewindable` 兼容层

目标：旧组件级历史模型不再进入运行时程序集的核心路径。

1. 将仍被全局模型使用的 `RewindTimelineFrameContext` 从 `RewindBuffer.cs` 拆到独立文件。
2. 将 `RewindStateWriter`、`RewindStateReader` 与状态通道所需接口保留在编码层；从 `RewindStateEncoding.cs` 拆出并删除 `RewindStateTimeline<T>`。
3. 从 `TimeRewindManager` 删除：
   - `List<IRewindable>` 及其时间控制集合；
   - `Register(IRewindable)` / `Unregister(IRewindable)`；
   - 旧捕获、前进、后退与旧参与者时间控制循环。
4. 从 `RewindHistoryStore` 删除旧参与者 ObjectId、旧生命周期记录、旧 payload 记录和以 `IRewindable` 为参数的 API；保留全局时间线、全局诊断、页回收和分支截断能力。
5. 删除 `IRewindable.cs` 与 `RewindBuffer<T>`，并按阶段 0 的映射将仅服务旧模型的测试替换为全局时间线测试；不得因删除测试而降低历史窗口、分支、页回收或重建的覆盖。

验收：运行时代码中不存在 `IRewindable`、`RewindStateTimeline<`、`RewindBuffer<`、`Register(IRewindable)` 或 `Unregister(IRewindable)`；项目可编译，阶段 0 所列替代测试通过，且全局存储的裁剪、分支、生命周期和页回收行为仍有自动化保护。

## 阶段 2：移除 Prefab 过渡组件

目标：不再依赖名称为 `Rewindable*` 的升级壳组件。

1. 审核 Player、PatrolEnemy、AmbushRabbitEnemy、CannonProjectile 等 prefab，以及场景、Prefab Variant 和 Builder 上的 `RewindableTransform`、`RewindableRigidbody2D`、`RewindableAnimator`。
2. 为每个实体根建立明确的替代接入点：在业务组件的 `Awake`/`OnEnable` 调用 `RewindFrameworkChannelBootstrap`，或将所需标准状态通道显式序列化到 prefab。替代接入点必须在首次全局帧捕获前完成实体注册。
3. 单独处理 Animator：根 Animator 必须获得唯一的 `RewindAnimatorStateChannel`；嵌套 Animator 必须保留等价的 `RewindNestedAnimatorPlaybackController` 所有者绑定和回溯暂停/恢复语义，不能仅以创建 `RewindEntity` 作为替代。
4. 移除对旧类型的源代码依赖（包括 `RequireComponent(typeof(RewindableRigidbody2D))` 等特性），然后从 prefab、场景和 Builder 移除过渡组件，最后删除 `RewindableTransform.cs`、`RewindableRigidbody2D.cs`、`RewindableAnimator.cs`。
5. 更新 prefab/场景验证，确保 Transform、Rigidbody2D、Animator 通道仍由 `RewindEntity` 统一采集与恢复，并验证 Rigidbody 的时间控制冻结边界和 Animator 的暂停/恢复。

验收：运行时代码和可加载资源中不再引用或序列化 `RewindableTransform`、`RewindableRigidbody2D`、`RewindableAnimator`；Play Mode 中相关对象在首次捕获前注册实体，具备唯一且预期的标准状态通道；根与嵌套 Animator、Rigidbody 时间控制均通过自动化验证。

## 阶段 3：直接恢复与逐帧回放等价性

目标：证明同一目标帧的三种访问方式得到一致的权威状态。

1. 使用阶段 0 的只读查询，为固定帧构建稳定排序、可比较的状态摘要：实体 `IsExist`、`EntityId` 关系、重建配方、通道 ID/版本/原始 payload，以及解析后的运行时关系。运行时断言还应覆盖实例重建、Collider 忽略关系、Rigidbody 冻结状态和关键派生状态。
2. 在编辑器/Play Mode 测试中分别执行：
   - 从未来帧直接 `TryRestoreGlobalFrame(targetFrame)`；
   - 连续逐帧后退至 `targetFrame`；
   - 从更早帧连续逐帧前进至 `targetFrame`。
3. 三条路径必须从相同的已知世界状态重建，或在彼此隔离的场景实例中运行；不得让前一路径遗留的实体、Physics2D 忽略关系或派生状态污染后一路径。
4. 比较三条路径的权威摘要与运行时断言，并覆盖关键帧边界、稀疏差分帧、实体创建/销毁帧、分支首帧和历史窗口裁剪后的最早保留帧。
5. 将发现的恢复顺序、派生状态同步、关系解析或物理忽略对问题修正为全局模型行为，而不是重新引入组件私有历史。

验收：三条路径的权威摘要完全相同，且所有运行时断言通过；新测试覆盖关键帧、差分、生命周期、分支、历史裁剪、关系解析和失效实例重建。

## 阶段 4：KC062 完整场景回归

目标：将现有 F10 最小自动探针扩展为主计划要求的场景级验收。

1. 补齐 KC062 的真实场景对象与确定性驱动器：伏击兔、食人花、钥匙持有/掉落关系、清敌门、拉杆/移动平台、云平台、两类炮台及其生成物、`IgnoreTimeRewind` 继承、视差和背景音乐。仅摆放 prefab 不构成覆盖；驱动器必须实际制造所要验证的状态转换。
2. 为每个站点建立测试矩阵，至少记录前置条件、固定帧事件、目标帧、预期状态摘要，以及直接恢复、反向历史浏览、正向历史浏览和分支后的断言结果。
3. 对创建、失效、回溯物化、工厂重建、关系解析和从中间帧分支设置确定性断言点；已销毁实体必须通过历史实体查询与重建结果一并验证。
4. 验证暂停回溯、不同回溯速度、正向历史浏览，以及 `IgnoreTimeRewind` 本体和生成物的继承语义。
5. 保留 F10 作为快速冒烟验证；新增独立的 Play Mode/Editor 回归执行完整矩阵，不把人工交互结果当作唯一证据。

验收：KC062 的测试矩阵覆盖主计划列出的全部对象类别、关系和状态转换；每项都有可追溯的固定帧断言；直接恢复、逐帧回放、分支、重建和豁免继承均通过自动化断言。

## 阶段 5：调试能力补齐

目标：满足主计划的只读调试定位能力。

1. 扩展 `TimeRewindDebuggerWindow`：支持历史中已销毁/未出生实体的稳定选择与完整负载查看，不只显示截断的十六进制预览。
2. 在 KC062 运行时面板补充实体选择、当前帧/速度/关键帧段显示、实体标记与轨迹显示，以及历史实体列表。
3. 保持调试 API 只读；禁止调试面板改写历史页、实体状态或业务字段。

验收：可区分“未写快照、生命周期错误、差分覆盖错误、关系未解析、实例未重建”，并能定位到实体和目标帧。

## 推荐执行顺序

`阶段 0 → 阶段 1 → 阶段 2 → 阶段 3 → 阶段 4 → 阶段 5`

阶段 0 先锁定删除范围、替代接入和回归保护；阶段 1 与阶段 2 再消除旧模型与资源壳组件。阶段 3 证明新模型的恢复等价性，阶段 4 在完整对象集合上回归，最后补齐用于定位后续问题的完整调试体验。
