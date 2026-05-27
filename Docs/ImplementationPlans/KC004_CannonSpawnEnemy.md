# KC004 Cannon Spawn Enemy Implementation Plan

## 目标

基于 `Docs/PRD/KC004_CannonSpawnEnemy.md` 实现一个可复用的大炮 Prefab，并让它按规则生成标准 `Enemy`。

## 执行步骤

### 1. 搭 Common 能力边界

优先把大炮做进 `Assets/Common`，因为 PRD 已明确它是可复用能力。

建议新增：

1. `Assets/Common/Prefabs/Devices/Cannon.prefab`
2. `Assets/Common/Scripts/Devices/CannonSpawner.cs`

`KC004` 场景只负责验证，不承载大炮能力本体。

### 2. 实现 Cannon Prefab 结构

建立一个 `Cannon` Prefab，至少包含以下层级：

1. `Base`
2. `Barrel`
3. `Muzzle`

要求：

1. `Muzzle` 固定挂在 `Barrel` 出口位置
2. `Muzzle` 作为唯一生成点
3. 炮口朝向优先使用 `Muzzle.right` 或明确的本地方向定义，不依赖魔法值推断

### 3. 实现大炮生成逻辑

`CannonSpawner` 负责：

1. 按可配置时间间隔生成敌人
2. 引用标准 `Enemy.prefab`
3. 从 `Muzzle` 位置生成敌人
4. 在生成瞬间设置敌人初始朝向
5. 给敌人一个沿炮口方向的初速度

Inspector 至少暴露：

1. `enemyPrefab`
2. `spawnInterval`
3. `initialSpeed`，默认值为 `5`
4. `muzzleTransform`

### 4. 给标准 Enemy 补“空中不自驱，落地后再移动”规则

这一步修改标准敌人逻辑，而不是只改 `KC004`。

目标文件：

1. `Assets/Common/Scripts/Characters/EnemyPatrol.cs`

调整内容：

1. 增加敌人朝向概念，至少支持左和右
2. 支持外部在生成时设置初始朝向
3. 敌人在空中阶段不主动写入自己的横向巡逻速度
4. 敌人检测到接地后，才按当前朝向开始恒定移动

这样炮台生成的敌人和场景直接放置的敌人都能复用同一套标准行为。

### 5. 新建 KC004 验证场景

创建：

1. `Assets/KnowledgeChecks/Checks/KC004_CannonSpawnEnemy/Scenes/KC004_CannonSpawnEnemy.unity`

场景中放置：

1. `Main Camera`
2. 地板
3. 一个或多个 `Cannon` prefab instance
4. 必要的观察空间

验证建议：

1. 至少覆盖炮口朝左和朝右两种情况
2. 如有必要，可在同一场景中放两个炮台实例，分别验证左右朝向

### 6. 做针对 PRD 的行为验证

重点核验：

1. 大炮按配置间隔生成敌人
2. 敌人从 `Muzzle` 位置生成
3. 敌人初始朝向和炮口一致
4. 敌人初速度方向和炮口一致，默认值为 `5`
5. 敌人在空中阶段不自行横移
6. 敌人落地后才开始按朝向恒定移动
7. `Cannon` prefab 层级里明确存在 `Base / Barrel / Muzzle`

## 边界说明

1. 不单独创建 `KC004Enemy`，直接扩展标准 `Enemy`
2. 不实现开火动画、粒子、音效
3. 不实现复杂的多方向旋转瞄准，先支持稳定的左右朝向
4. 如果 `EnemyPatrol` 现有逻辑不适合直接扩展，优先最小改造，不重写整套敌人系统
