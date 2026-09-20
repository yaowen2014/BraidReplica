# KeyPickup 非阻挡动态对象执行计划

## 目标

修正 `KeyPickup` 的物理碰撞行为，使钥匙在场景中的实体碰撞只用于“落地并停留在支撑平面上”，而不会阻挡不应被钥匙影响的动态对象。

本次计划的目标约束如下：

1. `Key` 仍然需要能落在地面 / 平台 / 支撑面上。
2. `Key` 不应阻挡 `EnemyPatrol`。
3. `Key` 不应阻挡类似 `CannonProjectile` 的动态物体。
4. 巡逻敌人接触钥匙时，应按预期拾取钥匙，而不是像撞墙一样折返。
5. 不破坏现有玩家拾钥、敌人持钥、掉钥和时间回溯链路。

## 当前问题

当前 [Key.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Interactables/Key.prefab:1) 同时包含两类碰撞体：

1. 一个非 Trigger 的实体碰撞盒，用于物理存在和落地。
2. 一个 Trigger 碰撞盒，用于进入后触发 `KeyPickup.TryCollect()`。

这套结构本身没有问题，但当前碰撞过滤口径不完整，导致钥匙实体碰撞盒会被其他动态对象当成普通障碍。

具体表现为：

1. `EnemyPatrol` 的前方障碍检测会把 `Key` 的实体碰撞盒识别成墙体。
2. 敌人在真正进入钥匙拾取 Trigger 之前，就先触发“前方被阻挡 -> 掉头”的逻辑。
3. 结果上看，敌人不是拾钥，而是像撞到墙一样折返。
4. 同样的底层问题也可能影响炮弹等动态对象，使其被钥匙错误阻挡。

## 根因分析

### 1. 问题不在 KeyPickup 的拾取逻辑缺失

当前 [KeyPickup.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/KeyPickup.cs:1) 的拾取逻辑已经支持敌人：

1. `TryCollect()` 会先解析玩家持钥状态。
2. 然后会解析 `EnemyKeyState`。
3. 如果碰到的是敌人但还没有 `EnemyKeyState`，还会在运行时补挂。

因此“敌人完全不会拾钥”不是主因。

### 2. 真正问题在于 Key 的实体碰撞被当成普通阻挡物

当前 [EnemyPatrol.IsBlockedAhead()](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/EnemyPatrol.cs:481) 使用 `bodyCollider.Cast(...)` 做前方障碍检测，并只忽略：

1. 玩家
2. 其他敌人
3. 可移动支撑面

它没有把 `KeyPickup` 排除掉。

因此当敌人靠近钥匙时，会先检测到钥匙的实体碰撞盒，并将其视为前方障碍，进而掉头。

### 3. 仅修 EnemyPatrol 还不够

如果只在 `EnemyPatrol.IsBlockedAhead()` 中忽略 `KeyPickup`，确实能修复“敌人折返”这一种现象，但仍不足以满足你的新约束：

1. `Key` 不能只对敌人特殊处理。
2. `Key` 也不应阻挡炮弹等其他动态对象。
3. 因此问题本质应归类为“钥匙的物理阻挡范围定义错误”，而不是“巡逻敌人单点兼容不足”。

## 为什么不建议改成 EdgeCollider2D

你举的例子是把 `Key` 的碰撞体改成 `EdgeCollider2D`。这个方向不建议采用，原因如下：

1. `Key` 是一个需要掉落、落地、静置、被拾取、被再次掉回场景的实体对象，不是地表边界。
2. `EdgeCollider2D` 是线段碰撞，更适合表达边界或轮廓，不适合表达一个小型实体拾取物的稳定物理占位。
3. 把碰撞盒改成 `EdgeCollider2D` 也不能自然表达“只对支撑平面有效，不对敌人/炮弹生效”。
4. 这个问题的本质是碰撞过滤规则，而不是碰撞几何类型。

因此，本次修复应聚焦“碰撞忽略策略”和“障碍识别过滤”，而不是把钥匙实体碰撞替换成 `EdgeCollider2D`。

## 执行原则

1. 保留 `KeyPickup` 的“双碰撞体”模型：
   1. 非 Trigger 实体碰撞体负责落地和物理存在
   2. Trigger 碰撞体负责拾取
2. 用碰撞过滤规则定义“谁会被钥匙阻挡”，而不是通过不合适的 Collider 形状曲线救国。
3. 物理层面上，`Key` 应只与支撑它的场景几何保持碰撞。
4. 动态角色和动态投射物应默认穿过 `Key` 的实体碰撞，不被其阻挡。
5. 即使做了物理忽略，也应在行为层保留一层防御性过滤，避免未来回归。

## 实施步骤

### 1. 保留 Key 的实体碰撞盒 + 拾取 Trigger 结构

不修改 [Key.prefab](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Interactables/Key.prefab:1) 的基础双碰撞设计：

1. 保留非 Trigger 碰撞盒
2. 保留 Trigger 拾取碰撞盒
3. 不改为 `EdgeCollider2D`

这样可以继续保证：

1. 钥匙能稳定掉落到地面
2. 钥匙能停留在平台上
3. 钥匙拾取逻辑与物理存在分离

### 2. 扩展 KeyPickup 的碰撞忽略策略

调整 [KeyPickup.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/KeyPickup.cs:1) 中对实体碰撞盒的忽略规则。

当前只对角色类对象建立 IgnoreCollision，还需要扩展到“所有不应被钥匙阻挡的动态对象”。

至少需要纳入：

1. `EnemyPatrol`
2. `CannonProjectile`

如项目中还有其他明确“不应被钥匙阻挡”的动态对象，也应一起纳入同一口径。

目标效果：

1. 敌人经过钥匙时不会与钥匙实体碰撞发生阻挡
2. 炮弹经过钥匙时不会被钥匙卡住或提前销毁
3. 钥匙仍与地面、平台、障碍地形保持正常碰撞

### 3. 在 EnemyPatrol 的障碍判定中增加防御性过滤

即使完成物理忽略，也建议同步修正 [EnemyPatrol.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/EnemyPatrol.cs:481) 的前方阻挡识别：

1. `IsBlockedAhead()` 检测到 `KeyPickup` 时，直接跳过
2. 不把钥匙实体碰撞盒视为巡逻敌人的导航障碍

这样做的原因是：

1. 物理 IgnoreCollision 是运行态关系，未来若某种钥匙变体漏建忽略，敌人仍可能再次把钥匙当墙
2. 行为层再加一层过滤，可以降低同类回归风险

### 4. 验证 KeyPickup 现有拾取链路是否自然恢复

碰撞过滤修完后，理论上敌人应能自然进入钥匙的拾取 Trigger，因此需要验证：

1. 地面敌人接触钥匙后正常拾取
2. 已持钥敌人不会重复拾取第二把
3. 空中下落敌人接触钥匙后仍能拾取
4. 玩家拾钥流程不受影响

### 5. 做 KC036 专项回归

重点在 [KC036_EnemyKeyPickupDrop](/mnt/f/UnityProjects/Unity2DDemo/Assets/KnowledgeChecks/Checks/KC036_EnemyKeyPickupDrop/README.md:1) 场景中验证：

1. `Enemy_GroundCarrier` 接触 `Key_GroundPrimary` 后不再折返，而是正常拾取
2. `Key_GroundIgnored` 在敌人已持钥后不会被再次拾取
3. `Enemy_AirCarrier` 在空中接触 `Key_Airborne` 时仍可正常拾取
4. 持钥敌人死亡后，钥匙掉回地面并可再次被玩家或另一只敌人拾取
5. 炮弹若经过钥匙，不会被钥匙阻挡
6. 时间回溯后，钥匙状态、敌人持钥状态、场景掉落状态不回归

## 预期修改文件

预计至少涉及以下文件：

1. [Assets/Common/Scripts/Interactables/KeyPickup.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Interactables/KeyPickup.cs:1)
2. [Assets/Common/Scripts/Characters/EnemyPatrol.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Characters/EnemyPatrol.cs:1)

如在回归中发现炮弹侧也需要补显式过滤，可能还会涉及：

3. [Assets/Common/Scripts/Projectiles/CannonProjectile.cs](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Projectiles/CannonProjectile.cs:1)

## 风险与注意事项

### 1. 只修 EnemyPatrol，不修通用碰撞忽略，会留下同类问题

如果只让敌人“不把钥匙当墙”，但炮弹、其他动态体仍和钥匙实体碰撞，仍不符合“钥匙只对支撑平面有效”的要求。

### 2. 过度放宽碰撞可能导致钥匙自身落地失效

忽略策略必须只针对动态对象，不能误把地面 / 平台 / 支撑面也忽略掉，否则钥匙会悬空、穿地或无法稳定停留。

### 3. 运行时 IgnoreCollision 需要持续维护

如果相关动态对象是在运行时生成的，需要确认 `KeyPickup` 的忽略列表刷新逻辑能覆盖到这些新对象，而不是只处理初始场景对象。

### 4. 仅靠物理层忽略仍可能被行为层误识别

即使已经不发生真实碰撞，某些基于 Cast/Raycast 的前方探测逻辑仍可能看到钥匙实体碰撞，因此 `EnemyPatrol.IsBlockedAhead()` 的防御性过滤仍然必要。

## 完成标准

本计划完成后，应满足以下结果：

1. `Key` 仍能稳定落在地面或平台上
2. `EnemyPatrol` 接触钥匙后会正常拾取，不会像撞墙一样折返
3. `Key` 不会阻挡巡逻敌人
4. `Key` 不会阻挡类似炮弹的动态对象
5. 玩家拾钥、敌人持钥、死亡掉钥、再次拾取、时间回溯链路均保持正常
