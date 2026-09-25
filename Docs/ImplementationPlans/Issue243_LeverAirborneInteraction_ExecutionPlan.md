# Issue243 拉杆浮空交互限制 执行计划

关联：[Issue #243](https://github.com/yaowen2014/BraidReplica/issues/243)；前置：[#242](https://github.com/yaowen2014/BraidReplica/issues/242)（门的地面资格，见 `Docs/ImplementationPlans/Issue242_DoorAirborneEntry_ExecutionPlan.md`）。

## 目标

拉杆的 `W` 交互与门保持一致：只有玩家站在地面（且未死亡、未处于时间控制）时按 `W` 才扳动拉杆；同时把"地面交互资格"从门里抽出来共用，避免每加一个 `W` 交互物件就再漂移一次。

## 现状与根因

1. `Assets/Common/Scripts/Devices/LeverSwitch2D.cs`：
   - `Update()`（约第 81–105 行）在 `W` 按下时调用 `TryInteract(overlappingPlayer)`，前置条件只有 `overlappingPlayer != null` 与 `manager.IsTimeControlActive`；
   - `TryInteract(PlayerController player)`（约第 158 行起，public）同样只校验 `player == overlappingPlayer` 与时间控制，没有玩家状态校验。
   - 因此浮空（跳跃、下落）时按 `W` 会照常翻转拉杆并驱动联动平台。
2. 门在 #242 里已经有了共用谓词 `LevelDoor.CanPlayerEnterDoor(...) = !IsDead && IsGrounded && !IsTransitioning && !IsTimeControlActive`；拉杆没有等价判定，两处规则不一致。
3. 当前用 `W` 交互的运行时组件只有 `LevelDoor`、`LeverSwitch2D` 与 `TimeRewindManager`（后者是回溯速度调节，不属于场景交互）。

## 改动清单

### 1. 新增共享谓词 `Assets/Common/Scripts/Interactables/PlayerGroundInteraction.cs`

```csharp
/// 需要"站在地面"的 W 键世界交互的共用资格判定。
public static class PlayerGroundInteraction
{
    public static bool IsAllowed(bool isDead, bool isGrounded, bool isTimeControlActive)
        => !isDead && isGrounded && !isTimeControlActive;

    public static bool IsAllowed(PlayerController player);   // 从玩家与 TimeRewindManager 取状态
}
```

只包含三个维度（死亡 / 地面 / 时间控制）。"关卡过渡中"是门特有的维度，留在 `LevelDoor`：

```csharp
public static bool CanPlayerEnterDoor(bool isDead, bool isGrounded, bool isTransitioning, bool isTimeControlActive)
    => PlayerGroundInteraction.IsAllowed(isDead, isGrounded, isTimeControlActive) && !isTransitioning;
```

门的公开 API 与既有单测（`LevelDoorInteractionPredicateTests`）保持不变，`InteractHintService` 无需再改。

### 2. `LeverSwitch2D` 接入共用谓词

- `Update()`：把 `manager.IsTimeControlActive` 判断替换为 `if (!PlayerGroundInteraction.IsAllowed(overlappingPlayer)) return;`（`ApplyVisualState()` 仍然每帧执行，不受影响）。
- `TryInteract(PlayerController player)`：在 `player == overlappingPlayer` 之后加入同一判定，失败返回 `false`；外部调用方（含将来的自动化）同样受约束。

### 3. 不改动的部分

- 拉杆的翻转逻辑、`InteractionMode`、联动平台、音效与回溯状态。
- `LevelDoor` 的对外行为与提示条件（仅内部改为复用共享谓词）。
- `PlayerController` 的 `isGrounded` 语义（沿用既有的一帧滞后，与 #242 一致）。

## 决策点

### D1 共享谓词 vs 拉杆内就地判断

- **A（建议）抽共享谓词**：门与拉杆共用同一判定，单测只需覆盖一处；未来新的 `W` 交互物件直接复用。代价是新增一个小文件与一次门内的等价改写。
- **B 在拉杆内就地复制两行判断**：改动最小，但同一规则出现第三处，Issue 里担心的漂移问题保留。

**已采用 A**：新增 `Assets/Common/Scripts/Interactables/PlayerGroundInteraction.cs`，`LevelDoor.CanPlayerEnterDoor` 内部改为复用它（签名与语义不变）。

### D2 拉杆是否也要求"非过渡中"

- **A（建议）不加**：拉杆行为只补齐"浮空"这一处缺口，改动面最小；过渡期间场景正在卸载，拉杆本身会随场景销毁。
- **B 一并加上** `LevelTransitionManager.IsTransitioning`：与门完全一致，但会额外改变过渡瞬间的行为。

**已采用 A**：`PlayerGroundInteraction` 只含死亡 / 地面 / 时间控制三个维度，门的"非过渡中"仍留在 `LevelDoor`。

### D3 探针场景

当前编辑器打开的场景（`World3-TightChannel`）没有拉杆，带拉杆的关卡有 `World3-Tingling`、`World3-TheGroundBeneathHerFeet`、`World2-LeapOfFaith`。

- **A（建议）打开 `World3-Tingling` 做探针，结束后重新打开 `World3-TightChannel`**：真实关卡语境；代价是两次场景打开与一次还原。
- **B 在 `World3-TightChannel` 里运行时实例化 `LeverSwitch.prefab` 做探针**：不动编辑器场景，但缺少真实关卡上下文（联动平台为空、会打印缺平台日志）。

**实际执行**：按 A 打开了 `World3-Tingling`，但那里的两个真实拉杆站位都贴在实体地形夹层附近，无法稳定构造"真实浮空 + 触发区重叠"的连续状态（瞬移进触发区会嵌进实体并坠落致死；出生点头顶仅约 0.09 m，跳跃被压成 3 cm；`Rigidbody2D.Sleep()` 悬停也会被重力拉回）。因此改用 A+B 的组合：在实际关卡里**运行时实例化**拉杆 prefab 作为受控样本杆，并用同帧反射设定判定所读字段（`overlappingPlayer`、`isGrounded`）后调用 public 的 `TryInteract`；真实 `W` 输入用于地面用例，验证 `Update → TryInteract` 路径确实可扳动。

### D4 单测覆盖范围

共享谓词是纯函数，直接写真值表；`LeverSwitch2D.TryInteract` 需要场景对象，仍由播放态探针覆盖（不引入为单测而生的测试替身）。

**已采用**。

## 验证方案

### 1. EditMode 单测

- 新增 `Assets/Common/Tests/Editor/SceneFlow/PlayerGroundInteractionTests.cs`（或与门测试同目录）覆盖共享谓词真值表：全满足 → `true`；浮空 / 死亡 / 时间控制分别 → `false`；三项同时成立 → `false`。
- 既有 `LevelDoorInteractionPredicateTests`（4 条）必须继续通过，证明门的语义未变。

### 2. 播放态探针（`World3-Tingling`）

1. 打开场景 → 进入 Play Mode → 用 `FindObjectsOfType<LeverSwitch2D>()` 找到拉杆，把玩家瞬移进拉杆触发区并确认与触发区重叠（`overlappingPlayer` 有值，可通过 `TryInteract` 的返回行为间接确认）；
2. 记录初始 `CurrentDirection` / `HasBeenUsed`；
3. **浮空 + `W`**：反射置 `jumpQueued = true` 起跳，同一帧注入 `W`；采样 `player.IsGrounded`、`lever.CurrentDirection`、`lever.TryInteract(player)` 的返回值 → 期望方向不变、`TryInteract` 返回 `false`；
4. **落地 + `W`**：等玩家落地后再按 `W` → 期望方向翻转（正控制，证明探针与联动路径可用）；
5. 修复前用同一探针复现"浮空按 `W` 直接翻转"，作为对照；
6. 收尾：`ClearAllInput()`、退出 Play Mode、重新打开 `World3-TightChannel`，确认 `Time.timeScale == 1`、`AudioListener.pause == false`。

### 3. 回归清单

1. 站在地面上按 `W` 正常扳动拉杆，联动平台方向与音效不变；
2. 浮空中按 `W` 无反应；
3. 回溯中按 `W`（`IsTimeControlActive`）行为不变；
4. 死亡冻结中按 `W` 无反应；
5. 门的浮空限制与提示行为不回归（跑 #242 的谓词单测与门探针结论）；
6. `InteractionMode.OneShot` 的拉杆不受额外影响。

## 实施与验证结果

实现：新增 `PlayerGroundInteraction.cs`（共用谓词），`LevelDoor.CanPlayerEnterDoor` 改为复用（对外签名与语义不变），`LeverSwitch2D.Update()` / `TryInteract()` 接入该谓词；新增 `PlayerGroundInteractionTests.cs`。

EditMode 单测：

1. 新增共享谓词真值表 5 条全部通过（浮空 / 死亡 / 时间控制 / 三者叠加 / null 玩家 → 拒绝）；
2. 门侧 `LevelDoorInteractionPredicateTests` 4 条回归通过，证明共享谓词抽取未改变门的行为；
3. 连同 `LevelDoorEndpointRoleTests` 同批 19 / 19 通过。

播放态探针（`World3-Tingling`，运行时实例化拉杆作为受控样本杆）：

| 检查 | 修复前 | 修复后 |
| --- | --- | --- |
| 浮空 + `TryInteract` | `allowed = True`，方向 Left → Right | `allowed = False`，方向保持 Left |
| 地面 + `TryInteract` | `allowed = True` | `allowed = True`，方向 Left → Right |
| 地面 + 真实 `W` 输入 | — | 方向 Right → Left（`Update → TryInteract` 路径可正常扳动） |

修复前那条读数即本 Issue 报告的缺陷；修复后浮空被拒绝、地面（含真实按键路径）正常。

未覆盖：真实浮空按键的拉杆用例（改用同帧确定性验证，原因见 D3；该共用判定在 #242 的门端已用真实起跳验证）、拉杆驱动平台与音效的完整手感回归、OneShot 模式拉杆。

验证数据已写入 [Issue #243 评论](https://github.com/yaowen2014/BraidReplica/issues/243#issuecomment-5825896464)。

## 风险与对策

1. **共享谓词抽取影响门**：门的 `CanPlayerEnterDoor` 保持同样的语义与签名，只改内部实现；用既有 4 条单测回归。
2. **`TryInteract` 被外部调用**：加守卫后，任何绕过 `Update` 的调用都会同样受限；若将来有需要忽略地面的调试调用，再单独提供测试入口。
3. **一帧滞后**：与门、提示一致，作为已知边界记录。
4. **场景切换风险**：探针会切换场景，收尾必须恢复 `World3-TightChannel`（本计划已列为收尾项）。

## 交付物

1. `PlayerGroundInteraction.cs`（新增）、`LeverSwitch2D.cs`、`LevelDoor.cs`（等价改写）与新增单测。
2. Issue #243 评论：单测结果 + 播放态探针读数（修复前后对照）。
3. 代码、单测与本文档同一次提交，提交信息草案：

```
fix(device): 拉杆浮空时不再响应 W 交互 (#243)

根因：LeverSwitch2D 的 W 交互只校验触发区重叠与时间控制，没有玩家状态校验，浮空也能扳动拉杆。
取舍：把"地面交互资格"（非死亡 + IsGrounded + 非时间控制）抽成 PlayerGroundInteraction 供门与拉杆共用，
门的"非过渡中"维度保留在 LevelDoor；拉杆的翻转、联动与回溯状态不变。
验证：新增共享谓词真值表单测 5/5 通过、门侧 4 条回归通过；播放态探针中"浮空 + 触发区重叠"在修复前会扳动拉杆
（Left → Right），修复后被拒绝且方向不变，地面（含真实 W 输入）仍正常扳动。
详见 Docs/ImplementationPlans/Issue243_LeverAirborneInteraction_ExecutionPlan.md
Fixes #243
```

## 不在本次范围

1. 拉杆的交互提示（目前没有拉杆提示，`InteractHintService` 只处理门与时间回溯提示）。
2. `PlayerController` 的 `isGrounded` 即时化改造。
3. 其它尚未使用 `W` 交互的场景物件。
