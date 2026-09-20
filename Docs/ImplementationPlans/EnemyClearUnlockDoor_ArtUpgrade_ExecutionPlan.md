# EnemyClearUnlockDoor 美术升级执行计划

## 目标

基于 GitHub issue [#60](https://github.com/yaowen2014/BraidReplica/issues/60) 和 [敌人清空开锁门-PRD.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/敌人清空开锁门-PRD.md)，升级 `EnemyClearUnlockDoor.prefab` 的正式视觉表现与门面板状态展示方式，同时保留现有“敌人全部死亡自动开锁”的玩法逻辑与时间回溯兼容性。

本次执行的核心交付结果是：

1. `EnemyClearUnlockDoor.prefab` 不再使用纯占位门体和 `TextMesh` 数字显示。
2. 门体基础样式向 `KeyDoor` / `Door.prefab` 的正式视觉靠拢。
3. 门中央改为 `2 x 3` 的 6 格敌人状态面板。
4. 6 个格位按固定顺序表示“当前死亡数量进度”，并显示存活 / 死亡 / 大叉叠加状态。
5. 门状态、6 格面板状态、时间回溯结果保持一致。

## 当前现状

### 1. 运行时逻辑现状

当前 [EnemyClearUnlockDoor.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/EnemyClearUnlockDoor.cs:1) 的数据模型较简单：

1. 门只有 `lockedVisual`、`unlockedVisual` 和 `remainingCountText` 三类显示引用。
2. 门的显示逻辑以“剩余存活敌人数”驱动，不支持 6 个独立槽位。
3. 门还没有“固定顺序的死亡进度槽位”表达能力。

这意味着当前实现虽然满足“敌人死光后开门”，但不满足 issue #60 对以下能力的要求：

1. 6 格固定敌人状态面板
2. 死亡数量按固定顺序推进的面板
3. 死亡图标与大叉叠加
4. 回溯后死亡进度稳定恢复

### 2. Prefab 结构现状

当前 [EnemyClearUnlockDoor.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Interactables/EnemyClearUnlockDoor.prefab:1) 还是旧占位方案：

1. 根节点下只有 `LockedVisual`、`UnlockedVisual`、`RemainingCount`
2. `LockedVisual` / `UnlockedVisual` 只是不同颜色的占位 Sprite
3. `RemainingCount` 是 `TextMesh`

这与 issue #60 要求的门框、门板、面板容器、6 槽位、死亡大叉等结构存在明显差距。

### 3. Builder 与验证场景现状

当前 [KC021EnemyClearUnlockDoorBuilder.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor/Editor/KC021EnemyClearUnlockDoorBuilder.cs:1) 仍生成旧视觉结构，而且验证场景只摆了 5 个敌人，不符合本次 PRD 的 6 敌人口径。

这会直接影响：

1. 正式 Prefab 生成结果
2. 6 格门面板的验证完整性
3. 死亡进度展示的验证完整性

## 执行原则

1. 优先保留现有“敌人全部死亡自动开锁”的玩法判断，不重写敌人系统。
2. 优先把“固定顺序的死亡数量进度”作为第一约束，而不是把门做成具体敌人身份面板。
3. 视觉结构与显示逻辑同步升级，避免先堆美术节点、后返工数据模型。
4. 验证场景必须与正式口径一致，即按 6 个敌人验证，不接受 5 敌人的过渡方案。

## 实施步骤

### 1. 重构门的数据模型与显示接口

先调整 [EnemyClearUnlockDoor.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/EnemyClearUnlockDoor.cs:1)，把显示驱动从“总数文本”升级为“6 个固定顺序的死亡进度槽位状态”。

计划修改方向：

1. 为门增加 6 槽位所需的引用结构。
2. 每个槽位至少持有：
   1. `Alive` 图标引用
   2. `Dead` 图标引用
   3. `DeadCross` 图标引用
3. 运行时先计算当前总死亡数，再按固定顺序决定前几个槽位显示死亡层。
4. 门是否开锁仍由“全部关联敌人都死亡”判断得出。
5. 原 `remainingCountText` 从正式显示链路退场，不再作为主要展示方式。

本步骤的目标是先让门具备正确的数据表达能力，避免后续美术层级接上后还要回头改驱动模型。

### 2. 明确并固化 6 槽位的死亡进度规则

issue #60 修正后的关键约束不是“6 个格位和 6 个敌人稳定一一对应”，而是“死亡数量变化时，门面板按固定顺序推进”。

因此本次计划默认采用以下口径：

1. 当死亡数量为 `1` 时，固定显示左上角第 `1` 格为 `Dead + DeadCross`。
2. 当死亡数量为 `2` 时，固定显示前 `2` 格为 `Dead + DeadCross`。
3. 格位推进顺序固定为从左到右、从上到下。
4. 无论具体是哪一个敌人死亡，只要总死亡数相同，门面板表现必须相同。

这样做的原因是：

1. 这更符合你确认后的交互语义，即“门的进度条”而不是“敌人身份面板”。
2. 实现更简单，也更不容易在回溯时出现跳位问题。
3. 参考图本质上表达的是死亡数量累计进度，而不是具体敌人身份。

### 3. 重建 EnemyClearUnlockDoor Prefab 的视觉层级

在 [EnemyClearUnlockDoor.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Interactables/EnemyClearUnlockDoor.prefab:1) 上，按正式门结构重建可读层级。

目标结构建议如下：

1. 门根节点
2. 锁定态门框 / 门板视觉
3. 开锁态门框 / 门板视觉
4. 敌人状态面板容器
5. 6 个固定槽位节点
6. 每个槽位下的 `Alive`
7. 每个槽位下的 `Dead`
8. 每个槽位下的 `DeadCross`

这里的重点不是“节点数量多”，而是：

1. 结构必须能清晰表达 issue #60 的视觉语义。
2. 后续调排序、调偏移、调资源引用时，必须保持可维护。

### 4. 复用 Door/KeyDoor 风格与 DeviceSprite 子图

视觉接入分两块处理：

#### 4.1 门体基础样式

参考 [Door.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Interactables/Door.prefab:1) 的 `Border + Panel` 结构和正式门体观感，让 `EnemyClearUnlockDoor` 从当前纯色占位升级为可用正式方案。

#### 4.2 门面板子图

接入 [DeviceSprite.png.meta](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Environment/DeviceSprite.png.meta:381) 中已有子图：

1. `EnemyCountContainer`
2. `EnemyIcon_Alive_01 ~ 06`
3. `EnemyIcon_Dead_01 ~ 06`
4. `EnemyIcon_DeadCross_01 ~ 06`

接入目标：

1. 面板容器显示在门板中央
2. 6 个存活图标按固定 2 列 x 3 行排布
3. 敌人死亡后切换为对应 `Dead` 图标，并显示 `DeadCross`

### 5. 更新锁定态 / 开锁态视觉切换

当前门的视觉切换只是在 `lockedVisual` 和 `unlockedVisual` 两张占位图之间切换。升级后需要同步梳理：

1. 锁定态门体如何显示
2. 开锁态门体如何显示
3. 门面板在锁定态和开锁态下是否都保留
4. 当 `Alive 0 / Dead 6` 时，门体与 6 槽位完成态是否一致

执行口径：

1. 开锁后门必须解除阻挡
2. 开锁后门体视觉必须区别于锁定态
3. 开锁后 6 个格位保持“全部死亡 + 大叉”的完成态，不清空、不退回数字

### 6. 重写 KC021 Builder

同步升级 [KC021EnemyClearUnlockDoorBuilder.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor/Editor/KC021EnemyClearUnlockDoorBuilder.cs:1)，确保生成链与正式实现一致。

计划内容：

1. Builder 生成新的 Prefab 结构，而不是旧的 `TextMesh` 计数门
2. Builder 正确挂接门体视觉、面板容器、6 槽位和各层图标引用
3. Builder 生成的验证场景补足到 6 个敌人
4. Builder 保证门的总目标敌人数与场景内受统计敌人数一致为 `6`

这样做的目的是：

1. 避免手改 Prefab 后 Builder 再把旧结构覆盖回去
2. 保证验证场景和正式 Prefab 使用同一套结构口径

### 7. 重建 KC021 验证场景

验证场景需要从“旧逻辑可用”升级到“issue #60 口径可验证”。

场景调整目标：

1. 场景内固定存在 6 个受门控的敌人
2. 门面板能展示 6 槽位状态
3. 通过击杀顺序可以观察：
   1. `Alive 6 / Dead 0`
   2. `Alive 5 / Dead 1`
   3. `Alive 1 / Dead 5`
   4. `Alive 0 / Dead 6`
4. 回溯后可以观察门重新上锁，以及最后一个死亡格位恢复为存活图标

### 8. 做专项验证

最终验证不只看“门能不能开”，而要覆盖 issue #60 的几个关键风险点：

1. 每次死亡数量变化时，只推进或回退一个固定顺序格位
2. 不出现跳格、乱序或依赖敌人身份的表现
3. 第 6 个敌人死亡后门立即开锁
4. 门开锁后玩家可通过
5. 回溯后门状态与槽位状态一起恢复
6. 中间态观感与参考图基本一致

## 预期修改文件

预计至少会涉及以下文件：

1. [Assets/Common/Scripts/Interactables/EnemyClearUnlockDoor.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/EnemyClearUnlockDoor.cs:1)
2. [Assets/Common/Prefabs/Interactables/EnemyClearUnlockDoor.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Interactables/EnemyClearUnlockDoor.prefab:1)
3. [Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor/Editor/KC021EnemyClearUnlockDoorBuilder.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor/Editor/KC021EnemyClearUnlockDoorBuilder.cs:1)
4. [Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor/Scenes/KC021_EnemyClearUnlockDoor.unity](/mnt/f/UnityProjects/Unity2DDemo/Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor/Scenes/KC021_EnemyClearUnlockDoor.unity:1)

如为支持美术结构生成，需要额外新增或调整辅助节点，也会落在上述 Prefab / Scene / Builder 链路中。

## 主要风险

### 1. 死亡进度推进顺序实现错误

这是本次实现里最需要提前规避的问题。若实现时仍把格位和具体敌人身份绑死，最终结果会偏离你确认后的需求。

对应策略：

1. 显示逻辑只依赖“总死亡数”
2. 槽位推进顺序固定写死为从左到右、从上到下

### 2. Prefab 手工改与 Builder 自动改互相覆盖

如果只手改 Prefab，不改 Builder，后续重建验证场景时旧结构会被重新生成回来。

对应策略：

1. Prefab 与 Builder 同步修改
2. 最终以 Builder 生成结果为准做验证

### 3. 回溯后显示残留

如果槽位显示只是“事件触发切一次”，而不是每次根据敌人现态重算，回溯后很容易残留错误状态。

对应策略：

1. 保持门显示逻辑基于当前敌人状态持续刷新
2. 重点验证回溯时的逐槽位恢复

## 完成标准

本计划执行完成后，应满足以下结果：

1. `EnemyClearUnlockDoor.prefab` 具备正式门体视觉，而不是纯占位色块
2. 门中央存在固定 `2 x 3` 的 6 格敌人状态面板
3. 格位按固定顺序表达总死亡数进度，而不是绑定具体敌人
4. 死亡数量增加时，前序格位依次变为 `Dead + DeadCross`
5. `Alive 0 / Dead 6` 时门自动开锁
6. 回溯后门状态与 6 格状态同步恢复
7. KC021 验证场景可以直接演示 issue #60 要求的完整链路
