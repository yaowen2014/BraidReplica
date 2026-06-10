# KC003 Key Door Common Prefab Refactor

## 目标

将 `KC003_KeyDoorRewind` 中当前只服务于单个 Knowledge Check 的 Door / Key 交互抽离为可复用的 Common 能力：

1. 将 Door 和 Key 抽象为公共 Prefab
2. 将对应脚本从 `KC003_*` 命名迁移到 `Assets/Common/Scripts/`
3. 保持 `KC003` 当前“拾钥匙 -> 开门 -> 时间回溯恢复”的行为不变
4. 清理 `KC003` 对专属 Door / Key 脚本的直接依赖

## 当前代码现状

### 1. `KC003` 当前仍使用场景内对象 + 专属脚本

当前 `KC003` 的核心对象仍直接挂在场景里：

1. `Door`
2. `Door (1)`
3. `Key`
4. `Player` 上的 `KC003PlayerKeyState`

对应脚本位于：

1. `Assets/KnowledgeChecks/Checks/KC003_KeyDoorRewind/Scripts/KC003Door.cs`
2. `Assets/KnowledgeChecks/Checks/KC003_KeyDoorRewind/Scripts/KC003KeyPickup.cs`
3. `Assets/KnowledgeChecks/Checks/KC003_KeyDoorRewind/Scripts/KC003PlayerKeyState.cs`

### 2. 当前实现已经具备可复用雏形

这三份脚本本质上已经是相对独立的通用行为：

1. `KC003KeyPickup` 负责自动拾取、隐藏表现、参与回溯
2. `KC003Door` 负责检测玩家持钥状态、开门、隐藏表现、参与回溯
3. `KC003PlayerKeyState` 负责记录玩家是否持钥、显示身上钥匙标记、参与回溯

因此这次重构的重点不是重写玩法，而是：

1. 去掉 `KC003` 前缀命名
2. 移入 Common 目录
3. 抽成可实例化的公共 Prefab
4. 把 `KC003` 场景切换到新的公共资产

### 3. 当前依赖关系决定了不能只改 Door / Key 两个类名

`KC003Door` 和 `KC003KeyPickup` 当前都直接依赖 `KC003PlayerKeyState`：

1. `KC003KeyPickup.TryCollect()` 会调用 `KC003PlayerKeyState.TryAcquireKey()`
2. `KC003Door.TryOpen()` 会调用 `KC003PlayerKeyState.ConsumeKey()`

这意味着如果只把 Door / Key 去前缀，而保留 `KC003PlayerKeyState`，那么 Common 抽象层仍然会残留 `KC003` 依赖。

本次重构应一并处理玩家持钥状态脚本。

## 重构范围

### 本次包含

1. 将 Door / Key / PlayerKeyState 脚本迁移到 `Assets/Common/Scripts/`
2. 去掉 `KC003` 前缀并改为通用命名
3. 基于 `KC003` 当前对象生成公共 Door / Key Prefab
4. 将 `KC003` 场景中的 Door / Key / Player 组件切到 Common 版本
5. 清理原 `KC003` 专属脚本引用
6. 做一次 Unity 编译与行为回归验证

### 本次不包含

1. 不把当前 Door 与 `LevelDoor` 合并
2. 不扩展成多钥匙 / 多门 / 钥匙 ID 系统
3. 不新增 UI 背包或复杂库存系统
4. 不重做美术资源、开门动画、音效
5. 不改造 `TimeRewindManager` 的基础机制

## 命名与目录规划

### 1. 脚本迁移

建议迁移到：

1. `Assets/Common/Scripts/Interactables/KeyPickup.cs`
2. `Assets/Common/Scripts/Interactables/KeyDoor.cs`
3. `Assets/Common/Scripts/Characters/PlayerKeyState.cs`

说明：

1. `KeyPickup` 对应当前 `KC003KeyPickup`
2. `KeyDoor` 对应当前 `KC003Door`
3. `PlayerKeyState` 对应当前 `KC003PlayerKeyState`

如果实现过程中发现 `KeyDoor` 命名不够准确，也可以改为 `DoorUnlockReceiver` 一类名称，但需要保证语义仍然清晰。

### 2. Prefab 目录

建议新增：

1. `Assets/Common/Prefabs/Interactables/Key.prefab`
2. `Assets/Common/Prefabs/Interactables/Door.prefab`

这两个 Prefab 应尽量保留当前 `KC003` 的视觉、碰撞和交互结构，先完成复用，再考虑后续扩展。

## 执行步骤

### 1. 抽离并重命名脚本

先将 `KC003` 下三份脚本复制/迁移到 Common：

1. `KC003Door.cs` -> `KeyDoor.cs`
2. `KC003KeyPickup.cs` -> `KeyPickup.cs`
3. `KC003PlayerKeyState.cs` -> `PlayerKeyState.cs`

迁移时同步处理：

1. 类名修改
2. 文件名修改
3. 相互引用修改
4. 玩家钥匙标记子物体名称中的 `KC003` 文案清理

### 2. 保持运行时行为不变

迁移后的 Common 脚本必须继续保留当前行为：

1. Key 靠近自动拾取
2. Key 拾取后隐藏 Sprite 和 Collider
3. 玩家最多同时持有一把钥匙
4. 玩家持钥时显示身上的钥匙标记
5. Door 接触持钥玩家后消失并关闭碰撞
6. Door 开启时同步消耗玩家钥匙
7. 三者都继续参与 `IRewindable` 回溯

### 3. 生成公共 Prefab

以 `KC003_KeyDoorRewind.unity` 当前的 Door / Key 为基底生成 Prefab：

1. 用现有 `Key` 物体生成 `Assets/Common/Prefabs/Interactables/Key.prefab`
2. 用现有 `Door` 物体生成 `Assets/Common/Prefabs/Interactables/Door.prefab`

要求：

1. 保留现有 SpriteRenderer、Collider2D、Transform 配置
2. Prefab 上的脚本引用必须切换到新的 Common 脚本
3. Prefab 不应继续依赖 `KC003_*` 类

### 4. 替换 `KC003` 场景引用

修改 `Assets/KnowledgeChecks/Checks/KC003_KeyDoorRewind/Scenes/KC003_KeyDoorRewind.unity`：

1. Door 场景对象改为公共 Door Prefab 实例
2. Key 场景对象改为公共 Key Prefab 实例
3. Player 上的 `KC003PlayerKeyState` 改为 `PlayerKeyState`

如果当前场景里存在多个 Door，需要逐个确认：

1. 替换后位置不变
2. 碰撞设置不变
3. 场景引用不丢失

### 5. 清理 `KC003` 专属脚本

在确认场景和 Prefab 都已切换后，清理：

1. `KC003Door.cs`
2. `KC003KeyPickup.cs`
3. `KC003PlayerKeyState.cs`

同时全仓搜索：

1. `KC003Door`
2. `KC003KeyPickup`
3. `KC003PlayerKeyState`

确保不再有残留引用、Missing Script 或错误序列化类型。

### 6. 编译与回归验证

至少验证以下内容：

1. Unity 刷新后无新的编译错误
2. 玩家碰到 Key 后，场景 Key 消失
3. 玩家身上出现钥匙标记
4. 无钥匙接触 Door 时，Door 保持阻挡
5. 有钥匙接触 Door 时，Door 消失并消耗钥匙
6. 回溯到拾取前时，Key 恢复、玩家失去钥匙
7. 回溯到开门前时，Door 恢复、玩家重新持钥
8. 回溯到开门后时，Door 保持消失、玩家无钥匙

## 风险与注意事项

### 1. Prefab 化后的序列化引用风险

当前对象是场景内对象，切到 Prefab 后需要注意：

1. 是否出现脚本 GUID 变化导致的 Missing Script
2. 是否出现 Prefab 覆盖把 Collider / Sprite 状态写坏
3. 是否出现 Player 上旧脚本未正确迁移

### 2. 玩家钥匙标记命名残留

当前 `KC003PlayerKeyState` 会创建或查找名为 `KC003KeyMarker` 的子物体。

迁移时应一并清理这类命名，否则虽然功能可用，但 Common 资产中仍残留 `KC003` 痕迹。

### 3. 不与 `LevelDoor` 混用

`LevelDoor` 是场景切换系统门，当前 `KC003Door` 是钥匙消耗式阻挡门，两者职责不同。

本次重构只抽公共“钥匙门”交互，不把它和 `LevelDoor` 合并，以免把两个模型耦合在一起。

## 成功判定标准

1. `KC003` 中 Door / Key 已变为 Common Prefab 实例
2. 原 `KC003Door` / `KC003KeyPickup` / `KC003PlayerKeyState` 不再被场景引用
3. 新 Common 脚本不再包含 `KC003` 前缀
4. `KC003` 原有玩法与回溯行为保持不变
5. 项目编译通过，且没有新的 Missing Script / 序列化错误
