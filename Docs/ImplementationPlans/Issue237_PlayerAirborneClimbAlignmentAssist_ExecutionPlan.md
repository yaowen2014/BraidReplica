# Issue237 浮空状态攀爬水平对齐辅助 执行计划

关联：[Issue #237](https://github.com/yaowen2014/BraidReplica/issues/237)

相关前序工作：

- KC023 / #17 / #70：地面部分重叠时的水平对齐辅助
- #72：空中高速经过梯子中心时的跨帧穿越判定
- `Docs/ImplementationPlans/Player_ClimbLadder_XAlignmentSnap_ExecutionPlan.md`
- `Docs/PRD/KC023_PlayerClimbPartialOverlapAlignment.md`（当前仅覆盖地面态）

## 目标

让攀爬水平对齐辅助在**浮空状态**下同样生效：玩家在空中与 `ClimbableZone` 部分重叠并按住 `W`/`S` 时，被水平拉向对齐目标 X，满足附着条件后按既有逻辑进入攀爬。不新增自动寻路语义，不放宽附着阈值。

## 当前行为与根因

复现：站在梯子旁（身体只部分覆盖 `ClimbableZone`，未达附着阈值）→ 原地起跳 → 全程按住 `W` → 玩家原地直上直下，始终不进入攀爬；落地后按住 `W` 才会被地面辅助拉过去。

根因是两处**着地专属**门禁，缺一不可：

1. `PlayerController.UpdateClimbAlignmentAssist(...)` 的早退条件含 `!isGrounded`，浮空时直接 `ClearClimbAlignmentAssist()`，辅助状态根本不会建立。
2. `FixedUpdate` 中水平速度写作 `velocity.x = (grounded ? GetEffectiveGroundHorizontalVelocity() : playerDrivenHorizontalVelocity) + ...`，浮空时对齐辅助速度即使存在也不会写入刚体。

而判定层本身与着地无关：`ClimbableZone.CanUsePartialAlignmentAssist` / `GetClimbAlignmentTargetX` / `HasReachedPartialAlignmentCompletion` / `TryGetPartialAlignmentScores` 只依赖玩家 bounds，其中 `CanEnterClimbFromVerticalBounds` 还顺带保证“玩家在梯子底端以下时不会被吸附”。

因此“空中部分重叠”的玩家：直接附着路径 `FindBestCurrentClimbZone` → `CanBeginClimbFromCurrentBounds` 因未对齐而不成立，对齐辅助路径又被上面两处门禁挡住，两条路都走不通。

## 改动清单

### 1. `Assets/Common/Scripts/Characters/PlayerController.cs` — 放开辅助建立门禁

`UpdateClimbAlignmentAssist(...)`：从早退条件中移除 `!isGrounded`，其余判定（`isClimbing` / `directAttachZone != null` / 垂直意图 / `body` 与 `bodyCollider` 非空）保持不变。

### 2. 同文件 — 让浮空水平速度也走对齐辅助

将 `GetEffectiveGroundHorizontalVelocity()` 泛化为对两种状态都适用的有效水平速度：

1. 保留现有优先级规则：`Mathf.Abs(playerDrivenHorizontalVelocity) > 0.01f || climbAlignmentAssistZone == null` 时返回 `playerDrivenHorizontalVelocity`；
2. 否则返回朝目标 X 的对齐速度（步进上限 `moveSpeed * Time.fixedDeltaTime`，与地面一致）；
3. `FixedUpdate` 中 `velocity.x` 的三元表达式改为统一调用该函数；
4. `GetGroundConnectivityHorizontalSign()` 与 `GetAnimationHorizontalSpeed()` 的调用点同步改为该函数，保持“实际水平位移”与动画/坡面连通性读数一致。

### 3. 不改动的部分（明确边界）

- `ClimbableZone.cs` 不改：附着阈值、`attachSnapRangeX`、`CenterAutoAttachCompletionTolerance` 全部保持原值。
- #72 的跨帧中心穿越判定不改。
- 不改 `BeginClimbing` / `SnapHorizontallyIntoClimbZone` 的进入吸附语义。
- 不改攀爬、脱离、回溯、死亡等既有分支。

## 决策点（已按建议确认）

### D1 空中的优先级：对齐辅助 vs 保留的水平动量

- **R1（保守）**：完全照抄地面规则——只有 `|playerDrivenHorizontalVelocity| <= 0.01` 时才对齐。等价于“原地垂直跳跃可对齐；起跳时带水平动量则不干预（靠 #72 穿越判定附着）”。改动最小，但“跑动中起跳、松手后按住 W”仍不会对齐。
- **R2（建议）**：空中以“是否有水平输入”为准——无 `A/D` 输入时对齐辅助优先于保留的起跳动量。覆盖原地跳跃与“跑动起跳后松手”两场景，更贴合“W 表示攀爬意图”的语义；代价是贴近梯子且未操作方向时，水平动量会被辅助速度接管（表现为轻微刹车/横移）。

**已采用 R2**。实现上由 `ResolveAirborneHorizontalVelocity()` 承担：无水平输入且存在对齐辅助时返回辅助速度，并同步写回 `playerDrivenHorizontalVelocity`，避免辅助结束后起跳动量回弹。

### D2 是否对 `Fence` 一并生效

- **建议**：统一生效。`Fence` 使用 `ClampInsideZone`，其对齐目标为 `GetHorizontalSnapX`（限制在触发区内），空中的判定链路与梯子共用，分开处理会引入两套语义。
- 备选：给 `ClimbableZone` 增加可配置开关（例如 `airborneAlignmentAssist`），梯子开、篱笆关。会增加一处配置面，非必要不推荐。

**已采用统一生效**，未新增配置开关。

### D3 空中对齐速度取值

**已采用复用 `moveSpeed`**（与地面一致，行为可预测），未新增空中对齐速度字段；手感不合适再单独引入。

## 验证方案

按仓库约定，验证数据写入 Issue #237 评论，不写进提交正文。

### 1. 静态核对

确认三处调用点（`FixedUpdate` 水平速度、`GetGroundConnectivityHorizontalSign`、`GetAnimationHorizontalSpeed`）都走到统一的有效水平速度函数，且地面分支行为与改动前逐行等价。

### 2. 编辑器运行时探针（unity-repl）

场景：`Assets/Scenes/Main/World2/Levels/World2-ThreeEasyPieces.unity`（同时含梯子与篱笆）；梯子侧复查 `World3-Tingling`。

步骤：

1. 打开 `Player.prefab` 的 `enableClimbDebug`（或运行时置 `EnableClimbDebug`）以便采样。
2. 把玩家摆到与梯子 `ClimbableZone` 部分重叠、但未达附着阈值的水平位置，置 `isGrounded=false`，设 `verticalInput=1`、`playerDrivenHorizontalVelocity=0`。
3. 采样 1 秒（固定步长）的 `climbBounds.center.x`、`zone.GetClimbAlignmentTargetX`、`IsClimbing`、`body.linearVelocity.x`。
4. 对照组：未做修改前跑同一探针，记录“X 不收敛、`IsClimbing` 始终为 false”作为回归基线。
5. 走查 `ClimbAlignmentAssist` / `BeginClimbing` 调试日志，确认路径是“辅助 → 满足附着条件 → 进入攀爬”，而不是被强制附着。

### 3. 手感与回归清单

1. 地面部分重叠按 `W`/`S`：行为与改动前一致（同一探针对比位移与耗时）。
2. 浮空部分重叠按 `W`：被拉向梯子中线并进入攀爬。
3. 高速跳跃经过梯子中心按 `W`：仍稳定附着（#72 不回归）。
4. 未与任何 `ClimbableZone` 重叠时起跳：空中水平轨迹与改动前一致（同场景同一输入对比落点）。
5. `Fence`（`ClampInsideZone`）进入与对齐不回退。
6. 梯子底端以下按 `W`：不被吸附（`CanEnterClimbFromVerticalBounds` 生效）。
7. 攀爬中脱离、时间回溯、死亡重生：无异常。

探针脚本按仓库约定放 `.codex_tmp/`，收尾删除。

## 实施与验证结果

实现落在 `Assets/Common/Scripts/Characters/PlayerController.cs`：

1. `UpdateClimbAlignmentAssist(...)` 早退条件移除 `!isGrounded`。
2. 新增 `ResolveAirborneHorizontalVelocity()`（浮空对齐辅助接管水平速度，并同步动量记忆）。
3. 抽出 `ResolveClimbAlignmentAssistVelocity()`，地面分支与修复前逐行等价。

实测数据见 [Issue #237 评论](https://github.com/yaowen2014/BraidReplica/issues/237#issuecomment-5824301058)，结论：

| 用例 | 修复前 | 修复后 |
| --- | --- | --- |
| 浮空 + 部分重叠 0.60 + `W` | 无辅助、X 不收敛、不攀爬 | 有辅助、X 收敛到中线、第 9 步攀爬（全程未落地） |
| 浮空 + 不重叠 + `W` | 无辅助、X 不变 | 逐值一致（无额外横向位移） |
| 地面 + 部分重叠 + `W` | 有辅助、进入攀爬 | 一致 |

### 探针过程中的两个环境事实（供后续复用）

1. `PlayerController.FixedUpdate` 每步重写 `body.gravityScale`，因此“把玩家按在空中”不能靠置零重力，需要每步维持浮空状态。
2. `grounded` 依赖 `hasToleratedContinuousGroundSupport`，瞬移后会在若干步内粘住为 `true`；同时梯子底端与地面齐平时 `CanEnterClimbFromVerticalBounds` 处于 ±0.01 临界，地面用例应改用梯子旁的 `OneWayPlatform`。

## 风险与对策

1. **靠近梯子起跳被“吸住”**：这是本 Issue 的预期语义（按住 `W` 即攀爬意图），但需在清单第 2、4 项用实测确认“不按 `W` 时完全无横向干预”。
2. **空中动量被抹平（仅 R2）**：限制在“无水平输入且已与有效 zone 部分重叠”时才接管；若手感不佳，退回 R1。
3. **`Update()` 与 `FixedUpdate()` 的执行顺序**：辅助状态由 `Update()` 每帧刷新、`FixedUpdate()` 消费，与地面现状相同，不新增时序假设。
4. **回溯期间的状态污染**：`climbAlignmentAssistZone` 为非序列化临时引用，回溯早退分支不刷新它，`ResolveRewindEntityReferences` / `StopClimbing` / 死亡分支均已 `ClearClimbAlignmentAssist()`；作为回归项核对，不额外改动。

## 交付物

1. `PlayerController.cs` 的行为修复（改动集中在辅助门禁与有效水平速度两处）。
2. Issue #237 评论：复现基线读数 + 修复后读数 + 回归结论。
3. 修复与本文档同一次提交，提交信息草案：

```
fix(player): 浮空状态下也触发攀爬水平对齐辅助 (#237)

根因：对齐辅助以 isGrounded 为建立门禁，且浮空水平速度直接取 playerDrivenHorizontalVelocity，
辅助速度不会写入刚体，空中部分重叠时附着与对齐两条路径都不成立。
取舍：空中以“是否有水平输入”判定是否接管，无 A/D 输入时攀爬意图优先，
浮空接管时同步写回 playerDrivenHorizontalVelocity，避免起跳动量回弹。
验证：浮空部分重叠按 W 从 38.150 收敛到梯子中线 38.750 并进入攀爬（全程未落地）；
不重叠时浮空水平轨迹与修复前一致；地面吸附与修复前相同。
```

## 不在本次范围

1. 放宽任何附着阈值或吸附范围。
2. 空中自动寻路 / 远距离磁吸。
3. 攀爬速度、脱离速度、动画资源的调整。
