# KC019 Collectible System Execution Plan

## 目标

基于 GitHub issue `#9` 和 [关卡固定点位一次性收集物系统-PRD.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/关卡固定点位一次性收集物系统-PRD.md)，为项目补一套可复用的“关卡固定点位一次性收集物系统”。

本次实现目标不是只做一个场景里的临时拾取物，而是补齐以下四层能力：

1. 可由策划在关卡中固定摆放的通用收集物组件
2. 基于 `LevelId + CollectibleId` 的已收集状态持久化
3. 已收集状态在重复进入关卡时的稳定恢复
4. 可验证多对象、多槽位、重进关卡行为的验证场景

## 当前代码现状

### 1. 已有可复用能力

当前项目已经具备以下基础：

1. 通用玩家 Prefab：`Assets/Common/Prefabs/Characters/Player.prefab`
2. 通用关卡切换与入口恢复能力：`Assets/Common/Scripts/LevelFlow/LevelDoor.cs`
3. 关卡加载后的入口解析能力：`Assets/Common/Scripts/LevelFlow/LevelSceneBootstrap.cs`
4. 多个 Knowledge Check 的 builder 组织方式
5. 一套稳定的通用 Prefab 目录结构与验证场景生成模式

### 2. 当前缺口

当前项目还缺少以下能力：

1. 通用 `Collectible` 组件
2. 通用收集状态仓库
3. 可切换的最小存档槽上下文
4. 已收集状态的本地持久化文件
5. `CollectibleId` 的自动生成与重复校验
6. 关卡维度的收集进度统计能力
7. 对应的验证场景与 builder

### 3. 当前实现约束

当前仓库没有发现可直接复用的收集物存档系统。项目内虽存在外部系统相关痕迹，但当前 Unity 代码中没有一套可直接挂接的通用“当前存档槽 + 收集状态存取”实现。

因此本次实现不应等待外部完整游戏框架接入，而应先在当前仓库内补一条最小可用、可验证、可扩展的本地持久化链路。

### 4. 需求口径说明

本次实现以以下文档为准：

1. GitHub issue `#9`
2. [关卡固定点位一次性收集物系统-PRD.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/关卡固定点位一次性收集物系统-PRD.md)

仓库中另有较早版本的 `Docs/PRD/CollectibleSystem.md`，其中包含“左上角收集计数 UI”等额外要求。本次不将该文件视为执行口径，避免范围漂移。

## 实现范围

### 本次包含

1. 通用 `Collectible` 运行时组件
2. 通用收集状态存储与查询接口
3. 最小存档槽上下文
4. 基于 JSON 文件的本地持久化
5. `CollectibleId` 自动生成与重复检测
6. 基于场景路径的 `LevelId` 绑定策略
7. 关卡维度收集进度统计能力
8. 通用收集物 Prefab
9. 新建验证用 Knowledge Check 与 builder

### 本次不包含

1. 收集音效、特效、弹窗提示
2. 左上角计数 UI
3. 图鉴、成就、100% 完成度系统
4. 账号级永久收集
5. 随机生成收集物
6. 不同类型收集物分类体系
7. 接入项目外部完整存档框架

## 命名与目录规划

### 1. Check 编号

当前已有 `KC018_SolidMovingPlatformLever`，因此本次验证目录建议使用：

1. `KC019_CollectibleSystem`

### 2. 新增脚本

建议新增：

1. `Assets/Common/Scripts/Collectibles/Collectible.cs`
2. `Assets/Common/Scripts/Collectibles/CollectibleStateRepository.cs`
3. `Assets/Common/Scripts/Collectibles/CollectibleSaveData.cs`
4. `Assets/Common/Scripts/Collectibles/CollectibleSaveSlotContext.cs`
5. `Assets/Common/Scripts/Collectibles/CollectibleRegistry.cs`

如需要编辑器辅助，则再补：

1. `Assets/Common/Scripts/Collectibles/Editor/CollectibleEditorUtility.cs`
2. `Assets/Common/Scripts/Collectibles/Editor/CollectibleIdMaintenance.cs`

### 3. 新增 Prefab

建议新增：

1. `Assets/Common/Prefabs/Collectibles/Collectible.prefab`

### 4. 新增验证目录

建议新增：

1. `Assets/KnowledgeChecks/Checks/KC019_CollectibleSystem/`

至少包含：

1. `Scenes/KC019_CollectibleSystem_A.unity`
2. `Scenes/KC019_CollectibleSystem_B.unity`
3. `Editor/KC019CollectibleSystemBuilder.cs`

## 设计选择

### 1. 持久化方式

本次建议使用 `Application.persistentDataPath` 下的 JSON 文件做最小本地持久化，而不是 `PlayerPrefs`。

原因：

1. 结构更清晰，便于表达槽位与关卡维度数据
2. 更容易人工检查、调试与验证
3. 后续替换成正式存档系统时迁移路径更清楚
4. 不会把复杂状态散落到多个 `PlayerPrefs` 键中

### 2. 存档槽策略

本次先实现最小“当前槽位上下文”，不引入完整主菜单或存档界面。

建议方案：

1. 提供一个运行时静态上下文保存当前槽位名
2. 默认槽位使用稳定默认值，例如 `slot_01`
3. 验证场景里提供切换槽位的方法，用于验证多槽位隔离

这样做的原因是：

1. 可以满足 issue `#9` 对“按槽位独立”的要求
2. 不依赖尚未接入到当前仓库的完整 UI / GameManager 体系
3. 不阻碍未来接入正式存档入口

### 3. `LevelId` 策略

本次建议直接使用“场景路径字符串”作为 `LevelId`。

原因：

1. 当前项目的 `LevelDoor.targetLevel` 已经使用场景路径
2. 不需要额外引入 `SceneReference` 或关卡配置资产
3. 与现有 `LevelFlow` 代码风格一致
4. 足够满足“每个收集物只属于一个关卡”的需求

### 4. `CollectibleId` 策略

本次不让策划手填 `CollectibleId`，而是在编辑器侧自动生成并持久化。

建议原则：

1. 普通改名、改位置、改资源时不变
2. 复制对象时新对象必须变成新 ID
3. 场景重开后保持稳定

实现上优先采用 Unity 编辑器可稳定识别对象身份的方式生成，再将结果落入序列化字段，避免运行时随机生成造成不可控变化。

### 5. 关卡总数统计策略

总数统计不直接依赖存档，而应来自“当前场景有效收集物注册结果”。

原因：

1. 总数是关卡配置事实，不是玩家进度事实
2. 已收集数才来自当前槽位存档
3. 这样可以避免总数被错误存档污染

## 详细执行步骤

### 1. 搭建最小存档槽上下文

先实现 `CollectibleSaveSlotContext`。

职责：

1. 提供当前槽位名读取
2. 提供切换槽位接口
3. 提供默认槽位回退

约束：

1. 本次只服务收集物系统
2. 不引入完整全局 `GameManager`
3. 不要求持久化“上次所选槽位”

### 2. 定义持久化数据结构

实现 `CollectibleSaveData` 及等价结构。

建议数据至少包含：

1. 槽位名
2. 按 `LevelId` 分组的已收集 `CollectibleId` 集合

约束：

1. 数据结构应支持快速判定某对象是否已收集
2. 数据结构应支持统计某关卡已收集数量
3. 文件内容应便于人工排查

### 3. 实现收集状态仓库

实现 `CollectibleStateRepository`。

职责：

1. 加载当前槽位对应的持久化文件
2. 查询某 `LevelId + CollectibleId` 是否已收集
3. 写入新的已收集状态
4. 返回某关卡已收集数量
5. 在必要时创建新槽位文件

异常处理：

1. 文件不存在时按新存档处理
2. 文件损坏时输出明确日志并回退到空数据
3. 写入失败时输出明确日志，避免静默失败

### 4. 实现场景内注册与统计

实现 `CollectibleRegistry`。

职责：

1. 维护当前场景有效收集物集合
2. 返回当前关卡收集物总数
3. 提供重复 `CollectibleId` 诊断

约束：

1. 注册结果只代表当前场景配置
2. 同一场景内重复 ID 必须输出清晰错误日志

### 5. 实现运行时收集物组件

实现 `Collectible`。

职责：

1. 持有 `CollectibleId`
2. 解析或持有 `LevelId`
3. 提供 trigger 判定
4. 仅响应玩家主碰撞体
5. 在首次收集时切换状态并写入仓库
6. 在场景启动时根据存档恢复显示状态

运行时规则：

1. 收集物不受重力影响
2. 收集物不参与物理阻挡
3. 非玩家对象进入不触发收集
4. 已收集状态下不重复触发

### 6. 实现视觉状态切换

`Collectible` 需要至少支持两组视觉状态：

1. 未收集状态
2. 已收集空框状态

建议实现方式：

1. 同一对象下挂两个视觉节点
2. 运行时通过激活状态切换

这样可以让后续美术替换成本更低，也避免运行时直接改复杂资源引用。

### 7. 实现编辑器侧 ID 维护

实现或补充编辑器工具，解决以下问题：

1. 新建对象时生成 `CollectibleId`
2. 复制对象时自动获得新 ID
3. 普通修改时不重置 ID
4. 对缺失 ID 的对象提供明确修复路径

同时补充基础校验：

1. `LevelId` 缺失日志
2. `CollectibleId` 缺失日志
3. 同场景重复 ID 日志

### 8. 创建通用 Collectible Prefab

新增 `Assets/Common/Prefabs/Collectibles/Collectible.prefab`。

建议结构：

1. 根对象挂 `Collectible`
2. 根对象挂 `Collider2D` 且设为 trigger
3. 根对象挂 `Rigidbody2D` 且设为 kinematic、无重力
4. 子对象 `Visual_Uncollected`
5. 子对象 `Visual_CollectedFrame`

### 9. 创建验证场景与 builder

新增 `KC019_CollectibleSystem` 验证目录与 builder。

验证场景至少覆盖：

1. 单关卡内多个收集物
2. 玩家首次收集
3. 退出重进后恢复已收集状态
4. 使用不同槽位时状态隔离
5. 关卡切换后进入另一场景再返回
6. 重复 `CollectibleId` 的日志诊断

builder 职责：

1. 创建场景
2. 放置玩家与基础地形
3. 放置多个收集物
4. 配置关卡门，验证重复进入恢复逻辑
5. 自动加入 `EditorBuildSettings`

### 10. 验证与收尾

最终验证至少包括：

1. 首次进入场景时均为未收集
2. 玩家触碰后立即切换为空框
3. 收集后持久化文件立即更新
4. 重进关卡后正确恢复为空框
5. 切换到另一槽位后重新显示为未收集
6. 切回原槽位后恢复原有进度
7. 关卡统计结果正确
8. 重复 ID 和缺失配置日志可读

## 风险与注意事项

### 1. `CollectibleId` 稳定性风险

如果 ID 生成策略处理不好，复制、改名、移动对象时都可能误触发 ID 变化，直接导致历史收集状态丢失。

### 2. 场景初始化顺序风险

如果先显示未收集视觉，再异步恢复已收集状态，进入场景时可能出现错误闪现。恢复逻辑要尽量早于玩家交互。

### 3. 玩家碰撞体识别风险

当前很多交互代码直接 `GetComponent<PlayerController>()`。如果玩家主碰撞体结构发生变化，收集物可能需要像 `DeadlySurface` 那样兼容 `attachedRigidbody` 和父层级查找。

### 4. 持久化目录风险

在不同运行环境下，`Application.persistentDataPath` 行为不同。验证时需要明确实际落盘路径，避免误判“未保存”。

### 5. 范围膨胀风险

UI 计数、复杂存档接入、成就系统都容易把任务拉大。本次必须严格按 issue `#9` 和新版 PRD 执行，先交付最小可用链路。

## 建议的实施顺序

1. 先完成 `CollectibleSaveSlotContext`、`CollectibleSaveData`、`CollectibleStateRepository`
2. 再完成 `CollectibleRegistry` 和 `Collectible`
3. 然后补编辑器 ID 自动生成与日志校验
4. 再创建通用 Prefab
5. 最后做 `KC019_CollectibleSystem` 验证场景与 builder
6. 以真实落盘和重进关卡验证收尾

## 版本结论

本次目标是交付一套可在当前仓库独立运行、可跨关卡重复进入恢复、可按槽位隔离、可供后续正式存档系统替换接入的“最小可用收集物系统”。

重点在于：

1. 固定点位摆放
2. 稳定 `CollectibleId`
3. `LevelId + CollectibleId` 判定
4. 槽位隔离
5. 立即持久化
6. 已收集空框恢复
7. 可验证的 Knowledge Check 场景
