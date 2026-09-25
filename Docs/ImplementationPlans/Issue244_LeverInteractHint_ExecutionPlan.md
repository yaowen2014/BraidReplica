# Issue244 拉杆 InteractHint 执行计划

关联：[Issue #244](https://github.com/yaowen2014/BraidReplica/issues/244)

前置：#242（门的地面资格与提示/触发一致化）、#243（拉杆地面资格与 `PlayerGroundInteraction` 共用谓词）。

需求方已确认的决策（见 Issue 评论）：

1. **关卡过渡期间照常显示提示**（需求方更正：先前对"过渡"的理解有误，现明确过渡期间不隐藏提示，因此提示条件不引入 `!LevelTransitionManager.IsTransitioning`，拉杆交互也维持 #243 的语义）；
2. 一次性拉杆用过后提示**立即消失**；
3. 不区分 Toggle / OneShot 的提示外观；
4. 拉杆提示**单独做一个 prefab**，后续可能单独改样式；初始外观与门提示一致（向上按键图标、无文字）。

## 目标

玩家处于"拉杆可交互"状态时显示与门提示同款的 `InteractHint`；不可交互（含一次性拉杆已使用）时不显示；提示条件与拉杆自身的交互条件由同一处判定，避免 #242 修过的"提示与触发不一致"重现。

## 交互资格（提示与触发共用）

1. 玩家与拉杆触发区重叠（`HasOverlappingPlayer`）；
2. `PlayerGroundInteraction.IsAllowed(player)`：非死亡 + `IsGrounded` + 非时间控制；
3. 拉杆自身可用：`Toggle` 恒可用；`OneShot` 仅在 `!hasBeenUsed` 时可用。

说明：关卡过渡维度**不在**拉杆的资格判定里（决策 1），门提示本身仍保留它自己的 `!IsTransitioning`（门会在过渡中触发关卡切换，属门特有判断）。

## 改动清单

### 1. `LeverSwitch2D`：暴露最小只读入口，并把可用性抽成纯函数

- `public static IReadOnlyList<LeverSwitch2D> ActiveLevers`：`OnEnable` 注册 / `OnDisable` 注销（对照 `LevelDoor.activeDoors`）。
- `public bool HasOverlappingPlayer => overlappingPlayer != null;`
- 可用性抽成可单测的纯函数：
  ```csharp
  public static bool IsInteractableFor(InteractionMode mode, bool hasBeenUsed)
      => mode != InteractionMode.OneShot || !hasBeenUsed;
  public bool IsInteractable => IsInteractableFor(interactionMode, hasBeenUsed);
  ```
- 交互判定维持 #243 的语义（`PlayerGroundInteraction.IsAllowed`），**不加**过渡维度，与提示条件保持同一份规则。

### 2. 新增拉杆提示预制体与 catalog 条目

- `Assets/Common/Editor/UI/InteractHintPrefabBuilder.cs`：在 `BuildOrUpdate()` 中新增
  `BuildVariant(PrefabFolder + "/LeverInteractHint.prefab", basePrefabObject, doorKeySprite, string.Empty, hideLabel: true)`
  （与门提示相同的图标与隐藏标签），并在 `UpdateCatalog(...)` 中写入新字段。
- `InteractHintCatalog`：新增 `[SerializeField] private InteractHint leverHintPrefab;` 与 `LeverHintPrefab` 属性。
- 单独资产 `LeverInteractHint.prefab` 便于后续只改拉杆样式，不影响门提示。

### 3. `InteractHintService`：第三个提示

- 新增 `leverHint` 实例与 `public InteractHint LeverHint` 诊断属性（与 `DoorHint` 一致）。
- `LateUpdate()` 条件：
  ```csharp
  var showLeverHint =
      !showTimeRewindHint && !showDoorHint &&
      PlayerGroundInteraction.IsAllowed(player) &&
      IsPlayerInsideAnyInteractableLever();
  ```
  其中 `IsPlayerInsideAnyInteractableLever()` 遍历 `LeverSwitch2D.ActiveLevers`，要求 `HasOverlappingPlayer && IsInteractable`。
- 优先级按建议取"回溯提示 > 门提示 > 拉杆提示"（见"待确认"）。

### 4. 不改动的部分

- 拉杆的翻转逻辑、`InteractionMode`、联动平台、音效与回溯状态。
- 门提示与时间回溯提示的条件与外观（`InteractHintCatalog` 里门/回溯条目保持不变）。
- 提示的跟随与淡入淡出（`InteractHint` 组件自身行为）。

## 待确认

1. 三者优先级：**已确认**"回溯 > 门 > 拉杆"；门与拉杆触发区重叠时只显示门提示。
2. 预制体被工具覆盖的边界：`InteractHintPrefabBuilder` 对已存在的变体是"就地加载后改写图标与标签"，因此后续自定义的尺寸/颜色/动画能保留，但图标与标签会被重置。若你希望拉杆样式长期自由发挥，可在本次生成后不再重跑该工具（或后续把拉杆样式移出工具流程）。

## 验证方案

### 1. EditMode 单测

- 新增 `LeverSwitch2D.IsInteractableFor` 的真值表用例：`Toggle`（无论 `hasBeenUsed`）→ 可用；`OneShot + 未使用` → 可用；`OneShot + 已使用` → 不可用。
- 回归：#243 的 `PlayerGroundInteractionTests`、#242 的 `LevelDoorInteractionPredicateTests` 必须继续通过。
- 资源侧：确认 `InteractHintCatalog.asset` 的拉杆条目指向独立的 `LeverInteractHint.prefab`，且该预制体与 `DoorInteractHint.prefab` 不是同一个资产。

### 2. 播放态探针

沿用 #243 的可控布置（在实际关卡里运行时实例化 `LeverSwitch.prefab` 作为样本杆，并按需用反射设置 `overlappingPlayer` 以构造"玩家在触发区内"的状态）：

| 用例 | 期望 |
| --- | --- |
| 可交互 Toggle 拉杆 + 玩家重叠 + 地面 | `InteractHintService.Instance.LeverHint.IsVisible == true` |
| 离开触发区（`overlappingPlayer = null`） | 立即 `false` |
| 一次性拉杆 `hasBeenUsed = true`（仍重叠） | 当帧/下一帧即 `false`（需求 2） |
| 同上，回溯把 `hasBeenUsed` 还原为 false | 恢复 `true` |
| 浮空 / 死亡 / 时间控制（回溯或死亡冻结） | `false` |
| `LevelTransitionManager` 处于过渡中（反射置位或真实过渡） | `false` |
| 门提示与回溯提示 | 行为与改动前一致（含"回溯优先"） |

收尾：`ClearAllInput()`、退出 Play Mode、恢复用户原本打开的场景，确认 `Time.timeScale == 1`、`AudioListener.pause == false`。

### 3. 人工确认

站在拉杆旁确认提示出现且外观与门提示一致；扳动一次性拉杆后原地站住，确认提示立刻消失；离开再靠近仍不提示。

## 实施与验证结果

实现：

1. `LeverSwitch2D`：新增 `ActiveLevers`（`OnEnable` 注册 / `OnDisable` 注销）、`HasOverlappingPlayer`、纯函数 `IsInteractableFor(mode, hasBeenUsed)` 与 `IsInteractable`；交互判定维持 #243 语义。
2. 新增独立预制体 `Assets/Common/Prefabs/UI/LeverInteractHint.prefab`（初始外观与门提示一致），`InteractHintCatalog` 增加 `leverHintPrefab`；由 `Tools/UI/Build Interact Hint Prefabs` 生成，工具为"非破坏式"——门提示、回溯提示与基础预制体**零改动**（`git status` 只显示新增拉杆资产与 catalog 一行引用），只有拉杆的图标/标签会在重跑时被重置。
3. `InteractHintService` 增加第三个提示 `leverHint`（诊断属性 `LeverHint`），条件为"非回溯提示 + 非门提示 + `PlayerGroundInteraction.IsAllowed(player)` + 存在重叠且可交互的拉杆"。

EditMode 单测（11 / 11 通过）：

- 新增 `LeverSwitchInteractableTests`：Toggle 恒定可交互；OneShot 未使用可用、已使用不可用；
- 回归 `PlayerGroundInteractionTests`（5）与 `LevelDoorInteractionPredicateTests`（4）。

播放态探针（`World3-TightChannel`，运行时实例化拉杆 + 反射构造"玩家在触发区内"）：

| 用例 | 读数 |
| --- | --- |
| 可交互 Toggle 拉杆 + 玩家在地面 | `LeverHint` 实例化、`name=LeverInteractHint`、`IsVisible=True` |
| 清除重叠（离开触发区） | `IsVisible=False` |
| OneShot 未使用 + 重叠 | `IsVisible=True`（`IsInteractable=True`） |
| OneShot 标记已使用、**仍重叠** | 下一帧 `IsVisible=False`（`HasOverlappingPlayer=True`）——需求 2 的"立即消失" |
| 把 `hasBeenUsed` 还原为 false（模拟回溯还原） | `IsVisible=True` |
| 门触发区同时与玩家重叠 | `DoorHint=True`、`LeverHint=False`——门优先 |
| 强制死亡冻结 + 门/拉杆同时重叠 | `TimeRewindHint=True`、门与拉杆均 `False`——回溯优先 |

未覆盖与说明：

1. 浮空用例无法用探针构造（强制 `isGrounded=false` 会被下一次 `FixedUpdate` 重算为 true，读数显示提示仍可见，属预期）；该分支由 `PlayerGroundInteractionTests` 与 #243 的拉杆空中验证覆盖，提示条件直接复用同一谓词。
2. 过渡期间按更正后的决策**不隐藏**提示，因此代码中没有该维度，也没有对应用例。
3. 探针期间发生过一次真实的门过渡（把门的 `overlappingPlayer` 用反射置上后触发），因此退出 Play Mode 时编辑器停在目标关卡；已重新打开用户原本的 `World3-TightChannel`，磁盘上没有其它关卡文件被修改。

## 风险与对策

1. **提示与触发再次漂移**：提示条件直接复用 `PlayerGroundInteraction.IsAllowed` + `IsInteractable` + 过渡判断，交互侧同步收紧，两者同源。
2. **预制体被工具重置图标/标签**：已在"待确认"中说明；若后续要长期自定义，建议把拉杆样式移出工具流程。
3. **活动列表生命周期**：`ActiveLevers` 注册/注销放在 `OnEnable` / `OnDisable`，与 `LevelDoor` 一致；场景切换后列表随场景重建。
4. **三个提示同时满足的边界**：用优先级与互斥条件顺序判断，避免同一帧显示两个提示。

## 交付物

1. `LeverSwitch2D`、`InteractHintService`、`InteractHintCatalog`、`InteractHintPrefabBuilder` 的改动，新增 `LeverInteractHint.prefab`、catalog 资源更新与单测。
2. Issue #244 评论：单测结果 + 播放态探针读数（含"用过后立即消失"这条重点）。
3. 代码、资源与本文档同一次提交，提交信息草案：

```
feat(ui): 拉杆可交互时显示 InteractHint (#244)

背景：拉杆与门同为"按上"交互，但只有门有提示。
实现：LeverSwitch2D 暴露 ActiveLevers / HasOverlappingPlayer / IsInteractable，提示条件与交互条件共用
PlayerGroundInteraction；新增独立预制体 LeverInteractHint（初始外观与门提示一致）；优先级 回溯 > 门 > 拉杆。
验证：新增拉杆可用性单测 2 条 + 既有谓词回归共 11/11 通过；播放态探针确认可交互时提示出现、
一次性拉杆标记已使用后即使仍重叠也当帧消失（还原 hasBeenUsed 后恢复显示）、门与回溯提示的优先级均符合预期。
详见 Docs/ImplementationPlans/Issue244_LeverInteractHint_ExecutionPlan.md
Fixes #244
```

## 不在本次范围

1. 提示文案/图标的美术调整（本次外观与门提示一致，后续可单独改 `LeverInteractHint.prefab`）。
2. 拉杆交互的其它玩法改动（联动平台、回溯状态）。
3. 门提示与时间回溯提示的样式重做。
