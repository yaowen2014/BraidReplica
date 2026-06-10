# KC020 Cannon Fuse Burn Effect Execution Plan

## 目标

基于 GitHub issue `#10` 和 [KC017_CannonFuseBurnEffect.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/KC017_CannonFuseBurnEffect.md)，为项目内大炮补一套可复用的“发炮前引线燃烧视觉预警”能力。

本次实现目标不是只把一个特效 prefab 挂到某个炮台上，而是补齐以下四层能力：

1. 大炮统一的“发射预备 -> 发射 -> 重置”流程
2. 可复用的 Cannon 引线特效接入组件
3. `EnemySpawnCannon` 和 `CloudPlatformCannon` 的统一接入
4. 可同时验证两种 Cannon 行为的专用验证场景

## 当前代码现状

### 1. 已有可复用能力

当前项目已经具备以下基础：

1. 通用敌人发射炮台：`Assets/Common/Scripts/Devices/CannonSpawner.cs`
2. 通用云平台发射炮台：`Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`
3. 可复用的引线燃烧效果组件：`Assets/Common/Scripts/Effects/FuseBurnEffect.cs`
4. 可复用的引线效果 prefab：`Assets/Common/Prefabs/Effects/FuseBurnEffect.prefab`
5. 现有炮台 prefab：`Assets/Common/Prefabs/Devices/Cannon.prefab`
6. 现有云平台炮台 prefab：`Assets/Common/Prefabs/Devices/CloudPlatformCannon.prefab`
7. 至少一个云平台炮台 builder：`Assets/KnowledgeChecks/Checks/KC016_CloudPlatformCannon/Editor/KC016CloudPlatformCannonBuilder.cs`

### 2. 当前缺口

当前项目还缺少以下能力：

1. Cannon 层面的显式“发射预备状态”
2. Cannon 层面的统一引线挂点配置
3. Cannon 层面的统一引线特效生命周期管理
4. `FuseBurnEffect` 对“外部按时长驱动”的标准接入方式
5. 同时覆盖两种 Cannon 的统一验证场景

### 3. 当前实现约束

现有两个 Cannon 脚本都是“时间到点立即发射”，没有显式前摇阶段：

1. `CannonSpawner` 在 `Update()` 中累计 `spawnTimer`，到达 `spawnInterval` 后直接 `SpawnEnemy()`
2. `CloudPlatformCannonSpawner` 在 `Update()` 中累计 `spawnTimer`，到达 `spawnInterval` 后直接 `SpawnPlatform()`
3. 当前代码里没有“进入预备态”的事件、字段或状态机

这意味着本次实现不能只做特效挂接，否则无法保证：

1. 引线燃烧开始时刻 = 发射倒计时开始
2. 引线燃烧时长 = 发炮前摇时长
3. 引线烧完瞬间 = 实际发射时刻

### 4. 当前效果组件约束

`FuseBurnEffect` 已具备以下运行时能力：

1. `StartBurn()`
2. `ResetBurn()`
3. `SetProgress(float value)`
4. `onBurnComplete`

但当前仍有两个接入缺口：

1. `burnDuration` 目前是序列化字段，没有明确的运行时 setter
2. Cannon 侧还没有一个统一桥接层，负责在预备态开始、取消、完成时驱动效果

因此本次实现建议优先复用 `FuseBurnEffect`，只补最小接入能力，不重做特效本体。

## 实现范围

### 本次包含

1. 为 Common Cannon 补统一预备态
2. 为 Common Cannon 补统一引线效果接入层
3. 支持每个 Cannon prefab 配置引线挂点
4. 支持每个 Cannon 独立配置前摇时长
5. 支持 `FuseBurnEffect.prefab` 复用到不同 Cannon
6. 支持 Cannon 禁用、销毁、重置、回溯时同步重置引线状态
7. 新建同时覆盖两种 Cannon 的验证场景

### 本次不包含

1. 新的引线燃烧音效
2. 新的引线特效资源制作
3. 炮口闪光、爆炸烟雾、震屏等额外反馈
4. 复杂炮台动画状态机
5. 不同 Cannon 使用不同特效资源的分支体系

## 命名与目录规划

### 1. Check 编号

当前执行计划已到 `KC019_CollectibleSystem_ExecutionPlan`，本次建议使用：

1. `KC020_CannonFuseBurnEffect`

### 2. 新增脚本

建议新增：

1. `Assets/Common/Scripts/Devices/CannonFuseController.cs`
2. `Assets/Common/Scripts/Devices/CannonShotCycle.cs`

说明：

1. `CannonFuseController` 负责持有 `FuseBurnEffect`、引线挂点、运行时实例和重置逻辑
2. `CannonShotCycle` 负责表达“冷却 / 预备 / 发射”的统一时间流程

如果实现过程中发现 `CannonShotCycle` 对现有两个 Cannon 过重，也可以退而求其次：

1. 保留两个 Spawner 各自的主体逻辑
2. 只抽一个更薄的 `CannonFuseController`
3. 在两个 Spawner 中引入一致的预备态字段和流程

### 3. 修改脚本

需要改动：

1. `Assets/Common/Scripts/Devices/CannonSpawner.cs`
2. `Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`
3. `Assets/Common/Scripts/Effects/FuseBurnEffect.cs`

### 4. 可能需要调整的 Prefab

需要检查并调整：

1. `Assets/Common/Prefabs/Devices/Cannon.prefab`
2. `Assets/Common/Prefabs/Devices/CloudPlatformCannon.prefab`

建议新增或挂接：

1. 引线挂点 `FuseAnchor`
2. `CannonFuseController`
3. 对 `FuseBurnEffect.prefab` 的引用

### 5. 新增验证目录

建议新增：

1. `Assets/KnowledgeChecks/Checks/KC020_CannonFuseBurnEffect/`

至少包含：

1. `Scenes/KC020_CannonFuseBurnEffect.unity`
2. `Editor/KC020CannonFuseBurnEffectBuilder.cs`

## 设计选择

### 1. 统一“发射周期”模型

本次建议把 Cannon 的时间轴拆成三段：

1. 冷却阶段
2. 发射预备阶段
3. 发射执行阶段

其中：

1. 冷却阶段用于等待下一次进入预备
2. 预备阶段对应引线燃烧
3. 预备结束瞬间立即执行发射

这样才能严格满足 PRD 对时序同步的要求。

### 2. 前摇时间与循环周期分离

当前 `spawnInterval` 语义更接近“发射周期”。

本次建议将 Cannon 配置拆成：

1. `shotInterval` 或保留 `spawnInterval` 作为整轮发射周期
2. `windupDuration` 作为发射前摇时长

约束：

1. `windupDuration` 必须大于等于 0
2. `shotInterval` 必须大于等于 `windupDuration`
3. 若 `shotInterval < windupDuration`，应在 `OnValidate()` 中钳制或报错

这样可以避免把“引线时长”和“整体节奏”混成一个参数。

### 3. 特效接入方式

本次不建议直接把 `FuseBurnEffect` 逻辑硬写进两个 Spawner。

建议增加一层 `CannonFuseController`，职责如下：

1. 负责在运行时定位或实例化引线特效
2. 负责将特效对齐到 `FuseAnchor`
3. 负责设置本轮燃烧时长
4. 负责开始燃烧、强制重置、隐藏
5. 负责在 Cannon 被禁用、销毁、回溯时清理状态

这样做的原因是：

1. 两种 Cannon 可以共享接线逻辑
2. 后续新增 Cannon 类型时接入成本更低
3. `FuseBurnEffect` 本体保持纯视觉组件职责

### 4. `FuseBurnEffect` 的时长适配方式

本次建议优先给 `FuseBurnEffect` 补一个最小运行时接口，而不是让外部通过反射或直接改序列化值：

建议新增：

1. `SetBurnDuration(float duration)` 或等价 API

要求：

1. 接口只修改本轮播放时长，不改变效果组件其他视觉参数
2. 对非法值进行钳制
3. `StartBurn()` 前后都能安全调用

### 5. 验证场景策略

本次不建议只依赖 `KC004_CannonSpawnEnemy` 和 `KC016_CloudPlatformCannon` 做分散验证。

建议新增独立 `KC020` 验证场景，同时摆放：

1. 一个敌人炮台
2. 一个云平台炮台
3. 两个不同前摇时长配置
4. 一组便于观察引线挂点和发射时机的固定地形

原因：

1. 验收标准要求两种 Cannon 都通过
2. 同场景观察更容易比较时序是否一致
3. 后续回归测试成本更低

## 详细执行步骤

### 1. 先抽象 Cannon 的发射周期

先不要急着挂引线特效，先把时间流程拉直。

建议把当前 Cannon 的“到点立即发射”改为：

1. 累计冷却计时
2. 到达“进入预备”的时机时切到预备态
3. 记录本轮预备剩余时间
4. 预备计时结束后立即执行发射
5. 发射完成后进入下一轮冷却

需要至少暴露或维护：

1. `IsPreparingToFire`
2. `CurrentWindupDuration`
3. `CurrentWindupElapsed`
4. `shotInterval`
5. `windupDuration`

目标：

1. 让引线效果有可靠的开始时机
2. 让发射时刻不再由单一 `spawnTimer` 直接决定

### 2. 给 `FuseBurnEffect` 补运行时时长接口

在现有 `FuseBurnEffect` 基础上补最小必要能力。

建议内容：

1. 新增 `SetBurnDuration(float duration)`
2. 保持 `StartBurn()`、`ResetBurn()`、`SetProgress(float value)` 现有语义不变
3. 如果已经处于播放态，再次设置时长时应明确定义行为
4. 优先保证“开始前设置时长”这条主路径稳定

约束：

1. 不重构整个 `FuseBurnEffect`
2. 不把业务侧 Cannon 概念写进效果组件

### 3. 实现 Cannon 特效桥接层

新增 `CannonFuseController`。

职责：

1. 引用 `FuseBurnEffect` prefab 或场景内实例
2. 引用 `FuseAnchor`
3. 在 `Awake` / `OnEnable` 时建立运行时实例
4. 提供 `Play(float duration)`
5. 提供 `ResetFuse()`
6. 提供 `SyncTransform()`，确保挂点、缩放、朝向正确

需要处理的边界：

1. Cannon 未配置挂点时输出清晰 warning
2. Cannon 未配置 `FuseBurnEffect` 时静默跳过或输出 warning
3. Cannon 被禁用时停止播放并重置
4. Cannon 被销毁时安全清理运行时实例

### 4. 接入 `CannonSpawner`

在敌人炮台里引入统一预备态。

建议行为：

1. 冷却结束后先进入预备态
2. 进入预备态时调用 `fuseController.Play(windupDuration)`
3. 预备完成瞬间执行 `SpawnEnemy()`
4. 发射后调用 `fuseController.ResetFuse()`

同时需要保证：

1. 回溯时不要错误推进预备计时
2. 回溯结束后引线状态与当前 Cannon 时间状态一致
3. 已有敌人生成数量回溯逻辑不被破坏

### 5. 接入 `CloudPlatformCannonSpawner`

云平台炮台与敌人炮台采用同样的时序口径。

建议行为：

1. 冷却结束后进入预备态
2. 进入预备态时调用 `fuseController.Play(windupDuration)`
3. 预备完成瞬间执行 `SpawnPlatform()`
4. 发射后调用 `fuseController.ResetFuse()`

同时需要保证：

1. 云平台生成回溯逻辑继续有效
2. `spawnedPlatforms` 的回溯计数不受预备态重构影响
3. 左右朝向翻转后引线仍能正确对齐

### 6. 调整 Common Prefab

需要让 Common 炮台 prefab 具备统一挂点。

建议在两个 prefab 上：

1. 新增 `FuseAnchor`
2. 将其放在炮身引线视觉合理位置
3. 挂上 `CannonFuseController`
4. 配置 `FuseBurnEffect.prefab`

约束：

1. `CloudPlatformCannon.prefab` 应与 `Cannon.prefab` 尽量保持一致的层级口径
2. 左右翻转时不要让引线出现镜像错位

### 7. 设计回溯兼容口径

这是本次最容易漏掉的部分。

至少需要明确以下规则：

1. 回溯开始时，进行中的引线燃烧应停止“按正常时间推进”
2. Cannon 时间状态回退到未预备时，引线应回到未燃烧态
3. Cannon 时间状态回退到预备中时，引线应回到对应进度
4. 回溯前进到已发射后但尚未开始下一轮预备时，引线应保持重置态

建议实现方式：

1. 把预备态相关信息写入 Cannon 自身 rewind snapshot
2. 在 `ApplySnapshot()` 后用 `fuseController` 同步视觉状态
3. 不让 `FuseBurnEffect` 自己单独接入回溯系统，避免双重时间源

### 8. 新建 KC020 验证场景

建议 builder 自动生成以下内容：

1. `TimeRewindManager`
2. 玩家
3. 一门 `EnemySpawnCannon`
4. 一门 `CloudPlatformCannon`
5. 不同 `windupDuration` 配置
6. 便于观察发射时机的固定参考地形

建议场景至少验证：

1. 两种 Cannon 都会在预备态点燃引线
2. 两种 Cannon 都会在引线烧完瞬间发射
3. 两种 Cannon 在不同前摇时长下都能正常适配
4. 回溯中引线进度与 Cannon 状态一致

### 9. 做一轮回归验证

除了 `KC020`，还应至少回归：

1. `KC016_CloudPlatformCannon`
2. `KC004_CannonSpawnEnemy`

目的：

1. 确认原有发射功能没被预备态重构打坏
2. 确认 prefab 调整不会让旧场景失效

## 实现顺序建议

建议按以下顺序执行：

1. 先改 `FuseBurnEffect` 运行时接口
2. 再实现 `CannonFuseController`
3. 再重构 `CannonSpawner`
4. 再重构 `CloudPlatformCannonSpawner`
5. 再改 prefab
6. 最后补 `KC020` 验证场景和 builder

原因：

1. 先把效果接口稳定下来
2. 再把 Cannon 侧接线收敛成统一方式
3. Prefab 和验证场景应放在逻辑稳定后处理，避免反复返工

## 风险点

1. 现有 `spawnInterval` 语义改变后，旧场景节奏可能被意外改掉
2. 若未把“冷却时间”和“前摇时间”明确拆分，最终容易出现发射节奏漂移
3. 左右翻转炮台可能导致引线挂点朝向异常
4. 回溯如果只回退发射结果、不回退预备进度，会出现视觉和逻辑不同步
5. 若 `FuseBurnEffect` 仍由自己推进时间，而 Cannon 侧又尝试强同步进度，容易出现双重驱动冲突

## 完成判定

完成本计划后，应满足：

1. `EnemySpawnCannon` 支持发炮前引线燃烧预警
2. `CloudPlatformCannon` 支持发炮前引线燃烧预警
3. 引线燃烧开始、推进、结束与 Cannon 发射时机严格同步
4. 每个 Cannon prefab 可独立配置挂点和前摇时长
5. `FuseBurnEffect.prefab` 可被两种 Cannon 复用
6. Cannon 被禁用、销毁、回溯、重置时，引线状态正确重置
7. `KC020_CannonFuseBurnEffect` 验证场景可稳定复现并验收
