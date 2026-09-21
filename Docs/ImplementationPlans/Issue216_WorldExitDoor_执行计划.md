# Issue #216 执行计划：WorldExitDoor 预制体（运行时推断当前 World）

日期：2026-09-21
状态：**待确认**——用户确认后执行
关联：GitHub Issue [#216](https://github.com/yaowen2014/BraidReplica/issues/216)、[#184](https://github.com/yaowen2014/BraidReplica/issues/184)
方案：**运行时推断**（用户已选定）

## 一、目标

提供一个基于 `LevelDoor` 的 `WorldExitDoor` 预制体：玩家进入后退出当前 World，回到 Main 场景（`main_entry`）里本 World 的入口门 `world{N}_entry`。`N` 在**运行时**从当前场景推断，因此同一个预制体在 World2 / World3 的任意关卡场景都能直接用，不需要按世界做变体。

## 二、推断链条（运行时）

```
当前门的场景 (door.gameObject.scene)
  └─ SceneFlowCatalog.LoadDefault()
      └─ TryGetMapForScene(scene) → MapDefinition（含 WorldId）
          └─ WorldId > 0 ?
              └─ TryGetMainEntry() → main_entry 的 mapId
                  └─ targetMapId = main_entry
                     targetDoorId = LevelDoor.TryGetGeneratedDoorId($"world{WorldId}", Entry)
                                  → world{N}_entry
```

伪代码（放在 `LevelDoor` 内，便于测试与在 Inspector 预览）：

```csharp
public static bool TryResolveWorldExitTarget(
    SceneFlowCatalog catalog, MapDefinition currentMap,
    out string targetMapId, out string targetDoorId, out string error)
```

失败分支都要给出明确日志，并且**不触发传送**：

1. 找不到 catalog（`Resources/SceneFlow/SceneFlowCatalog` 为空）；
2. `TryGetMapForScene` 失败——场景没配在 catalog 里（例如 KnowledgeChecks 场景）；
3. `currentMap.WorldId <= 0`——当前场景不属于任何 World（例如 Main 自身）；
4. `TryGetMainEntry` 失败——catalog 没配 main entry。

## 三、改动清单

### 1. `Assets/Common/Scripts/LevelFlow/LevelDoor.cs`

1. 新增枚举与字段：
   ```csharp
   public enum LevelDoorTargetMode { Explicit, WorldExit }
   [SerializeField] private LevelDoorTargetMode targetMode = LevelDoorTargetMode.Explicit;
   ```
   默认 `Explicit`，保证现有门（Main 的两扇、各关卡门、入口门）行为完全不变。
2. 抽出目标解析：`TryEnterDoor()` 里先解析出 `resolvedTargetMapId` / `resolvedTargetDoorId`，再复用现有的 `LevelTransitionManager.TryBeginMapTransition(...)` 调用；`Explicit` 走原来的静态字段，`WorldExit` 走第二节的推断。
3. 新增静态解析函数 `TryResolveWorldExitTarget(...)`（第二节），供运行时与 EditMode 测试共用。
4. 保持 `targetLevel` 的 legacy 分支不动（`WorldExit` 模式下不再使用）。

### 2. `Assets/Common/Editor/SceneFlow/DoorIdGenerationPolicy.cs`

1. 新增 `DoorIdGenerationKind.WorldExitDoor`，并在 `GetKind()` 里按预制体名识别 `WorldExitDoor`（现有实现是按名字判断：`LevelEntryDoor`、`WorldDoor`、`World*-Level-Door`）。
2. `GetDisplayName()` 增加一行说明该类型的 id 规则：门自身的 doorId 仍按"当前 map + 用途"生成（与 `WorldLevelDoor` 相同：`{CurrentMapId}_{DoorPurpose}`），**目标**由运行时推断，不由 id 推导。
3. `GetEffectiveRole()` 保持：`WorldExitDoor` 用门自身序列化的 `DoorRole`（这扇门的用途是"离开当前世界"，即 `Exit`）。

### 3. `Assets/Common/Editor/SceneFlow/LevelDoorEditor.cs`

1. 增加 `targetMode` 的绘制。
2. `WorldExit` 模式下：隐藏 `targetMapId` / `targetDoorId` 输入框，改为显示**只读预览**——按该门当前所在场景解析出的 `targetMapId = main_entry`、`targetDoorId = world{N}_entry`；解析失败时用 `HelpBox(Error)` 显示第二节里对应的原因。
3. `Explicit` 模式下保持现有绘制与校验（包括"目标 map 为空"的 Error）。
4. `doorId` 生成仍走现有生成逻辑；`WorldExit` 模式下不再因为 `targetMapId` 为空而报 Error。

### 4. 新预制体 `Assets/Common/Prefabs/LevelFlow/WorldExitDoor.prefab`

1. 基于 `LevelDoor.prefab` 的变体（与 `WorldDoor.prefab` 同一做法），预置：
   - `targetMode = WorldExit`
   - `doorRole = Exit (1)`
   - `targetMapId` / `targetDoorId` 留空（运行时推断）
2. 视觉：沿用现有世界门的外观（与 `WorldDoor.prefab` 一致的 sprite / 尺寸），方便美术统一；档位差异只在组件字段，不复制美术资源。
3. 创建方式（待确认，见第七节）：优先做一个可重复执行的 Editor 菜单工具（例如 `Tools/Doors/Build WorldExitDoor Prefab`），符合仓库"Builder 生成资产"的惯例；若你希望最小改动，也可以直接用 Unity REPL 生成一次并提交。

### 5. 测试

1. 新增 `Assets/Common/Tests/Editor/SceneFlow/WorldExitDoorTargetResolutionTests.cs`：
   - World2 关卡 map（`world2_hunt` 等，`WorldId = 2`）→ `main_entry` + `world2_entry`；
   - World3 关卡 map（`world3_tingling`，`WorldId = 3`）→ `main_entry` + `world3_entry`；
   - `main_entry`（`WorldId = 0`）→ 失败并给出"不属于任何 World"的错误；
   - 不存在的 map → 失败并给出"场景未配置"的错误。
   测试直接用工程里的 `Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset`（现有 `LevelDoorEndpointRoleTests` 已经有读取工程资产的先例）。
2. 扩展 `LevelDoorEndpointRoleTests.PrefabUsesExpectedDoorIdGenerationKind`：新增 `WorldExitDoor.prefab → DoorIdGenerationKind.WorldExitDoor` 用例。
3. 可选：断言 `WorldExitDoor.prefab` 上的 `targetMode == WorldExit` 且显式目标为空。

## 四、执行步骤（确认后按此顺序）

1. 改 `LevelDoor`：加枚举、字段、静态解析函数，改造 `TryEnterDoor()`。
2. 改 `DoorIdGenerationPolicy`：新增种类与显示名。
3. 改 `LevelDoorEditor`：模式绘制 + 只读预览 + 校验分支。
4. 生成 `WorldExitDoor.prefab`（Builder 工具或 REPL 生成一次）。
5. 补测试（第三节第 5 条），运行 EditMode 全量并与基线对比（当前基线 **159 通过 / 3 既有失败**）。
6. Play 模式验证（见第五节），记录验证数据。
7. 提交：`feat(door): 新增 WorldExitDoor，按当前场景推断回到 Main 的 world 入口 (#216)`，正文写根因/取舍/验证结论，长文引用本计划。

## 五、验收标准与验证数据

1. **World2 关卡场景**放同一个 `WorldExitDoor` → 按 `W` 后 `SceneManager.GetActiveScene().name == "Main"`，落点在 Main 的 `world2_entry` 门处。
2. **World3 关卡场景**同上 → 落点在 `world3_entry` 门处。
3. 落点记录：玩家位置与 Main 里目标门位置两端坐标（记录容差）。
4. 推断链记录（各一条）：`场景路径 → mapId → WorldId → targetMapId / targetDoorId`。
5. 错误路径：把该门放进 Main（`WorldId = 0`）→ 明确错误日志、不发生传送。
6. EditMode：新增用例通过，全量与基线一致（既有 3 条失败不变）。
7. 不回归：`WorldDoor.prefab` 与 Main 里两扇门、`World2-Entry` / `World3-Entry` 的门行为不变（这些门都是 `Explicit` 模式）。

## 六、风险与回滚

1. 风险：运行时要读 catalog，若场景明显不在 catalog 内（KnowledgeChecks 场景）必须报错而不是静默传送——已列为验收项。
2. 风险：`DoorIdGenerationPolicy` 按预制体名识别种类，重命名预制体会改变 id 生成行为；命名一旦确定就不要改。
3. 风险：`WorldExitDoor` 的 doorId 由 Editor 按当前场景生成，跨场景复用预制体时每个场景里的实例需要各自生成一次（属于既有工作流，`LevelDoorEditor` 已经这么做）。
4. 回滚：`LevelDoor` 的新模式默认 `Explicit`，把预制体删掉即可回到当前状态；代码侧 `git revert` 单次提交。

## 七、待你确认的两个小项

1. `WorldExitDoor` 的**视觉**：直接沿用 `WorldDoor.prefab` 的外观，还是要用另外的美术（如果有独立资源，请在确认时给出路径）。
2. 预制体**生成方式**：加一个可重复执行的 Editor 菜单工具（推荐，便于以后重跑），还是直接用 REPL 生成一次并提交（改动最小）。

## 八、本次不做

1. 不替换 `Main.unity` 里现有的两扇门（它们是从 Main 进入世界的门，语义与 `WorldExitDoor` 相反）。
2. 不改 `WorldDoor.prefab` 的既有配置与 `LevelEntryDoor`。
3. 不做 Editor 侧自动填充目标的方案（用户已选运行时推断）；如后续想要"构建时固化"，可在本计划基础上追加。
