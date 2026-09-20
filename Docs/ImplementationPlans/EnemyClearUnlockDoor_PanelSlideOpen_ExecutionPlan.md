# EnemyClearUnlockDoor 门板下滑开门效果执行计划

## 目标

将 [EnemyClearUnlockDoor.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Interactables/EnemyClearUnlockDoor.prefab:1) 的开门表现调整为与 `KeyDoor` 一致的视觉语义：

1. 开门后不再简单切换“锁定态 / 开锁态”整张贴图。
2. 门框保持不动。
3. 门板部分向下移动。
4. 低于门框底部的门板内容通过遮罩直接裁切。
5. 门中央的敌人计数面板需要跟随门板一起下移。

本次仅调整 `EnemyClearUnlockDoor` 的开门视觉实现和相关 prefab / builder 结构，不改变“敌人全部死亡后解锁”的玩法判定口径。

## 当前问题

当前 [EnemyClearUnlockDoor.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/EnemyClearUnlockDoor.cs:1) 的开门视觉仍然是基于：

1. `lockedVisual`
2. `unlockedVisual`
3. `blockingCollider`

也就是门解锁时只做显示切换，不存在真正的门板位移动画。

这与目标表现不一致，主要差距有：

1. 门框和门板没有形成可分离的运动层。
2. 门板不会向下滑出。
3. 超出门框底部的区域不会被裁切。
4. 门中央计数面板也没有挂在可移动门板层上。

## 参考基线

本次实现将直接参考 [KeyDoor.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/KeyDoor.cs:1) 已有的门板运动模型：

1. 缓存门板关闭位置和打开位置。
2. 开门后仅关闭阻挡碰撞。
3. 视觉上通过逐帧下移 `Panel` 节点实现开门。
4. 通过 `SpriteMask` 让门板移出门框后被裁切。
5. 时间回溯时记录并恢复门板当前位置。

`EnemyClearUnlockDoor` 的目标不是完全复刻 `KeyDoor` 的所有逻辑，而是复用同一套开门视觉结构和运动语义。

## 执行原则

1. 优先复用 `KeyDoor` 已验证过的“门板下滑 + 遮罩裁切”结构，而不是再设计一套新的门体动画模型。
2. 门的解锁判断继续由当前 `trackedEnemies` / `trackAllSceneEnemies` 统计逻辑驱动，不借这次调整改玩法条件。
3. 门板上的敌人进度面板属于门板内容，必须和门板一起运动，不能独立悬浮。
4. Prefab、脚本、Builder 三处同步调整，避免 Builder 重新生成后把新结构覆盖掉。
5. 时间回溯兼容性必须保留，不能出现回溯后碰撞状态和门板位置不同步。

## 实施步骤

### 1. 重构 EnemyClearUnlockDoor 的视觉层级引用

先调整 [EnemyClearUnlockDoor.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Interactables/EnemyClearUnlockDoor.prefab:1) 的结构，使其具备和 `KeyDoor` 对齐的分层：

1. `Border`
2. `Panel`
3. `PanelMask`

其中：

1. `Border` 保持静止，作为门框。
2. `Panel` 作为唯一可移动门板根节点。
3. 原本位于门板上的计数容器 `EnemyCountContainer` 需要成为 `Panel` 的子节点。
4. `Panel` 及其子节点都需要使用 `SpriteMaskInteraction.VisibleInsideMask`。

这样可以保证门板和计数面板作为一个整体一起下移，并且统一受门框可视区域裁切。

### 2. 调整 EnemyClearUnlockDoor.cs 的开门表现模型

调整 [EnemyClearUnlockDoor.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/EnemyClearUnlockDoor.cs:1) 的视觉驱动方式：

1. 去掉当前依赖 `lockedVisual` / `unlockedVisual` 显隐切换来表达开门的主逻辑。
2. 改为持有：
   1. `borderRenderer`
   2. `panelRenderer` 或 `panelTransform`
   3. `blockingCollider`
   4. 门板运动参数，例如 `openDuration`
3. 参考 `KeyDoor` 缓存：
   1. 关闭态门板 `localY`
   2. 打开态门板 `localY`
   3. 门板移动速度
4. 当门满足解锁条件时：
   1. `IsUnlocked = true`
   2. 立即关闭阻挡碰撞
   3. 逐帧将 `Panel` 向目标打开位置下移
5. 当门重新锁上或回溯恢复时：
   1. 碰撞状态恢复
   2. `Panel` 回到对应位置

### 3. 保留并接入当前敌人进度显示

本次不是重做敌人计数逻辑，而是把现有进度显示挂接到新的门板结构上：

1. `aliveSlotRenderers`
2. `deadSlotRenderers`
3. `deadCrossSlotRenderers`

这些 renderer 仍由当前死亡数量逻辑驱动，但它们所在的节点需要跟随 `Panel` 一起移动。

预期效果是：

1. 门关闭时，敌人计数面板正常显示在门中央。
2. 门打开时，敌人计数面板和门板一起向下滑出。
3. 超出门框底部后，计数面板也会被遮罩裁切。

### 4. 引入门板位置的状态记录与回溯恢复

为了保持和 `KeyDoor` 一样的时间回溯稳定性，需要给 `EnemyClearUnlockDoor` 增加门板位置状态记录。

计划做法：

1. 如果当前门脚本尚未接入 `IRewindable` 的门板位置记录，则补齐对应 snapshot 数据。
2. Snapshot 至少记录：
   1. `IsUnlocked`
   2. `blockingCollider.enabled`
   3. `Panel.localPosition.y`
3. 回放、回退时直接恢复门板当前位置，而不是只恢复最终开关状态。

这样可以避免：

1. 回溯时门已经重新锁上，但门板仍停在半开位置。
2. 或者门板复位了，但碰撞器状态还停留在打开态。

### 5. 同步重写 KC021 Builder 生成结构

更新 [KC021EnemyClearUnlockDoorBuilder.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor/Editor/KC021EnemyClearUnlockDoorBuilder.cs:1)，使 Builder 生成的新 prefab 结构与脚本引用一致。

具体包括：

1. 生成 `Border`
2. 生成 `Panel`
3. 生成 `PanelMask`
4. 将 `EnemyCountContainer` 和 6 个槽位挂到 `Panel` 下
5. 挂接新的 `borderRenderer` / `panelRenderer` / `blockingCollider` 等脚本引用
6. 移除旧的 `lockedVisual` / `unlockedVisual` 生成依赖

这样能保证：

1. 正式 prefab 和 KC021 验证场景来自同一套结构
2. 后续重新 Build 不会把新门体结构覆盖回旧方案

### 6. 回归验证

完成实现后需要在 `KC021_EnemyClearUnlockDoor` 中重点验证以下结果：

1. 初始状态下门框静止，门板完整显示在门框内。
2. 击杀全部目标敌人后，阻挡碰撞立即关闭。
3. 门板向下移动，而不是整门切图切换。
4. 门板低于门框底部的部分被 `PanelMask` 裁切。
5. 门中央 6 格敌人状态面板跟随门板一起移动并一起被裁切。
6. 时间回溯时，门板位置、碰撞状态、敌人进度状态都能一致恢复。

## 预期修改文件

预计至少涉及以下文件：

1. [Assets/Common/Scripts/Interactables/EnemyClearUnlockDoor.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/EnemyClearUnlockDoor.cs:1)
2. [Assets/Common/Prefabs/Interactables/EnemyClearUnlockDoor.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Interactables/EnemyClearUnlockDoor.prefab:1)
3. [Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor/Editor/KC021EnemyClearUnlockDoorBuilder.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor/Editor/KC021EnemyClearUnlockDoorBuilder.cs:1)
4. [Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor/Scenes/KC021_EnemyClearUnlockDoor.unity](/mnt/f/UnityProjects/Unity2DDemo/Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor/Scenes/KC021_EnemyClearUnlockDoor.unity:1)

## 风险与注意事项

### 1. 只改 Prefab 不改 Builder，会被重新覆盖

如果这次只手改 prefab，而不更新 Builder，那么后续执行 `BuildOrRebuild()` 时会把结构重新生成回旧版本。

因此 Prefab 和 Builder 必须同时修改。

### 2. 计数面板若未挂到 Panel 下，会出现“门板动、图标不动”

这是这次结构调整里最容易遗漏的问题。

必须确保：

1. `EnemyCountContainer` 是 `Panel` 的子节点。
2. 6 个槽位都是 `Panel` 运动链路的一部分。

### 3. 遮罩排序不对会导致裁切失败

即使已经有 `PanelMask`，如果 `sortingOrder` 或 `maskInteraction` 设置不对，也会出现：

1. 门板不被裁切
2. 图标被裁切但门板不被裁切
3. 裁切层级错乱

因此需要按 `KeyDoor` 口径统一校准 `SpriteMask` 和 renderer 的排序关系。

### 4. 回溯只恢复开关状态，不恢复门板位置，会产生半开残留

如果只保留 `IsUnlocked`，不记录 `Panel.localY`，则门板动画在回溯场景下容易残留错误中间态。

因此门板位置必须进入 snapshot。

## 完成标准

本计划完成后，应满足以下结果：

1. `EnemyClearUnlockDoor` 的开门效果不再是整张贴图切换。
2. 门框静止，门板向下滑出。
3. 低于门框底部的门板内容会被直接裁切。
4. 门中央敌人状态面板跟随门板一起下移并被裁切。
5. 解锁判定仍然基于当前敌人清空逻辑，不发生玩法回归。
6. KC021 验证场景可以稳定演示该开门效果。
7. 时间回溯过程中门板位置和碰撞状态保持一致恢复。
