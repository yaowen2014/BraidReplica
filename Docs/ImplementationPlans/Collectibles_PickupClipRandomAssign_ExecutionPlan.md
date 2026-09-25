# 为未配置 PickupClip 的 Collectible 随机补上拾取音效——执行计划

## 目标

在 `Assets/Scenes/Main/World*/Levels/` 下、且已登记进 `SceneFlowCatalog` 的**正式关卡**里，为所有**没有配置 `PickupClip`** 的 `Collectible.prefab` 实例，随机分配 `got_piece_medium` 或 `got_piece_hard`，使碎片拾取不再静音。

## 范围与基线数据（运行时口径，2026-09-25）

判定来源：`SceneFlowCatalog`（`Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset`）中 `scenePath` 位于 `Assets/Scenes/Main/World*/Levels/` 的关卡共 11 个；`Levels/Raw/` 下的场景不在其中，本次不动。

下表的「实例」按**运行时可枚举到的 `Collectible` 组件**统计（含嵌套在其它 prefab 实例内的子对象），「未配置」按 `SerializedObject` 读到的**有效值**为空判定：

| 场景 | Collectible 实例 | 已配置 PickupClip | 未配置（本次目标） |
| --- | --- | --- | --- |
| World2-ThreeEasyPieces | 3 | 3 | 0 |
| World2-TheCloudBridge | 2 | 2 | 0 |
| World2-Hunt | 1 | 1 | 0 |
| World2-LeapOfFaith | 4 | 4 | 0 |
| World3-ThePit | 0 | 0 | 0 |
| World3-ThereAndBackAgain | 1 | 0 | **1** |
| World3-Phase | 2 | 0 | **2** |
| World3-TheGroundBeneathHerFeet | 2 | 1 | **1** |
| World3-TightChannel | 2 | 2 | 0 |
| World3-IReservable | 2 | 0 | **2** |
| World3-Tingling | 2 | 0 | **2** |
| **合计** | **21** | **13** | **8** |

### 判定口径说明（执行时修正）

首版计划里的静态 YAML 扫描把「其它 prefab 实例中引用 `Collectible.prefab` guid 的嵌套子对象 / `m_Modifications.target` 条目」误算成了 Collectible 实例（例如 `EnemySpawnerCannon`、`SolidTerrain2D` 等实例内部包含 Collectible 子对象），因此得到 27 / 14 的偏大数字。以运行时有效值为准：**21 个实例、13 已配置、8 未配置**，且 8 个未配置实例都没有任何 `pickupClip` 覆盖。

## 判定规则

1. **未配置**的定义：实例没有 `pickupClip` 的 prefab 覆盖，因而沿用 `Collectible.prefab` 的默认值 `pickupClip: {fileID: 0}`（空）。统计确认：14 个实例中**没有**「显式覆盖为 None」的情况，即全部是完全没有覆盖。
2. **已配置的 13 个实例一律不动**：其引用分别是 `got_piece_easy` / `got_piece_easiest` / `got_piece_medium` / `got_piece_hard`，全部位于允许目录内。
3. 允许目录：`Assets/Audios/Environments/Puzzles`（`Collectible.PickupAudioDirectory`）。`CollectibleEditor` 的下拉只列该目录下的片段，`Collectible.ValidatePickupClipPath` 会清掉目录外的引用；本次只在这两个候选内挑，天然合规。
4. 候选片段（本次仅二者）：
   - `Assets/Audios/Environments/Puzzles/got_piece_medium.wav`（guid `89d6a1e72c12ec24982be6f122e4ef11`）
   - `Assets/Audios/Environments/Puzzles/got_piece_hard.wav`（guid `bad6e4d655d61524d827f3e4a4d8e6dc`）

## 随机策略

- 逐实例独立随机，两个候选等概率。
- 使用固定种子的 `System.Random`（拟 `20260925`）以便结果可复现、可审计；执行报告里给出 seed 与 medium/hard 的实际分布。若你更想要不可复现的真随机，我改成无种子。

## 执行方式

### 方案 A（推荐）：走 Unity Editor API，由 Unity 自己写 YAML

在 `UnityREPL`（编辑器主线程）里跑一段一次性脚本：

1. 记录执行前的工作区状态（`git status`）与你当前打开的场景名。
2. 逐个关卡场景：`EditorSceneManager.OpenScene(path, OpenSceneMode.Additive)` —— **附加加载，不关闭也不修改你当前打开的场景**。
3. 在加载的场景内取所有 `Collectible`：`pickupClip == null` 的实例，按随机结果赋值。
4. 对改动过的实例 `PrefabUtility.RecordPrefabInstancePropertyModifications(component)`，然后 `EditorSceneManager.MarkSceneDirty(scene)` + `EditorSceneManager.SaveScene(scene)`，最后 `EditorSceneManager.CloseScene(scene, true)`。
5. 输出每场景改动数、总计、随机分布与 seed。

优点：prefab 覆盖条目由 Unity 序列化，格式一定正确；只新增 `pickupClip` 覆盖，不动其它字段。

### 方案 B（备选，不推荐）

直接改场景 YAML：给对应 PrefabInstance 的 `m_Modifications` 追加
`propertyPath: pickupClip` + `objectReference: {fileID: 8300000, guid: <clip guid>, type: 3}`。
仅在编辑器不可用时使用；手写 YAML 容易破坏场景结构。

## 验证

1. **重读取计数**：保存后再次扫描 11 个场景，未配置实例应从 14 → 0；已配置的 13 个实例引用 guid 与执行前逐一比对不变。
2. **diff 审查**：`git diff --stat` 确认只有 6 个场景文件发生变化；逐场景检查 diff 只新增 `pickupClip` 覆盖条目（`propertyPath: pickupClip` + `objectReference`），不出现其它字段或对象增删。
3. **编辑器抽查**：在编辑器里打开 2～3 个改动过的场景，选中 Collectible 实例，确认 Inspector 的 `Pickup Clip` 显示为 `got_piece_medium.wav` / `got_piece_hard.wav`（自定义 Inspector 的下拉项）。
4. **分布报告**：给出 seed、medium/hard 各自数量，以及每场景明细。

## 风险与回退

| 风险 | 说明 | 处置 |
| --- | --- | --- |
| 场景保存产生额外 YAML 变更 | Unity 保存时理论上只写本次覆盖；若出现无关字段变动 | diff 审查会发现，逐条确认后再提交 |
| 追加加载场景影响编辑器状态 | 只会临时把场景加入 Hierarchy，不改变你当前打开的场景 | 执行后 `CloseScene` 并复核当前场景名未变 |
| 误改已配置实例 | 规则是「只改 `pickupClip == null`」 | 验证步骤 1 的 guid 比对可发现 |
| 回退 | 只涉及场景文件，且本次改动集中在 6 个文件 | 若需回滚：`git checkout -- <场景路径>`（执行前我会先记录工作区状态，只回滚本次涉及的场景） |

注：当前工作区还有与本次无关的未提交改动（`Roboto-Bold SDF.asset`、`ProjectSettings/AudioManager.asset`、`ProjectSettings/QualitySettings.asset`），本次不会触碰。

## 非目标

1. 不改 13 个已配置实例，也不改 `Collectible.prefab` 的默认值。
2. 不动 `Levels/Raw/` 场景、入口场景（World2-Entry / World3-Entry / Main）与知识验证场景。
3. 不新增/迁移音频资源，不改 `fragmentId`、`audioSource` 等其它字段。
4. 不统一既有音效风格（easy / easiest 等既有取值保持原样）。

## 落地约定

1. 执行后先给出「每场景改动数 + 随机分布 + diff 摘要」，**不自动提交**。
2. 你确认后再按仓库规范提交，例如 `chore(scenes): 14 个未配置的 Collectible 补齐随机拾取音效`（无 Issue 编号；长表留在本执行计划文档里）。

## 执行记录（2026-09-25，seed = 20260925）

按方案 A 执行，追加加载各关卡、改完即存盘并关闭；用户当前打开的场景（`World2-LeapOfFaith`）始终未被关闭，执行结束时仍是活动场景。

| 场景 | 改动实例 | 分配 |
| --- | --- | --- |
| World3-ThereAndBackAgain | 1 | `got_piece_hard`（fragment_world3_010） |
| World3-Phase | 2 | `got_piece_medium` ×2（fragment_world3_010 / 011） |
| World3-TheGroundBeneathHerFeet | 1 | `got_piece_hard`（fragment_world3_007） |
| World3-IReservable | 2 | `got_piece_hard`（003）、`got_piece_medium`（010） |
| World3-Tingling | 2 | `got_piece_medium`（009）、`got_piece_hard`（009） |
| **合计** | **8** | **medium 4 / hard 4** |

验证结果：

1. 运行时复扫 11 个关卡：`instances=21 configured=21 missing=0`；各场景片段分布分别为 ThreeEasyPieces `easy/easiest/hard`、TheCloudBridge `easy×2`、Hunt `medium`、LeapOfFaith `easy×2 + medium + easiest`、ThereAndBackAgain `hard`、Phase `medium×2`、TheGroundBeneathHerFeet `medium + hard`、TightChannel `medium×2`、IReservable `medium + hard`、Tingling `medium + hard`。
2. `git diff` 审查：只有 5 个场景文件变化，共新增 8 条 `propertyPath: pickupClip` 覆盖（每条 4 行），其中 4 条引用 `got_piece_medium`（guid `89d6a1e7…`）、4 条引用 `got_piece_hard`（guid `bad6e4d6…`）；没有任何既有 `pickupClip` 行被修改或删除，也没有其它字段/对象变化。
3. 执行前后 `Time.timeScale`、编辑器 Play Mode 状态未变（全程未进入 Play Mode）。
