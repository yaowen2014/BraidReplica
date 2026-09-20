# Cannon Projectile Execution Plan

## 目标

基于当前“可发射炮弹的大炮机关”需求 Brief 与对应 GitHub Issue 草案，为项目新增一套可复用的“大炮发射炮弹危险机关”。

本次实现目标不是只做一个场景专用炮台，而是补齐以下三层能力：

1. 可周期性发射炮弹的大炮
2. 作为独立实体存在并可参与时间回溯的炮弹
3. 用于专项验收的 `KnowledgeChecks` 独立验证场景

同时，本次必须覆盖以下关键行为：

1. 炮弹命中敌人后继续飞行
2. 炮弹命中玩家后继续飞行
3. 炮弹命中 `SolidObstacle` 后立即消失
4. 炮弹与炮弹相撞后双方同时消失
5. 新增能力不破坏现有时间回溯链路

## 当前代码现状

### 1. 已有可复用能力

当前项目已经具备以下基础：

1. 敌人大炮生成逻辑：`Assets/Common/Scripts/Devices/CannonSpawner.cs`
2. 云平台大炮生成逻辑：`Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`
3. 大炮发炮前引线控制：`Assets/Common/Scripts/Devices/CannonFuseController.cs`
4. 标准玩家控制与死亡入口：`Assets/Common/Scripts/Characters/PlayerController.cs`
5. 标准敌人控制与死亡入口：`Assets/Common/Scripts/Characters/EnemyPatrol.cs`
6. 时间回溯系统：`Assets/Common/Scripts/Rewind/TimeRewindManager.cs`
7. 实体障碍标记：`Assets/Common/Scripts/Environment/SolidObstacleMarker.cs`
8. 通用大炮 Prefab：`Assets/Common/Prefabs/Devices/Cannon.prefab`

### 2. 当前缺口

当前项目还缺少以下能力：

1. 独立的炮弹实体与 Prefab
2. 炮弹的稳定直线飞行逻辑
3. 炮弹对玩家、敌人、实体障碍物、其他炮弹的差异化碰撞规则
4. 炮弹生成后忽略自身大炮碰撞的能力
5. 与炮弹生成节奏绑定的回溯恢复逻辑
6. 针对该功能的独立 `KnowledgeChecks` 验证场景

### 3. 当前实现约束

当前系统有几个必须遵守的边界：

1. `PlayerController.Die()` 和 `EnemyPatrol.Die()` 已经是现成死亡入口，本次不应重造一套伤害系统。
2. 现有 `CannonSpawner` 和 `CloudPlatformCannonSpawner` 都是“具体生成器”，尚未抽出统一泛型炮台基类。
3. `TimeRewindManager` 依赖 `IRewindable` 对象自己维护快照，本次炮台和炮弹都需要按这个口径接入。
4. `SolidObstacle` 的识别口径已经由 `SolidObstacleMarker` 提供，本次应复用它，不新增第二套障碍识别语义。
5. 炮弹需要“穿透角色、阻挡实体”，这类规则不适合直接依赖默认物理碰撞结果，必须由脚本明确控制。

## 实现范围

### 本次包含

1. 新增炮弹大炮 Common 能力
2. 新增炮弹 Common 能力
3. 大炮定时发射、初始延迟、循环开关
4. 炮弹直线飞行
5. 炮弹命中玩家、敌人、`SolidObstacle`、其他炮弹的差异化处理
6. 大炮与炮弹的时间回溯兼容
7. 新建 `KnowledgeChecks` 独立验证场景
8. 如有必要，补少量调试可视化或验证辅助对象

### 本次不包含

1. 抛物线弹道
2. 追踪、自动瞄准、旋转索敌
3. 爆炸范围伤害
4. 炮弹反弹、折射、受风力影响
5. 全新玩家死亡演出或敌人死亡演出系统
6. 对现有所有大炮脚本做统一抽象重构

## 文件规划

### 1. 新增脚本

建议新增：

1. `Assets/Common/Scripts/Devices/ProjectileCannonSpawner.cs`
2. `Assets/Common/Scripts/Projectiles/CannonProjectile.cs`

说明：

1. `ProjectileCannonSpawner` 只负责发射节奏、生成位置、初始参数下发和回溯恢复。
2. `CannonProjectile` 负责飞行、碰撞规则、生命周期与回溯恢复。

### 2. 可能修改脚本

按当前代码现状，优先不改玩家和敌人的主逻辑；如实现过程中发现接口缺口，再最小改动：

1. `Assets/Common/Scripts/Devices/CannonFuseController.cs`
2. `Assets/Common/Scripts/Characters/EnemyPatrol.cs`
3. `Assets/Common/Scripts/Characters/PlayerController.cs`

约束：

1. 只有在现有公开接口不足时才改这些脚本。
2. 不为炮弹需求重写 `PlayerController` 或 `EnemyPatrol` 主流程。

### 3. 新增 Prefab

建议新增：

1. `Assets/Common/Prefabs/Devices/ProjectileCannon.prefab`
2. `Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab`

### 4. 新增验证目录

建议新增：

1. `Assets/KnowledgeChecks/Checks/KC029_CannonProjectileHazard/`

至少包含：

1. `Scenes/KC029_CannonProjectileHazard.unity`
2. `Editor/KC029CannonProjectileHazardBuilder.cs`

说明：

1. `KC029` 编号按当前仓库最高 `KC028` 顺延。
2. 若落地时已有新的 `KC029` 占用，再整体顺延编号，但“独立 `KnowledgeChecks` 场景”这件事不变。

## 详细执行步骤

### 1. 先实现独立炮弹实体

先做 `CannonProjectile`，不要先从场景拼装开始。

目标：

1. 炮弹被发射后稳定沿单一方向飞行
2. 炮弹默认只做直线匀速运动
3. 炮弹可区分“命中角色但继续飞行”和“命中阻挡物后销毁”
4. 炮弹自身可参与时间回溯

建议组件结构：

1. `Rigidbody2D`
2. `Collider2D`
3. `RewindableRigidbody2D` 是否保留需视最终快照策略决定
4. `SpriteRenderer`
5. `CannonProjectile`

建议实现口径：

1. 使用脚本显式控制飞行方向和速度，不依赖物理碰撞自然反应。
2. 在 `FixedUpdate()` 中按当前速度推进。
3. 每个物理步在前进方向上做碰撞检测，而不是只依赖“碰上了再说”。
4. 同一步中允许先命中玩家/敌人并继续飞行，直到遇到阻挡型目标后才结束本步。

原因：

1. 本需求同时存在“穿透”和“阻挡”两类相反规则。
2. 如果完全依赖默认物理碰撞，炮弹容易在命中玩家或敌人时被阻挡、弹开或停止，不符合需求。

### 2. 明确炮弹碰撞优先级与销毁语义

本功能最核心的不是发射，而是碰撞语义必须稳定。

建议规则口径：

1. 命中 `EnemyPatrol`
   - 调用 `enemy.Die()`
   - 炮弹继续飞行
2. 命中 `PlayerController`
   - 调用 `player.Die()`
   - 炮弹继续飞行
3. 命中 `SolidObstacleMarker`
   - 炮弹立即失效
   - 停止继续推进
4. 命中另一枚 `CannonProjectile`
   - 两枚炮弹同时失效
   - 当前步终止

实现注意：

1. 炮弹命中敌人或玩家后，可能在后续物理步再次与已死亡对象重叠，因此判定代码要能容忍重复触发。
2. 炮弹与炮弹相撞不能只销毁“主动检测到的一方”，必须同步让对方也进入失效状态。
3. 炮弹不应命中发射它自己的大炮，发射后应忽略 owner cannon 的相关碰撞体。

### 3. 给炮弹补生命周期与时间线存在性

本次虽然默认不强制最大飞行距离或寿命，但时间回溯要求炮弹必须区分：

1. 是否已经在当前时间线中被生成
2. 是否已经在当前时间点上被销毁

建议状态拆分：

1. `isSpawnedInTimeline`
2. `isLifecyclePresent`
3. `launchDirection`
4. `moveSpeed`

快照至少记录：

1. 位置
2. 旋转
3. 速度
4. 是否存在于时间线
5. 是否已被生命周期销毁
6. 是否正在模拟

目标：

1. 回溯到炮弹发射前时，炮弹应从场景中消失
2. 回溯到炮弹尚未撞墙前时，炮弹应恢复存在
3. 正放回到销毁时刻时，炮弹应再次消失

### 4. 实现炮弹大炮生成器

不要复用 `CannonSpawner` 直接硬改为多用途炮台，避免把“生成敌人”“生成云平台”“生成炮弹”三套逻辑拧成一个超大脚本。

建议新增 `ProjectileCannonSpawner`。

职责：

1. 按配置节奏发射 `CannonProjectile`
2. 从 `Muzzle` 位置生成炮弹
3. 给炮弹注入方向、速度、owner cannon 信息
4. 维护自身发射节奏快照与已生成炮弹列表
5. 在回溯结束时丢弃时间线未来的隐藏炮弹实例

Inspector 至少暴露：

1. `projectilePrefab`
2. `spawnInterval`
3. `projectileSpeed`
4. `initialDelay`
5. `loopFire`
6. `muzzleTransform`
7. `launchDirection`
8. 可选 `fuseController`

说明：

1. `initialDelay` 是本需求明确要求的参数，现有 `CannonSpawner` 系列没有这一项，本次需要补齐。
2. `loopFire == false` 时，只发射一次；`true` 时持续循环。
3. `launchDirection` 优先允许用 `Muzzle.right` 或等价方向定义，不依赖魔法值。

### 5. 复用现有 Cannon Prefab 结构，不重做美术骨架

建议直接复用现有 `Cannon.prefab` 的层级口径：

1. `Base`
2. `Barrel`
3. `Muzzle`

执行方式：

1. 基于现有 `Cannon.prefab` 做一个 `ProjectileCannon.prefab`
2. 保持 `Muzzle` 作为唯一发射点
3. 若引线效果要沿用，则只把 `CannonFuseController` 作为可选依赖挂接，不把它写成强依赖

原因：

1. 当前项目已有大炮结构和相关视觉资产，没有必要为炮弹版本再造一套层级标准。
2. 统一 `Muzzle` 口径后，后续同类大炮都能共享同一摆放认知。

### 6. 实现炮弹与时间回溯系统兼容

本次必须把炮台和炮弹都纳入回溯，而不是只让炮台自己回退计时器。

需要覆盖：

1. 炮台计时器回溯
2. 首次发射延迟回溯
3. 非循环模式下“已发射 / 未发射”状态回溯
4. 炮弹的生成与消失回溯
5. 炮弹飞行中的位置、速度、存在性回溯

建议口径：

1. `ProjectileCannonSpawner` 自己维护 `spawnTimer`、`hasFiredOnce` 或等价状态快照。
2. 炮弹实例自己维护位置和生命周期快照。
3. 炮台只记录“已生成到第几个炮弹”，炮弹自身负责自己的细节历史。
4. 回溯结束后，炮台应丢弃那些“只存在于被裁掉未来段”的炮弹实例，避免残留隐藏对象。

### 7. 单独建设 `KnowledgeChecks` 验证场景

这个功能点必须有独立 `KnowledgeChecks` 场景，不和现有 `KC004` 或 `KC016` 混用。

建议新增：

1. `Assets/KnowledgeChecks/Checks/KC029_CannonProjectileHazard/Scenes/KC029_CannonProjectileHazard.unity`
2. `Assets/KnowledgeChecks/Checks/KC029_CannonProjectileHazard/Editor/KC029CannonProjectileHazardBuilder.cs`

场景职责：

1. 只做炮弹大炮专项验证
2. 不承载通用能力本体
3. 覆盖所有高风险碰撞规则和回溯链路

建议场景布局至少包含四个验证区：

1. 敌人穿透区
   - 一门大炮
   - 两到三个敌人排成一线
   - 用于确认一枚炮弹可连续击杀多个敌人
2. 玩家击杀区
   - 一门朝向玩家路径的大炮
   - 用于确认玩家死亡后炮弹继续飞行
3. 实体阻挡区
   - 一门大炮
   - 一块 `SolidObstacle`
   - 用于确认炮弹命中墙体后立即消失
4. 炮弹对撞区
   - 两门相向发射的大炮
   - 用于确认两枚炮弹碰撞后双方同时消失

如果场景中加入 `TimeRewindManager`，还应额外覆盖：

1. 大炮发射后按住 `Shift` 回溯到未发射前
2. 回溯到炮弹飞行途中再正放
3. 回溯到炮弹撞墙或对撞前后，确认销毁状态恢复正确

### 8. 用 Builder 脚本保证验证场景可重建

参考现有 `KC016`、`KC020`、`KC028` 的做法，建议直接提供 Builder。

Builder 至少负责：

1. 创建空场景
2. 摆放 `Main Camera`
3. 摆放 `TimeRewindManager`
4. 摆放玩家
5. 摆放 `SolidObstacle`
6. 摆放 `ProjectileCannon` 实例
7. 摆放敌人和观察路径
8. 保存到 `KC029` 目标场景路径

好处：

1. 该功能验证对象较多，手工搭场景容易漂移
2. 后续若碰撞尺寸、炮口位置或时间回溯结构调整，可一键重建验证资产

### 9. 做针对需求的专项行为验证

验收时重点确认以下行为：

1. 大炮按 `initialDelay` 和 `spawnInterval` 正确发射
2. `loopFire` 开关行为正确
3. 炮弹从 `Muzzle` 位置生成
4. 炮弹按预设方向稳定直线飞行
5. 炮弹命中敌人后敌人死亡、炮弹继续飞行
6. 炮弹命中玩家后玩家死亡、炮弹继续飞行
7. 炮弹命中 `SolidObstacle` 后立即消失
8. 两枚炮弹相撞后双方同时消失
9. 发射自己的大炮不会在生成瞬间误销毁炮弹
10. 回溯前后大炮计时、炮弹存在性和位置保持一致

## 边界说明

1. 本次不把现有 `CannonSpawner` 和 `CloudPlatformCannonSpawner` 立刻抽成统一基类，先以最小新增方式交付功能。
2. 如果 `CannonFuseController` 接入成本过高，首版允许它保持可选，不阻塞炮弹机关主逻辑交付。
3. 如果纯物理碰撞方案无法稳定满足“穿透角色、阻挡实体、炮弹对撞”三类规则，应优先采用脚本主导判定，不强行依赖默认碰撞响应。
4. `KC029` 场景是本需求的一部分，不是可选项。
5. 若实现过程中发现“无寿命上限”导致场景中残留过多远离视野的炮弹，再单独补充受控销毁策略，但不能在未说明的情况下擅自改变首版玩法语义。
