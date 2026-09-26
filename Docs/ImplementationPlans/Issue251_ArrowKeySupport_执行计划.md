# Issue #251 执行计划：在 WASD 之外补上方向键等价键

- GitHub Issue：[#251【输入】交互提示显示方向键，但拉杆/进门/回溯倍速只接受 W 与 S](https://github.com/yaowen2014/BraidReplica/issues/251)
- 状态：**已确认并执行**（2026-09-26，当前 `main`，与本文档同一次提交）
- 用户给定的最终语义（2026-09-26）：
  1. 在支持 WASD 的同时支持方向键，映射为 **W = 上、S = 下、A = 左、D = 右**，即 `W↔↑`、`S↔↓`、`A↔←`、`D↔→`；
  2. 门 / 拉杆的交互键只需"上"这一个方向：`W` 或 `↑`；
  3. 回溯倍速：`W`/`S` **与** `↑`/`↓` 等价；
  4. **提示不用改**。

## 一、现状（核对结果）

| 输入点 | 当前接受的键 | 需要补的等价键 |
|---|---|---|
| `PlayerController`（移动 / 跳跃 / 攀爬） | WASD **与** 方向键都已支持 | 无（作为对照） |
| `LeverSwitch2D`（拉杆交互） | 仅 `Key.W` | `↑` |
| `LevelDoor`（进门交互） | 仅 `Key.W` | `↑` |
| `TimeRewindManager`（回溯倍速增减） | 仅 `Key.W` / `Key.S` | `↑` / `↓` |
| `SystemMenuController`（菜单导航） | 注释标明已含方向键 | 无（执行时顺带确认） |
| `RuntimeDebugDisplayToggle`（调试） | 仅 `Key.D` | 不在本 Issue 范围（调试用，非玩家可见） |

即：移动侧早已是"主键 + 方向键"的写法，交互与倍速漏了这一层。

## 二、目标与验收语义

1. 拉杆与进门：`W` 与 `↑` 都能触发，行为一致（含提示的显示/隐藏时机、触发一次只生效一次）；
2. 回溯倍速：`W`/`S` 与 `↑`/`↓` 行为一致（加速/减速各一档，与既有速度阶梯规则相同）；
3. 移动 / 跳跃 / 攀爬行为不变（原本就支持方向键）；
4. **提示不改**：`LeverInteractHint` / `DoorInteractHint` / `TimeRewindInteractHint` 的图标与文案保持现状；
5. 不引入按键冲突：方向键在这些场景下没有被其它系统占用（菜单场景除外，菜单是独立状态）。

## 三、方案设计

### 方案 A（推荐）：共享"主键 + 等价键"判定，沿用项目既有模式

项目里已经有这个模式的先例，直接沿用即可：

- `TimeRewindManager` 的回溯键本身就是 `rewindKey`（`LeftShift`）+ `alternateRewindKey`（`RightShift`）；
- `PlayerController` 也写成 `wKey.isPressed || upArrowKey.isPressed` 的成对判断。

具体做法：

1. 新增共享工具 `Assets/Common/Scripts/Input/KeyBindings.cs`（新目录 `Input/`，属于公共能力）：
   - `Key GetAlternate(Key primary)`：`W→UpArrow`、`S→DownArrow`、`A→LeftArrow`、`D→RightArrow`，其余返回 `Key.None`；
   - `bool IsAnyPressed(bool primaryPressed, bool alternatePressed)`（纯函数，便于单测）；
   - `bool IsPressed(Keyboard keyboard, Key primary)` 与 `bool WasPressedThisFrame(Keyboard keyboard, Key primary)`：内部按 `primary` 与其等价键取"或"，`GetAlternate` 为 `None` 时只判断主键；
2. 三个输入点改为调用该工具：
   - `LeverSwitch2D`：`KeyBindings.WasPressedThisFrame(keyboard, InteractionKey)`；
   - `LevelDoor`：`KeyBindings.WasPressedThisFrame(keyboard, EnterDoorKey)`；
   - `TimeRewindManager`：加速/减速各用一次 `KeyBindings.WasPressedThisFrame(...)`；
3. 各输入点保留自己的 `const Key`（主键），等价键由工具统一推导，避免在四处重复写方向键、也避免以后新增键位时再漏。

优点：改动小、语义集中、可单测；不触碰提示资源与移动侧代码。

### 方案 B（不推荐）：逐处写 `primary || arrowKey`

在每个输入点手写 `keyboard[Key.W] || keyboard[Key.UpArrow]`。
代价：正是当前漏接的成因（同一规则散在四处），以后再加输入点还会漏。

## 四、实施步骤（方案 A，确认后执行）

### 阶段 A：单测先行

1. 新增 `Assets/Common/Tests/Editor/Input/KeyBindingsTests.cs`：
   - 映射表：`W→UpArrow`、`S→DownArrow`、`A→LeftArrow`、`D→RightArrow`、其余（如 `Space`、`LeftShift`）→ `Key.None`；
   - 判定逻辑（纯函数重载）：主键按下 / 等价键按下 / 都不按 / 都按 四种组合；
2. 先确认这些断言在"还没有 `KeyBindings`"时不成立（实现后转绿），并把"交互键只需要上"这一语义写进用例名或注释。

### 阶段 B：实现

1. 新增 `Assets/Common/Scripts/Input/KeyBindings.cs`（含 XML 注释说明"WASD 与方向键等价"的映射来源）；**这次会一并提交新目录与脚本的 `.meta`**（吸取前几次漏 `.meta` 的教训）；
2. 改 `Assets/Common/Scripts/Devices/LeverSwitch2D.cs`、`Assets/Common/Scripts/LevelFlow/LevelDoor.cs`、`Assets/Common/Scripts/Rewind/TimeRewindManager.cs` 三处判定；
3. 不动提示 prefab、图集与 `InteractHintPrefabBuilder`（按"提示不用改"）。

### 阶段 C：实机验证（前后对照）

1. 选一个同时含拉杆与门的场景（World3 关卡或带 `LeverInteractHint` / `DoorInteractHint` 的场景），进入 Play Mode；
2. 用输入注入分别按 `W` 与 `↑`，断言拉杆状态各翻转一次、门各开启一次，两次行为一致；
3. 回溯倍速：分别按 `W`/`↑`（加速）与 `S`/`↓`（减速），断言 `TimeRewindManager` 的当前速度档位变化一致；
4. 顺带确认方向键不会误触发其它系统（菜单未打开时无副作用）。

### 阶段 D：回归

1. `Assets/Common/Tests/Editor/Interactables/LeverSwitchInteractableTests.cs`；
2. 相关既有 Issue：#244（拉杆可交互时显示提示）、#243（拉杆浮空交互）、#242（浮空进门）、#248（回溯期间忽略输入，确认本次改动不改变该语义）；
3. EditMode 全量测试与基线比较（当前基线：256 例 / 248 通过 / 8 个既有失败）；
4. 确认 `PlayerController` 与 `SystemMenuController` 未受影响（前者不改，后者顺带核对已支持方向键）。

### 阶段 E：文档与提交

1. Issue #251 补前后对照数据与结论；
2. 提交：`feat(input): 交互与回溯倍速补上方向键等价键 (#251)`，正文三段（根因/取舍/验证结论），带 `Fixes #251`；提交到当前 `main`；
3. 本计划文档随修复一起入库。

## 五、风险与回滚

1. **方向键冲突**：需确认这些场景里方向键没有被其它系统占用（菜单是独立状态；移动侧本来就接受方向键，交互多一层"上"的判定不会与移动冲突，因为交互判定基于 `wasPressedThisFrame`）；
2. **倍速键的语义**：`W`/`↑` 加速、`S`/`↓` 减速；需要确认与"玩家上/下输入"不会互相干扰（#248 已保证回溯期间玩家不接受操作输入，倍速键只在回溯中判定，二者不冲突）；
3. **回滚**：改动集中在新增工具与三处判定，`git revert` 即可回到当前行为。

## 六、非目标

1. 不改交互提示的图标与文案（用户明确）；
2. 不改移动 / 跳跃 / 攀爬（已支持方向键）；
3. 不改回溯主键（`LeftShift` / `RightShift` 已是主备模式）；
4. 不处理调试按键（`RuntimeDebugDisplayToggle` 的 `D`）。

## 七、决策确认（用户已回复）

1. "回溯倍速映射 ↑/↓，同时也包含 **w/d**" 是笔误，按 **`W`/`S`**（上/下）理解；
2. 拉杆与门的交互键只补 `↑`，**不补** `↓`/`←`/`→`；
3. 实施与提交放当前 `main`、与本文档同一次提交。

## 八、实施记录（2026-09-26）

### 8.1 落地改动

| 文件 | 改动 |
|---|---|
| `Assets/Common/Scripts/Input/KeyBindings.cs`（含 `Input.meta`、`KeyBindings.cs.meta`） | 新增：`GetAlternate(Key)` 映射 `W→↑`、`S→↓`、`A→←`、`D→→`，其余 `Key.None`；`IsAnyPressed(bool,bool)` 纯函数；`IsPressed(Keyboard,Key)` / `WasPressedThisFrame(Keyboard,Key)` 做"主键 ∨ 等价键"判定 |
| `Assets/Common/Tests/Editor/Input/KeyBindingsTests.cs`（含目录与文件 `.meta`） | 新增 4 例：映射表、无等价键、`↑/W/↓/←/→` 组合判定、空键盘 |
| `Assets/Common/Scripts/Devices/LeverSwitch2D.cs` | `Update()` 的交互判定改为 `KeyBindings.WasPressedThisFrame(keyboard, InteractionKey)` |
| `Assets/Common/Scripts/LevelFlow/LevelDoor.cs` | `Update()` 的进门判定改为 `KeyBindings.WasPressedThisFrame(keyboard, EnterDoorKey)` |
| `Assets/Common/Scripts/Rewind/TimeRewindManager.cs` | `HandleTimeSpeedInput()` 的加速/减速判定改用 `KeyBindings.WasPressedThisFrame(...)` |

未改动：交互提示 prefab / 图集 / `InteractHintPrefabBuilder`（按"提示不改"）、`PlayerController`（本就支持方向键）、回溯主键（`LeftShift` / `RightShift`）、调试键。

### 8.2 单元测试

`KeyBindingsTests` 4 例全绿（在运行中的 Unity Editor 内执行）：

```text
PASS InteractionOnlyAcceptsTheUpDirection
PASS KeysWithoutAnEquivalentReturnNone
PASS NullKeyboardIsNotPressed
PASS PrimaryKeysMapToTheirArrowEquivalent
TOTAL=4
```

### 8.3 实机探针（Play Mode，逐帧）

探针场景：`Assets/KnowledgeChecks/Checks/KC018_SolidMovingPlatformLever/Scenes/KC018_SolidMovingPlatformLever.unity`（含 Player、`TimeRewindManager`、3 个拉杆）；门用 `Assets/Common/Prefabs/LevelFlow/LevelDoor.prefab` 实例化（`doorId` 为空，`TryEnterDoor` 在配置校验处早退并打一条 `[LevelDoor]` error，用该报错计数观测"判定是否触发"）。探针脚本为一次性草稿，验证后删除，未入库。

先按生产常量核对键位映射：

```text
LeverSwitch2D.InteractionKey        = 37 (Key.W) -> UpArrow
LevelDoor.EnterDoorKey              = 37 (Key.W) -> UpArrow
TimeRewindManager.IncreaseTimeSpeed = 37 (Key.W) -> UpArrow
TimeRewindManager.DecreaseTimeSpeed = 33 (Key.S) -> DownArrow
```

同一帧按住 `↑` 时，修复前 / 修复后的判定表达式对照：

```text
修复前键盘表达式 keyboard[Key.W].wasPressedThisFrame = False
修复后 KeyBindings.WasPressedThisFrame(kb, Key.W)    = True
```

拉杆（真实 `Update()` + 真实帧，合成按键）：

```text
UpArrow    dir Left -> Right  翻转=True   符合预期=True
W          dir Right -> Left  翻转=True   符合预期=True
DownArrow  dir Left -> Left   翻转=False  符合预期=True
LeftArrow  dir Left -> Left   翻转=False  符合预期=True
RightArrow dir Left -> Left   翻转=False  符合预期=True
```

回溯倍速（按住 `LeftShift` 进入回溯，起始档位 −1）：

```text
UpArrow  speed -1 -> 0   delta=+1  符合预期=True
DownArrow speed 0 -> -1  delta=-1  符合预期=True
W        speed -1 -> 0   delta=+1  符合预期=True
S        speed  0 -> -1  delta=-1  符合预期=True
```

进门（`[LevelDoor]` 报错计数 = 判定触发次数）：

```text
UpArrow    触发次数=1  符合预期=True
W          触发次数=1  符合预期=True
DownArrow  触发次数=0  符合预期=True
LeftArrow  触发次数=0  符合预期=True
RightArrow 触发次数=0  符合预期=True
```

收尾：`Time.timeScale=1`、`AudioListener.pause=false`、退出 Play Mode、`isRewinding=false`、`LevelTransitionManager.IsTransitioning=false`。

### 8.4 回归

EditMode 全量：**260 例 / 252 通过 / 8 例失败**；新增的 4 例即 `KeyBindingsTests`（全通过），失败清单与执行前基线（256 例 / 248 通过 / 8 例失败）完全一致：

```text
GroundConnectivity2DContactTests.GroundedCastAcceptsCapsuleContactOnWalkableSlope
RewindEntityLifecycleIntegrationTests.MissingEntityDoesNotUseHistoricalGameObjectReferenceAsARebuildSource
SceneFlowCatalogValidatorWorldExitTests.WorldExitDoorInLevelValidatesCleanly("world2_leap_of_faith","world2_leap_of_faith_exit")
SceneFlowCatalogValidatorWorldExitTests.WorldExitDoorInLevelValidatesCleanly("world3_tingling","world3_tingling_exit")
SceneFlowCatalogValidatorWorldExitTests.WorldExitDoorInMapWithoutWorldReportsError
SceneFlowCatalogValidatorWorldExitTests.WorldExitDoorOutsideAnyRegisteredMapReportsError
SceneFlowCatalogValidatorWorldExitTests.WorldExitDoorWithoutMainEntryReportsError
TyndallLightShaftBatchTests.ReusedKc060SceneContainsThreeBatchExamplesAndNoLegacySwayGroup
```

`SystemMenuController` 顺带核对：菜单导航由 UI Toolkit `InputSystemEventSystem` 的 Navigate 映射（`W`/`S`/方向键）处理，其 `Update()` 只读 `Escape`，本次无需改动。

### 8.5 探针经验（可复用）

1. 用 `InputAbility.PressKey` / `InputSystem.QueueStateEvent` 注入按键时，**不要**在同一帧手动 `InputSystem.Update()`：手动处理会当场消费掉 `wasPressedThisFrame` 边沿，而游戏 `Update()` 已经跑过，真实 `Update()` 永远看不到这次按下。正确做法是只排队状态，让下一帧 player loop 的 EarlyUpdate 处理，游戏 `Update()` 就能观测到边沿。
2. 探针里不要用 `component.enabled = false` 来"独占"驱动 `Update()`：`OnDisable()` 会清掉 `overlappingPlayer` 之类的缓冲字段，判定会静默早退。要观测交互判定，就让它带着真实重叠状态跑真实 `Update()`。
