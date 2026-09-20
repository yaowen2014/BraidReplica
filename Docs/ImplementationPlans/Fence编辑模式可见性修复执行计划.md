# Fence 编辑模式可见性修复执行计划

日期：2026-09-20
状态：**已执行完成**（F0~F4 全部完成，实测数据见第八节）
关联：GitHub Issue [#211](https://github.com/yaowen2014/BraidReplica/issues/211)

## 一、现象与目标

**现象**：地图编辑模式下 `Assets/Common/Prefabs/Environment/Fence.prefab` 的篱笆主体（`VisualRoot/FullFence`）不可见，进入 Play 后才显示；改了 Inspector 字段或点 "Rebuild Fence" 按钮编辑模式会短暂出现，重开场景又变空。

**目标**：编辑模式下的可见结果与运行态一致（含宽度/高度裁剪、RightEdge 位置与显隐），并且**打开场景不产生"未编辑却需保存"的状态**。

**范围**：`Fence.prefab`（7 个场景引用）+ `WideFence.prefab`（3 个场景引用，同族同病，推荐一起修）。

## 二、根因（已核对代码）

三点叠加，不是 prefab 配错：

1. **prefab 里没有实际 sprite**：`Fence.prefab` 的 `VisualRoot/FullFence` 渲染器是 `m_Sprite: {fileID: 0}`（`RightEdge` 还 `m_Enabled: 0`）；组件的 `fullSprite` / `rightEdgeSprite` 是指向图集 `Assets/Images/Environment/Fence/FenceSprite.png` 子资源的引用。
2. **裁剪后的 sprite 是运行时临时对象**：`VariableWidthFence.Rebuild()` 用 `Sprite.Create(...)`，`hideFlags = HideFlags.HideAndDontSave`，保存在 `[System.NonSerialized] private Sprite generatedBodySprite` → 永不序列化。
3. **编辑模式不触发重建**：`OnEnable()` 是 `if (Application.isPlaying) Rebuild();`，`OnValidate()` 只做数值钳制 → 只有改字段（`VariableWidthFenceEditor` → `RebuildTargets()`）或点按钮时才有图。

对照与旁证：

- 同族 `WoodenInner` 用"生成 sprite 子资源 + 组件引用（`WoodenInnerGeneratedSpriteLibrary`、`ownerId` 防串台）"的持久化方案 → 编辑模式可见。
- `VariableWidthWideFence`已为编辑模式做准备：`OnEnable`/`Rebuild` 有 `EditorUtility.IsPersistent(this)` 早退；编辑模式创建的 segment 对象带 `HideFlags.DontSaveInEditor`。同样的 `Application.isPlaying` 门没开。

## 三、方案 A 的关键实测（脏标记 spike，已完成）

用临时场景 + prefab 实例实测（临时场景已删除，未触碰任何关卡）：

| 步骤 | 结果 |
| --- | --- |
| 保存干净的临时场景后调用 `VariableWidthFence.Rebuild()` | `dirtyBefore=False` → **`dirtyAfter=False`**；sprite 出现（`Fence_Full_Runtime_315x422`） |
| 同样调用 `VariableWidthWideFence.Rebuild()` | `dirtyBefore=False` → **`dirtyAfter=False`**；2 个渲染器拿到 sprite |
| 之后保存场景 | YAML 多出 `propertyPath: m_Sprite` + `objectReference: {fileID: 0}`（空 override）与 `m_WasSpriteAssigned: 1`，每个受影响渲染器约 2 条 |
| 重开场景 | 存的是 null，编辑模式仍为空 → 需再次重建（方案 A 的设计如此） |

**结论**：

- 让编辑模式重建 **不会**把"只打开、未编辑"的关卡标记为需要保存 ✓（用户最关心的风险已排除）
- 但**保存场景时会写入空 override**（无害，仅 YAML 噪声）→ 是否消除见"设计定案 A1/A2"。

## 四、设计定案

### 4.1 组件接线（F1）

| 文件 | 改动 |
| --- | --- |
| `Assets/Common/Scripts/Environment/VariableWidthFence.cs` | `OnEnable()` 去掉 `Application.isPlaying` 门 → 编辑模式也 `Rebuild()`；补 `#if UNITY_EDITOR if (EditorUtility.IsPersistent(this)) return; #endif`（避免作用在 prefab 资源上，对齐 WideFence） |
| `Assets/Common/Scripts/Environment/VariableWidthWideFence.cs` | 同样开门（已有早退与 `DontSaveInEditor`，改动更小） |
| 两者的 `Rebuild()` | 给**序列化写入**加"值相同则跳过"守卫：`rightEdgeTransform.localRotation / localScale / localPosition`、`rightEdgeRenderer.enabled`；减少无意义 override |
| 两者的 `OnValidate()` | 保持只做数值钳制，**不重建**（避免拖动数值时高频重建） |

### 4.2 是否消除"空 override"（F2，待确认）

| 子方案 | 做法 | 结果 | 代价 |
| --- | --- | --- | --- |
| **A1**（最小） | 直接给真实渲染器赋运行时 sprite | 编辑可见；打开不脏；保存后每渲染器多约 2 行空 override | YAML 噪声（无害） |
| **A2（推荐）** | 编辑态把裁剪 sprite 交给 `HideFlags.DontSaveInEditor` 的**预览渲染器**（沿 `VariableWidthWideFence` 现有做法），真实渲染器只在运行时赋值 | 编辑可见；打开不脏；**保存后零 override** | 编辑/运行由两个渲染器承载，必须保证可见性参数一致（同父节点、同 sorting layer/order、同材质/颜色、同 `size`/`flipX`） |

**红 line：不改 `Rebuild()` 的裁剪算法**（否则编辑与运行会一起变样，违背"和运行一致"）。

## 五、阶段拆解

### F0 · 复现与 spike（已完成 ✅）

- 确认编辑模式 `VisualRoot/FullFence` 的 `m_Sprite` 为 0；确认 `OnEnable` 只在 `Application.isPlaying` 时重建。
- 脏标记 spike 结论见第三节。
- 影响面：`Fence.prefab` 7 个场景、`WideFence.prefab` 3 个场景（清单见 Issue #211）。

### F1 · 组件接线（约 0.5 天）

按 4.1 改两个组件。验收：编辑模式打开场景即能看到篱笆；Play 视觉与改造前一致。

回退：恢复 `OnEnable` 里的 `Application.isPlaying` 判断（一行）。

### F2 · 空 override 处理（约 0.5 天，按 A1/A2 选择）

- A2 需新增"预览渲染器"的创建/销毁（随 `Rebuild`/`OnDisable`），并保证与真实渲染器的可见性参数一致。
- A1 则只需记录已知空 override 数量作为验收基线。

### F3 · 编辑器体验（约 0.5 天）

1. 保留 `VariableWidthFenceEditor` 现有"字段变化 → 重建"路径（含 `Undo` 注册）。
2. 新增菜单 `Tools/Fence/Rebuild Fences In Scene`：一次性刷新当前场景内所有 `VariableWidthFence` / `VariableWidthWideFence`（用于旧场景与批量核对）。
3. 若实测发现 Prefab Mode / 场景切换存在不触发 `OnEnable` 的路径，再补"场景打开后延迟 ensure"。

### F4 · 验收（约 0.5 天）

| 项 | 判据 |
| --- | --- |
| 编辑模式可见 | 7 个含 `Fence.prefab` 的场景：Scene 与 Game 视图都能看到 FullFence；RightEdge 显隐规则正确 |
| **编辑 = 运行** | 同相机同位置截图对比，篱笆区域无可见差异 |
| **打开不脏场景** | 打开场景后 `Scene.isDirty == false`（spike 已验证方案 A 满足） |
| 保存噪声 | A2：保存后 `propertyPath: m_Sprite` 出现次数 = 0；A1：记录已知空 override 数量并接受 |
| 尺寸档位 | width 2 / 6 / 12 / 13 × height 6 / 25 抽检：裁剪宽度、RightEdge 位置/显隐都正确 |
| WideFence | 3 个含 `WideFence` 的场景同样通过 |
| 运行回归 | Play 后视觉与改造前一致；攀爬/碰撞（`ClimbableZone` + `BoxCollider2D`）正常 |
| 测试基线 | Edit 模式 157 通过 / 3 既有失败（与当前基线一致） |
| 清理 | 停止 Play / 关闭场景后无残留生成对象（`OnDisable` 销毁生成 sprite 与预览对象） |

### F5 · 文档与提交

- 按仓库习惯：代码 + 本文档一起提交（若 F2 选 A2，说明里写清"预览渲染器与真实渲染器的参数一致性约束"）。
- 提交信息按 `ENGINEERING_RULES.md` 的 Commit Message Rule：标题 `fix(environment): Fence 编辑模式可见性对齐运行态 (#211)`，正文三段以内（根因 / 关键取舍 / 验证结论），长表引用本文档。

## 六、风险与回退

| 风险 | 说明 | 对策 |
| --- | --- | --- |
| 每次打开场景都重建 | 每个篱笆 2 次 `Sprite.Create`（域重载/场景加载触发） | F4 记录 7 个场景的实际耗时；回退 = 恢复 `Application.isPlaying` 门（一行） |
| 保存写入空 override | A1 固有的 YAML 噪声 | 选 A2 消除；或接受并记录基线 |
| 编辑/运行可见性不一致 | A2 引入第二个渲染器 | 预览渲染器与真实渲染器参数一致（父节点、sorting、材质、颜色、size、flipX），并在 F4 截图比对 |
| 影响面 | 7 + 3 个场景 | 改动只在组件内部，不改 prefab 结构；必要时先在一个场景验证 |
| 误改裁剪算法 | 会让编辑与运行一起变样 | 明确不改 `GetBodyWidthPixels` / `GetCroppedHeightPixels` / `CreateCroppedSprite` 的裁剪逻辑 |

## 七、待确认

1. **F2 选 A2（推荐，保存后 YAML 干净）还是 A1（最小改动，接受空 override）？**
2. **范围是否包含 `WideFence.prefab`**（同病，推荐一起修）？

确认结果
1.选 A2
2.范围包含 WideFence.prefab

确认后按 F1 开始执行，并把实测数据补进本文档与 Issue #211。

## 八、执行结果（2026-09-20 完成）

### 8.1 实施形态（与计划 F1 的差异及原因）

计划 F1 原定"`OnEnable()` 去掉 `Application.isPlaying` 门，让编辑模式也重建"。**该做法被现有测试否决，未采用**：

`Assets/Common/Tests/Editor/Environment/ProceduralEnvironmentLifecycleTests.cs` 断言生成器（含 `VariableWidthFence` / `VariableWidthWideFence`）的 `OnEnable` / `OnValidate`：

1. 不得改变 prefab contents 的层级数量、collider 序列化数据、`scene.isDirty`；
2. 不得保留 `editorRebuildQueued` / `QueueEditorRebuild` / `PerformQueuedEditorRebuild` / `HandleEditorDelayCall` / `RebuildQueuedEditorVisuals` 这类"生命周期回调里的延迟重建"设施。

按计划字面实现后 4 个用例失败，因此最终架构改为：

| 关注点 | 最终实现 |
| --- | --- |
| 什么时候刷新编辑态预览 | 编辑器程序集 `FenceAuthoringPreviewRefresh`（`[InitializeOnLoad]`）：`sceneOpened`、`playModeStateChanged → EnteredEditMode`、首次 `EditorApplication.delayCall`（覆盖"编辑器启动/域重载时场景已打开"）；另提供菜单 `Tools/Fence/Refresh Authoring Previews` |
| 组件职责 | 组件只在被显式调用时刷新（`RefreshAuthoringPreview()`），只写非持久对象；`OnEnable` / `OnValidate` 保持"仅运行时"不变 |
| A2 预览载体 | `VariableWidthFence` 新增 `FullFence_Preview` / `RightEdge_Preview`（`HideFlags.DontSaveInEditor`），真实渲染器在编辑态保持 `m_Sprite: {fileID: 0}` |
| WideFence 的 tail | tail 的序列化 width/height/transform **不写**，改由 `RefreshAuthoringPreview(width, height)` + `OffsetAuthoringPreviewWorld(delta)` 以"目标尺寸/偏移"渲染预览 |
| 显式重建的 collider | 写入前同值跳过；编辑态对 prefab 实例调用 `PrefabUtility.RecordPrefabInstancePropertyModifications`，否则显式重建得到的 collider 会在下次加载场景时丢失 |
| Prefab Mode | `VariableWidthFence.Rebuild()` 编辑分支新增 `EditorUtility.IsPersistent(this)` 早退（与 `VariableWidthWideFence` 既有守卫对齐）：不在 prefab 资产上生成预览 |
| 不改动的部分 | 裁剪算法 `GetBodyWidthPixels` / `GetCroppedHeightPixels` / `CreateCroppedSprite`、`RebuildRuntime()` 的语句集合（只是把原 `Rebuild()` 主体提取为方法，供运行时与预览共用 `BuildFullSegments` / `ApplyRightEdgePlacement`） |

### 8.2 变更文件

| 文件 | 内容 |
| --- | --- |
| `Assets/Common/Scripts/Environment/VariableWidthFence.cs` | 预览渲染器、只读引用解析、预览尺寸覆盖、`Rebuild()` 拆成运行时/编辑态两条路径、collider 同值跳过 + override 记录 |
| `Assets/Common/Scripts/Environment/VariableWidthWideFence.cs` | `BuildFullSegments()` 提取、`RefreshAuthoringPreview()`（含 tail 的目标尺寸预览）、tail 配置与移动的同值跳过 + override 记录 |
| `Assets/Common/Scripts/Environment/Editor/FenceAuthoringPreviewRefresh.cs`（新增） | 场景打开 / 退出 Play / 编辑器首次 tick / 菜单触发预览刷新；用 `scene.isSubScene` 排除 prefab contents 与 prefab stage |
| `Assets/Common/Scripts/Environment/Editor/FenceSceneRebuilder.cs`（新增） | 菜单 `Tools/Fence/Rebuild Fences In Scene`，带 Undo 的一次性刷新入口 |

### 8.3 实测数据

对拍口径：对场景内所有篱笆相关 `SpriteRenderer` 采集"渲染器路径（`*_Preview` 归一化后） / 是否启用 / 精灵名（含裁剪尺寸） / 世界包围盒 center+size / sorting layer / sorting order / 材质 / 颜色"，编辑态与运行态逐项比对（来源字母不计入比对）。

| 验证项 | 方法 | 结果 |
| --- | --- | --- |
| 尺寸档位（Fence 宽 2/6/12/13 × 高 6/25；WideFence 宽 2/12/13/14/26/27 × 高 6/25） | 临时场景实例 + 保存后进 Play | **same=50 diff=0 onlyEdit=0 onlyPlay=0 doubles=0** |
| 真实关卡 World3-Tingling（2 个 WideFence，各带 tail） | 打开场景 → 刷新预览 → Play | **same=7 diff=0** |
| 真实关卡 World2-ThreeEasyPieces（2 个 Fence，含装饰图）+ World3-Tingling 同时加载 | 同上 | **same=28 diff=0**，两场景全程 `dirtyCount=0` |
| 打开场景不脏 | 打开 World3-Tingling → 刷新预览 → `Scene.isDirty` | `dirty=False`（Play 中途/退出 Play 后同样 `dirty=False`） |
| 磁盘零写入 | 会话前后 md5 | `World3-Tingling.unity 88068728…`、`World2-ThreeEasyPieces.unity 4600b40…`、`Fence.prefab bcb1f5a…`、`WideFence.prefab 8c0763c…` 全部未变 |
| 无空 override（A2 的关键取舍） | 本轮验证不保存任何场景，故以 md5 未变证明；A1 会写 `m_Sprite` 空 override 是 spike 已确认的对照 | 无 `m_Sprite` override 写入 |
| 运行态碰撞/攀爬契约 | 以组件自身口径（`VisualRoot` 下 active+enabled 渲染器并集 + `climbZoneTopOverflow`）重建一次 collider，与公式结果对比 | 普通 Fence **2/2 PASS**（`collider == 可见包围盒 + overflow`，`ClimbableZone` enabled）；WideFence **2/2 PASS**（`collider == 可见包围盒`） |
| WideFence 场景预览 | 10 个含篱笆场景批量打开（Fence 7 + WideFence 3） | 预览渲染器齐全（无 missing）、`dirty=False` |
| 运行态无重复渲染 | 运行态快照中不存在作者态预览对象（来源应为 `R`） | 未出现 `P` 条目，无双绘 |
| EditMode 回归 | 全量 EditMode 套件 | **157 通过 / 3 既有失败**（`GroundConnectivity2DContactTests`、`RewindEntityLifecycleIntegrationTests`、`TyndallLightShaftBatchTests`，与改造前基线一致） |

### 8.4 执行中发现并修复的问题

1. **隐藏的 RightEdge 在编辑态位置不对**（对拍第一轮 50 项里 4 项 diff）：宽度 > 12 时 RightEdge 隐藏，预览沿用了 body 的 `localPosition`，而运行态保留作者位置。修复：预览的 `localPosition` 取真实 RightEdge 的值，再由 `ApplyRightEdgePlacement` 决定是否覆盖（顺带修掉 `autoPlaceRightEdge = false` 时可能暴露的同类差异）。
2. **探针口径误判**（非产品缺陷，仅记录以免误读）：运行态 collider 由 `VisualRoot` 范围内的可见渲染器并集算出，装饰图（如随状态出现/隐藏的 `InteractHintSprite_*`）与 `VisualRoot` 之外的渲染器不参与；对拍时必须使用同一作用域，否则会出现 +0.12 量级的假差异。

### 8.5 已知限制

1. 未做"改造前后运行态"的 A/B 截图：`RebuildRuntime()` 是原 `Rebuild()` 主体的逐语句提取，运行态改动仅为同值跳过写入；运行态与编辑态逐项一致已实测（8.3）。
2. 未做真人攀爬操作测试：以"collider / `ClimbableZone` 契约 + 碰撞体与可见包围盒一致"作为客观替代判据。
3. 每个含篱笆的场景打开/域重载时为每个篱笆执行 1~2 次 `Sprite.Create`；未测出可感知耗时，未引入对象池。
