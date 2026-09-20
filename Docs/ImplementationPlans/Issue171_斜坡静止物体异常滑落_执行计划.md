# Issue #171：斜坡静止物体异常滑落执行计划

## 对应需求

- GitHub Issue：[#171 斜坡上静止的开启重力物体会异常滑落](https://github.com/yaowen2014/BraidReplica/issues/171)
- 目标：对象在可停留斜坡上没有主动移动或跳跃意图时保持静止；移动、跳跃、掉落、死亡和贴墙下落仍保持各自原有行为。

## 设计结论

本问题不采用“一种高摩擦材质覆盖所有对象”的方案。`PhysicsMaterial2D` 的摩擦会对所有接触生效，既会影响斜坡静止，也会影响主动移动、斜坡行走和接触竖直墙面后的下落。

对象按控制模型分为两类：

| 对象 | 防滑方案 | 原因 |
| --- | --- | --- |
| `Key`、`UsedKey` | 高摩擦物理材质 | 物理道具没有持续写入移动速度；材质能在静止时自然抵抗沿坡重力分量。 |
| `AmbushRabbitEnemy` | 接地状态驱动的重力/速度控制 | 有待机、蓄力、跳跃、攻击和死亡等明确状态，必须只在静止接地状态防滑。 |
| `PatrolEnemy` | 接地状态驱动的斜坡移动控制 | AI 持续写入水平速度；需要由脚本计算沿坡速度，而非让高摩擦同时影响移动和贴墙接触。 |

`Door.prefab` 的 `Rigidbody2D` 为 Static。其序列化数据中的 `gravityScale: 1` 不参与实际重力模拟，因此不属于本 Issue 范围。

`PlayerController` 已有同类但不可直接复用的机制：在底部接地且未起跳时关闭重力，并用地面法线计算沿坡垂直速度。玩家还包含输入、攀爬、平台补偿、起跳和回溯等专用规则；本次只借鉴其控制原则，不抽取或复制其控制器代码。

## 已确认的现状

1. 通用地形碰撞体使用 `Assets/Common/PhysicsMaterials/NoFriction.physicsMaterial2D`，摩擦系数为 `0`。
2. `Key.prefab` 与 `UsedKey.prefab` 的实体碰撞体未配置 `PhysicsMaterial2D`。
3. `Assets/Common/PhysicsMaterials/MaxFriction.physicsMaterial2D` 当前未被引用，且实际配置为摩擦 `0`、弹性 `0.3`，不符合其名称和道具防滑用途。
4. `AmbushRabbitEnemy` 激活后会启用重力；其回溯快照已记录 `GravityScale`、线速度和状态。
5. `PatrolEnemy` 始终由 AI 写入水平速度，但目前没有像 Player 一样基于斜坡法线同步垂直速度或在接地期间抑制重力切向分量。

## 实现范围

### 本次包含

1. 为 Key 与 UsedKey 配置高摩擦、零弹性的实体碰撞材质。
2. 在 AmbushRabbit 的静止接地状态中临时抑制重力造成的沿坡滑落。
3. 在 PatrolEnemy 的接地巡逻状态中接管沿坡速度并抑制重力切向分量。
4. 为涉及动态修改重力的角色补全回溯快照状态。
5. 增加同时覆盖静止、防滑、移动、跳跃和贴墙下落的验证场景。

### 本次不包含

1. 不修改 `NoFriction` 地形材质，不改变 Player 的既有斜坡手感。
2. 不为 AmbushRabbit 或 PatrolEnemy 的碰撞体配置全程高摩擦。
3. 不修改 Key 的拾取 Trigger；仅处理实体碰撞体。
4. 不为 Door 或其他 Static Rigidbody2D 增加防滑逻辑。
5. 不抽取或重写 `PlayerController` 的整套移动控制器。

## 详细执行步骤

### 1. 为物理道具配置高摩擦

修正 `Assets/Common/PhysicsMaterials/MaxFriction.physicsMaterial2D`：

1. 设置高摩擦、零弹性。
2. 使用“取最大值”的摩擦组合模式，使道具接触 `NoFriction` 地形时仍能获得道具侧的抗滑摩擦。
3. 保留资源与 GUID，不创建重复材质。

仅将该材质分配给：

| 预制体 | 目标碰撞体 | 不修改内容 |
| --- | --- | --- |
| `UsedKey.prefab` | 根节点实体 `BoxCollider2D` | 掉落、回溯、角色碰撞忽略逻辑。 |
| `Key.prefab` | 非 Trigger 的实体 `BoxCollider2D` | 拾取用 Trigger 的碰撞层和材质。 |

高摩擦道具仍需验证贴墙下落：道具未主动向墙施压时应正常下落；若存在明确的推墙玩法，再按该玩法单独评估摩擦值。

### 2. AmbushRabbit：仅在静止接地状态防滑

在 `AmbushRabbitEnemy` 内增加清晰的“静止接地防滑”判定，不新建脱离状态机的通用组件。

1. 只有在已确认有地面支撑，且处于静止地面状态时，临时将刚体重力设为 `0` 并清除沿坡的被动速度。
2. 预计纳入：`ActiveIdle`、`AttackWindup`，以及确认已落地的 `AttackRecovery`。
3. `HorizontalJump`、`SmallHorizontalJump`、`AttackJump` 与死亡抛射必须始终恢复 `activeGravityScale`，不得被防滑逻辑接管。
4. 在状态切换、起跳、失去地面支撑和死亡时，立即恢复 `activeGravityScale`，并保留原有发射速度。
5. 继续使用现有快照中的 `GravityScale`、线速度、状态和接地相关字段，确保任意回溯落点恢复到正确的防滑/重力状态。

### 3. PatrolEnemy：接地时由 AI 控制沿坡速度

在 `EnemyPatrol` 的普通存活巡逻流程中加入 Player 同等原则的轻量实现：

1. 当检测到可行走地面支撑时，根据地面法线把 AI 目标水平速度投影为匹配的垂直沿坡速度。
2. 在该接地巡逻期间暂时关闭刚体重力，防止物理步之间重新引入沿坡的被动下滑。
3. 当失去地面支撑、进入死亡抛射、炮管弹射或其他空中状态时，立即恢复默认重力，让其继续原有的空中物理。
4. 若 PatrolEnemy 进入无主动速度的等待/暂停状态，沿用同一接地控制，使其保持静止而不滑落。
5. 在回溯快照中补充并恢复 `GravityScale`，避免结束回溯后以错误重力状态继续模拟。

### 4. 检查运行时路径与场景覆盖

1. 检查 Key 释放与 UsedKey 掉落路径，确认不会在运行时替换实体碰撞体的 `sharedMaterial`。
2. 检查 AmbushRabbit 的激活、起跳、攻击跳跃、落地和死亡路径，确认每条路径都会恢复或保持正确的重力。
3. 检查 PatrolEnemy 的巡逻、转向、斜坡边缘、落下、撞墙、死亡和炮管弹射路径。
4. 扫描主场景和验证场景的 Key/UsedKey Collider 材质覆盖，修复绕过预制体配置的无材质覆盖；角色行为由脚本统一生效，无需在场景逐个设置。

### 5. 新增斜坡验证场景

新增独立知识检查场景，至少包含 `10.893°` 与 `25°` 斜坡，并提供可重复观察的诊断输出。

1. `Key`、`UsedKey`：静止于斜坡中段，记录固定时间内的沿坡位移，并验证离开斜坡后正常掉落。
2. `AmbushRabbit`：验证静止接地、攻击蓄力、攻击跳跃上升段、下降段、落地恢复与死亡抛射。
3. `PatrolEnemy`：验证斜坡上巡逻、测试专用静止状态、失去支撑后的下落、撞墙后的正常下滑，以及死亡抛射。
4. 输出初始/最终位置、速度、重力值、当前状态与最大沿坡位移；必要时保留 Game View 截图。

## 验证与回归检查

1. Key 与 UsedKey 的实体碰撞体引用 `MaxFriction`；Key 的拾取 Trigger 保持不变。
2. Key 与 UsedKey 在测试斜坡静止时无可见下滑，离开支撑面后正常受重力下落。
3. AmbushRabbit 在静止接地状态不滑；攻击跳跃和死亡抛射的水平、垂直速度与重力保持正确。
4. PatrolEnemy 可沿斜坡正常巡逻；无主动速度时不滑；离开斜坡或进入空中状态后正常受重力。
5. AmbushRabbit、PatrolEnemy 在竖直墙面接触时不出现由高摩擦造成的异常挂墙或下滑减速。
6. 回溯停在角色的接地、跳跃或空中状态时，重力值、速度和状态与历史帧一致。
7. Player 在斜坡上的行走、静止、跳跃及离开斜坡后的重力恢复不回归。
8. 对本次修改文件执行 Unity 编译检查与范围限定的 `git diff --check`。

## 预计改动文件

1. `Assets/Common/PhysicsMaterials/MaxFriction.physicsMaterial2D`
2. `Assets/Common/Prefabs/Interactables/UsedKey.prefab`
3. `Assets/Common/Prefabs/Interactables/Key.prefab`
4. `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs`
5. `Assets/Common/Scripts/Characters/EnemyPatrol.cs`
6. `Assets/KnowledgeChecks/Checks/KC055_SlopeStaticObjectValidation/Editor/KC055SlopeStaticObjectBuilder.cs`
7. `Assets/KnowledgeChecks/Checks/KC055_SlopeStaticObjectValidation/Scripts/KC055SlopeStaticObjectDiagnostics.cs`
8. `Assets/KnowledgeChecks/Checks/KC055_SlopeStaticObjectValidation/Scenes/KC055_SlopeStaticObjectValidation.unity`

## 风险与注意事项

1. Key/UsedKey 的高摩擦仍会改变其所有接触；必须验证竖直墙面下落与被角色推动的表现。
2. AmbushRabbit 的防滑判定不得覆盖任何起跳帧，否则会吞掉攻击跳跃的初始垂直速度。
3. PatrolEnemy 的沿坡速度必须以地面法线和当前 AI 目标速度计算，不能只把 `gravityScale` 设为 `0`，否则无法自然上下坡。
4. 动态修改 `gravityScale` 的角色必须将该值纳入回溯快照；否则停止回溯时可能出现重力状态与位置/速度不一致。
5. 斜坡与平台边缘交界处需要验证接地/失地切换，避免重力开关抖动或单帧悬停。

## 完成标准

1. Key 与 UsedKey 在可停留斜坡上静止时不再可见滑落，且空中掉落保持正常。
2. AmbushRabbit 仅在静止接地状态防滑；所有跳跃和死亡空中状态保持原有物理。
3. PatrolEnemy 在斜坡上能稳定巡逻、在无主动速度时不滑，并在离开支撑面后正常下落。
4. 角色贴墙下落不受“全程高摩擦”副作用影响。
5. 时间回溯能正确恢复角色的重力、速度和状态。
