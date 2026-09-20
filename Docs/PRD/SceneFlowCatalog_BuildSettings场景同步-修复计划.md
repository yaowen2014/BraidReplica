# SceneFlowCatalog：Build Settings 场景同步修复计划

## 问题概述

从 `World2-Hunt` 场景中的 `LevelDoor` 按 `W` 触发进入下一关时，转场失败并出现：

```text
[SceneFlow] Target scene 'Assets/Scenes/Main/World2/Levels/World2-LeapOfFaith.unity'
for map 'world2_leap_of_faith' is not present in Build Settings.
```

## 原因分析

`World2-Hunt` 中的门配置为：

```text
targetMapId = world2_leap_of_faith
```

`SceneFlowCatalog` 可以正确通过该 MapId 找到目标地图，并解析出目标场景：

```text
Assets/Scenes/Main/World2/Levels/World2-LeapOfFaith.unity
```

问题发生在 `LevelTransitionManager` 的加载前检查：

```csharp
SceneUtility.GetBuildIndexByScenePath(targetMap.ScenePath)
```

该方法返回 `-1`，说明目标场景没有启用在 `ProjectSettings/EditorBuildSettings.asset` 中。系统因此主动拒绝转场，这是预期的安全失败行为，不是 `W` 键监听或 `LevelDoor.targetMapId` 解析错误。

## 当前缺失的业务场景

当前 Build Settings 中没有完整登记 SceneFlowCatalog 的业务场景。需要同步以下场景：

| 地图 | 场景路径 |
| --- | --- |
| MainEntry | `Assets/Scenes/Main/Main.unity` |
| World 2 | `Assets/Scenes/Main/World2/World2-Entry.unity` |
| World 2 - The Cloud Bridge | `Assets/Scenes/Main/World2/Levels/World2-TheCloudBridge.unity` |
| World 2 - Hunt | `Assets/Scenes/Main/World2/Levels/World2-Hunt.unity` |
| World 2 - Leap Of Faith | `Assets/Scenes/Main/World2/Levels/World2-LeapOfFaith.unity` |
| World 3 | `Assets/Scenes/Main/World3/World3-Entry.unity` |

## 修复方案

### 1. 同步 Build Settings

- 保留现有 KnowledgeCheck 场景及其顺序。
- 将上表中的 SceneFlow 业务场景加入 Build Settings，并设为启用。
- 不依赖 Build Index 作为游戏路由依据；SceneFlow 仍通过 ScenePath 和 MapId 工作。

### 2. 增强编辑器检查

- 使用现有 `SceneFlowCatalogValidator` 检查每个 Catalog 场景是否已加入并启用 Build Settings。
- 确保错误信息包含 MapId、场景路径和缺失原因。
- 在构建前阻断缺失场景，避免运行时才发现转场失败。

### 3. 推荐：增加一键同步菜单

新增编辑器菜单：

```text
Tools/Braid Replica/Scene Flow/Sync Catalog Scenes to Build Settings
```

菜单执行逻辑：

- 读取 `SceneFlowCatalog` 中 MainEntry、World 和 Level 的全部有效 `ScenePath`。
- 检查每个场景是否已存在于 `EditorBuildSettings`。
- 缺失场景自动追加，并设置为启用状态。
- 已存在的场景保持原有顺序和启用状态，不重复添加。
- 不自动删除 Catalog 中已移除的旧场景，避免误删其他系统或测试场景。
- 不依赖或重写 Build Index；SceneFlow 仍通过 `MapId` 和 `ScenePath` 路由。
- 执行结束后输出新增场景、已存在场景和无效路径列表。

推荐工作流：

1. 在 `SceneFlowCatalog` Inspector 中新增或替换场景资源。
2. 执行 `Sync Catalog Scenes to Build Settings`。
3. 执行 `Validate Default Catalog` 检查剩余配置错误。
4. 再进行 Play Mode 或构建验证。

### 4. 校验 LevelDoor 配置

- 确认 `World2-Hunt` 的门仍使用 `targetMapId = world2_leap_of_faith`。
- 确认目标 MapId 存在且类型为 `Level`。
- 确认目标场景路径与 Catalog 中的 SceneReference 一致。
- 确认目标关卡的 `LevelDoor` 存在 `targetDoorId = entry`，用于出生点/入口定位。

## 验证步骤

1. 执行 Catalog 场景同步菜单。
2. 运行 SceneFlow Catalog 校验。
3. 确认不再报告 `World2-LeapOfFaith.unity` 缺失 Build Settings。
4. 从 `World2-Hunt` 进入门触发 `W`。
5. 确认成功加载 `World2-LeapOfFaith`。
6. 确认目标入口 Door 和出生点上下文正确生效。
7. 验证 MainEntry → World → Level 的基础流程。
8. 逐一验证 Catalog 中其他 World/Level 的转场，确保没有同类遗漏。

## 完成标准

- 所有 SceneFlowCatalog 中有效地图的场景均已加入并启用 Build Settings。
- `World2-Hunt → World2-LeapOfFaith` 的 `W` 键转场成功。
- Catalog 校验能够在编辑器或构建前发现缺失场景。
- 不改变现有 `MapId`、`targetMapId`、WorldId 和关卡门路由规则。
- 不依赖 Build Index 顺序进行地图识别或存档引用。
