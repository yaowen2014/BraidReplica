# Issue #114：CloudPlatformCannon 发射方向与炮口朝向同步——执行计划

关联 Issue：[#114 fix: CloudPlatformCannon 面向左时云平台仍向右发射](https://github.com/yaowen2014/BraidReplica/issues/114)

## 目标

使 `CloudPlatformCannon.prefab` 的云平台发射方向始终与炮口实际朝向一致：

1. `FacingDirection.Right` 时，炮口与云平台均向右。
2. `FacingDirection.Left` 时，炮口与云平台均向左。
3. 该规则与 `ProjectileCannon.prefab`、`EnemySpawnerCannon.prefab` 的既有行为保持一致。

## 问题现状与根因

`CannonFacingController` 通过镜像 `FacingRoot` 改变炮口视觉和 `Muzzle` 的世界朝向。`CannonFacingUtility.GetWorldRight(muzzleTransform)` 已可正确返回镜像后的方向；`CannonSpawner` 也直接使用该结果作为敌人发射方向。

但 `CloudPlatformCannonSpawner.GetSpawnDirection()` 当前优先读取并直接返回序列化字段 `defaultMoveDirection`：

1. `CloudPlatformCannon.prefab` 将该字段保存为 `(1, 0)`。
2. 因此云平台总是以世界向右的方向初始化，不会随 `FacingRoot` 的镜像变化。
3. 只有当该字段 X 分量接近零时，代码才会回退到 `CannonFacingUtility.GetWorldRight()`。
4. `OnValidate()` 又会把零方向自动重置为 `Vector2.right`，使上述回退分支在正常 Inspector 配置下不可达。

现有 `KC016` 和 `KC020` 构建器会在左向云炮实例上额外写入 `Vector2.left`，属于对当前缺陷的手动补偿。若仅改变方向计算而不清理这些写入，重新生成验证场景时可能出现双重翻转或留下无效配置。

## 设计决策

云平台大炮的发射方向由炮口决定，不提供与炮口朝向相反的独立覆盖项。

具体规则：每次生成云平台时，以 `CannonFacingUtility.GetWorldRight(muzzleTransform)` 的结果调用 `CloudPlatform.Initialize()`。这既支持运行时调用 `SetFacingDirection()` 后的下一发云平台正确转向，也沿用现有炮台的方向来源。

`defaultMoveDirection` 将被移除，而非改为“本地方向乘镜像”。后者仍允许配置出与炮口相反的发射轨迹，和本 Issue 的行为契约冲突。

## 实施步骤

### 1. 修正运行时方向来源

修改 `Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`：

1. 将 `GetSpawnDirection()` 改为直接返回 `CannonFacingUtility.GetWorldRight(muzzleTransform)`。
2. 保持 `SpawnPlatform()` 在创建实例后调用 `instance.Initialize(direction, speed)` 的现有职责分层；不改动 `CloudPlatform` 对移动、碰撞淡出和回溯状态的管理。
3. 确保方向在每次发射时重新读取，不能在 `Awake()` 或 `OnEnable()` 缓存，保证运行时调整 `FacingDirection` 会影响后续发射。

### 2. 移除冲突的序列化配置

继续修改 `CloudPlatformCannonSpawner.cs`：

1. 删除 `defaultMoveDirection` 序列化字段。
2. 删除 `OnValidate()` 中对该字段的零方向校验与规范化逻辑。
3. 保留 `defaultMoveSpeed`、发射周期、预热和引线逻辑，避免扩大改动范围。

更新 `Assets/Common/Prefabs/Devices/CloudPlatformCannon.prefab`，移除遗留的 `defaultMoveDirection` 序列化项；由 Unity 保存后的 Prefab 作为最终结果。

### 3. 更新资源构建器

移除下列构建器中对已删除字段的赋值，并同步简化仅用于传递方向的参数：

| 文件 | 调整 |
| --- | --- |
| `Assets/KnowledgeChecks/Checks/KC016_CloudPlatformCannon/Editor/KC016CloudPlatformCannonBuilder.cs` | 构建公共 Prefab 时不再写入方向；左右验证炮台仅设置 `FacingDirection`。 |
| `Assets/KnowledgeChecks/Checks/KC020_CannonFuseBurnEffect/Editor/KC020CannonFuseBurnEffectBuilder.cs` | 删除云炮配置函数的 `moveDirection` 参数及字段赋值；左向场景仅设置 `FacingDirection.Left`。 |
| `Assets/KnowledgeChecks/Checks/KC028_PlayerDeathWorldFreeze/Editor/KC028PlayerDeathWorldFreezeBuilder.cs` | 删除云炮配置函数的方向参数及字段赋值；保留现有右向配置。 |
| `Assets/KnowledgeChecks/Checks/KC031_IgnoreTimeRewindGeneratedObjectInheritance/Editor/KC031IgnoreTimeRewindGeneratedObjectInheritanceBuilder.cs` | 删除无效的方向字段赋值。 |

不修改 `CannonFacingController`、`CannonFacingUtility` 或 `CloudPlatform`，因为它们的职责与当前行为均正确。

### 4. 重新生成受影响资源

在 Unity 中运行相关的 Editor Builder，使生成资源与新序列化结构一致：

1. 重新生成 `CloudPlatformCannon.prefab` 及 `KC016_CloudPlatformCannon` 验证场景。
2. 重新生成 `KC020_CannonFuseBurnEffect` 与 `KC028_PlayerDeathWorldFreeze` 的验证场景。
3. 重新生成 `KC031_IgnoreTimeRewindGeneratedObjectInheritance` 验证场景。
4. 检查生成后的 YAML 中不再存在 `defaultMoveDirection`。

## 验证计划

### 自动与静态验证

1. 运行 Unity 编译或 Batch Mode，确认修改后的脚本与所有 Builder 均无编译错误。
2. 搜索项目中 `defaultMoveDirection` 的引用，确认生产代码、Prefab 与构建器均已清理。
3. 检查 `CloudPlatformCannon.prefab` 的 `Muzzle` 引用仍指向 `FacingRoot/Barrel/Muzzle`。

### Play Mode 验证

在 `KC016_CloudPlatformCannon` 场景中验证：

1. 右向云炮：云平台从右侧炮口方向生成并持续向右移动。
2. 左向云炮：云平台从左侧炮口方向生成并持续向左移动。
3. 在运行时分别切换两个炮台的 `FacingDirection`；下一次发射的云平台必须立即采用切换后的方向。
4. 云平台的生成展开、移动、单向承载、碰到 `SolidObstacle` 后的淡出/销毁保持原有行为。
5. 在云平台已生成后执行时间回溯与恢复，验证既有平台的时间线存在状态、位置和速度不回归；回到正向时间后，新发射的平台仍以当前炮口方向移动。

同时在 `KC020`、`KC028` 和 `KC031` 场景中进行冒烟验证，确保引线、世界暂停与 Ignore Time Rewind 继承能力不受影响。

## 受影响文件

| 文件 | 变更 |
| --- | --- |
| `Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs` | 发射方向改为炮口世界朝向，移除 `defaultMoveDirection`。 |
| `Assets/Common/Prefabs/Devices/CloudPlatformCannon.prefab` | 移除废弃的序列化方向字段。 |
| `Assets/KnowledgeChecks/Checks/KC016_CloudPlatformCannon/Editor/KC016CloudPlatformCannonBuilder.cs` | 移除旧方向配置并使左右案例只依赖 `FacingDirection`。 |
| `Assets/KnowledgeChecks/Checks/KC020_CannonFuseBurnEffect/Editor/KC020CannonFuseBurnEffectBuilder.cs` | 移除旧方向配置。 |
| `Assets/KnowledgeChecks/Checks/KC028_PlayerDeathWorldFreeze/Editor/KC028PlayerDeathWorldFreezeBuilder.cs` | 移除旧方向配置。 |
| `Assets/KnowledgeChecks/Checks/KC031_IgnoreTimeRewindGeneratedObjectInheritance/Editor/KC031IgnoreTimeRewindGeneratedObjectInheritanceBuilder.cs` | 移除旧方向配置。 |

## 验收标准

- [ ] `FacingDirection.Left` 时，云炮炮口朝左，后续生成的云平台也向左飞行。
- [ ] `FacingDirection.Right` 时，云炮炮口朝右，后续生成的云平台也向右飞行。
- [ ] 运行时切换 `FacingDirection` 后，无需额外修改云炮字段，下一发云平台即使用新方向。
- [ ] `ProjectileCannon` 与 `EnemySpawnerCannon` 的现有发射方向行为不受影响。
- [ ] `defaultMoveDirection` 不再存在于运行时代码、公共 Prefab 或关联 Builder 中。
- [ ] 云平台的移动、承载、障碍淡出、时间回溯、世界暂停及 Ignore Time Rewind 行为均无回归。
- [ ] Unity 编译与相关验证场景运行通过。

## 非目标

1. 不增加斜向、曲线或反向独立发射配置。
2. 不重构 `CannonFacingController`、`CannonFacingUtility` 或通用敌人炮台逻辑。
3. 不改变已生成云平台在发射后的方向；运行时改朝向只影响后续发射的平台。

## 实施与验证结果

- 已移除 `CloudPlatformCannonSpawner.defaultMoveDirection`，云平台在每次发射时直接读取 `CannonFacingUtility.GetWorldRight(muzzleTransform)`。
- 已更新 `CloudPlatformCannon.prefab` 及 KC016、KC020、KC028、KC031 的 Builder，清理废弃字段写入与仅为该字段存在的方向参数。
- 重建过程中发现这些关联 Builder 仍指向已重命名的旧资源路径；已同步为 `EnemySpawnerCannon.prefab` 和 `PatrolEnemy.prefab`，使四个 Builder 可以重新运行。
- 已在 Unity 中成功重建 KC016、KC020、KC028、KC031 的相关 Prefab 与验证场景。
- 已确认废弃字段不再存在于 Common 运行时代码、公共云炮 Prefab 或上述关联 Builder/验证资源中。
- 已在 `KC016_CloudPlatformCannon` 的 Play Mode 验证同一云炮的运行时切换：右向发射的平台速度为 `+3.00`，将 `FacingDirection` 切至左向后新发射的平台速度为 `-3.00`。
