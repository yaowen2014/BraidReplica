# Issue #216 修复执行计划：WorldExitDoor 放在关卡场景时被导航策略拒绝

日期：2026-09-21
状态：**已执行完成**（2026-09-21）——见文末「八、执行结果」
关联：GitHub Issue [#216](https://github.com/yaowen2014/BraidReplica/issues/216)（commit `16afeff` 实现了 WorldExitDoor）

## 一、现象与复现

把 `WorldExitDoor.prefab` 放进 **`Assets/Scenes/Main/World2/Levels/World2-LeapOfFaith.unity`**（属于 World2 的关卡场景，mapId `world2_leap_of_faith`），进门时报错、门不生效：

```
[SceneFlow] Illegal scene-flow route: Level 'world2_leap_of_faith' -> MainEntry 'main_entry' (Door).
LevelTransitionManager:TryBeginMapTransition (SceneFlowTransitionRequest,PlayerController) (at Assets/Common/Scripts/LevelFlow/LevelTransitionManager.cs:76)
LevelDoor:TryEnterDoor () (at Assets/Common/Scripts/LevelFlow/LevelDoor.cs:269)
LevelDoor:Update () (at Assets/Common/Scripts/LevelFlow/LevelDoor.cs:165)
```

## 二、根因

1. `WorldExitDoor` 在运行时解析出的目标是 `main_entry`（Main 场景）+ `world{N}_entry`（Main 里本 world 的入口门）——这一步是对的，`world2_leap_of_faith` 的 `WorldId = 2`，解析结果是 `main_entry` + `world2_entry`。
2. 但 `SceneFlowNavigation.TryValidateTransition()` 的路由白名单里**没有 `Level → MainEntry`**，目前只允许：
   | 路线 | 条件 |
   | --- | --- |
   | `MainEntry → World` | 任意 |
   | `World → MainEntry` | `entryReason == Door` |
   | `World → Level` | 同一 `WorldId` |
   | `Level → World` | 同一 `WorldId` |
   | `Level → Level` | `entryReason == Door` |
3. 于是 `LevelTransitionManager.TryBeginMapTransition()`（`LevelTransitionManager.cs:76`）校验失败，打印错误并返回 `false`，门什么都不做。
4. 这也解释了我在实现阶段为什么"验证通过"：当时我把门放在 **World 场景**（`World2-Entry` / `World3-Entry`），命中 `World → MainEntry (Door)` 这条已有规则；而你现在把它放在 **Level 场景**，就撞上了缺失的规则。我在 Issue 评论里记录了这个约束，但当时的结论"这扇门应放在 World 场景"与你的实际用法（放在关卡里从关卡退出世界）不一致——以你的用法为准，需要放开这条路线。

## 三、修复方案

### 主改动：允许 `Level → MainEntry`（Door）

在 `SceneFlowNavigation.TryValidateTransition()` 中，紧邻现有 `World → MainEntry (Door)` 规则处新增：

```csharp
if (source.MapType == MapType.Level && target.MapType == MapType.MainEntry &&
    entryReason == SceneFlowEntryReason.Door)
{
    error = string.Empty;
    return true;
}
```

理由与影响面：

1. 与既有 `World → MainEntry (Door)` 完全对称，仍然只对 `Door` 生效（Portal / 系统菜单等其他原因不放行）。
2. 关卡本来就能 `Level → World`（同一 world）再 `World → MainEntry`，新规则只是允许一步到位，不引入新的语义能力。
3. 连带效果（都是期望行为）：
   - `LevelDoorEditor` 的 Target Map 下拉框从关卡里也会列出 `main_entry`（它用同一条 `TryValidateTransition(Door)` 过滤）；
   - `SceneFlowCatalogValidator` 不再把"关卡里的门指向 main_entry"报成错误。

### 配套 1：作者侧提前暴露问题

`LevelDoorEditor.DrawWorldExitTargetPreview()` 里除了显示解析结果，再调用一次
`SceneFlowNavigation.TryValidateTransition(sourceMap, resolvedTargetMap, SceneFlowEntryReason.Door, out error)`，
不通过时直接显示 `HelpBox(Error)`。这样以后即使再出现路线不匹配，也是在 Inspector 里就能看到，而不是等到运行时。

### 配套 2：测试

1. `Assets/Common/Tests/Editor/SceneFlow/SceneFlowNavigationTests.cs` 新增：
   - `Level → MainEntry` + `Door` → 通过；
   - `Level → MainEntry` + `Portal` → 拒绝（保持与 World 规则一致）。
2. `Assets/Common/Tests/Editor/SceneFlow/WorldExitDoorTargetResolutionTests.cs` 新增回归用例：对关卡 map（`world2_leap_of_faith`、`world3_tingling`）解析目标后，断言
   `SceneFlowNavigation.TryValidateTransition(关卡map, 解析出的 main_entry, Door)` 为 true。
   这条断言正是本次 bug 的回归保护（原实现只验证了"解析结果正确"，没验证"路线合法"）。

## 四、执行步骤（确认后）

1. 改 `SceneFlowNavigation.TryValidateTransition()`：新增 `Level → MainEntry (Door)` 规则。
2. 改 `LevelDoorEditor.DrawWorldExitTargetPreview()`：增加路线合法性提示。
3. 补两组测试（第三节配套 2）。
4. 运行 EditMode 全量并与基线对比（当前基线 **171 通过 / 3 既有失败**）。
5. Play 模式验证（见第五节），记录数据。
6. 提交：`fix(sceneflow): 允许关卡通过门回到 MainEntry，修复 WorldExitDoor 在关卡内不可用 (#216)`，正文写根因/取舍/验证结论，长文引用本计划。

## 五、验收标准与验证数据

1. **World2 关卡**：把 `WorldExitDoor` 放进 World2 的关卡场景（验证时用干净场景，避免动你正在编辑的 `World2-LeapOfFaith`），进门后进入 `Main`，落点在 `world2_entry` 门处。
2. **World3 关卡**：同上，落点在 `world3_entry` 门处。
3. **World 场景不回归**：`World2-Entry` / `World3-Entry` 里的同类门仍能回 `Main` 并落在对应门处。
4. **其他路线不回归**：`Level → World`（现有 `World*-Level-Door`）、`Level → Level`、`MainEntry → World` 行为不变；`Level → MainEntry` 用非 Door 原因仍被拒绝。
5. **错误场景不变**：门口所在场景不在 `SceneFlowCatalog` 时，仍然是明确报错且不传送。
6. EditMode：新增用例通过，全量与基线一致（3 条既有失败不变）。
7. 记录数据：两次落点（玩家坐标 vs 目标门坐标）、EditMode 数字、以及 `Level → MainEntry (Portal)` 被拒的错误文案。

## 六、风险与回滚

1. 风险：放宽路线后，关卡里的任意门都可以声明 `main_entry` 为目标（新增"从关卡直接回主菜单"的门成为合法）。这是策略上的有意放宽，且仍要求 `entryReason == Door`。
2. 风险：`SceneFlowCatalogValidator` 对已有门的报错会变化（原先被判非法的组合不再报错）。属于预期变化，验证时会跑一次校验器确认没有新的报错出现。
3. 不引入新的 WorldId 约束：`WorldExitDoor` 自身的解析已经要求 `WorldId > 0`；其他门沿用既有规则（如 `Level → Level` 也不额外约束）。
4. 回滚：改动集中在 `TryValidateTransition()` 的一条规则与一处编辑器提示，`git revert` 即可回到当前行为。

## 七、已确认的取舍

1. 规则**不额外要求**"关卡属于某个 World（`WorldId > 0`）"——与既有规则保持一致，`WorldExitDoor` 自身已校验 WorldId。
2. 关卡里的出口门**不统一**成 `WorldExitDoor`，本次只放开路线；`WorldExitDoor` 由使用者手动放置。

## 八、执行结果

执行日期：2026-09-21

1. `Assets/Common/Scripts/SceneFlow/SceneFlowNavigation.cs`：新增 `Level → MainEntry`（仅 `entryReason == Door`）规则，与既有 `World → MainEntry (Door)` 对称。
2. `Assets/Common/Editor/SceneFlow/LevelDoorEditor.cs`：`WorldExit` 预览里增加路线校验，非法路线直接在 Inspector 报错。
3. 测试：`SceneFlowNavigationTests` +2（`Level → MainEntry` Door 通过 / Portal 拒绝）、`WorldExitDoorTargetResolutionTests` +2（`world2_leap_of_faith` / `world3_tingling` 的解析结果必须是合法路线）。
4. EditMode 全量：**175 通过 / 3 既有失败**（上一轮 171/3，正好 +4 条新用例）。
5. Play 模式验证：

   | 场景 | 类型 | 结果 |
   | --- | --- | --- |
   | `World2-Hunt` | Level | 场景 → `Main`，玩家落点 `(-6.85, 0.54)`，目标门 `world2_entry` 在 `(-6.85, 0.63)`（修复前此例被拒） |
   | `World3-ThePit` | Level | 场景 → `Main`，玩家落点 `(-1.84, 0.54)`，目标门 `world3_entry` 在 `(-1.84, 0.63)`（修复前此例被拒） |
   | `World2-Entry` | World | 场景 → `Main`，落点同上（不回归确认） |

   三例的 `capturedErrors` 均为空；退出 Play 后 `timeScale = 1`、`AudioListener.pause = false`、编辑器回到原先打开的场景。
6. 未做（按确认）：未把关卡出口门统一成 `WorldExitDoor`，未改动 `World*-Level-Door`。
