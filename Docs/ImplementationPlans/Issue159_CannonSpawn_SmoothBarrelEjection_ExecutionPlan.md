# Issue #159：敌人/炮弹炮台的炮管内平滑推出——执行计划

关联 Issue：[炮台发射物应从炮台内部平滑移出](https://github.com/yaowen2014/BraidReplica/issues/159)

## 目标与范围

让下列两种炮台生成的对象从炮管内部连续地推出，再进入各自现有的正常行为：

| 炮台 | Spawner | 生成对象 |
| --- | --- | --- |
| 敌人炮台 | `CannonSpawner` | `EnemyPatrol` |
| 炮弹炮台 | `ProjectileCannonSpawner` | `CannonProjectile` |

本需求只影响上述两个 Spawner 的运行时生成路径。直接放入场景的敌人和炮弹不会调用炮台专用的启动入口，必须维持当前的出现、移动、碰撞和回溯行为。

`CloudPlatformCannon` 不在本 Issue 范围内。云平台当前通过 `generationDurationSeconds` 从 `initialVisibleLength` 展开至 `fullVisibleLength`，这是其自身的生成表现，不是需要修正的“炮口瞬间出现”问题；本次不会修改云平台、云炮台或它们的 Prefab。

## 现状与根因

两个目标 Spawner 目前都在 `muzzleTransform.position` 实例化对象，随后立即启动对象的正常运动：

1. `CannonSpawner` 立即调用 `EnemyPatrol.Launch()`。
2. `ProjectileCannonSpawner` 立即调用 `CannonProjectile.Initialize()`。

因此对象的第一帧就位于炮口，且已带有常规移动/物理状态，视觉上是“突然出现在炮口”，没有炮管内向外移动的连续过程。

仅把实例化坐标改到炮口内侧并不足够：炮弹会开始飞行、敌人会进入抛射/巡逻流程，还可能在炮管内发生碰撞；此外，炮管 `Barrel` 的前景 Sprite 当前排序在普通生成物之前/之后并不统一，单纯位移可能让物体显示在炮管贴图的上层，看起来仍不像在炮管内部。

## 方案概览

为两类生成物增加一个仅由炮台调用的“炮管推出阶段”（Barrel Ejection Phase）。每个对象都维护自己的阶段状态并接入自己的回溯快照；位置计算、曲线和渲染排序规则则由共享的小型工具统一，避免两套实现的观感漂移。

状态流转如下：

```text
Spawner 到达发射时刻
        │
        ▼
在炮口内侧实例化，并进入 Ejecting
        │  固定步内按曲线从 P0 推至 P1
        ▼
到达炮口，退出 Ejecting
        │  恢复各对象原本的 Initialize / Launch 行为
        ▼
Flying / EnemyActive
```

### 推出位置与时间曲线

每次发射时读取炮口的实际世界朝向，保证左右翻转炮台使用同一规则：

```text
d  = Normalize(CannonFacingUtility.GetWorldRight(muzzleTransform))
P0 = muzzleTransform.position - d × ejectionDistance  // 炮管内起点
P1 = muzzleTransform.position                         // 炮口终点
t  = Clamp01(ejectionElapsed / ejectionDuration)
P  = Lerp(P0, P1, EjectionCurve(t))
```

`EjectionCurve` 采用端点连续的三次 Hermite 插值：起点速度为 0，终点切线匹配对象离开炮口后的常规速度。这样物体从静止开始被推出，在炮口处不会发生位置跳变或突然减速；随后直接衔接原有的炮弹匀速飞行或敌人发射初速度。曲线的终点切线会按 `normalSpeed × ejectionDuration / ejectionDistance` 限制在单调区间内，防止中途倒退或越过炮口。

初始建议值将在 Play Mode 中按实际美术尺寸校准，而不是写死为全类型相同数值：

| 类型 | 建议推出距离 | 建议时长 | 目的 |
| --- | ---: | ---: | --- |
| 炮弹 | 约 `0.40–0.45` 世界单位 | 约 `0.12–0.16 s` | 在 8 的飞行速度下仍能看到推出过程。 |
| 敌人 | 约 `0.40–0.50` 世界单位 | 约 `0.16–0.20 s` | 使敌人的初始抛射速度自然承接。 |

数值暴露在三个 Spawner 的 Inspector 中，允许个别 Prefab 覆盖；距离或时长为零时退化为当前的“直接出现在炮口并立即运动”行为，方便保留特殊关卡的选择权。

### “从炮管内部”而非“炮口前滑动”的视觉保证

1. 起点 `P0` 位于炮口反方向的炮管内，而非炮口外侧。
2. 推出期间，生成物的所有可见 `SpriteRenderer` 临时放在炮管前景 Sprite 的后方；到达 `P1` 后恢复其原有的 Sorting Layer、Order 和相对层级。现有 `CannonBase/Barrel` 的排序为实现该遮挡的基准。
3. 若一个生成物含多个 SpriteRenderer（如炮弹火焰），将通过一个临时 `SortingGroup` 或保存后的相对排序偏移整体下移，避免只遮住主体、粒子/火焰却浮在炮管外的错误。
4. 若实际炮管美术没有可用于遮挡的前景部分，会在 `CannonBase.prefab` 增加只承担前景遮挡的 Barrel Front Sprite；不会通过透明度渐现伪造效果。

因此观感是“物体被炮管遮住，随后沿发射方向连续露出”，而不是物体完整可见地从炮口外侧平移。

## 运行时行为约束

### 推出期间的共同行为

在 `Ejecting` 阶段：

1. 对象可见，但刚体不参与模拟。
2. 对象自身 Collider、伤害和障碍检测均不生效。
3. 与炮台本体的忽略碰撞规则继续保留；即使炮台带有 Collider，也不会阻挡推出过程。
4. 发射音效、引线和炮口烟雾仍在 Spawner 进入 `Ejecting` 的发射时刻触发，不改变现有发射周期。
5. 时间暂停或倒带时，推出计时不向前推进。

在到达 `P1` 的同一固定步内，先设置最终位置，再恢复该对象的常规运行状态，避免一帧内既在炮管内又能造成命中或敌人巡逻。

### `CannonProjectile`

新增炮台专用初始化入口，例如 `BeginCannonLaunch(owner, muzzle, direction, speed, settings)`：

1. `CannonProjectile` 在 `Ejecting` 中按上述曲线写入 Rigidbody/Transform 位置，保持旋转朝向 `direction`。
2. `bodyCollider.enabled = false`，刚体不模拟，且不执行伤害、障碍和炮弹互撞判定。
3. 到达炮口后，调用现有等价的飞行初始化：恢复 Collider、刚体模拟和 `CurrentVelocity`。
4. 普通 `Initialize()` 不修改，供直接放置于场景的炮弹继续使用。

### `EnemyPatrol`

新增炮台专用初始化入口，例如 `BeginCannonLaunch(direction, initialSpeed, settings)`：

1. `Ejecting` 期间显示敌人、保持面向炮口方向，但禁用 `Rigidbody2D`、Collider、巡逻速度写入、落地检测和死亡/受击交互。
2. 到达炮口后才执行现有 `Launch(direction, initialSpeed)`，因此重力、初速度、落地和巡逻均从炮口开始，而不是在炮管内部提前运行。
3. 直接摆放的敌人仍走 `Awake`/正常巡逻路径，不会进入该状态。

## 回溯与时间控制设计

两个对象都需要将 `IsEjecting`、`EjectionElapsed`、发射方向、炮口终点、起点/距离，以及推出阶段的物理和视觉排序恢复信息写入自身快照。

1. `CannonProjectile` 已保存位置、旋转和模拟状态；在其现有快照中补充推出状态即可在倒带时精确还原轨迹。
2. `EnemyPatrol` 的位置已由 Prefab 上的 `RewindableRigidbody2D` 负责恢复；`EnemyPatrol` 自身快照需补充推出状态，用于正确恢复 Collider、巡逻门控、模拟状态和视觉排序。
3. 两个 Spawner 现有的“生成数量”快照不改变：对象一创建即属于当前时间线的已生成对象；对象自身决定它正处于 `Ejecting` 还是已离开炮口。
4. 倒带到生成前时，Spawner 的既有存在性同步应隐藏该对象；正放跨过发射时刻后，对象必须从 `P0` 重新连续推出，而不能直接跳至 `P1`。
5. 忽略时间回溯的继承逻辑仍在 Spawner 实例化后立即调用。若炮台被设置为忽略回溯，其推出过程也随该对象按既有规则持续向前，不受普通时间线恢复影响。

## 实施步骤

### 1. 新增共享的推出数据与工具

新增 `Assets/Common/Scripts/Devices/CannonEjectionUtility.cs`（文件名以实际代码组织为准）：

1. 定义可序列化的 `CannonEjectionSettings`：`distance`、`duration`、曲线/切线参数。
2. 统一计算起点、终点、固定步进度和 Hermite 插值位置。
3. 提供保存/恢复多个 `SpriteRenderer` 原始排序状态的辅助逻辑。
4. 不承担对象生命周期或回溯注册；对象自身继续是唯一的行为和快照所有者。

### 2. 为两类对象接入阶段状态

修改下列文件：

| 文件 | 修改 |
| --- | --- |
| `Assets/Common/Scripts/Projectiles/CannonProjectile.cs` | 实现炮台专用初始化、推出阶段移动、碰撞门控、视觉排序恢复及快照字段。 |
| `Assets/Common/Scripts/Characters/EnemyPatrol.cs` | 实现炮台专用初始化、巡逻/物理门控、视觉排序恢复及快照字段。 |

不会改动直接放置对象所使用的常规初始化契约。

### 3. 在两种 Spawner 中调用专用入口

修改：

1. `Assets/Common/Scripts/Devices/CannonSpawner.cs`
2. `Assets/Common/Scripts/Devices/ProjectileCannonSpawner.cs`

每个 Spawner 增加序列化的推出配置；每次发射重新从 `muzzleTransform` 取得世界方向并调用对象的 `BeginCannonLaunch`。保留现有发射计时、最大敌人数、引线、音效、冒烟与 Ignore Time Rewind 继承顺序。

### 4. 配置 Prefab 与必要的美术层级

更新：

1. `Assets/Common/Prefabs/Devices/CannonBase.prefab`：提供炮管前景排序基准；如现有 Barrel 无法遮挡，补最小化的 Barrel Front 节点。
2. `Assets/Common/Prefabs/Devices/EnemySpawnerCannon.prefab`：写入敌人推出默认值或确认继承 `CannonBase` 的值。
3. `Assets/Common/Prefabs/Devices/ProjectileCannon.prefab`：写入炮弹推出默认值。

不会在 `PatrolEnemy.prefab` 或 `CannonProjectile.prefab` 上默认启用推出状态；这些 Prefab 仍可作为普通场景物体直接使用。

### 5. 验证与校准

先在现有验证资源中校准，而非直接批量改主关卡：

1. `KC031_IgnoreTimeRewindGeneratedObjectInheritance`：验证敌人炮台与炮弹炮台的正向、倒带、前进、暂停和 Ignore Time Rewind 继承；云炮台仅作无回归观察，不改动其逻辑。
2. 现有含 `ProjectileCannon` 与 `EnemySpawnerCannon` 的 World2/World3 关卡：检查真实美术遮挡、连续发射与节奏。
3. 如现有场景无法同时直观覆盖两类对象，将新增一个最小的 Issue #159 Knowledge Check；只有在确有覆盖缺口时才新增资源。

## 验收标准

- [ ] 两种目标炮台在左右朝向时，生成物都从炮口内侧沿实际炮口朝向连续推出。
- [ ] 生成物在炮管内被炮管前景正确遮挡，不会完整地漂浮在炮管贴图上方。
- [ ] 推出期间，炮弹不会伤害或碰撞；敌人不会巡逻或落地。
- [ ] 离开炮口后，两类对象分别无跳帧地衔接既有飞行和敌人发射行为。
- [ ] 发射周期、引线、音效、冒烟、朝向、敌人数量限制和 Ignore Time Rewind 继承不回归。
- [ ] 倒带/前进跨越发射时刻时，推出位置、可见性、碰撞和后续行为可重复且连续。
- [ ] 直接摆放的炮弹和敌人不出现推出动画或额外延迟。
- [ ] `CloudPlatformCannon`、`CloudPlatform` 与相关 Prefab 没有代码或资源改动，既有云平台展开逻辑保持不变。
- [ ] Unity 编译与上述 Play Mode 验证通过。

## 非目标

1. 不改变炮台发射频率、发射音效、引线燃烧节奏或炮口烟雾表现。
2. 不改变两类对象在离开炮口后的运动规则、伤害规则或生命周期规则。
3. 不修改 `CloudPlatformCannon` 或 `CloudPlatform`，也不改变云平台的宽度展开逻辑。
4. 不将两个 Spawner 重构为单一泛型炮台基类。
5. 不用透明度渐现替代真实的空间推出与炮管遮挡。

## 实施结果

已实现并配置：

1. 新增 `CannonEjectionSettings`、Hermite 推出位置计算及临时 Sprite 排序状态工具。
2. `CannonSpawner` 与 `ProjectileCannonSpawner` 均从炮口内侧生成对象，并调用各自的炮台专用初始化入口。
3. `EnemyPatrol` 与 `CannonProjectile` 在推出阶段同步移动 Transform 和 `Rigidbody2D`，禁用物理/碰撞；抵达 `Muzzle` 后恢复原有的 `Launch` 或飞行速度。
4. 推出阶段和炮管前景遮挡状态已记录在对象快照中；直接摆放对象仍使用原有初始化入口。
5. `CannonBase.prefab` 的敌人推出默认值为距离 `0.46`、时长 `0.18 s`、视觉清除距离 `0.14`；`ProjectileCannon.prefab` 对应为 `0.42`、`0.14 s`、`0.12`。

已在 `KC031_IgnoreTimeRewindGeneratedObjectInheritance` 的运行实例中验证：

1. 炮弹从 `(0.99, -2.83)` 平滑推进至炮口 `(1.41, -2.83)`；结算后 Collider 与刚体恢复，飞行速度为该场景配置的 `7`。
2. 敌人从 `(0.95, 3.97)` 平滑推进至炮口 `(1.41, 3.97)`；结算后 Collider 与刚体恢复，初始速度为该场景配置的 `4`。
3. 推出阶段敌人的最大 Sorting Order 为 `0`，低于炮管 Sprite 的 `1`，确认对象位于炮管前景后方。
4. Unity 已完成脚本导入与编译；`CloudPlatformCannon` 与 `CloudPlatform` 未被修改。
