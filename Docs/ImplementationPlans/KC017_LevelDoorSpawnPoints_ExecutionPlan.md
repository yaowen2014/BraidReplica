# KC017 Level Door Spawn Points Execution Plan

## 目标

基于 GitHub issue `#5` 和 [KC016_LevelDoorSpawnPoints.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/KC016_LevelDoorSpawnPoints.md)，为项目补一套可复用的“基于门的关卡切换与入口路由系统”。

本次实现目标不是做一个知识点场景里的特例门，而是补齐以下三层能力：

1. 可配置目标关卡与目标门的门
2. 目标场景中的入口门解析与默认回退
3. 可验证多门、多入口、双向互返的跨场景验证场景

## 当前代码现状

### 1. 已有可复用能力

当前项目已经具备以下基础：

1. 通用玩家 Prefab：`Assets/Common/Prefabs/Characters/Player.prefab`
2. 通用回溯系统：`Assets/Common/Prefabs/Systems/TimeRewindManager.prefab`
3. 多个 Knowledge Check 的 builder 组织方式
4. 单场景门交互示例：`Assets/KnowledgeChecks/Checks/KC003_KeyDoorRewind/Scripts/KC003Door.cs`

### 2. 当前缺口

当前项目还缺少以下能力：

1. 通用跨场景门组件
2. 门自身兼任入口点的公共模型
3. 场景加载后的入口路由入口
4. 门进入来源在跨场景之间的传递能力
5. 对目标门缺失时的默认回退逻辑
6. 对双向门配置闭环关系的校验
7. 用于验证该机制的双场景 Check

### 3. 当前实现约束

当前项目没有现成的：

1. 常驻 `GameManager`
2. 常驻 `Player`
3. `ScriptableObject` 关卡配置系统
4. 统一的场景加载框架

因此本次实现不应先引入一整套新的启动架构，而应采用和现有项目最兼容的最小方案。

## 实现范围

### 本次包含

1. 通用 `LevelDoor` 能力
2. 门自身兼任入口点的路由能力
3. 场景加载后按进入来源重定位玩家
4. 默认入口门回退逻辑
5. 双向门互返关系校验
6. 清晰的错误日志与 warning
7. 新建双场景验证 Check
8. 验证场景自动加入 `EditorBuildSettings`

### 本次不包含

1. 钥匙、门锁、剧情条件
2. 淡入淡出、加载界面、过场
3. 存档 / 读档后的出生恢复
4. 跨场景持续回溯
5. 专门的编辑器可视化工具

## 命名与目录规划

### 1. Check 编号

由于 `KC016_CloudPlatformCannon` 已存在，本次验证目录继续使用：

1. `KC017_LevelDoorSpawnPoints`

### 2. 新增脚本

建议新增或调整：

1. `Assets/Common/Scripts/LevelFlow/LevelDoor.cs`
2. `Assets/Common/Scripts/LevelFlow/LevelSceneBootstrap.cs`
3. `Assets/Common/Scripts/LevelFlow/LevelTransitionContext.cs`

说明：

1. `LevelDoor` 负责读取门配置、充当入口点并发起场景切换
2. `LevelSceneBootstrap` 负责在场景加载后解析进入来源并重定位玩家到目标门
3. `LevelTransitionContext` 负责临时保存本次跨场景进入信息

### 3. 退出主路径的脚本

`LevelSpawnPoint` 不再作为这套系统的主路径对象。

说明：

1. 门本身就是入口点
2. 不再维护“门一套、出生点一套”的双模型
3. 默认入口也统一落在 `LevelDoor` 上

### 4. 新增验证目录

建议新增：

1. `Assets/KnowledgeChecks/Checks/KC017_LevelDoorSpawnPoints/`

至少包含：

1. `Scenes/KC017_LevelDoorSpawnPoints_A.unity`
2. `Scenes/KC017_LevelDoorSpawnPoints_B.unity`
3. `Editor/KC017LevelDoorSpawnPointsBuilder.cs`

## 设计选择

### 1. `targetLevel` 的配置方式

本次建议先按“场景路径字符串”落地，而不是引入独立关卡资产。

原因：

1. 当前项目没有现成的 `SceneReference` 或 `ScriptableObject` 关卡配置体系
2. `SceneManager.LoadScene` 可以直接消费场景路径或场景名
3. 这样可以避免为了一个最小能力引入额外基础设施

### 2. 玩家跨场景处理方式

本次建议采用“目标场景内现有玩家重定位”，不引入常驻玩家。

也就是说：

1. 每个验证场景继续直接放置 `Player.prefab`
2. 目标场景加载完成后，由 `LevelSceneBootstrap` 查找场景中的 `Player`
3. 再根据进入来源把玩家移动到正确目标门的位置

这样做的原因是：

1. 和当前项目结构最兼容
2. 不需要引入 `DontDestroyOnLoad`
3. 不需要额外的全局启动器或完整 `GameManager`

### 3. 门触发方式

本次采用显式进门交互方案：

1. 玩家进入门触发区后，门进入“可交互”状态
2. 只有当玩家位于门范围内并按下 `W` 时，才真正触发进门切换

本期不做：

1. 可配置按键系统
2. 门开启动画
3. 复杂门状态机

### 4. 门即入口点

本次采用“门本身就是入口点”的模型。

也就是说：

1. `LevelDoor` 既是切换出口
2. 也是目标场景中的落点入口
3. 默认入口也由带 `isDefaultEntry` 的 `LevelDoor` 提供

这样做的原因是：

1. 入口语义更集中
2. 不再需要门和出生点两份配置同时维护
3. 双向门关系可以直接落在门和门之间

### 5. 双向门闭环约束

本次新增一条显式约束：

1. 如果 `A` 场景的门 `Door_A_1` 传送到 `B` 场景的门 `Door_B_1`
2. 则 `B` 场景的门 `Door_B_1` 必须传回 `A` 场景的门 `Door_A_1`

这条规则会同时体现在：

1. builder 生成的验证场景配置
2. 运行时或启动期的一致性校验日志

## 详细执行步骤

### 1. 搭建跨场景进入上下文

先实现或调整 `LevelTransitionContext`，用于在切换前记录本次进入来源。

建议保存：

1. `targetLevel`
2. `targetDoorId`
3. `sourceDoorId`
4. `sourceDoorName`
5. `entryReason` 或等价来源标记

约束：

1. 该上下文只用于一次场景切换后的入口解析
2. 在目标场景成功消费后应清空，避免污染后续非门进入

### 2. 调整通用门组件

`LevelDoor` 成为这套系统里的唯一入口对象。

职责：

1. 配置 `doorId`
2. 配置 `targetLevel`
3. 配置 `targetDoorId`
4. 配置 `isDefaultEntry`
5. 识别玩家是否处于门触发范围内
6. 监听门范围内玩家按下 `W`
7. 在切换前写入 `LevelTransitionContext`
8. 调用 `SceneManager.LoadScene`
9. 作为目标场景里的玩家落点提供位置

异常处理：

1. 如果 `targetLevel` 未配置，则阻止切换并输出错误日志
2. 如果 `doorId` 缺失，则输出错误日志
3. 如果玩家对象不匹配，则忽略，不进入可交互状态
4. 如果玩家不在门范围内按下 `W`，则不触发切换

### 3. 实现场景启动入口

新增或调整 `LevelSceneBootstrap`。

职责：

1. 在场景加载后查找场景中的玩家
2. 收集场景内所有 `LevelDoor`
3. 根据优先级决定最终入口门
4. 将玩家重定位到入口门位置
5. 输出必要的诊断日志
6. 校验门之间的双向互返关系

入口解析优先级：

1. 如果进入来源是门，且 `targetDoorId` 有效，则使用该目标门
2. 如果进入来源是门，但目标门缺失或无效，则使用默认门
3. 如果进入来源不是门，则使用默认门

### 4. 默认入口策略

每个场景必须至少有一个默认门。

约束：

1. 默认门通过 `isDefaultEntry` 标识
2. 非门进入时，玩家落到默认门
3. 目标门失效时，玩家也回退到默认门
4. 若存在多个默认门，需要输出清晰日志，并采用稳定规则选择一个

### 5. 双向门一致性校验

必须覆盖以下关系：

1. `A.door.targetLevel == B.scene`
2. `A.door.targetDoorId == B.doorId`
3. `B.door.targetLevel == A.scene`
4. `B.door.targetDoorId == A.doorId`

校验方式：

1. builder 生成的验证场景默认满足该关系
2. `LevelSceneBootstrap` 在场景启动时对当前场景中的门做一致性检查
3. 若不闭环，输出 warning 或 error，便于定位配置问题

### 6. 明确日志与失败策略

必须覆盖以下情况：

1. 门缺少 `targetLevel`
2. 门缺少 `doorId`
3. 目标门缺失或无效
4. 场景缺少默认门
5. 场景中找不到玩家
6. 场景中找到多个玩家
7. 双向门关系不闭合

日志要求：

1. 至少包含门名、场景名、`doorId` 或等价定位信息
2. 目标门缺失时打 warning
3. 默认门缺失时打 error，并阻止随意生成
4. 双向关系不闭合时给出明确配对信息

### 7. 新建验证 Check

新增 `KC017_LevelDoorSpawnPoints`。

建议验证结构：

1. `A` 场景中放多个门
2. `A` 中至少 2 扇门分别传送到 `B` 中不同门
3. `B` 中对应门必须分别传回 `A` 中原门
4. 每个场景都提供一个默认门
5. 再保留一个无效目标门配置，用于验证默认回退

### 8. 编写 builder

新增或调整 `KC017LevelDoorSpawnPointsBuilder`。

职责：

1. 自动创建或重建 `A / B` 两个验证场景
2. 放置 `Main Camera`
3. 放置 `Player`
4. 放置 `TimeRewindManager`
5. 放置地形和门
6. 给门写入双向闭环配置
7. 标记每个场景的默认门
8. 自动把验证场景加入 `EditorBuildSettings.scenes`

说明：

1. 当前项目没有统一的 Build Settings 管理层
2. 如果不把场景加入 `EditorBuildSettings`，运行时 `LoadScene` 可能无法正常验证

## 验证项

至少覆盖以下场景：

1. 玩家进入门范围但不按 `W` 时，不发生场景切换
2. 玩家在门范围内按下 `W`，从 `A` 门 1 进入 `B` 门 1
3. 玩家在 `B` 门 1 再次按下 `W`，必定返回 `A` 门 1
4. 玩家在门范围内按下 `W`，从 `A` 门 2 进入 `B` 门 2
5. 玩家在 `B` 门 2 再次按下 `W`，必定返回 `A` 门 2
6. 玩家通过配置无效目标门的门进入目标场景时，回退到默认门
7. 直接打开 `A` 或 `B` 场景运行时，玩家落在各自默认门
8. 删除某个门的 `targetLevel` 后，在门范围内按 `W` 时切换被阻止且日志清晰
9. 删除某个门的 `doorId` 后，日志清晰
10. 打破双向门闭环关系后，输出明确诊断日志
11. 删除目标场景默认门后，输出阻断级错误日志

## 验收标准

1. 门能够正确切换到配置的目标场景
2. 同一目标场景支持多个独立门入口落点
3. 目标门缺失或无效时，稳定回退默认门
4. 非门进入时，始终使用默认门
5. 双向门配置满足“传过去的门一定传回来”
6. 关键配置缺失时，有清晰可诊断日志
7. 实现不依赖常驻玩家或额外复杂启动框架

## 边界说明

1. 本次不复用 `KC003Door` 作为公共门能力
2. `LevelSpawnPoint` 不再作为这套系统的主配置对象
3. 本次不引入新的存档、场景管理或常驻对象体系
4. 本次优先保证最小可运行链路清晰、稳定、易验证
