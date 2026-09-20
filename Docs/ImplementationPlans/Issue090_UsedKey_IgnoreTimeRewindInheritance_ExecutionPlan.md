# Issue #90：UsedKey 继承 IgnoreTimeRewind 执行计划

## 目标

修复 GitHub Issue #90：当玩家使用带有 `IgnoreTimeRewind` 的钥匙开门时，生成的 `UsedKey` 也必须忽略时间回溯，并显示 `IgnoreTimeRewindVisual`。

本次规则以**被消耗的钥匙**为唯一来源，而不是以门为来源：

1. 回溯免疫钥匙 -> 回溯免疫 `UsedKey`
2. 普通钥匙 -> 普通 `UsedKey`
3. 门自身是否带有 `IgnoreTimeRewind` 不影响 `UsedKey` 的回溯语义

## 问题现状与根因

当前链路如下：

1. `KeyPickup` 被拾取时，`PlayerKeyState` 分别记录普通钥匙与回溯免疫钥匙。
2. 玩家接触 `KeyDoor` 时，`KeyDoor.TryOpen()` 调用 `PlayerKeyState.ConsumeKey()`。
3. `ConsumeKey()` 只返回是否消耗成功，未向调用者返回被消耗钥匙是否带有 `IgnoreTimeRewind`。
4. `KeyDoor` 在运行时预创建 `UsedKey` 时，调用 `IgnoreTimeRewindInheritanceUtility.ApplyFromSpawner(this, ...)`。
5. 因此 `UsedKey` 当前继承的是门的回溯免疫状态，而不是实际被消耗钥匙的状态。

这造成回溯免疫钥匙开启普通门时，`UsedKey` 没有 `IgnoreTimeRewind`，也就不会由 `IgnoreTimeRewind` 自动补齐 `IgnoreTimeRewindVisual`。

## 改动范围

修改以下脚本：

1. `Assets/Common/Scripts/Characters/PlayerKeyState.cs`
2. `Assets/Common/Scripts/Interactables/KeyDoor.cs`
3. `Assets/Common/Scripts/Rewind/IgnoreTimeRewindInheritanceUtility.cs`

本次不修改：

1. `Assets/Common/Prefabs/Interactables/UsedKey.prefab`
2. `Assets/Common/Scripts/Rewind/IgnoreTimeRewind.cs`
3. `Assets/Common/Scripts/Rewind/IgnoreTimeRewindVisual.cs`
4. `TimeRewindManager` 的核心回溯逻辑
5. 普通钥匙、门和 UsedKey 的美术资源

## 实施步骤

### 1. 让消耗接口传递钥匙类型

文件：`Assets/Common/Scripts/Characters/PlayerKeyState.cs`

将仅返回成功状态的 `ConsumeKey()` 替换为能返回钥匙回溯属性的接口，例如：

```csharp
public bool TryConsumeKey(out bool consumedIgnoreTimeRewind)
```

实现要求：

1. 入口先将 `consumedIgnoreTimeRewind` 初始化为 `false`。
2. 消耗回溯免疫钥匙时，在清空 `hasIgnoreTimeRewindKey` 前将输出参数设为 `true`。
3. 消耗普通钥匙时，输出参数保持 `false`。
4. 没有钥匙时返回 `false`，且输出参数保持 `false`。
5. 保持现有 `ApplyVisuals()` 调用和持钥状态清理逻辑。
6. 不改变快照逻辑：回溯免疫钥匙仍不可通过回溯被恢复。

### 2. 由 KeyDoor 将被消耗钥匙的属性传给 UsedKey

文件：`Assets/Common/Scripts/Interactables/KeyDoor.cs`

在 `TryOpen()` 中：

1. 使用新的 `TryConsumeKey(out bool consumedIgnoreTimeRewind)` 接口。
2. 仅在成功消耗钥匙后才继续开门和生成 `UsedKey`。
3. 将 `consumedIgnoreTimeRewind` 传给 `SpawnUsedKeyDrop(...)`。

调整 `SpawnUsedKeyDrop(...)`：

1. 增加 `bool shouldIgnoreTimeRewind` 参数。
2. 在确认 `UsedKey` 实例存在、且尚未掉落后，依据该参数应用回溯免疫。
3. 必须在 `DropAt()` 前完成应用，确保对象显示的第一帧即为正确的回溯语义与视觉效果。

调整 `EnsureUsedKeyDropInstance()`：

1. 保留运行时预创建、命名和隐藏 `UsedKey` 的逻辑。
2. 删除 `IgnoreTimeRewindInheritanceUtility.ApplyFromSpawner(this, usedKeyDropInstance.gameObject)`。
3. 不再允许门自身的 `IgnoreTimeRewind` 决定 `UsedKey` 是否免疫。

### 3. 扩展统一的回溯免疫工具

文件：`Assets/Common/Scripts/Rewind/IgnoreTimeRewindInheritanceUtility.cs`

为工具增加一个可由布尔条件调用的公共入口，例如：

```csharp
public static void ApplyIfNeeded(bool shouldIgnoreTimeRewind, GameObject target)
```

实现要求：

1. `shouldIgnoreTimeRewind` 为 `false` 时不做任何修改。
2. `target` 为空时安全返回。
3. 目标已有 `IgnoreTimeRewind` 时不重复添加。
4. 否则添加 `IgnoreTimeRewind`。

`IgnoreTimeRewind` 自身会在生命周期中自动确保 `IgnoreTimeRewindVisual` 存在并启用，因此不应在 `KeyDoor` 或 `UsedKeyDrop` 中复制视觉组件管理逻辑。

## 预期结果

| 被消耗钥匙 | 开门的门 | 生成的 UsedKey | 回溯期间表现 | 视觉 |
| --- | --- | --- | --- | --- |
| 普通钥匙 | 普通门 | 普通 | 参与回溯 | 无免疫高亮 |
| 回溯免疫钥匙 | 普通门 | 回溯免疫 | 不参与回溯 | 显示 `IgnoreTimeRewindVisual` |
| 普通钥匙 | 回溯免疫门 | 普通 | 参与回溯 | 无免疫高亮 |
| 回溯免疫钥匙 | 回溯免疫门 | 回溯免疫 | 不参与回溯 | 显示 `IgnoreTimeRewindVisual` |

## 验证计划

### 1. 编译与静态检查

1. 确认 `PlayerKeyState.ConsumeKey()` 的调用点全部迁移到新接口。
2. 确认项目可在 Unity 中完成脚本编译且无 C# 错误。
3. 确认 `KeyDoor` 不再调用 `ApplyFromSpawner(this, usedKeyDropInstance.gameObject)`。

### 2. 行为验证

使用 `Assets/KnowledgeChecks/Checks/KC033_IgnoreTimeRewindKeyDoor/Scenes/KC033_IgnoreTimeRewindKeyDoor.unity`：

1. 让玩家只拾取 `Key_IgnoreTimeRewind`，再用它打开 `Door_Normal`。
2. 检查生成的 `Door_Normal_UsedKey`：
   - 带有 `IgnoreTimeRewind`。
   - 带有且启用了 `IgnoreTimeRewindVisual`。
   - 掉落并显示时有免疫高亮。
3. 按住回溯键：该 `UsedKey` 不应被历史快照倒放或隐藏。
4. 使用普通钥匙开启普通门，确认生成的 `UsedKey` 不带上述两个组件，并维持原有可回溯行为。
5. 使用普通钥匙开启回溯免疫门，确认 `UsedKey` 仍为普通对象，以验证免疫来源已从门改为被消耗钥匙。

### 3. 回归验证

1. 没有钥匙时接触门，不开门且不生成 `UsedKey`。
2. 每扇门成功开锁一次只掉落一个 `UsedKey`。
3. 普通钥匙开门后，回溯到开门前时，门、玩家持钥状态和 `UsedKey` 状态仍保持既有一致性。
4. 回溯免疫钥匙被消耗后，玩家不应因回溯重新获得该钥匙。

## 风险与注意事项

1. `UsedKey` 在门初始化阶段已预创建，但其免疫状态必须延迟到确认实际消耗了哪种钥匙之后再设置。
2. 一扇门只能成功开锁一次，因此本需求不需要支持同一 `UsedKey` 在普通与免疫状态之间反复切换。
3. 不能通过给 `UsedKey.prefab` 默认添加 `IgnoreTimeRewind` 来修复；那会使所有 UsedKey 都错误地免疫回溯。
4. 不应把 `IgnoreTimeRewindVisual` 直接加入 prefab 或在开门代码中手动添加；应通过添加 `IgnoreTimeRewind` 复用统一的视觉生命周期。

## 完成标准

1. 回溯免疫钥匙开启任意门后，生成的 `UsedKey` 均回溯免疫且显示高亮。
2. 普通钥匙开启任意门后，生成的 `UsedKey` 均保持普通回溯行为。
3. `UsedKey` 的回溯语义只由被消耗钥匙决定，不受门自身标记影响。
4. Issue #90 的三个验收条件全部满足，且现有钥匙开门和回溯行为无回归。
