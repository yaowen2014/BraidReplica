# Issue #202：Play Mode 退出后场景意外变更——执行计划

## Issue

- GitHub Issue：[ #202 Play Mode 退出后未编辑的场景仍被标记为已修改](https://github.com/yaowen2014/BraidReplica/issues/202)
- 受影响场景：`Assets/Scenes/Main/World2/Levels/World2-TheCloudBridge.unity`

## 目标

在没有任何用户地图编辑的前提下，进入并退出 Play Mode 不得使任何已打开场景进入 Dirty 状态，也不得让 Git 工作区出现意外的场景修改。

显式的关卡美术编辑（修改生成参数、点击重建或重新生成变体）仍应能正确更新生成视觉和碰撞体，并具备 Undo 支持。

## 根因

这不是纯粹的 YAML 换行或序列化格式问题。现有 diff 包含生成子物体的名称、fileID、父子关系、位置、Sprite、排序层级与 Collider 数据的实质变化。

场景中存在以下程序化环境组件：

- 4 个 `VariableWidthOneWayPlatform`
- 3 个 `VariableWidthDeadlySurface`
- 2 个 `VariableHeightLadder`

目标场景中的前三类组件共同存在以下问题：

1. 组件带有 `[ExecuteAlways]`。
2. `OnEnable` 和/或 `OnValidate` 在非 Play Mode 通过 `EditorApplication.delayCall` 排队完整 `Rebuild()`。
3. 退出 Play Mode 后，Unity 已回到 Edit Mode，`Application.isPlaying == false`，因此这些回调被执行。
4. `Rebuild()` 销毁后重建 `VisualRoot` 下的程序化子物体；`VariableWidthDeadlySurface` 还会显式调用 `EditorUtility.SetDirty`。

对应实现：

- `Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs`
- `Assets/Common/Scripts/Environment/VariableWidthDeadlySurface.cs`
- `Assets/Common/Scripts/Environment/VariableHeightLadder.cs`

全项目审计还发现两类使用完全相同“生命周期回调 → 延迟重建”模式的程序化生成器：

- `Assets/Common/Scripts/Environment/VariableWidthFence.cs`
- `Assets/Common/Scripts/Environment/VariableWidthWideFence.cs`

它们虽未出现在 `World2-TheCloudBridge` 的当前组件查询结果中，但会影响所有引用它们的场景。因此 Issue #202 的修复范围必须覆盖全部五类程序化环境生成器，而不是仅处理目标地图。

此外，项目中还有一组 `[ExecuteAlways]` 或 Edit Mode `OnValidate` 组件会自动写入 Transform、Renderer、引用或预览对象。它们尚未被当前 diff 证明为本 Issue 的直接来源，但必须纳入第二阶段审计，防止修复五类生成器后其他地图仍在退出 Play Mode 时变 Dirty。

## 实施范围

### 1. 禁止五类程序化生成器在生命周期回调中自动重建

对以下五个程序化环境组件执行一致改造：

- `VariableWidthOneWayPlatform`
- `VariableWidthDeadlySurface`
- `VariableHeightLadder`
- `VariableWidthFence`
- `VariableWidthWideFence`

- 移除 `OnEnable` 中的 Edit Mode 重建排队。
- 移除 `OnValidate` 中的 Edit Mode 重建排队。
- 删除不再需要的 `editorRebuildQueued`、`QueueEditorRebuild()` 和延迟回调方法。
- 保留运行时所需行为；本次不以移除 `[ExecuteAlways]` 为目标，避免扩大行为变更范围。

退出 Play Mode、域重载、打开场景、Prefab 导入和普通 Inspector 重绘均不得创建、删除或重新排序场景子物体。

### 2. 将生成器的 `OnValidate` 收敛为无层级副作用的校验

`OnValidate` 只保留必要的标量约束和兼容性校验，例如宽高下限、索引范围与数值范围。

在 Edit Mode 下，禁止由五类生成器的 `OnValidate` 自动执行以下操作：

- 创建或销毁 `VisualRoot` 及其子物体；
- 重建 SpriteRenderer、改变图块随机选择或排序；
- 修改 Collider 尺寸/点集；
- 自动写入缺失引用、自动生成皮肤数组或迁移数据。

这些会持久化改变场景的数据，只能在明确的编辑操作或受控迁移工具中发生。

### 3. 保持显式的程序化环境编辑工作流

保留以下显式操作，并确保它们是唯一会重建生成层级的入口：

- `Rebuild Platform` / `Rebuild Ladder` / `Rebuild Deadly Surface` / `Rebuild Fence` / `Rebuild Wide Fence`；
- `Regenerate Variants` / `Regenerate Middle Flips`；
- 由用户在 Inspector 中实际修改生成参数后触发的一次重建。

实现要求：

- 重建前调用 `Undo.RegisterFullObjectHierarchyUndo`。
- 重建后只在明确的用户操作路径调用 `EditorUtility.SetDirty`。
- 五类组件的 Custom Editor 都使用 `BeginChangeCheck` 或 `ApplyModifiedProperties()` 的返回值识别用户编辑，并在一次属性提交后重建一次。
- 为目前没有 Custom Editor 的 `VariableWidthDeadlySurface`、`VariableWidthFence`、`VariableWidthWideFence` 新增对应 Inspector；它们不得再依赖 `OnValidate` 自动重建。

### 4. 明确重建与修复/迁移的责任边界

当前 `TryAssignDefaultSkins()`、`AssignReferences()`、`EnsureVisualRoot()`、`ConfigureRequiredComponents()` 等方法会修改序列化对象或场景层级。

- 仅在 `Reset`、显式 `Rebuild`、专用 Repair/Migration 操作或 prefab builder 中调用它们。
- 不从 Edit Mode 生命周期回调调用它们。
- 如果已有旧场景缺少必要引用，提供明确的 Repair/Rebuild 操作，而不是在加载或退出 Play Mode 时静默修复。

### 5. 审计其余 Edit Mode 自动写入组件

#### 第二阶段必要性与优先级

第一阶段完成后，第二阶段仍有必要执行，但不应将所有命中 `OnValidate` 的组件直接重构。应分为“已确认的自动持久化写入，必须修复”与“存在风险，先以干净场景回归测试验证”两类。

静态复查发现，原第一阶段范围遗漏了一个与 Issue #202 根因完全相同的正式关卡组件：

| 优先级 | 组件 | 证据与处理方向 |
| --- | --- | --- |
| 必须 | `SolidMovingPlatform` | `OnValidate` 会补引用和默认资源，并通过 `EditorApplication.delayCall` 排队 `RebuildVisuals()`；回调最终调用 `EditorUtility.SetDirty`。该组件已用于 World2 和 World3 多张正式地图。应按第一阶段生成器的同一规则处理：Edit Mode 生命周期只保留纯数值校验；重建、补引用、默认资源写入和 Collider/视觉更新仅由显式 Inspector 操作触发，并具备完整 Undo。横向与纵向 Prefab 都必须覆盖测试。 |
| 必须 | `CannonFacingController` | `[ExecuteAlways]` 的 `Awake`、`OnEnable`、`OnValidate` 都会写入 `FacingRoot.localScale`。应将 Edit Mode 生命周期改为只读；朝向变更改由用户显式 Inspector 操作应用，或仅在运行时应用。 |
| 高 | `GoldenHighlightSpriteRenderer`、`SpriteColorOverlay`、`SpriteCropFeather` | 编辑态生命周期会写入 `SpriteRenderer.sharedMaterial`，并将原始材质/“已捕获”状态写入序列化字段。应将缓存状态改为非序列化运行时数据，禁止生命周期自动变更 `sharedMaterial`；保留基于 `MaterialPropertyBlock` 的非持久化预览，材质配置改为显式编辑操作。 |
| 高 | `TyndallLightShaft` | `OnEnable` / `OnValidate` 会自动写入 `sharedMaterial`。其 rest pose 已是非序列化状态，但材质写入仍须从自动生命周期路径移除；运行时动画和 PropertyBlock 更新应保留。 |

下列组件有实际风险，但尚未证明会在无用户操作的 Play Mode 往返中产生持久化场景修改；必须先建立复现测试，再决定是否改动：

- `CannonFuseController` / `FuseBurnEffect`：预览对象已递归使用 `HideFlags.DontSaveInEditor`，方向正确；但 Edit Mode 仍会自动补 `fuseAnchor`、刷新 LineRenderer 和预览状态。
- `CloudPlatform`、`KeyDoor`、`LevelEntryDoorDisplay`：`OnValidate` 会补引用或同步 Sprite、Collider、Transform；它们不是 `[ExecuteAlways]`，但不得因静态推测直接重构。
- `KeyPickup`、`UsedKeyDrop`、`DeadlySurface` 及审计中新发现的普通 `OnValidate` 同步器：纳入同一回归测试清单，只有证明其生命周期写入持久状态时才修复。

第二阶段执行顺序：

1. 先补修 `SolidMovingPlatform`，将其视为第一阶段遗漏的同类根因，而不是可选优化。
2. 修复 `CannonFacingController` 的 Edit Mode Transform 写入。
3. 收敛四个渲染组件的自动材质/缓存写入：`GoldenHighlightSpriteRenderer`、`SpriteColorOverlay`、`SpriteCropFeather`、`TyndallLightShaft`。
4. 对 Fuse、Door、Cloud、Pickup 等候选组件按测试失败结果逐项修复，避免扩大范围。

`Assets/Scenes/Main/World3/Levels/World3-TightChannel.unity` 可作为第二阶段的早期验收场景：当前 clean 状态下包含 4 个 `CannonFacingController`、4 个 `CannonFuseController` 和 2 个 `SpriteCropFeather`。这表明这些组件不会在每次生命周期触发时必然使场景变 Dirty，但其自动写入路径仍不符合本 Issue 的目标。

对所有 `[ExecuteAlways]` 组件及其余会在 Edit Mode 执行 `OnEnable` / `OnValidate` 的高风险组件进行逐项审计。重点对象包括：

| 类别 | 当前高风险组件 | 审计要点 |
| --- | --- | --- |
| 炮台视觉 | `CannonFacingController` | 生命周期回调是否修改子物体 `localScale`。 |
| 炮台预览 | `CannonFuseController`、`FuseBurnEffect` | 预览对象是否始终使用 `HideFlags.DontSaveInEditor`；自动补引用、LineRenderer 刷新是否写入场景。 |
| Sprite 表现 | `GoldenHighlightSpriteRenderer`、`SpriteColorOverlay`、`SpriteCropFeather` | `OnEnable` / `OnValidate` 是否写入 `SpriteRenderer.sharedMaterial`，以及停用/退出 Play Mode 后能否无损还原。 |
| 光束表现 | `TyndallLightShaft` | 是否自动修改 `sharedMaterial`、Transform 或捕获并持久化 rest pose。 |
| 普通 `OnValidate` 同步 | `CloudPlatform`、`KeyDoor`、`LevelEntryDoorDisplay` 及审计中新增对象 | 是否在非用户编辑路径写入 Sprite、Collider、Transform、引用或序列化状态。 |

审计规则：

- Edit Mode 生命周期回调默认只能读取状态、进行纯数值校验或刷新不持久化的预览。
- 自动创建的预览对象必须递归使用 `HideFlags.DontSaveInEditor`，且不成为场景序列化层级的一部分。
- `OnEnable` / `OnValidate` 不得自动写入持久化的 Transform、Collider、Renderer 的 `sharedMaterial`、序列化引用或业务状态。
- 若某组件需要编辑器预览，改由 Custom Editor 的用户操作或不持久化预览机制驱动；不得将预览实现为场景资产修改。

第二阶段对每个命中组件先添加复现测试；只有证明存在持久化写入时才改动该组件，避免把正常的运行时初始化扩大为无关重构。

## 测试计划

### 自动化 Editor 测试

新增或扩展环境组件的 Editor 测试，覆盖：

1. 五种生成器在 Edit Mode 生命周期回调后不改变已存在的生成层级、子物体数量或 Collider 数据。
2. 显式重建后，OneWay Platform 的图块、EdgeCollider2D 和 Effector 配置正确。
3. 显式重建后，Deadly Surface 的生成尖刺、表面 Collider 和 KillZone Collider 正确。
4. 显式重建后，Ladder 的视觉子物体与 `ClimbableZone` Collider 正确。
5. 显式重建后，Fence / Wide Fence 的视觉、Collider、生成 Sprite 与临时生成段正确。
6. 显式的参数编辑路径可 Undo，且只触发一次重建。
7. 以临时测试场景验证：场景加载、等待 Editor 延迟回调、进入/退出 Play Mode 后保持未 Dirty。
8. 对第二阶段审计组件建立共用回归测试：在无用户编辑的情况下调用其 Edit Mode 生命周期路径后，场景序列化快照和 Dirty 状态不变。
9. 对 `SolidMovingPlatform` 单独覆盖横向与纵向 Prefab：生命周期、等待 Editor 延迟回调、进入/退出 Play Mode 后，生成视觉层级、Collider 数据、序列化快照和 Dirty 状态均保持不变；显式参数编辑/重建仍可 Undo。
10. 对 `CannonFacingController` 和四个渲染组件覆盖 Edit Mode 生命周期：不得改变 `Transform`、`sharedMaterial` 或序列化缓存字段；仅用户显式编辑或运行时路径可应用对应效果。
11. 对 Fuse、Door、Cloud、Pickup 等候选组件先使用同一临时干净场景测试夹具复现；测试失败才将其纳入修复集。

### 手工验收

1. 确保目标场景在测试前没有待保存的用户编辑。
2. 打开 `World2-TheCloudBridge.unity`，不操作 Hierarchy、Inspector 和 Scene View。
3. 进入 Play Mode，等待正常运行，再退出。
4. 检查 Unity 场景标签不显示 `*`，并执行：

   ```bash
   git status -- Assets/Scenes/Main/World2/Levels/World2-TheCloudBridge.unity
   ```

5. 修改一项 OneWay Platform、Deadly Surface、Ladder、Fence、Wide Fence 的生成参数，确认视觉/Collider 更新、场景变 Dirty、Undo 能恢复。
6. 在包含第二阶段审计组件的代表性场景中重复进入/退出 Play Mode，并确认未出现新的场景修改。

## 风险与处理

| 风险 | 处理方式 |
| --- | --- |
| 取消自动重建后，直接改 Inspector 参数不再立即更新视觉。 | 在五类组件 Custom Editor 的用户编辑路径中触发一次明确重建。 |
| 旧场景缺少引用或皮肤数据。 | 不在加载时静默写入；通过明确的 Repair/Rebuild 操作处理。 |
| Transform、Collider 或生成子物体的重建遗漏 Undo。 | 将所有 Inspector 触发的重建包裹在完整层级 Undo 中，并加自动化测试。 |
| 其他 `[ExecuteAlways]` 或 `OnValidate` 组件也可能污染场景。 | 第一阶段修复五类同模式生成器；第二阶段以自动化 clean-scene 回归测试审计所有高风险对象。 |

## 当前工作区的场景 diff

`World2-TheCloudBridge.unity` 目前已有大范围未提交修改。虽然其内容与本 Issue 的自动重建现象一致，但本计划不自动执行 `git checkout`、还原场景或覆盖现有修改。

修复完成后，先在不丢失用户数据的前提下复测；是否将当前场景恢复至 Git 基线，需要单独明确授权。

## 第二阶段实施记录（2026-09-17）

- 已修复 `SolidMovingPlatform`：移除 Edit Mode 的延迟重建队列、自动补引用/默认资源和自动视觉重建；其 Custom Inspector 现在在用户修改参数或点击重建时，以完整层级 Undo 执行一次重建。
- 已修复 `CannonFacingController`：`Awake`、`OnEnable` 只在 Play Mode 应用朝向，`OnValidate` 只规范枚举值；新增显式 Apply Facing Inspector 操作。
- 已修复 `GoldenHighlightSpriteRenderer`、`SpriteColorOverlay`、`SpriteCropFeather`、`TyndallLightShaft`：Edit Mode 生命周期不再自动设置 `sharedMaterial` 或补 `targetRenderer` 引用；前三者的原始状态缓存已改为非序列化运行时数据。四者均提供显式 Apply Material Inspector 操作，编辑态仅在已配置目标材质时更新 `MaterialPropertyBlock`。
- 已新增 `EditModePersistenceLifecycleTests`。其覆盖横向/纵向 `SolidMovingPlatform`、炮台朝向、裁切与光束渲染器、缺失渲染器引用、以及 Fuse、Door、Cloud、Pickup、DeadlySurface 候选组件的真实 Prefab 生命周期。候选组件测试均通过，因此未对它们进行无依据的代码改动。
- 已在 clean 的 `World3-TightChannel.unity`（包含炮台与 `SpriteCropFeather`）执行真实 Play Mode 往返；退出后场景仍为 clean。

## 完成标准

- 单纯进入并退出 Play Mode 不再修改目标场景或其他包含已审计组件的场景。
- 五类程序化环境生成器仅在用户明确编辑/重建时写入场景。
- 其余高风险 Edit Mode 组件已完成审计；确认存在持久化写入的组件已改为安全预览或显式编辑路径。
- 相关 Editor 测试通过。
- 目标场景的手工验收与 Git 状态检查通过。
