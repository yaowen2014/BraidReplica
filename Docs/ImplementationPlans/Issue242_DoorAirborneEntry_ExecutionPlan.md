# Issue242 浮空禁止进门 执行计划

关联：[Issue #242](https://github.com/yaowen2014/BraidReplica/issues/242)

## 目标

按 `W` 进门只在玩家处于 `IsGrounded` 时成立；门提示的显示条件与实际可触发条件收敛到同一处判定，不再出现"提示不显示、按 `W` 却能进门"。

## 现状与根因

1. `Assets/Common/Scripts/LevelFlow/LevelDoor.cs`：`Update()`（第 155 行）在 `W` 按下时调用 `TryEnterDoor()`（第 259 行），前置条件只有 `isLoadingScene`、`LevelTransitionManager.IsTransitioning`、`manager.IsTimeControlActive`、`overlappingPlayer != null`——没有任何玩家状态校验。
2. `Assets/Common/Scripts/UI/InteractHintService.cs`（第 68 行）：门提示要求 `!player.IsDead && player.IsGrounded && !LevelTransitionManager.IsTransitioning` 且与门触发区重叠。
3. 两处条件不同，因此：浮空时提示不显示但照样能进门；反过来在回溯（时间控制）中提示仍会显示，而门不会触发。
4. 攀爬态与死亡态会被"要求 `IsGrounded`"覆盖：`BeginClimbing(...)` 与 `ApplyDeathState()` 都会把 `isGrounded` 置为 false，而 `PlayerController.FixedUpdate` 在 `isDead` 时直接返回，死亡期间 `isGrounded` 不会重新变真。

## 改动清单

### 1. `LevelDoor`：把判定抽成一个纯函数谓词

```csharp
/// 进门资格：提示与触发共用，避免两处条件再次漂移；纯函数便于单测。
public static bool CanPlayerEnterDoor(
    bool isDead,
    bool isGrounded,
    bool isTransitioning,
    bool isTimeControlActive)
    => !isDead && isGrounded && !isTransitioning && !isTimeControlActive;
```

- `Update()`：`W` 边沿后先过谓词，再进入现有流程（保留 `isLoadingScene` 与 `overlappingPlayer != null` 这两个门自身的前置条件）。
- `TryEnterDoor()`：入口处再过一次谓词，避免将来有外部调用方绕过 `Update`。

### 2. `InteractHintService`：门提示改用同一谓词

门提示条件改为"与门触发区重叠 + `LevelDoor.CanPlayerEnterDoor(...)`"，并保留"时间回溯提示优先"的既有规则。

### 3. 不改动的部分

- `PlayerController` 的 `isGrounded` 计算与语义（含它与 `FixedUpdate` 的时序）。
- `LevelTransitionManager` 的过渡流程、门的 `doorId`/目标解析。
- `KeyDoor` / `EnemyClearUnlockDoor`（另一套解锁逻辑）。

## 决策点

### D1 谓词是否包含"过渡中 / 时间控制中"

- **A（建议）包含**：提示与触发使用完全相同的条件。副作用是回溯（时间控制）期间不再显示门提示——本来也不能进门，属于修正。
- **B 只共用玩家状态**（`!IsDead && IsGrounded`），过渡/时间控制仍各自判断：改动更小，但"提示显示却按不动"的差异会保留。

**已采用 A**。

### D2 `IsGrounded` 的一帧滞后

`LevelDoor.Update()` 读到的是上一次 `FixedUpdate` 的地面判定结果（`InteractHintService` 同样如此）。

- **A（建议）接受该滞后**：与提示条件完全一致，改动最小；边界是"起跳与按 W 落在同一帧"时仍可能进门，窗口极窄。
- **B 引入即时地面查询**：需要在 `PlayerController` 暴露"本帧是否贴地"的即时检测（现有 `IsGrounded` / `LastHasBottomGroundContact` 都来自 FixedUpdate），改动面明显变大。

**已采用 A**，该一帧滞后作为已知边界记录在案。

### D3 攀爬中按 `W`

按 `IsGrounded` 规则会被排除（挂梯时 `isGrounded == false`）。请确认这符合预期——`W` 同时是攀爬键，在梯子与门触发区重叠的位置按住 `W` 上爬时不应被门抢走输入。

**已确认**：攀爬中按 `W` 只爬梯，不进门。

### D4 `LeverSwitch2D` 有同样的缺口

`Assets/Common/Scripts/Devices/LeverSwitch2D.cs` 同样用 `W` 交互，且只判断 `IsTimeControlActive`，没有地面校验——浮空也能扳动拉杆。建议本次只修门，拉杆另开 Issue 跟踪（要不要一起修由你定）。

**已采用**：本次只修门，拉杆另开 [#243](https://github.com/yaowen2014/BraidReplica/issues/243) 跟踪。

## 验证方案

### 1. EditMode 单测（新文件 `Assets/Common/Tests/Editor/SceneFlow/LevelDoorInteractionPredicateTests.cs`）

对谓词写真值表用例：

1. 全部满足 → `true`；
2. 浮空（`isGrounded == false`）→ `false`，其余组合满足也一样；
3. 死亡 / 过渡中 / 时间控制中分别 → `false`；
4. 死亡 + 浮空 + 过渡中 + 时间控制中 → `false`。

与既有 `Assets/Common/Tests/Editor/SceneFlow/` 下的门相关测试同目录，便于一起跑。

### 2. 播放态探针（`World3-TightChannel`，场景内已有 `World3-Level-Door` 实例）

1. 进入 Play Mode，用 `LevelDoor.ActiveDoors` 找到门与触发区 `Collider2D.bounds`；
2. 把玩家瞬移进触发区，确认 `HasOverlappingPlayer == true`；
3. **浮空 + `W`**：让玩家离地（起跳或置空中态）后注入 `W`，断言 `LevelTransitionManager.IsTransitioning == false` 且当前场景未变；
4. **落地 + `W`**：等玩家落地后再注入 `W`，断言过渡开始（`IsTransitioning == true` 或场景切换），随后立即退出 Play Mode；
5. 修复前用同一探针复现"浮空按 `W` 直接开始过渡"作为对照；
6. 收尾：`ClearAllInput()`、退出 Play Mode，确认 `Time.timeScale == 1`、`AudioListener.pause == false`、编辑器仍停留在 `World3-TightChannel`。

注入细节：`LevelDoor` 读的是 `wasPressedThisFrame`，`InputAbility.PressKey` 的合成边沿若未被识别，则退化为"反射直接调用 `TryEnterDoor()`"——它内部同样要过新谓词，因此仍能验证修复点。

### 3. 回归清单

1. 站在门口按 `W` 正常进门（普通门与 `WorldExitDoor`）；
2. 浮空中按 `W` 不进门，也不显示门提示；
3. 攀爬中按 `W` 只爬梯、不进门；
4. 回溯中按 `W` 不进门、不显示门提示；
5. 死亡冻结中按 `W` 无反应；
6. 关卡过渡进行中按 `W` 不重复触发。

## 实施与验证结果

实现落在 `LevelDoor.cs`（新增两个 `CanPlayerEnterDoor` 重载，`Update()` 与 `TryEnterDoor()` 改用谓词）、`InteractHintService.cs`（门提示复用谓词）与新增测试文件 `Assets/Common/Tests/Editor/SceneFlow/LevelDoorInteractionPredicateTests.cs`。

EditMode 单测：

1. 新增 4 条谓词真值表用例全部通过（其中"浮空 → 拒绝"直接覆盖本 Issue 的缺陷）；
2. 同批运行的门与场景流测试类合计 34 通过；
3. `SceneFlowCatalogValidatorWorldExitTests` 的 5 条既有失败与本改动无关（异常发生在测试自建 scratch 场景时，早于任何 `LevelDoor` 判定；重跑稳定复现），已在 Issue 中记录建议单独跟进。

播放态探针（`World3-TightChannel`，玩家出生点即与 entry 门触发区重叠）：

| 阶段 | 修复前 | 修复后 |
| --- | --- | --- |
| 起跳后（浮空、仍在触发区内）+ `W` | `grounded=False overlap=True transitioning=True` | `grounded=False overlap=True canEnter=False transitioning=False` |
| 随后 | 场景切到 `World3-TheGroundBeneathHerFeet` | 场景保持 `World3-TightChannel` |
| 落地后 | — | `grounded=True overlap=True canEnter=True` |

修复前的过渡确实被触发，说明探针的 `W` 合成边沿有效，修复后的"未触发"不是假阴性。

未覆盖：真实的地面进门动画、攀爬/回溯/死亡冻结/过渡中的手感回归（建议人工过一遍，清单见上）。

验证数据已写入 [Issue #242 评论](https://github.com/yaowen2014/BraidReplica/issues/242#issuecomment-5825792467)。

## 风险与对策

1. **提示可见性变化**（D1 选 A 时回溯中不再显示门提示）：属预期修正，写入验收。
2. **谓词收敛后行为收紧**：门的"重叠"来源是它自己的 `overlappingPlayer`，提示用的是 `ActiveDoors` 扫描，两者都表达"与触发区重叠"，本次不改；只统一资格判定。
3. **一帧滞后窗口**（D2 选 A）：在文档与 Issue 中记录为已知边界，不做额外机制。

## 交付物

1. `LevelDoor.cs` / `InteractHintService.cs` 的改动 + 新增单测。
2. Issue #242 评论：单测结果 + 播放态探针读数（修复前后对照）。
3. 代码、单测与本文档同一次提交，提交信息草案：

```
fix(door): 浮空状态下不再触发进门 (#242)

根因：LevelDoor 的 W 触发只校验过渡/时间控制/触发区重叠，没有玩家状态校验，而门提示要求 IsGrounded，
于是出现"提示不显示但按 W 能进门"。
取舍：把进门资格抽成纯函数谓词（非死亡 + IsGrounded + 非过渡 + 非时间控制），门的触发与 InteractHintService
的提示共用同一判定，避免条件再次漂移；沿用 IsGrounded 的既有语义（含其一帧滞后）。
验证：新增谓词真值表单测 4/4 通过；播放态探针中"起跳 + W"修复前会开始过渡并切关，
修复后浮空期间不触发过渡且落地后资格恢复为 true。
详见 Docs/ImplementationPlans/Issue242_DoorAirborneEntry_ExecutionPlan.md
Fixes #242
```

## 不在本次范围

1. `LeverSwitch2D` 的同类缺口（见 D4，建议另开 Issue）。
2. `PlayerController` 的 `isGrounded` 语义或时序改造。
3. `WorldExitDoor` 的目标解析与 `doorId` 生成规则。
