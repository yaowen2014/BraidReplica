# 巡逻敌人动画增强 PRD

## 1. 需求名称

巡逻敌人动画增强

## 2. 背景

当前项目中的巡逻敌人使用预制体 [Assets/Common/Prefabs/Characters/PatrolEnemy.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Characters/PatrolEnemy.prefab)，并挂载了现有 Animator Controller [Assets/Generated/EnemyMove/Enemy.controller](/mnt/f/UnityProjects/Unity2DDemo/Assets/Generated/EnemyMove/Enemy.controller)。

现状存在以下问题：

1. 巡逻敌人当前只有单一 `Move` 状态，对应动画资源为 [Assets/Generated/EnemyMove/Clips/EnemyMove.anim](/mnt/f/UnityProjects/Unity2DDemo/Assets/Generated/EnemyMove/Clips/EnemyMove.anim)。
2. 敌人移动动画仍使用旧的敌人移动资源，不对应你新提供的 `EnemyRunSprite`。
3. 敌人没有 `Air` 动画，离地、掉落、被发射时缺少与状态匹配的视觉表现。
4. 敌人没有 `Die` 动画，且当前 [Assets/Common/Scripts/Characters/EnemyPatrol.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/EnemyPatrol.cs) 的 `Die()` 逻辑会立即关闭刚体模拟、禁用碰撞并隐藏 Sprite，导致死亡后直接消失。

你已经在 `Assets/Images/Character/PatrolEnemy/` 中新增了三张已完成切图的雪碧图：

1. [Assets/Images/Character/PatrolEnemy/EnemyRunSprite.png](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Character/PatrolEnemy/EnemyRunSprite.png)
2. [Assets/Images/Character/PatrolEnemy/EnemyDieSprite.png](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Character/PatrolEnemy/EnemyDieSprite.png)
3. [Assets/Images/Character/PatrolEnemy/EnemyAirSprite.png](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Character/PatrolEnemy/EnemyAirSprite.png)

本需求需要基于这三张资源，增强巡逻敌人的动画状态与死亡表现，同时保持与现有巡逻、踩踏击杀、炮弹击杀、时间回溯逻辑兼容。

## 3. 目标

1. 巡逻敌人在地面正常巡逻时播放新的 `Run` 动画。
2. 巡逻敌人在浮空、下落、被发射等离地状态下播放 `Air` 动画。
3. 巡逻敌人新增 `Die` 动画，并在死亡后保留可见表现，而不是立即消失。
4. 巡逻敌人死亡后参考玩家死亡表现，以抛物线方式掉出屏幕外。
5. 在保持现有玩法手感的前提下，保证时间回溯对敌人动画与死亡离场状态可正确恢复。

## 4. 用户故事

1. 作为关卡设计者，我希望巡逻敌人在正常移动、浮空和死亡时有不同的动画表现，以提升角色状态可读性。
2. 作为玩家，我希望能够一眼分辨敌人当前是在地面巡逻、空中掉落还是已经死亡，从而更准确地理解交互结果。
3. 作为系统维护者，我希望新动画状态接入后不破坏现有敌人巡逻、碰撞、踩踏、炮弹击杀与时间回溯逻辑。
4. 作为关卡设计者，我希望已经使用 `PatrolEnemy.prefab` 的关卡自动获得新的动画和死亡表现，而不需要逐场景手工替换。

## 5. 当前对象定义

### 5.1 巡逻敌人

当前巡逻敌人由 [Assets/Common/Prefabs/Characters/PatrolEnemy.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Characters/PatrolEnemy.prefab) 提供，核心行为逻辑在 [Assets/Common/Scripts/Characters/EnemyPatrol.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/EnemyPatrol.cs)。

### 5.2 敌人可视节点

当前敌人的 SpriteRenderer 位于 prefab 的 `Visual` 子节点上，动画也应继续驱动该节点上的 `m_Sprite`，不改动节点层级。

### 5.3 当前控制器

当前控制器 [Assets/Generated/EnemyMove/Enemy.controller](/mnt/f/UnityProjects/Unity2DDemo/Assets/Generated/EnemyMove/Enemy.controller) 只有一个 `Move` 状态，默认即进入该状态。

## 6. 资源输入

以下资源已切好子图，本次不要求重命名：

1. `EnemyRunSprite.png`
   当前共 `16` 帧
2. `EnemyDieSprite.png`
   当前共 `8` 帧
3. `EnemyAirSprite.png`
   当前共 `13` 帧

资源路径统一位于：

`Assets/Images/Character/PatrolEnemy/`

## 7. 核心规则

1. `Run` 动画必须改为使用 `EnemyRunSprite` 的全部子图。
2. `Air` 动画必须在敌人离地时播放，而不是继续播放地面巡逻动画。
3. `Die` 动画必须在敌人死亡后进入，并保留敌人可见。
4. 敌人死亡后不得立即隐藏 Sprite。
5. 敌人死亡后需要以抛物线方式离场，视觉目标参考玩家死亡后的坠落表现。
6. 现有敌人左右朝向仍沿用 `SpriteRenderer.flipX` 机制，不为左右方向制作两套动画。
7. 本次不要求重构敌人巡逻 AI，只增强状态识别、动画和死亡表现。

## 8. 功能需求

### 8.1 Run 动画替换

需要将巡逻敌人的地面移动动画替换为 `EnemyRunSprite` 对应的子图序列。

要求：

1. `Run` 动画按 `EnemyRunSprite` 当前切图顺序播放。
2. `Run` 动画循环播放。
3. 巡逻敌人在地面正常巡逻时默认播放 `Run`。
4. 新的 `Run` 动画接入后，不应再引用旧的 `EnemyMove_Transparent` 资源。

### 8.2 Air 动画新增

需要新增 `Air` 动画，使用 `EnemyAirSprite` 对应的子图序列。

要求：

1. 当敌人处于离地状态时播放 `Air`。
2. 典型触发场景包括：
   1. 被炮管发射后的飞行阶段
   2. 从平台边缘走空后的下落阶段
   3. 死亡后抛物线离场的空中阶段
3. 敌人重新获得地面支撑且未死亡时，应从 `Air` 回到 `Run`。

### 8.3 Die 动画新增

需要新增 `Die` 动画，使用 `EnemyDieSprite` 对应的子图序列。

要求：

1. 敌人进入死亡流程后立即切换到 `Die`。
2. `Die` 状态优先级高于 `Run` 和 `Air`。
3. `Die` 动画播放期间敌人保持可见。
4. `Die` 动画可与抛物线离场并行，不要求播放完后再开始下坠。

### 8.4 Animator Controller 扩展

需要扩展或重构 [Assets/Generated/EnemyMove/Enemy.controller](/mnt/f/UnityProjects/Unity2DDemo/Assets/Generated/EnemyMove/Enemy.controller)，从当前单状态控制器升级为至少包含以下状态：

1. `Run`
2. `Air`
3. `Die`

要求：

1. `Run` 作为默认地面状态。
2. Controller 中新增必要参数，用于驱动：
   1. 是否死亡
   2. 是否在地面 / 是否浮空
3. 状态切换逻辑应简洁明确，不引入无关状态。

### 8.5 巡逻敌人动画状态驱动

需要为巡逻敌人提供 Animator 参数驱动能力，使其根据实际物理状态切换动画。

要求：

1. 地面移动时进入 `Run`
2. 离地时进入 `Air`
3. 死亡后进入 `Die`
4. 朝向翻转继续由现有 `spriteRenderer.flipX` 驱动，不新增 Animator 左右分支

建议：

1. 为巡逻敌人新增独立动画驱动脚本，职责类似玩家动画驱动脚本。
2. 尽量不要把 Animator 参数更新全部直接塞进 `EnemyPatrol` 的移动逻辑中。

### 8.6 死亡表现增强

当前 `EnemyPatrol.Die()` 会直接停止模拟并隐藏 Sprite，本次需要改为“保留死亡表现并离场”。

目标行为：

1. 敌人被踩死或被炮弹击杀后，不立即消失。
2. 敌人进入 `Die` 动画。
3. 敌人失去正常交互能力后，以抛物线方式掉出屏幕外。

要求：

1. 死亡后应关闭对玩家和地形的正常伤害/阻挡交互，避免“死尸仍可伤人”或“死尸仍当作活体巡逻”。
2. 敌人死亡后保留可见 Sprite，直到离场完成或被统一回收。
3. 抛物线离场表现应接近玩家死亡时的视觉观感，即有明确的飞出/下坠轨迹，而不是原地消失。
4. 若死亡表现依赖 Rigidbody2D，应允许在死亡后继续由物理驱动一段时间，而不是立即 `simulated = false`。
5. 死亡后离场过程应与回溯系统兼容。

### 8.7 与现有击杀逻辑兼容

以下既有击杀入口必须继续生效：

1. 玩家踩踏巡逻敌人
   参考 [Assets/KnowledgeChecks/Checks/KC002_TimeRewind/Scripts/KC002StompEnemy.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/KnowledgeChecks/Checks/KC002_TimeRewind/Scripts/KC002StompEnemy.cs)
2. 炮弹命中巡逻敌人
3. 其他调用 `EnemyPatrol.Die()` 的入口

要求：

1. 各入口仍然统一走敌人死亡链路。
2. 新动画与离场表现必须建立在统一死亡链路上，而不是每种击杀来源各做一套表现。

## 9. 与时间回溯的关系

本需求必须兼容当前 `IRewindable` / `RewindBuffer` 机制。

要求：

1. 敌人的位置、速度、可见性、死亡状态、是否存在于时间线中，回溯后应恢复一致。
2. 敌人若处于死亡离场中途，回溯后应回到对应历史状态，而不是固定回到“活着”或“已消失”。
3. 敌人的动画状态应与历史物理状态一致，避免出现回溯后动画和碰撞不一致。
4. 不允许因为新增动画状态而破坏现有 `EnemyPatrol` 的 snapshot 应用逻辑。

## 10. 成功判定标准

1. 巡逻敌人在地面巡逻时播放新的 `Run` 动画。
2. 巡逻敌人在离地状态下播放 `Air` 动画。
3. 巡逻敌人在死亡后播放 `Die` 动画，而不是立即隐藏。
4. 巡逻敌人死亡后会以抛物线方式离场。
5. 已有使用 `PatrolEnemy.prefab` 的场景无需手工换 prefab，即可获得新表现。
6. 玩家踩敌人、炮弹打敌人、时间回溯等现有玩法不被破坏。

## 11. 验证要求

至少验证以下场景：

1. 巡逻敌人在平地巡逻时持续播放 `Run`。
2. 巡逻敌人从平台边缘走空时切换到 `Air`。
3. 被 `CannonSpawner` 发射出来的敌人在飞行阶段播放 `Air`。
4. 玩家踩死巡逻敌人后，敌人进入 `Die` 并抛物线离场。
5. 炮弹击杀巡逻敌人后，敌人进入 `Die` 并抛物线离场。
6. 回溯发生在敌人巡逻中、浮空中、死亡离场中时，状态都能正确恢复。

## 12. 实现范围

本需求预期影响范围包括：

1. 巡逻敌人 Animator Controller 更新
2. 巡逻敌人动画 clip 更新与新增
3. 巡逻敌人动画状态驱动逻辑新增
4. 巡逻敌人死亡表现逻辑调整
5. `PatrolEnemy.prefab` 动画接入与参数配置更新

## 13. 非目标

1. 不重命名 `EnemyRunSprite`、`EnemyDieSprite`、`EnemyAirSprite` 的子图。
2. 不新增敌人攻击、受击、待机等更多动画状态。
3. 不重构现有巡逻路径算法与边缘行为算法。
4. 不修改玩家动画系统。
5. 不要求本期给不同敌人类型统一做通用动画框架，优先覆盖 `PatrolEnemy`。

## 14. 建议输出资源

建议生成或更新如下资源：

1. `Assets/Generated/EnemyMove/Clips/EnemyRun.anim`
2. `Assets/Generated/EnemyMove/Clips/EnemyAir.anim`
3. `Assets/Generated/EnemyMove/Clips/EnemyDie.anim`
4. `Assets/Generated/EnemyMove/Enemy.controller`

若继续沿用旧 `EnemyMove.anim` 路径，也可以直接重绑其内容为新的 `Run` 动画，但最终控制器中的状态语义需要清晰对应 `Run / Air / Die`。

## 15. 当前默认假设

1. `PatrolEnemy.prefab` 继续作为巡逻敌人的共享资源入口。
2. `Run`、`Air`、`Die` 都直接使用当前切好的全部子图。
3. 敌人的朝向翻转继续依赖 `SpriteRenderer.flipX`。
4. 敌人的死亡抛物线表现参考玩家死亡掉出屏幕的观感，而不是完全复用玩家控制逻辑。
5. 本次目标是“增强动画与死亡表现”，不是“重做敌人行为系统”。
