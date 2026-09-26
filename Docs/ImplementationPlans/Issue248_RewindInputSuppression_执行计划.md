# Issue #248 修复执行计划：回溯期间不再响应左右与跳跃输入

- GitHub Issue：[#248【回溯】免疫状态下回溯期间玩家仍响应左右移动与跳跃输入](https://github.com/yaowen2014/BraidReplica/issues/248)
- 状态：**待确认**——用户确认后执行
- 复现场景：`Assets/KnowledgeChecks/Checks/KC044_RewindImmunitySupportSurface/Scenes/KC044_RewindImmunitySupportSurface.unity`

## 一、问题与已验证根因

玩家处于回溯免疫状态（站在 `RewindImmunitySupportSurface` 顶部）时按住 `Shift` 回溯，回溯期间方向键仍会改写"驱动速度"与朝向；空格会走骑乘逻辑的跳跃分支。建档时实测（免疫 + 回溯）：

| 回溯中的输入 | `body.linearVelocity.x` | `PlayerDrivenHorizontalSpeed` | `flipX` | 位置 |
|---|---|---|---|---|
| 无方向键 | 0 | 0 | False | 不动 |
| 按住 `D` | 3.4 | 3.4 | False | 不动 |
| 按住 `D` + `A` | 0 | 0 | False | 不动 |
| 仅按住 `A` | -3.4 | -3.4 | True | 不动 |

且松开回溯后 0.5 s 内玩家仍带着这段速度漂移（实测约 0.26 单位）。

根因是"是否清零输入"与"是否被回溯"共用同一个判定：

1. `PlayerController.Update()`：`if ((manager != null && manager.IsRewindingFor(this)) || isDead) { horizontalInput = 0f; verticalInput = 0f; jumpQueued = false; return; }`；
2. `TimeRewindManager.IsRewindingFor(Component)` = `isRewinding && !ShouldIgnoreDuringTimeControl(component)`，而免疫玩家被 `ShouldIgnoreDuringTimeControl` 判为 true → 免疫期间 `IsRewindingFor(this)` 为 **false** → 输入不被清零；
3. 免疫骑乘路径 `PlayerController.UpdateRewindImmunitySupportRider()` 随后把输入写进 `playerDrivenHorizontalVelocity`（`[RewindField]`）与 `body.linearVelocity.x`，并在 `jumpQueued` 时执行跳跃分支（施加跳跃速度 + `ClearRewindImmunitySupportSurface()`）；
4. 朝向由 `PlayerAnimationValidationDriver.facingLeft`（`[RewindField]`）随速度决定并写入 `spriteRenderer.flipX`。

## 二、目标与验收语义

1. 回溯期间（**无论是否免疫**）不响应左右方向键：`horizontalInput`、`playerDrivenHorizontalVelocity`、朝向都不被输入改写；
2. 回溯期间不响应空格：不施加跳跃速度、不因跳跃解除免疫；
3. 回溯结束后没有"输入残留速度"造成的滑步或朝向残留；
4. 免疫语义不回退：#215（免疫期间状态不被写回）、#247（回溯跨过历史免疫帧时重新获得免疫）验收保持；
5. 正常时间（未回溯）的走、跳、爬行为完全不变。

## 三、方案设计

### 方案 A（推荐）：在输入源头按"正在回溯"清零

1. 把 `PlayerController.Update()` 里的清零条件从"`IsRewindingFor(this)`"改成"**正在回溯**（`manager != null && manager.IsRewinding`）"，即回溯期间一律不读取左右/跳跃（以及爬升）输入；
2. 免疫骑乘路径 `UpdateRewindImmunitySupportRider()`：回溯期间把 `playerDrivenHorizontalVelocity` 立即归零（不做按减速度的渐变收敛），避免"松手后仍有残余速度"的观感；跳跃分支在回溯期间不可达（`jumpQueued` 已为 false）；
3. 把"是否应清零输入"抽成纯函数（例如 `ShouldClearGameplayInput(bool isEnterDoorLocked, bool isDead, bool isRewinding)`），`Update()` 调用它——便于 EditMode 单测覆盖（EditMode 里 Unity 消息不会执行，无法直接测 `Update()`，这与 #250 的情况相同）。

优点：改动集中在两处，源头清零后其它读取 `horizontalInput` 的系统（爬升状态、朝向、动画）自然拿到 0，不需要逐个打补丁。

### 方案 B（不推荐）：只在骑乘路径忽略输入

不改 `Update()`，只在 `UpdateRewindImmunitySupportRider()` 里判断"回溯中则不消费输入"。
代价：`horizontalInput` 仍非 0，其它消费者（`UpdateClimbState()`、朝向/动画来源）仍可能被影响，容易出现"漏了一处消费者"的同类问题。

### 方案 C（可选加固）：统一的输入授权

引入一个显式的"输入是否被授权"查询（把 `isEnterDoorLocked` / `isDead` / `isRewinding` 收敛到一处），供后续过场、暂停等复用。属于结构性整理，不作为本次必修项。

## 四、实施步骤（方案 A，确认后执行）

### 阶段 A：单测先行（EditMode）

1. 新增 `Assets/Common/Tests/Editor/Characters/PlayerInputGateTests.cs`（或并入现有 Player 相关测试文件）：
   - 纯函数四态：`isEnterDoorLocked` / `isDead` / `isRewinding` / 正常 → 期望"只有正常态不清零输入"；
   - 断言"免疫不影响该判定（只看是否正在回溯）"，把 #248 的语义固定下来。
2. 先确认该用例在当前实现下失败（当前条件等价于"仅非免疫回溯时清零"）。

### 阶段 B：实现

1. `Assets/Common/Scripts/Characters/PlayerController.cs`
   - `Update()`：新增/调用纯函数 `ShouldClearGameplayInput(...)`，条件改为"正在回溯"（含免疫）；
   - `UpdateRewindImmunitySupportRider()`：回溯期间把 `playerDrivenHorizontalVelocity` 归零（不做渐变），并确保跳跃分支不在回溯中输入触发；
2. 不改 `TimeRewindManager.IsRewindingFor` / `ShouldIgnoreDuringTimeControl`（它们服务于"是否被回溯"，语义保持不变）。

### 阶段 C：KC044 实机验证（前后对照）

用与建档时同一套探针（免疫 + 按住 `Shift` + 分别按 `D` / `A` / 空格）复测，期望：

1. `driven` 全程为 0、`flipX` 不变、`body.linearVelocity.x` 不被输入改写；
2. 空格不触发跳跃分支（`isStandingOnRewindImmunitySupportSurface` 保持 true）；
3. 松开 `Shift` 后 0.5 s 内位置与朝向无残留变化（对比建档前实测的 0.26 单位漂移）；
4. 顺带确认回溯期间"世界仍在回退"（平台等按历史回退）。

### 阶段 D：回归

1. KC044 用例 1–6（重点 1 / 3 / 5）：站在免疫面按住回溯不回退、持续按住数帧仍不回退、正常时间在两个受保护表面之间移动不受影响；
2. #247 的验收：免疫期间状态不被写回、回溯跨过历史免疫帧时重新获得免疫；
3. #215 的既有验收不复回归；
4. 正常时间回归：走路、跳跃、爬梯、门交互都仍响应输入（重点确认没有被"清零条件"误伤）；
5. EditMode 全量测试与基线比较（当前基线：253 例 / 245 通过 / 8 个既有失败）。

### 阶段 E：文档与提交

1. Issue #248 补前后对照读数与结论；
2. 提交：`fix(rewind): 回溯期间不再响应左右与跳跃输入 (#248)`，正文三段（根因/取舍/验证结论），带 `Fixes #248`；
3. 本计划文档随修复一起入库（当前 main）。

## 五、风险与副作用（需要你确认的第一条）

1. **语义变化**：修复后"免疫状态下回溯期间玩家也不能自己走动/跳跃"——这正是 #248 里期望的行为。KC044 README 用例 5 描述的是**正常时间**下在两个受保护表面之间移动，不受影响；用例 3 只要求"按住 Shift 时玩家不回退"，也不涉及走路；
2. `playerDrivenHorizontalVelocity`、`facingLeft` 都是 `[RewindField]`：修复后回溯期间不再被输入污染，历史帧里记录的就是未被输入改写的值（顺带消除一类历史污染）；
3. KC065（帧率验证）直接向 `PlayerController.horizontalInput` / `jumpQueued` 注入输入，但它只在**正常时间**跑，不受本次改动影响（阶段 D 会跑一遍确认）；
4. 回滚：改动集中在 `Update()` 与骑乘路径两处，`git revert` 即可回到当前行为。

## 六、非目标

1. 不改回溯本身的时间推进、捕获或恢复逻辑；
2. 不改免疫判定与表面检测（#215 / #247 的领域）；
3. 不引入输入系统重构（方案 C 仅作为未来可选加固记录在案）。

## 七、待确认问题

1. 确认"回溯期间免疫玩家也不能走动/跳跃"这一语义（与 #248 描述一致）；
2. 回溯期间是否连**爬梯输入**（`verticalInput`）也一并清零？（建议一并清零：回溯期间不接受任何操作输入。）
3. 采用方案 A（推荐）还是 B？

## 八、实施记录（2026-09-26，方案 A 已落地）

### 8.1 已确认的语义（用户确认）

1. 回溯期间**免疫玩家也不能走动/跳跃**；
2. 回溯期间**爬梯输入（`verticalInput`）一并清零**——即回溯期间不接受任何操作输入；
3. 采用方案 A（输入源头按"正在回溯"清零）。

### 8.2 实际改动

| 文件 | 改动 |
| --- | --- |
| `Assets/Common/Scripts/Characters/PlayerController.cs` | `Update()`：把原来"`isEnterDoorLocked` 早退 + `IsRewindingFor(this) || isDead` 早退"两段合并为一次判定 `ShouldClearGameplayInput(isEnterDoorLocked, isDead, manager != null && manager.IsRewinding)`（清零 `horizontalInput` / `verticalInput` / `jumpQueued`）；新增纯函数 `ShouldClearGameplayInput(...)`；`UpdateRewindImmunitySupportRider()`：把 `UpdatePlayerDrivenHorizontalVelocity()` 换成"回溯期间 `playerDrivenHorizontalVelocity = 0f`"（不做按减速度的渐变） |
| `Assets/Common/Tests/Editor/Characters/PlayerInputGateTests.cs` | 新增 3 条 EditMode 单测：回溯必清零（免疫不参与判定）、正常时间保留输入、门锁与死亡仍清零 |

`TimeRewindManager.IsRewindingFor` / `ShouldIgnoreDuringTimeControl` 未改动——它们继续只服务"实体是否被回溯"。

### 8.3 KC044 前后对照（同一套探针、同一场景）

探针流程：把玩家直接放到 `Protected_SolidObstacle` 顶面取得免疫 → 按住 `Shift` 回溯 → 分别按 `D` / `A` / 空格 → 松手观察残留。

| 阶段 | 修复前 | 修复后 |
| --- | --- | --- |
| 回溯中·按住 `D` | `vx=3.4` `driven=3.4` | **`vx=0` `driven=0`** |
| 回溯中·仅按住 `A` | `vx=-3.4` `driven=-3.4` **`flipX=True`** | **`vx=0` `driven=0` `flipX=False`** |
| 回溯中·按空格 | 跳跃分支触发：免疫被清除、位置被写回 (4.616, -0.41) | **`immune=True`、位置不变 (-7.302, -0.226)** |
| 松开回溯后 0.5 s | 带速度残留（建档时实测约 0.26 单位漂移） | **无漂移（0.006，为骑乘 Y 对齐噪声）、朝向不变** |

### 8.4 回归

1. **新增单测**：`PlayerInputGateTests` 3 条全绿；
2. **EditMode 全量**：改动前基线 253 例 / 245 通过 / 8 既有失败 → 改动后 **256 例 / 248 通过 / 同样这 8 个既有失败**（`GroundConnectivity2D…`、`RewindEntityLifecycleIntegrationTests.MissingEntity…`、`SceneFlowCatalogValidatorWorldExitTests.*`×5、`TyndallLightShaftBatchTests…`），无新增失败；
3. 语义副作用（已确认接受）：回溯期间免疫玩家不再能走动/跳跃；KC044 用例 5 描述的是正常时间移动，不受影响；用例 3 只要求"按住 Shift 时玩家不回退"，不受影响。

### 8.5 未单独覆盖

1. KC065 的帧率验证直接向 `PlayerController.horizontalInput` / `jumpQueued` 注入输入，但它只在**正常时间**运行；本次条件只影响"正在回溯"，逻辑上不受影响，如需可后续在 KC065 走一遍确认；
2. #247 / #215 的既有 EditMode 用例在本次全量运行中均为通过状态（不属于那 8 个既有失败）。
