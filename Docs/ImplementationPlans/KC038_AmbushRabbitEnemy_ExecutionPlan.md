# KC038 Ambush Rabbit Enemy Execution Plan

## 目标

基于 GitHub issue [#59](https://github.com/yaowen2014/BraidReplica/issues/59) 和 [KC038_AmbushRabbitEnemy.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/KC038_AmbushRabbitEnemy.md:1)，为项目落地一套完整的“伏击兔”敌人能力。

本次实现目标不只是做一个能动起来的新敌人 Prefab，而是补齐一条可维护的落地链路：

1. 新增一个默认伪装隐藏、由玩家接近触发激活的移动型敌人
2. 基于 `AmbushRabbitSprite` 子图生成完整动画资源，不新增额外美术资源
3. 激活后按规则在发呆、水平小跳、水平跳和带前后摇的大跳攻击之间切换
4. 兼容项目现有的接触即死、踩踏击杀和时间回溯体系
5. 提供独立的 `KC038` 验证场景、builder 和说明文档

## 当前代码现状

### 1. 已有基础

当前项目已经具备以下可直接复用的基础：

1. 基础敌人运动、死亡和回溯链路：`Assets/Common/Scripts/Characters/EnemyPatrol.cs`
2. 隐藏/露出型敌人的阶段式控制与回溯示例：`Assets/Common/Scripts/Characters/PipePlantEnemy.cs`
3. 玩家死亡、踩踏判定与反弹入口：`Assets/Common/Scripts/Characters/PlayerController.cs`
4. 危险地形击杀入口：`Assets/Common/Scripts/Environment/DeadlySurface.cs`
5. 已稳定使用的 `KnowledgeChecks` builder 模式：
   `Assets/KnowledgeChecks/Checks/KC037_PipePlantEnemy/Editor/KC037PipePlantEnemyBuilder.cs`
6. `AmbushRabbitSprite` 已完成多 sprite 切图：
   `Assets/Images/Character/AmbushRabbit/AmbushRabbitSprite.png`

### 2. 当前缺口

当前仓库内还缺少以下能力：

1. 独立的 `AmbushRabbitEnemy` 运行时脚本
2. 伏击兔专用的 Animator、AnimationClip 和 Prefab
3. 隐藏触发激活后的跳跃追击与攻击状态机
4. `EnemyPatrol` 之外的新敌人类型与玩家/危险地形交互的通用识别口径
5. `KC038` 独立验证场景与 builder

### 3. 当前实现约束

本次实现应遵守以下约束：

1. 不为伏击兔引入新的血量系统，沿用当前命中即 `PlayerController.Die()` 的语义
2. 不把伏击兔继续硬塞进 `EnemyPatrol` 里做一堆布尔开关
3. 不把新敌人实现成只能被单点脚本特判识别的一次性对象
4. 不新增额外动画图集，所有动画都必须来自 `AmbushRabbitSprite` 的现有子图
5. 不要求本期支持攀爬、寻路、远程攻击或重新伪装

## 实现范围

### 本次包含

1. `AmbushRabbitEnemy` 运行时逻辑
2. 伏击兔动画资源生成与 Animator 组织
3. 伏击兔 Prefab 搭建
4. 新敌人与玩家、危险地形、时间回溯的集成
5. 最小通用敌人识别层补齐
6. `KC038` 独立验证场景、builder 和 README

### 本次不包含

1. 通用敌人框架的全面重构
2. 血量、受击硬直或多段连招系统
3. 远程攻击或 Boss 化扩展
4. 正式关卡中的批量布点接入
5. `Game Over UI` 或新的流程层系统

## 命名与目录规划

### 1. 运行时代码

建议新增：

1. `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs`
2. `Assets/Common/Scripts/Characters/AmbushRabbitAnimationDriver.cs`
3. `Assets/Common/Scripts/Characters/CommonEnemyResolver.cs`
4. 如有必要，新增一个最小通用敌人接口，例如：
   `Assets/Common/Scripts/Characters/ICommonEnemy.cs`

说明：

1. 本次优先走“轻量接口 + resolver”方案
2. 不要求把现有敌人全部迁移成抽象基类体系

### 2. Prefab 与生成资源

建议新增：

1. `Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab`
2. `Assets/Generated/AmbushRabbit/Clips/`
3. `Assets/Generated/AmbushRabbit/AmbushRabbit.controller`

### 3. Knowledge Check 目录

本次按 PRD 编号新建独立验证目录：

1. `Assets/KnowledgeChecks/Checks/KC038_AmbushRabbitEnemy/`

至少包含：

1. `Scenes/KC038_AmbushRabbitEnemy.unity`
2. `Editor/KC038AmbushRabbitEnemyBuilder.cs`
3. `README.md`

## 动画资源约束

### 1. 唯一动画来源

所有动画资源统一使用：

1. `Assets/Images/Character/AmbushRabbit/AmbushRabbitSprite.png`

不新增第二张图集，不手工导出额外 PNG 序列。

### 2. 子图分组规则

按你的说明，`AmbushRabbitSprite` 的动画分组固定为：

1. 第一行：从隐藏模式到激活模式的动画
2. 第二行：发呆动画
3. 第三行：水平小跳动画
4. 第四行：水平跳动画
5. 第五行：攻击动画
6. 第五行再按水平空白段切成三段：
   第一段是攻击前摇
   第二段是大跳
   第三段是后摇

### 3. 资源实现约束

由于当前切图 sprite 的包围框高度不完全一致，不能安全依赖“按 `y` 坐标自动聚类”来推断行为分组。

因此 builder 实现必须遵守：

1. 在代码里用显式 sprite 名单维护每个 clip 的帧顺序
2. 不依赖“按索引连续区间自动推断行”
3. 不依赖“按空白自动检测攻击三段”
4. 如果后续切图重新导入，只能更新显式帧列表，不改状态机语义

### 4. 建议生成的 clips

建议至少生成以下 clips：

1. `AmbushRabbit_Hide.anim`
2. `AmbushRabbit_Activate.anim`
3. `AmbushRabbit_Idle.anim`
4. `AmbushRabbit_SmallHorizontalJump.anim`
5. `AmbushRabbit_HorizontalJump.anim`
6. `AmbushRabbit_AttackWindup.anim`
7. `AmbushRabbit_AttackJump.anim`
8. `AmbushRabbit_AttackRecovery.anim`
9. `AmbushRabbit_Dead.anim`

说明：

1. `Hide` 可以使用激活前静止的第一帧或显式隐藏态帧
2. `Dead` 若图集中没有专用死亡序列，本期可先复用静止帧并配合运行时死亡飞出语义，避免强行伪造不存在的死亡动画

## 设计选择

### 1. 伏击兔作为独立敌人脚本实现

本次不建议把伏击兔继续做成 `EnemyPatrol` 的特殊模式。

原因：

1. Hidden 和 Activating 明显不是巡逻敌人的自然扩展
2. 攻击前摇、大跳、后摇会让 `EnemyPatrol` 状态职责过度膨胀
3. 项目里已经有 `PipePlantEnemy` 作为独立敌人类型先例

### 2. 最小通用敌人识别层

本次不做大而全的敌人架构改造，但必须补一层最小通用语义。

建议目标：

1. 玩家碰撞时能把 `EnemyPatrol` 和 `AmbushRabbitEnemy` 都识别为“敌人”
2. 危险地形能击杀这两类敌人
3. 后续其他系统若只需要“找到敌人并调用死亡入口”，优先复用同一 resolver

建议方式：

1. 用一个轻量接口表达 `IsDead`、`Die()` 和可选的“是否允许踩踏”
2. 用一个 resolver 从 `Collider2D`、`attachedRigidbody` 和 parent 链解析该接口

### 3. 动画与逻辑分层

建议新增 `AmbushRabbitAnimationDriver`，不要把所有 Animator 参数和 clip 控制直接塞进 `AmbushRabbitEnemy` 主逻辑中。

目标：

1. 逻辑状态仍由 `AmbushRabbitEnemy` 决定
2. Animator 状态映射由独立驱动脚本处理
3. 回溯时动画更新逻辑更容易收束

### 4. 攻击命中语义

本期沿用项目现有语义：

1. 伏击兔普通危险接触命中玩家时，直接调用 `PlayerController.Die()`
2. 伏击兔攻击判定命中玩家时，也直接调用 `PlayerController.Die()`
3. 不新增伤害值、血量或减血动画体系

### 5. 攻击与踩踏并存

本次需要保留“普通敌人可踩死”的项目基线体验。

建议口径：

1. 普通激活状态下，玩家从上方接触主体可以踩死伏击兔
2. 攻击判定区独立于主体顶部踩踏判定
3. 当玩家命中攻击区或非顶部危险接触时，玩家死亡

## 详细执行步骤

### 1. 补最小通用敌人接口与 resolver

本阶段目标：

1. 新增轻量通用敌人接口
2. 新增 `CommonEnemyResolver`
3. 让 `EnemyPatrol` 接入该接口
4. 为后续 `AmbushRabbitEnemy` 接入预留统一入口

优先修改范围：

1. `PlayerController`
2. `DeadlySurface`
3. 如改动成本低，可顺手覆盖 `CannonProjectile` 等其他命中敌人入口

阶段产出：

1. 玩家和危险地形不再只硬编码识别 `EnemyPatrol`

### 2. 生成 Ambush Rabbit 动画资产

本阶段目标：

1. 新增 `KC038` builder 中的动画资产生成逻辑
2. 从 `AmbushRabbitSprite` 显式组装 clips
3. 创建专用 Animator Controller

要求：

1. 激活动画使用第一行
2. 发呆动画使用第二行
3. 水平小跳使用第三行
4. 水平跳使用第四行
5. 攻击前摇、大跳、后摇按第五行三段生成
6. clip 的帧顺序必须显式写死在 builder 里

阶段产出：

1. `Assets/Generated/AmbushRabbit/` 下完整动画资源

### 3. 实现 AmbushRabbitEnemy 状态机

本阶段目标：

1. 实现 `Hidden`
2. 实现 `Activating`
3. 实现 `ActiveIdle`
4. 实现 `SmallHorizontalJump`
5. 实现 `HorizontalJump`
6. 实现 `AttackWindup`
7. 实现 `AttackJump`
8. 实现 `AttackRecovery`
9. 实现 `Dead`

关键规则：

1. Hidden 只保留检测触发器，不阻挡玩家，不造成伤害
2. Activating 只播动画，不移动，不攻击，不允许激活瞬间不公平命中
3. 普通行为决策只在接地时发起
4. 攻击方向在前摇结束时锁定
5. 攻击跳跃期间不追踪玩家
6. 攻击结束条件以首次落地为准

阶段产出：

1. 一个在运行时可完整切换行为的伏击兔主逻辑

### 4. 搭建伏击兔 Prefab

Prefab 至少应包含：

1. 主体 `Rigidbody2D`
2. 主体 `Collider2D`
3. `SpriteRenderer`
4. `Animator`
5. 玩家检测圆形触发器
6. 攻击判定触发器
7. `AmbushRabbitEnemy`
8. `AmbushRabbitAnimationDriver`
9. 必要的回溯组件

实现要求：

1. 检测触发器只负责激活
2. 攻击判定区默认关闭，仅 `AttackJump` 期间开启
3. Hidden 期间主体碰撞关闭
4. 激活完成后恢复主体碰撞与危险接触语义

阶段产出：

1. `Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab`

### 5. 接入玩家碰撞、踩踏和攻击命中

本阶段目标：

1. 玩家从顶部踩到伏击兔主体时，伏击兔死亡，玩家反弹
2. 玩家从侧面或底部接触伏击兔时，玩家死亡
3. 玩家进入攻击判定区时，玩家死亡

实现口径：

1. 主体碰撞仍走玩家现有踩踏判定逻辑
2. 攻击判定区建议走 `OnTriggerEnter2D` 直接击杀玩家
3. 不把攻击区和主体碰撞体混成一个区域

阶段产出：

1. 普通接触和攻击命中规则都符合 issue 与 PRD

### 6. 接入危险地形与死亡表现

本阶段目标：

1. 伏击兔接触 `DeadlySurface` 时可被击杀
2. 死亡后停止 AI 与攻击判定
3. 死亡表现与项目现有敌人体系保持一致的最小语义

说明：

1. 若图集中无专用死亡序列，本期先保证逻辑死亡、回溯恢复和可见离场语义正确
2. 死亡可先对齐当前项目常见“死亡后飞出 / 失效”的处理方式

阶段产出：

1. 伏击兔在危险地形和普通死亡链路下都可正常退出

### 7. 接入时间回溯

本阶段目标：

1. `AmbushRabbitEnemy` 实现 `IRewindable`
2. 快照覆盖状态、阶段计时、位置、速度、朝向、激活标记、攻击冷却、碰撞开关、攻击判定开关、可见性
3. 回溯后恢复 Hidden、Activating、AttackJump、Dead 等关键时刻

实现要求：

1. 回溯时不能只恢复位置，不恢复判定
2. 不能出现动画回去但逻辑状态没回去的问题
3. Hidden 和激活后的碰撞/伤害口径都必须随快照恢复

阶段产出：

1. 伏击兔完整进入现有回溯链路

### 8. 新建 KC038 验证场景与 builder

新增：

1. `Assets/KnowledgeChecks/Checks/KC038_AmbushRabbitEnemy/Editor/KC038AmbushRabbitEnemyBuilder.cs`
2. `Assets/KnowledgeChecks/Checks/KC038_AmbushRabbitEnemy/Scenes/KC038_AmbushRabbitEnemy.unity`
3. `Assets/KnowledgeChecks/Checks/KC038_AmbushRabbitEnemy/README.md`

builder 负责：

1. 生成或重建动画资产
2. 生成或更新伏击兔 Prefab
3. 创建验证场景
4. 放置玩家、地面、危险地形和多组伏击兔实例
5. 确保场景可重复重建

阶段产出：

1. 一个可以稳定复现实装效果的独立验证点

### 9. 编写验证说明并完成回归

README 至少说明：

1. 场景路径
2. 重建菜单路径
3. 伏击兔的预期行为
4. 建议验证步骤
5. 时间回溯需要重点观察的点

同时完成一次基础回归，确认：

1. `EnemyPatrol` 现有踩踏与死亡能力没有被通用接口改坏
2. `DeadlySurface` 现有杀敌和杀玩家语义没有回归

## 验证计划

### 1. 激活验证

在 `KC038` 场景中验证：

1. 玩家未进入检测半径前，伏击兔保持伪装
2. 玩家进入检测半径后，伏击兔只播放一次激活动画
3. 激活动画期间不会对贴脸玩家造成不公平秒杀

### 2. 普通行为验证

重点验证：

1. 玩家与伏击兔高度接近时，优先使用水平跳
2. 玩家与伏击兔高度差较大时，使用水平小跳
3. 玩家水平基本对齐但垂直差过大时，进入发呆

### 3. 攻击验证

重点验证：

1. 满足攻击阈值后，伏击兔按“前摇 -> 大跳 -> 后摇”执行
2. 攻击方向在前摇结束时锁定
3. 攻击跳跃过程中不实时追踪玩家
4. 只有 `AttackJump` 期间攻击判定区开启

### 4. 交互验证

重点验证：

1. 玩家从顶部踩踏可杀死伏击兔并触发反弹
2. 玩家从侧面或底部接触伏击兔会死亡
3. 玩家进入攻击判定区会死亡
4. 危险地形可击杀伏击兔

### 5. 回溯验证

重点验证：

1. 回溯到 Hidden 时，伏击兔重新变回伪装且不阻挡玩家
2. 回溯到 Activating 时，激活动画、碰撞和伤害状态一致恢复
3. 回溯到 AttackJump 时，位置、速度、朝向和攻击区启用状态一致恢复
4. 回溯到 Dead 前后时，死亡状态与可见性一致恢复

## 风险与控制

### 1. sprite 切图与视觉行不完全对齐

风险：

1. 如果实现时用自动分组，极易把第一行或第五行拆错

控制方式：

1. builder 中手写显式帧数组
2. 首次实现后在文档或代码注释中固定帧顺序

### 2. 玩家现有踩踏入口只识别 EnemyPatrol

风险：

1. 只加新敌人脚本会导致玩家无法踩死伏击兔或总是同归于尽

控制方式：

1. 先做最小通用敌人 resolver
2. 再接入伏击兔

### 3. 攻击判定与主体碰撞区打架

风险：

1. 攻击大跳期间可能同时触发踩踏和攻击命中，导致判定冲突

控制方式：

1. 主体顶部踩踏和攻击判定区职责分离
2. 在验证场景中刻意测试边界接触

### 4. 回溯只恢复位置不恢复判定

风险：

1. 回溯后视觉正常，但仍残留攻击区或错误碰撞状态

控制方式：

1. 把碰撞和攻击区启停纳入快照
2. 在 Hidden、Activating、AttackJump、Dead 四个阶段分别验证

## 建议实现顺序

1. 先补通用敌人接口与 resolver
2. 再生成动画资产和 Animator
3. 再实现 `AmbushRabbitEnemy` 状态机
4. 再搭 Prefab 和攻击判定
5. 再接入回溯
6. 最后补 `KC038` builder、场景和 README

这样做的原因是：

1. 先打通交互语义，避免后面写完敌人却接不进玩家/危险地形
2. 先确定动画资源分组，避免逻辑写完后再返工 Animator
3. 把验证场景放到最后生成，能一次性覆盖完整链路
