# PRD：地图分类与场景流程目录（Scene Flow Catalog）

## 1. 目标

`SceneFlowCatalog` 是项目中主入口、世界和关卡的唯一导航配置来源。配置按游戏层级组织，运行时仍可按全局唯一的 `MapId` 查询任意地图。各地图的场景在 Inspector 中通过 `SceneAsset` 资源选择框配置，不需要手填路径。

- 新游戏进入唯一的主入口。
- 世界包含其所属关卡；关卡从其父世界取得 `WorldId`。
- 转场、门、存档继续以稳定的 `MapId` 为引用，不依赖场景名或 Build Settings 顺序。

## 2. 配置结构

```text
SceneFlowCatalog
├─ MainEntry
│  ├─ MapId
│  └─ ScenePath
└─ Worlds[]
   ├─ WorldId
   ├─ MapId
   ├─ ScenePath
   └─ Levels[]
      ├─ MapId
      ├─ ScenePath
      ├─ Title
      ├─ Icon
      └─ UnlockedByDefault
```

### 2.1 MainEntry

`MainEntry` 是 Catalog 的单个根配置，也是新游戏的唯一入口。它不属于任何世界，且不需要 `IsNewGameStart` 标记。

### 2.2 World

每个 `World` 具有全局唯一的正整数 `WorldId`、全局唯一的 `MapId` 和有效的 `ScenePath`。World 本身没有额外的世界专属字段；其 `Levels` 列表定义了该世界下的关卡。

### 2.3 Level

每个 `Level` 只能存在于一个 `World.Levels` 列表中，所属世界由这一层级关系决定，不重复保存 `ParentWorldId` 或 `WorldId`。运行时索引会把父 World 的 `WorldId` 投影给关卡。

关卡字段：

| 字段 | 规则 |
| --- | --- |
| `MapId` | 必填、全局唯一、用于门、转场与存档。 |
| `ScenePath` | 必填、唯一，且场景必须加入 Build Settings。 |
| `Title` | 必填的展示文字。 |
| `Icon` | 必填的 `Sprite` 展示图标。 |
| `UnlockedByDefault` | 解锁系统的初始状态；当前不负责完整解锁逻辑。 |

## 3. 运行时查询

Catalog 在加载后由层级配置构建内部索引，提供：

- `TryGetMap(mapId)`：按全局 `MapId` 查找主入口、世界或关卡。
- `TryGetMapForScene(scenePath)`：按当前场景确认地图身份。
- `TryGetMainEntry()`：获取新游戏入口。
- `TryGetWorld(worldId)`：按世界编号获取 World 地图。

运行时返回的地图信息包含 `MapId`、`MapType`、`ScenePath` 和 `WorldId`；Level 同时提供其标题、图标和默认解锁状态。Inspector 选择的场景资源会自动同步为运行时使用的 `ScenePath`。

## 4. 导航规则

```text
MainEntry
  └─（世界入口）→ World
                      └─（关卡入口）→ Level
                                           └─（返回世界）→ 同 WorldId 的 World
```

| 发起地图 | 目标地图 | 允许条件 |
| --- | --- | --- |
| 新游戏 | `MainEntry` | 目标必须是唯一 MainEntry。 |
| `MainEntry` | `World` | 允许。 |
| `World` | `Level` | 两者 `WorldId` 必须一致。 |
| `Level` | `World` | 两者 `WorldId` 必须一致。 |
| `Level` | `Level` | 仅通过关卡门流程。 |

场景中的 `ScenePortal` 与 `LevelDoor` 只保存 `TargetMapId`；所有目标场景、类型和世界关系均从 Catalog 查询。

## 5. 校验要求

保存 Catalog、进入 Play Mode 或构建前必须检查：

- MainEntry 存在，且其场景有效并已加入 Build Settings。
- 所有 MapId 与 ScenePath 在整个 Catalog 中唯一。
- 所有 WorldId 为正整数且不重复。
- 每个 Level 都嵌套在有效 World 下，并拥有非空 Title 与有效 Icon。
- 所有 Catalog 场景已加入 Build Settings。
- 所有 Portal/门的 TargetMapId 存在且符合转场规则；目标出生点可解析。

关键错误必须阻止构建。运行时遇到未知目标、非法关系或缺失世界时必须拒绝转场并输出来源、目标和失败原因。

## 6. 不再使用的字段

- `DisplayOrder`：当前没有地图展示排序逻辑，不保留该字段。
- `IsNewGameStart`：由唯一 MainEntry 取代。
- `ParentWorldId`：由 World 与 Levels 的层级关系取代。

若未来需要世界或关卡的排序、章节、展示信息或解锁条件，应添加到实际拥有该语义的定义中，避免回到所有地图共用大量可选字段的结构。
