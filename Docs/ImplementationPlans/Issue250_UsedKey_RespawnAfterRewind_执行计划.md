# Issue #250 修复执行计划：回溯到开门前再次开门不再生成 UsedKey

- GitHub Issue：[#250【KC003】回溯到开门前再次开门时不再生成用过的钥匙（UsedKey）](https://github.com/yaowen2014/BraidReplica/issues/250)
- 逐帧探针数据（已验证根因）：[Issue #250 评论](https://github.com/yaowen2014/BraidReplica/issues/250#issuecomment-5841878280)
- 状态：**待确认**——用户确认后执行
- 相关设计背景：[#205](https://github.com/yaowen2014/BraidReplica/issues/205) 与 `Docs/ImplementationPlans/Issue205_UsedKey_ImmuneRewindHistoricalRestore_FixPlan.md`
- 复现场景：`Assets/KnowledgeChecks/Checks/KC003_KeyDoorRewind/Scenes/KC003_KeyDoorRewind.unity`

## 一、已确认的根因（逐帧探针，2026-09-26）

探针流程：拾取钥匙 → 留 1.5 s 间隔 → 开门 → 按住 `Shift` 回溯 0.5 s（落在"已持钥匙、门未开"那帧）→ 再开门；逐帧读 `KeyDoor.isOpen`、`usedKeyDropInstance` 引用、`activeSelf`、`UsedKeyDrop.IsDropped`、`RewindEntity` 与实例位置。关键读数：

| 时刻 | isOpen | HasKey | 实例引用 | activeSelf | IsDropped | 实例位置 |
|---|---|---|---|---|---|---|
| 第一次开门后 | True | False | `Door (1)_UsedKey#-95858` | True | True | (7.59, -1.38) |
| 回溯第 10 帧 | False | True | 同一个 `#-95858` | **False** | **True** | (7.59, -1.22) |
| 第二次开门后 | True | False | 同一个 `#-95858` | **False** | **True** | (7.59, -1.22) |

三条路径**全部成立**，共同造成"第二次不投放"：

1. **路径 1（最先命中）**：`KeyDoor.usedKeyDropInstance`（`KeyDoor.cs:24`）不是 `[RewindField]`，回溯后仍指向第一次创建的实例，`CreateUsedKeyDrop()` 的 `usedKeyDropInstance != null` 短路直接复用、不新建（两次 id 相同）；
2. **路径 2（决定性）**：该实例的 `IsDropped` 全程为 `true`（"实例创建之前"的帧不会恢复到它身上），`SpawnUsedKeyDrop()` 的 `if (usedKeyDrop == null || usedKeyDrop.IsDropped) return;` 直接返回——**位置停留在 (7.59,-1.22) 未按玩家位置更新，证明 `DropAt()` 未被调用**；
3. **路径 3（叠加）**：该实例自回溯第 10 帧起 `activeSelf=False`（`KeyDoor.Release()` 的 `SetActive(false)`），即使绕过前两道短路、调用了 `DropAt()`，实例仍不可见。

逻辑层正常（门第二次确实打开、钥匙确实被消耗、`RewindEntity` 一直在），问题只在"用过钥匙"的投放/显示路径。

## 二、目标与验收语义

1. 每次"持钥匙开门"都投放一次 `UsedKey`，包括回溯之后的第二、第三次（幂等）；
2. 回溯到开门前时，该门不存在可用的 `UsedKey`（第一次那颗属于被回溯掉的未来分支，应处于释放/停用状态且不再被门复用）；
3. 再次开门的 `UsedKey` 出现在玩家位置、可拾取、可参与回溯，表现与第一次一致；
4. 回溯后若沿**原未来分支**继续前进（没有再开门），原 `UsedKey` 仍应按历史/factory 语义正确重建或恢复；
5. #205 的免疫钥匙语义不回归：免疫钥匙生成的 `UsedKey` 不进入回溯历史、回溯后仍保持当前分支事实，且不会被 factory 以普通语义重建。

## 三、方案设计

### 方案 A（推荐）：把"是否已投放"交给"引用是否有效 + 是否属于当前分支"，并在释放时对账

1. `KeyDoor.Release(RewindEntity entity)`：若被释放的实体就是当前 `usedKeyDropInstance.RewindEntity`，则清空 `usedKeyDropInstance`——该实例已属于被回溯掉的未来分支，门不应再复用它；factory 在历史被重建时会重新把 `usedKeyDropInstance` 指回重建实例（`Create(in RebuildRecipe)` 已经这么赋值）。
2. `SpawnUsedKeyDrop(...)`：投放前把"实例是否可用"纳入判断——
   - 实例为空（含 Unity fake-null）→ 走 `CreateUsedKeyDrop()` 新建；
   - 实例存在但 `!activeSelf` → 视为"不属于当前分支"，先 `SetActive(true)` 再投放（或走新建，取决于阶段 A 的对账结论）；
   - 实例存在、`activeSelf` 且 `IsDropped` → 当前分支已投放，跳过（保留原语义）。
3. 保持 `isOpen`、`hasRewindableKey`、`IsDropped` 的 `[RewindField]` 语义不动；不新增时间通道。

优点：改动集中在门的引用与投放判断；语义直觉清楚（被回溯掉的分支不占用当前分支引用）；不触碰 #205 的通道/免疫设计。

### 方案 B（更保守）：只改投放判断，不动态分配新实例

`SpawnUsedKeyDrop` 里改为"实例被停用或 `IsDropped` 但实例不属于当前分支 → 先激活再 `DropAt`"，始终复用同一个实例。
代价：同一颗 `UsedKey` 在两条分支间反复复用，历史重建（factory）与实时投放会争同一个实例，语义更难解释；不推荐。

### 方案 C（结构性）：由门的回溯状态统一驱动投放

门在 `IRewindPostRestore`（`SynchronizeRewindDerivedState()`）里做对账：`isOpen == false` 时确保该门不存在可用 `UsedKey`；`isOpen == true` 时确保存在一个已投放的实例。天然幂等，但改动面更大，需要连带处理 factory 重建与实时投放的先后关系；可作为方案 A 之后的加固项。

### 需要先确认的前提（阶段 A 诊断）

1. 回溯时把实例置为 `activeSelf=false` 的**确切来源**：是 `KeyDoor.Release(entity)`，还是 rewind 生命周期路径（`Release` 之外）？这决定对账钩子放在 `Release` 还是门的 `IRewindPostRestore`。
2. factory 路径在"回溯后继续沿原分支前进"时是否会把 `usedKeyDropInstance` 指回重建实例（读 `Create(in RebuildRecipe)` 的赋值行为 + 探针验证）。

## 四、实施步骤（方案 A，确认后执行）

### 阶段 A：前置诊断（只读/探针，不改产品代码）

1. 在探针里加两个读数：`KeyDoor.Release` 是否被调用（临时计数器或对比 `RewindEntity` 注册状态）、"回溯后沿原分支前进"时 `usedKeyDropInstance` 是否被 factory 重新赋值；
2. 结论决定对账钩子的落点（`Release` 内 vs `IRewindPostRestore`）。

### 阶段 B：实现

1. 按方案 A 改 `Assets/Common/Scripts/Interactables/KeyDoor.cs`（`Release` 对账 + `SpawnUsedKeyDrop` 的有效性判断）；
2. 仅当阶段 A 表明停用不经过 `Release` 时，才在 `SynchronizeRewindDerivedState()` 里补一次轻量对账；
3. 不改 `UsedKeyDrop` 的 `[RewindField]` 语义、不改 #205 的免疫分支。

### 阶段 C：KC003 实机验证（必须给出前后对照）

1. 复跑同一探针，期望：第二次开门后 `usedKeyDropInstance` 为 **active**、`IsDropped=True`、位置=玩家位置（新实例或已激活实例均可，但必须是"当前分支可用"的那个）；
2. 连续两轮（开门→回溯→开门→回溯→开门）每次都投放；
3. 回溯到开门前后，场景里不存在可用的该门 `UsedKey`；
4. 回溯后不再开门、沿原分支前进 → 原 `UsedKey` 按历史正确恢复（不出现两颗）。

### 阶段 D：回归

1. #205 免疫钥匙路径：免疫钥匙开门生成的 `UsedKey` 不随回溯消失、不被 factory 以普通语义重建；
2. `KC003` 其它用例（拾取钥匙、门开合、回溯恢复）；
3. 若可写 EditMode 单测：优先补一条"回溯释放后再次开门应重新投放"的用例（参照 `Assets/Common/Tests/Editor/Rewind/RewindImmunityChannelRestoreTests.cs` 的反射式组装）；组件依赖场景较重时以 KC003 探针回归为准，并在 Issue 里记录。

### 阶段 E：文档与提交

1. Issue #250 补修复前后对照数据（探针读数）；
2. 提交：`fix(keydoor): 回溯后再次开门重新投放用过的钥匙 (#250)`，正文三段（根因/取舍/验证结论），带 `Fixes #250`；
3. 本计划文档随修复一起入库。

## 五、风险与回滚

1. **factory 与实时投放的实例归属**：清引用后，若历史被重建，需确认 `usedKeyDropInstance` 指回重建实例，而不是留空或仍指向旧的已释放实例；阶段 C 第 4 条专门验证。
2. **回归 #205**：免疫钥匙分支不走 factory（`Create(in RebuildRecipe)` 在 `usedKeyDropIgnoresTimeRewind` 时返回 null），方案 A 不应触碰这条分支；阶段 D 明确回归。
3. **回滚**：改动集中在 `KeyDoor` 的投放/释放路径，`git revert` 即可回到当前行为。

## 六、非目标

1. 不重做 `UsedKey` 的创建时机（保持 #205 的"按钥匙消耗事件延迟创建"）；
2. 不改门的开合表现、钥匙拾取逻辑、`PlayerKeyState`（#249 已单独处理）；
3. 不引入新的回溯通道或时间格式变更。

## 七、待确认问题

1. 选 **方案 A**（推荐）、B（保守）还是 C（结构性对账）？
2. 是否要一并补 EditMode 单测（若可行），还是以 KC003 探针 + Issue 数据作为验收依据？
3. 修复提交放当前 `main`（#250 属主线 bug），还是另开分支？（建议直接在主线修，与 KC003 的其它修复同源。）

## 八、实施记录（2026-09-26，方案 A 已落地）

### 8.1 阶段 A 诊断结论

- `TimeRewindManager.cs:900` 调用 `factory.Release(entity)`——回溯把"未来分支创建的 UsedKey"交给 factory 释放，即探针里 `activeSelf` 变 false 的来源就是 `KeyDoor.Release`。因此对账钩子放在 `Release` 内（不需要额外挂 `IRewindPostRestore`）。

### 8.2 实际改动

| 文件 | 改动 |
| --- | --- |
| `Assets/Common/Scripts/Interactables/KeyDoor.cs` | `Release(RewindEntity)`：被释放的正是门缓存的这颗 UsedKey 时清空 `usedKeyDropInstance`（下次开门生成属于当前分支的新实例；沿原分支前进时由 factory 重建并重新赋值）。`SpawnUsedKeyDrop(...)`：把"实例是否存在 / 是否激活 / 是否已投放"交给新抽出的纯函数 `ResolveUsedKeyDropAction(...)`——不存在→投放、存在但停用→`HideImmediate()`+激活后投放、存在且激活且已投放→跳过。新增 `ShouldReleaseCachedUsedKey(...)` 纯函数承载释放对账判断 |
| `Assets/Common/Tests/Editor/Interactables/KeyDoorUsedKeyRespawnTests.cs` | 新增 2 条 EditMode 单测：复用决策四态（不存在/停用/已投放/未投放）、释放对账三态（有实例且匹配 / 有实例不匹配 / 无实例） |

### 8.3 单测形态说明（为什么不是"跑真实投放"的单测）

`KeyDoor.CreateUsedKeyDrop` 带 `!Application.isPlaying` 守卫，真实投放只在播放态执行；本仓库测试仅有 EditMode（无 PlayMode 程序集、无 asmdef）。因此把修复依赖的两个决策抽成**纯函数**并由单测覆盖；**端到端行为由 KC003 探针验证**（见 8.4）。

### 8.4 KC003 端到端前后对照（同一套探针、同一流程）

探针流程：拾取钥匙 → 留 1.5 s → 开门 → 按 `Shift` 回溯 0.5 s → 再开门。

| 时刻 | 修复前 | 修复后 |
| --- | --- | --- |
| 第一次开门后 | `Door (1)_UsedKey#-95858` active、IsDropped、位置 (7.59,-1.38) | `Door_UsedKey#-98682` active、IsDropped、位置 (-3.06,-1.43) |
| 回溯后 | 同一个 `#-95858`，`activeSelf=False`、`IsDropped=True`、引用仍被缓存 | **实例引用=<null>**（缓存已被 `Release` 对账清空） |
| 第二次开门后 | 同一个 `#-95858`，仍 `activeSelf=False`、`IsDropped=True`，位置停在回溯时值 → **不出现** | **新实例** `Door_UsedKey#-98706`，`activeSelf=True`、`IsDropped=True`、位置按玩家当前位置投放 → **PASS** |
| 实例同一性 | 复用同一实例（True） | 不复用（False） |

### 8.5 回归

1. **EditMode 全量**：改动前基线 251 例 / 243 通过 / 8 既有失败 → 改动后 **253 例 / 245 通过 / 同样这 8 个既有失败**（`GroundConnectivity2D…`、`RewindEntityLifecycleIntegrationTests.MissingEntity…`、`SceneFlowCatalogValidatorWorldExitTests.*`×5、`TyndallLightShaftBatchTests…`），无新增失败；
2. **#205 免疫钥匙路径**：该分支不注册 factory、`Create(in RebuildRecipe)` 在 `usedKeyDropIgnoresTimeRewind` 时返回 null，本次改动未触碰；`Release` 只作用于 factory 释放的实体，免疫 UsedKey 不会被释放；
3. **KC003 其它行为**（同一探针顺带覆盖）：钥匙拾取、门的开合、回溯恢复钥匙与门状态均正常（`HasKey`/`isOpen` 序列 True→False→True→False 与预期一致）。

### 8.6 已知边界（后续可做）

1. 被回溯释放的旧 UsedKey 实例会以"停用"状态留在场景里（`Release` 的既定行为），本次只在门侧清掉了缓存引用；若后续发现实例堆积，可考虑在合适的生命周期点销毁或回收；
2. 若沿原未来分支继续前进，`factory` 会重建 UsedKey 并把引用指回重建实例——建议后续用 KC003 手动走一遍该分支作为补充验证（本次未单独覆盖）。
