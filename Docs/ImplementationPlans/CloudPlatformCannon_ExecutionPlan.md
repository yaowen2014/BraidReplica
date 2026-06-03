# Cloud Platform Cannon Execution Plan

## 目标

基于 GitHub issue `#4` 和 `Docs/PRD/可发射云平台的大炮机制-PRD.md`，为项目新增一套可复用的“发射云平台的大炮机制”。

本次实现目标不是只做一个新炮台，而是补齐以下三层能力：

1. 周期生成云平台的大炮
2. 作为独立实体存在的移动云平台
3. 玩家与敌人站在移动平台上时的位移补偿能力

## 当前代码现状

### 1. 已有可复用能力

当前项目已经具备以下基础：

1. 可周期生成对象的大炮：`Assets/Common/Scripts/Devices/CannonSpawner.cs`
2. 单向平台语义：`Assets/Common/Prefabs/Environment/OneWayPlatform.prefab`
3. 玩家控制器：`Assets/Common/Scripts/Characters/PlayerController.cs`
4. 敌人巡逻控制器：`Assets/Common/Scripts/Characters/EnemyPatrol.cs`
5. 回溯系统：`Assets/Common/Scripts/Rewind/TimeRewindManager.cs`

### 2. 当前缺口

当前项目还缺少以下能力：

1. 独立的云平台实体与 Prefab
2. 云平台的水平匀速移动与生命周期销毁逻辑
3. 玩家和敌人对移动平台的位移补偿
4. “被平台带动”与“主动输入移动”的明确区分
5. 针对该机制的专用验证场景

### 3. 当前实现约束

现有角色移动逻辑都是“直接写世界速度”，尚无平台补偿层：

1. `PlayerController` 在 `FixedUpdate` 中直接写入 `body.linearVelocity.x`
2. `EnemyPatrol` 在接地状态下直接写入 `body.linearVelocity.x`
3. `PlayerAnimationValidationDriver` 当前直接使用 `Rigidbody2D.linearVelocity.x` 驱动移动动画

因此本次实现不能只靠 `PlatformEffector2D` 完成，还必须补一层角色侧的承载补偿逻辑。

## 实现范围

### 本次包含

1. 新增云平台大炮 Common 能力
2. 新增云平台 Common 能力
3. 玩家与敌人的云平台承载补偿
4. 云平台与 `SolidObstacle` 的销毁交互
5. 云平台生命周期销毁
6. 多实例并存支持
7. 与时间回溯系统兼容
8. 新建验证场景

### 本次不包含

1. 曲线运动、斜向运动、往返巡逻
2. 动态尺寸云平台
3. 高级特效与音效
4. 大炮对已发射云平台的后续控制

## 文件规划

### 1. 新增脚本

建议新增：

1. `Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`
2. `Assets/Common/Scripts/Environment/CloudPlatform.cs`
3. `Assets/Common/Scripts/Environment/PlatformRider2D.cs`

说明：

1. `CloudPlatformCannonSpawner` 只负责生成，不负责移动与销毁
2. `CloudPlatform` 负责平台自身移动、寿命、销毁、回溯、承载速度暴露
3. `PlatformRider2D` 负责给玩家和敌人提供统一的平台位移补偿能力，避免把相同逻辑分别硬写两份

### 2. 修改脚本

需要改动：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`
2. `Assets/Common/Scripts/Characters/EnemyPatrol.cs`
3. `Assets/Common/Scripts/Characters/PlayerAnimationValidationDriver.cs`

### 3. 新增 Prefab

建议新增：

1. `Assets/Common/Prefabs/Devices/CloudPlatformCannon.prefab`
2. `Assets/Common/Prefabs/Environment/CloudPlatform.prefab`

### 4. 新增验证目录

建议新增：

1. `Assets/KnowledgeChecks/Checks/KC016_CloudPlatformCannon/`

至少包含：

1. `Scenes/KC016_CloudPlatformCannon.unity`
2. 如需要自动搭场景，再补 `Editor/` builder 脚本

## 详细执行步骤

### 1. 先搭独立云平台实体

先实现 `CloudPlatform`，不要先从场景拼装入手。

目标：

1. 云平台生成后立即水平匀速运动
2. 仅沿 X 轴运动
3. 平台自身维护生命周期
4. 平台自身负责销毁条件判断
5. 平台可向外暴露当前承载补偿速度

建议行为：

1. 使用 `Rigidbody2D` 作为 kinematic body
2. 用 `PlatformEffector2D + EdgeCollider2D` 实现单向承载语义
3. 用独立的检测方式判断与 `SolidObstacle` 接触
4. 平台之间不需要互相阻挡

建议 Inspector 配置：

1. `moveDirection`
2. `moveSpeed`
3. `lifetimeSeconds`
4. `destroyOnSolidObstacle`
5. `destroyOutOfBounds`
6. `boundsMinX / boundsMaxX` 或等价边界配置

### 2. 实现平台承载补偿公共层

本次的关键不是碰撞本身，而是“站上去以后角色如何跟着走”。

建议新增 `PlatformRider2D` 统一处理：

1. 检测脚底当前承载平台
2. 提供当前平台补偿速度
3. 提供是否处于平台承载状态
4. 在平台消失时安全脱离

建议识别规则：

1. 仅认定脚底法线满足顶部承载语义的接触
2. 不把侧面接触误判为承载
3. 不把下方穿越误判为承载

### 3. 接入玩家速度合成

`PlayerController` 当前逻辑需要从：

1. `velocity.x = horizontalInput * moveSpeed`

改为：

1. `velocity.x = playerSelfVelocityX + platformCompensationVelocityX`

其中：

1. `playerSelfVelocityX` 仍然完全由输入决定
2. `platformCompensationVelocityX` 来自当前承载平台

约束：

1. 平台补偿不能写回输入状态
2. 平台补偿不能触发“主动移动”语义
3. 玩家跳起、脱离、平台销毁时要能自然退出补偿

### 4. 接入敌人速度合成

`EnemyPatrol` 当前逻辑需要从：

1. 接地时直接写巡逻速度

改为：

1. `velocity.x = patrolSelfVelocityX + platformCompensationVelocityX`

约束：

1. 敌人空中阶段维持现有行为
2. 敌人接地在云平台上时能稳定随平台移动
3. 敌人自身巡逻速度与平台速度叠加后不抖动
4. 不因为侧向接触平台而错误翻向或卡住

同时应顺手移除 `EnemyPatrol` 里现有调试 `Debug.Log`。

### 5. 修正玩家动画驱动逻辑

`PlayerAnimationValidationDriver` 当前直接读取刚体世界速度：

1. 这样会把“站着被平台带动”错误识别为跑动

建议调整为：

1. 优先读取 `PlayerController` 暴露的主动水平移动量，或
2. 读取“自身速度”而不是“世界合成速度”

目标：

1. 玩家无输入时，仅被平台带动，不播放主动跑动表现
2. 玩家有输入时，仍能正常播放移动表现
3. 朝向翻转优先以主动移动方向为准，不被纯平台带动误导

### 6. 实现云平台大炮

不要复用现有 `CannonSpawner` 直接泛化，避免敌人生成逻辑和平台生成逻辑混在一起。

建议新增 `CloudPlatformCannonSpawner`：

职责：

1. 按固定间隔生成 `CloudPlatform`
2. 使用 `Muzzle` 或独立发射点作为生成位置
3. 给新平台传入初始方向、速度、寿命等参数
4. 维护自身回溯缓冲与已生成平台列表

建议 Inspector 暴露：

1. `cloudPlatformPrefab`
2. `spawnInterval`
3. `muzzleTransform`
4. `defaultMoveDirection`
5. `defaultMoveSpeed`
6. `defaultLifetime`

### 7. 制作 Common Prefab

#### 7.1 `CloudPlatform.prefab`

建议结构：

1. 根节点挂 `CloudPlatform`
2. `Rigidbody2D` 设为 kinematic
3. `PlatformEffector2D`
4. `EdgeCollider2D` 作为顶部承载碰撞
5. 视觉子节点 `Visual`
6. 如需可靠检测 `SolidObstacle`，可加额外检测子节点

#### 7.2 `CloudPlatformCannon.prefab`

建议复用现有 `Cannon.prefab` 的 `Base / Barrel / Muzzle` 结构。

调整点：

1. 根节点脚本替换为 `CloudPlatformCannonSpawner`
2. 引用新的 `CloudPlatform.prefab`
3. 保留左右朝向可配置能力

### 8. 接入时间回溯

由于当前相关系统均已支持回溯，本功能也应保持一致。

需要覆盖：

1. 大炮生成节奏回溯
2. 云平台生成与隐藏状态回溯
3. 云平台位置、速度、寿命回溯
4. 平台销毁与恢复回溯

建议：

1. `CloudPlatformCannonSpawner` 参考 `CannonSpawner`
2. `CloudPlatform` 参考当前其他 `IRewindable` 组件独立维护快照
3. 平台被回溯隐藏后，应和现有敌人处理方式一致，避免直接销毁导致前进回放丢失

### 9. 新建验证场景

建议创建：

1. `Assets/KnowledgeChecks/Checks/KC016_CloudPlatformCannon/Scenes/KC016_CloudPlatformCannon.unity`

场景建议包含：

1. `Main Camera`
2. `TimeRewindManager`
3. `Player`
4. 至少两个云平台大炮实例
5. 若干 `SolidObstacle`
6. 至少一个可被运载的 `Enemy`
7. 一段用于观察边界销毁和生命周期销毁的区域

建议覆盖以下验证点：

1. 大炮朝左发射
2. 大炮朝右发射
3. 多平台并存
4. 玩家从下方穿过
5. 玩家从侧面穿过
6. 玩家从上方落下并稳定承载
7. 玩家静止时被平台带动但不播放主动移动
8. 玩家主动输入时速度叠加正常
9. 敌人站上平台后稳定移动
10. 云平台碰 `SolidObstacle` 销毁
11. 云平台寿命到期销毁
12. 回溯时平台生成、移动、消失状态正确恢复

## 实现顺序建议

推荐严格按以下顺序做，避免问题交织：

1. `CloudPlatform` 本体与 Prefab
2. `PlatformRider2D` 公共补偿层
3. 玩家接入平台补偿
4. 敌人接入平台补偿
5. 玩家动画判定修正
6. `CloudPlatformCannonSpawner`
7. `CloudPlatformCannon.prefab`
8. `KC016` 验证场景
9. 回溯联调与验收

## 验收清单

### 功能验收

1. 大炮按固定间隔发射云平台
2. 每次只生成一个云平台
3. 云平台生成后立即水平匀速移动
4. 云平台不会自动变速或转向
5. 玩家可从下方与侧面穿过
6. 玩家可从上方稳定站立
7. 玩家静止时被平台带动但不触发主动移动表现
8. 玩家主动移动时速度与平台速度正确叠加
9. 敌人可站在云平台上并稳定随平台移动
10. 云平台碰到 `SolidObstacle` 后销毁
11. 云平台寿命到期后销毁
12. 多个云平台并存时行为稳定

### 技术验收

1. 大炮生成逻辑与云平台移动逻辑分离
2. 平台补偿没有污染输入链路
3. 玩家动画逻辑不会把纯平台带动识别为主动移动
4. 云平台与时间回溯系统兼容
5. 角色上下平台时不出现明显抖动、吸附错误或侧向卡住

## 风险与处理策略

### 1. 单向平台在移动状态下的稳定性风险

风险：

1. 现有单向平台是静态思路，移动后可能出现角色抖动或漏判接地

处理：

1. 先复用 `PlatformEffector2D` 的顶部承载语义
2. 再通过 `PlatformRider2D` 补足位移同步
3. 若单靠碰撞接触不稳定，再增加脚底额外检测做兜底

### 2. 动画误判风险

风险：

1. 世界速度被平台带动后，动画会误认为角色在主动奔跑

处理：

1. 改成基于主动输入或自身水平速度驱动动画参数

### 3. 敌人 AI 与平台速度冲突

风险：

1. 敌人巡逻逻辑会直接覆盖 `velocity.x`

处理：

1. 明确拆分“自身巡逻速度”和“平台补偿速度”
2. 最终合成后再一次性写入刚体

### 4. 回溯状态不一致

风险：

1. 若平台仅做即时销毁，回溯时可能无法恢复

处理：

1. 平台对象应参考现有敌人的时间线存在性策略
2. 能隐藏恢复的对象尽量不直接提前销毁

## 结论

本次功能应被视为一次“平台承载系统补全”而不是单点 Prefab 新增。

实施时优先保证：

1. Common 能力清晰分层
2. 平台补偿与主动输入语义分离
3. 玩家、敌人、回溯三条链路行为一致
4. 最终通过独立 `KC016` 场景完成集中验证
