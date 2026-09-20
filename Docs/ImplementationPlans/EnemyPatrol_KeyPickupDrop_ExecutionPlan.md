# EnemyPatrol Key Pickup Drop Execution Plan

## 目标

基于 issue [#40](https://github.com/yaowen2014/BraidReplica/issues/40) 和 [巡逻敌人拾取并掉落钥匙-PRD.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/巡逻敌人拾取并掉落钥匙-PRD.md)，为项目扩展一套与现有钥匙系统兼容的“巡逻敌人拾取并掉落钥匙”能力。

本次目标为：

1. 支持 `EnemyPatrol` 自动拾取场景中的 `KeyPickup`
2. 支持敌人在地面、掉落中和空中移动过程中拾取钥匙
3. 支持敌人死亡后把当前持有的同一把钥匙掉回场景
4. 支持掉落后的钥匙被玩家或其他敌人再次拾取
5. 保持 `KeyDoor` 仍然只由玩家持钥开启
6. 保证钥匙持有状态、场景状态和掉落状态能被时间回溯正确恢复

## 当前实现判断

### 1. `KeyPickup` 当前只支持玩家拾取

当前 [KeyPickup.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/KeyPickup.cs) 的拾取逻辑只会解析 `PlayerKeyState`：

1. `TryCollect(...)` 内部只调用 `ResolvePlayerKeyState(...)`
2. 若接触对象不是玩家，就不会触发拾取

这意味着：

1. `EnemyPatrol` 即使接触到钥匙，也不会拾取
2. 当前项目没有“敌人持有钥匙”的状态入口

### 2. 玩家持钥系统是独立状态，而不是钥匙对象自身驱动

当前 [PlayerKeyState.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/PlayerKeyState.cs) 只维护：

1. 是否持有可回溯钥匙
2. 是否持有 `IgnoreTimeRewind` 钥匙
3. 持钥可视反馈

但它并不记录“持有的是哪一把具体钥匙对象”。

这对玩家当前规则足够，但若扩展到敌人持钥并要求“同一把钥匙在场景/敌人/玩家之间流转”，就不够了。

### 3. `KeyPickup` 当前回溯信息不足以覆盖“场景掉落再拾取”

当前 `KeyPickup` 快照只保存：

1. `IsCollected`
2. `ColliderEnabled`
3. `SpriteVisible`

但没有保存：

1. 具体位置
2. 旋转
3. 被谁持有
4. 是否处于场景中还是角色持有中

这意味着一旦引入“敌人死亡掉钥匙回到场景”的流程，仅靠现在的快照结构无法可靠恢复完整历史状态。

### 4. `UsedKeyDrop` 不能直接复用为“敌人掉落钥匙”

当前 [UsedKeyDrop.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/UsedKeyDrop.cs) 是门消耗钥匙后的掉落表现：

1. 它不是 `KeyPickup`
2. 它不会重新参与玩家/敌人的正常拾取流程
3. 它表达的是“已被门使用过的钥匙”，不是“同一把钥匙重新回到场景”

因此本需求不应直接复用 `UsedKeyDrop` 作为敌人掉落后的可拾取钥匙实体。

### 5. `KeyDoor` 当前规则与需求一致，应保持不变

当前 [KeyDoor.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/KeyDoor.cs) 只解析 `PlayerKeyState`：

1. 敌人即使持钥，也不会自动开门
2. 门开启后钥匙消耗逻辑由玩家路径独占

这正符合 issue 40 的边界，本次不需要扩展敌人开门行为。

### 6. 当前敌人 Prefab 已具备较清晰的扩展挂载点

当前 [PatrolEnemy.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Characters/PatrolEnemy.prefab) 已挂载：

1. `EnemyPatrol`
2. `EnemyPatrolAnimationDriver`
3. `RewindableAnimator`

这说明：

1. 敌人逻辑状态、动画状态和回溯链路已经分层
2. 本次新增敌人持钥状态和持钥可视组件时，有明确挂载位置

## 实现原则

1. 同一把钥匙必须始终是同一个 `KeyPickup` 对象在流转
2. 不允许通过“复制一把新钥匙”来模拟敌人掉钥匙
3. 敌人持钥状态和钥匙场景状态都必须进入现有 `IRewindable` 链路
4. 敌人拾钥、掉钥、回溯恢复必须复用现有系统，而不是单独造一套敌人专用钥匙体系
5. `KeyDoor` 保持仅识别玩家持钥
6. 持钥可视反馈与逻辑状态分离，不把可视逻辑塞进 `EnemyPatrol`

## 计划改动范围

### 1. 新增 `EnemyKeyState` 作为敌人持钥状态源

新增：

1. `Assets/Common/Scripts/Characters/EnemyKeyState.cs`

职责：

1. 记录敌人当前是否持钥
2. 记录当前持有的是哪一个 `KeyPickup`
3. 提供 `TryAcquireKey(...)`
4. 提供 `DropHeldKey(...)`
5. 提供 `ClearHeldKey(...)`
6. 作为 `IRewindable` 参与时间回溯

原因：

1. issue 明确建议新增 `EnemyKeyState.cs`
2. 敌人持钥不能只靠 `EnemyPatrol` 上的一个布尔值表达
3. 如果不记录具体 `KeyPickup` 引用，无法保证“同一把钥匙不重复存在”

### 2. 扩展 `KeyPickup` 为“钥匙生命周期真源”

修改：

1. `Assets/Common/Scripts/Interactables/KeyPickup.cs`

处理方向：

1. 扩展拾取对象判定，不只识别 `PlayerKeyState`，同时识别 `EnemyKeyState`
2. 补充“被角色持有”和“回到场景中”两类显式状态切换接口
3. 补充位置与显示状态的回溯信息
4. 让 `KeyPickup` 能表达以下阶段：
   - 场景中未拾取
   - 被敌人持有
   - 掉回场景
   - 被玩家持有
   - 被门消耗

目标：

1. 钥匙对象自身成为单一真源
2. 无论玩家持有还是敌人持有，都不会复制出第二把钥匙
3. 回溯时可回到任意历史阶段

### 3. 为敌人补持钥可视组件

建议新增：

1. `Assets/Common/Scripts/Characters/EnemyHeldKeyVisual.cs`

职责：

1. 在敌人持钥时显示钥匙
2. 在敌人失钥时隐藏钥匙
3. 从场景钥匙同步 sprite / color
4. 与敌人朝向保持一致

处理方式：

1. 参考 [PlayerHeldKeyVisual.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/PlayerHeldKeyVisual.cs)
2. 但不直接复用玩家脚本，避免把玩家 `HandSocket` 语义硬套到敌人
3. 在 `PatrolEnemy.prefab` 上增加明确的敌人钥匙挂点或持钥可视节点

目标：

1. 玩家能清楚看出哪只敌人带着钥匙
2. 可视反馈与逻辑状态同步

### 4. 在 `EnemyPatrol` 中接入拾钥与死亡掉钥

修改：

1. `Assets/Common/Scripts/Characters/EnemyPatrol.cs`

处理方向：

1. 接入 `EnemyKeyState`
2. 支持敌人接触钥匙时自动拾取
3. 支持敌人在空中、掉落中和地面都能拾取
4. 敌人死亡时若持钥，则让当前持有的那一把 `KeyPickup` 回到场景
5. 敌人未持钥死亡时，不做额外掉钥处理

约束：

1. 一只敌人一次最多持有一把钥匙
2. 已持钥敌人不能再次拾取第二把

### 5. 明确“空中死亡掉钥匙”的落地语义

本次不直接复用 `UsedKeyDrop`，也不生成第二把钥匙。

建议实现方向：

1. 优先让原 `KeyPickup` 回到敌人死亡位置
2. 为其提供最小可用的掉落能力，使其能够回到可拾取位置
3. 若直接给 `KeyPickup` 增加物理掉落成本过高，则使用“落到合理地面点”的确定性放置方案

不允许：

1. 钥匙永久悬浮在空中
2. 钥匙掉落后不可达
3. 钥匙丢失

### 6. 保持 `KeyDoor` 玩家独占规则不变

本次不修改：

1. `Assets/Common/Scripts/Interactables/KeyDoor.cs`

原因：

1. 当前只识别 `PlayerKeyState` 的逻辑已经满足需求
2. 本次不扩展敌人使用钥匙开门

### 7. 补充敌人持钥回溯链路验证

由于本需求的核心风险是“钥匙对象状态”和“敌人持钥状态”分裂，因此实现后必须验证：

1. 回溯到敌人拾取前，钥匙回到场景原位
2. 回溯到敌人持有阶段，钥匙从地面消失并显示在敌人身上
3. 回溯到敌人死亡掉钥后，钥匙再次回到场景
4. 不出现“敌人持有一把，场景里还有同一把”的重复状态

### 8. 新增专用 Knowledge Check

issue 建议目录为：

1. `Assets/KnowledgeChecks/Checks/KC035_EnemyKeyPickupDrop/`

但当前项目中已经存在：

1. [KC035_StaticBackgroundImage](/mnt/f/UnityProjects/Unity2DDemo/Assets/KnowledgeChecks/Checks/KC035_StaticBackgroundImage)

因此本次不应继续使用 `KC035` 编号。

建议改为下一个可用编号：

1. `Assets/KnowledgeChecks/Checks/KC036_EnemyKeyPickupDrop/`

验证内容应覆盖：

1. 地面拾钥
2. 空中拾钥
3. 敌人死亡掉钥
4. 玩家拾回并开门
5. 其他敌人再次拾钥
6. 全流程时间回溯

## 建议实现顺序

### 第一阶段：状态模型打通

1. 新增 `EnemyKeyState`
2. 扩展 `KeyPickup` 的状态流转和拾取对象判定
3. 明确钥匙对象与敌人持钥状态之间的引用关系

目标：

1. 先把“敌人真的能持有同一把钥匙”做通
2. 先不急着做完整掉落演出

### 第二阶段：死亡掉钥与场景回归

1. 在 `EnemyPatrol` 中接入死亡掉钥
2. 完成空中死亡时的掉落/落地语义
3. 保证掉落后的钥匙再次可拾取

目标：

1. 跑通“敌人带走钥匙 -> 击杀敌人 -> 钥匙回场景”主路径

### 第三阶段：持钥可视反馈

1. 新增 `EnemyHeldKeyVisual`
2. 调整 `PatrolEnemy.prefab` 的挂点与可视节点
3. 同步朝向与显隐

目标：

1. 保证设计和测试能清楚看到敌人是否持钥

### 第四阶段：时间回溯与专用验证

1. 为钥匙场景状态和敌人持钥状态补全回溯快照
2. 建立 `KC036_EnemyKeyPickupDrop`
3. 补齐 issue 验收用例

目标：

1. 把最容易错乱的回溯链路收敛稳定

## 不包含内容

本次不包含：

1. 敌人使用钥匙开门
2. 一只敌人同时持有多把钥匙
3. 玩家不击杀直接从敌人身上夺钥匙
4. 新增背包 UI、HUD、专用音效或复杂粒子演出
5. 扩展除 `EnemyPatrol` 以外的新敌人类型

## 验证计划

### 1. 敌人拾钥基础验证

1. 地面巡逻敌人接触钥匙，确认立即拾取
2. 已持钥敌人再接触第二把钥匙，确认不会重复持有

### 2. 空中拾钥验证

1. 敌人走出平台下落时接触钥匙，确认可拾取
2. 敌人被发射或击飞过程中接触钥匙，确认可拾取

### 3. 敌人死亡掉钥验证

1. 未持钥敌人死亡，不会额外掉出钥匙
2. 持钥敌人地面死亡，钥匙回到场景并可再次拾取
3. 持钥敌人空中死亡，钥匙不会悬空不可达

### 4. 玩家与门系统兼容验证

1. 玩家击杀持钥敌人后能重新拾回钥匙
2. 玩家拿回钥匙后仍能正常开启 `KeyDoor`
3. 敌人持钥接触 `KeyDoor` 时不会自动开门

### 5. 再次流转验证

1. 另一只敌人可以再次拾取掉落后的钥匙
2. 钥匙在“场景 -> 敌人 -> 场景 -> 玩家 -> 门消耗”路径中不会重复存在

### 6. 时间回溯验证

1. 回溯到敌人拾钥前，钥匙回到原始场景位置
2. 回溯到敌人持钥中，钥匙只显示在敌人身上
3. 回溯到敌人死亡掉钥后，钥匙重新显示在场景中
4. 全流程不出现状态重复、丢失或错位
