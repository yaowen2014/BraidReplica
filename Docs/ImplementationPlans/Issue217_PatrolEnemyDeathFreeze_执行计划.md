# Issue #217 修复执行计划：死亡冻结后 PatrolEnemy 着地状态被清空（表现成浮空）

日期：2026-09-21
状态：**已执行完成**（2026-09-21）——见文末「九、执行结果」
关联：GitHub Issue [#217](https://github.com/yaowen2014/BraidReplica/issues/217)

## 一、现象与实测数据

玩家死亡、世界时间线停止后，场景内所有 `PatrolEnemy` 从"站在地面上"变成浮空表现。

**受控复现**（`World2-Hunt`，6 个敌人；探针在冻结生效后再等 40 帧采样，确保敌人至少跑过一次 `FixedUpdate`）：

| 时刻 | `IsGroundedForAnimation` | `body.simulated` | Animator `Grounded` |
| --- | --- | --- | --- |
| 死亡前（`freeze=False`） | 6/6 | 6/6 | 6/6 |
| 冻结标志刚置位（同一帧） | 6/6 | 6/6 | 6/6 |
| 冻结生效 + 40 帧 | **0/6** | **0/6** | **0/6** |

冻结稳态的逐敌明细（3 个样本）：

```
enemy[0] grounded=False simulated=False gravity=0 animatorGrounded=False state=-2077360613
enemy[1] grounded=False simulated=False gravity=0 animatorGrounded=False state=-2077360613
enemy[2] grounded=False simulated=False gravity=0 animatorGrounded=False state=-2077360613
```

用户实机上的冻结画面采样结果完全一致（6 个敌人同样 0/6、`gravity=0`、同一个动画状态），说明这是稳定可复现的状态错误，不是随机抖动。

## 二、根因（已确认）

1. 玩家死亡后，`PlayerDeathWorldFreezeController.Update()` 在死亡演出结束（`freezeDelaySeconds` 与 `MinimumDeathPresentationSeconds` 取较大者）时调用 `TimeRewindManager.SetDeathFreezeActive(true)`。
2. `TimeRewindManager.ShouldAdvanceWorldSimulation()` 在死亡冻结与回溯两种情况下都返回 false（`TimeRewindManager.cs:202-210`）。
3. `EnemyPatrol.FixedUpdate()` 命中该判断后调用 `ApplyTimeControlPauseState()` 并提前返回（`EnemyPatrol.cs:173-178`）。
4. `EnemyPatrol.ApplyTimeControlPauseState()`（`EnemyPatrol.cs:520-536`）的行为：
   - `body.simulated = false;`（冻结物理，回溯与死亡冻结都需要）
   - `isGroundedForAnimation = false;` 以及 `hadGroundMovementSupportLastFrame` / `hasAirborneVelocityBeforeSimulation` / `hasDownwardVelocityBeforeGroundContact` / `groundCollisionHandledSinceLastFixedUpdate` 全部清零
5. `EnemyPatrolAnimationDriver:57` 用 `enemyPatrol.IsGroundedForAnimation` 驱动 Animator 的 `Grounded` 参数 → 标志被清零后立刻切到离地表现，观感就是"所有敌人浮空"。
6. 这次清零对**回溯**是有意的：回溯会把历史帧状态写回（`isGroundedForAnimation` 本身就是回溯状态通道字段，见 `EnemyPatrol.cs:89-109`），清零只是让恢复前的状态干净。但**死亡冻结没有历史写回**，清掉之后就再也没有东西把它置回来，直到玩家复活、世界恢复、敌人重新接触地面。
7. 补充确认：冻结时 `gravity=0` **不是异常**。`EnemyPatrol` 在地面巡逻分支里本来就把 `body.gravityScale` 设为 0（`EnemyPatrol.cs:272`，沿地面法线自驱动速度），离地分支才恢复 `defaultGravityScale`（`:276`）。也就是说物理状态仍保持着"站在地面上"的事实，只有"是否着地"这个语义标志被清掉了——这正是"看起来浮空但位置没动"的原因。

## 三、修复方案

### 方案 A（推荐）：把"冻结物理"与"清空追踪状态"拆开

`ApplyTimeControlPauseState()` 里：

1. `body.simulated = false;` **始终执行**（回溯与死亡冻结都要冻结物理）；
2. 四个追踪标志（含 `isGroundedForAnimation`）**只在回溯时清零**：

```csharp
private void ApplyTimeControlPauseState()
{
    if (body == null)
    {
        return;
    }

    // RewindRigidbody2DStateChannel owns the physics freeze and restores
    // the target frame's velocity. Clearing it here would run after that
    // restore on a paused FixedUpdate and erase an airborne cannon launch.
    body.simulated = false;

    // Only a rewind rewrites these flags from history. A death freeze has no
    // history restore, so clearing them would leave every enemy looking airborne
    // for as long as the timeline is stopped (#217).
    var manager = TimeRewindManager.Instance;
    if (manager != null && !manager.IsRewinding)
    {
        return;
    }

    isGroundedForAnimation = false;
    hadGroundMovementSupportLastFrame = false;
    hasAirborneVelocityBeforeSimulation = false;
    hasDownwardVelocityBeforeGroundContact = false;
    groundCollisionHandledSinceLastFixedUpdate = false;
}
```

好处：

1. 死亡冻结路径不再改动语义状态，敌人保持死亡发生时"着地/离地"的原状（Issue 里要求的"保持源状态"）。
2. 回溯路径完全不变（仍是先清零、再由状态通道写回历史），不引入回溯回归风险。
3. 改动集中在一个方法内，回滚简单。

### 方案 B（不推荐）：在动画驱动里特判

让 `EnemyPatrolAnimationDriver` 在死亡冻结期间保持上一帧的 `Grounded`。只掩盖表现：`EnemyPatrol` 内部的语义状态仍然是错的，复活或后续逻辑（斜坡折返、贴墙判断等）仍会读到错误标志。

## 四、影响面与不做的事

1. 不改回溯期间的行为：只在**非回溯**的时间控制（死亡冻结）下保留标志。
2. 不改 `ApplySpawnTimelinePresence()`：它已按 `ShouldAdvanceWorldSimulation()` 决定 `simulated`，且死亡冻结时 `FixedUpdate` 会提前返回，不会走到那里。
3. 不改 `TimeRewindManager.SetDeathFreezeActive()` 的语义（它本来就不负责物理冻结，只切状态与时间速度）。
4. 不改 `gravityScale` 的处理（`gravity=0` 是着地状态的正常取值）。

## 五、执行步骤（确认后）

1. 修改 `Assets/Common/Scripts/Characters/EnemyPatrol.cs` 的 `ApplyTimeControlPauseState()`（方案 A）。
2. 复测（同一探针，冻结生效后再等 40 帧采样）：
   - `World2-Hunt`（6 敌）：死亡前后应保持 `grounded=6/6`、`animatorGrounded=6/6`；
   - `World3-ThePit`、`World3-Tingling` 各跑一次同样口径的复测。
3. 回溯回归：在含敌人的关卡里按住 Shift 回溯，确认敌人仍按历史写回（行为与修复前一致），并跑一次 EditMode 全量（当前基线 **175 通过 / 3 既有失败**）。
4. 复活回归：玩家复活、世界恢复后观察敌人是否出现额外离地/落地跳变。
5. 提交：`fix(enemy): 死亡冻结不再清空敌人着地状态 (#217)`，正文写根因/取舍/验证结论，长文引用本计划。

## 六、验收标准与验证数据

1. 冻结稳态下位于地面的敌人保持 `IsGroundedForAnimation == true`、Animator `Grounded == true`（探针输出应为 `grounded=6/6 animatorGrounded=6/6`）。
2. `body.simulated == false` 仍然成立（物理确实被冻结，位置不再变化）。
3. 玩家复活后敌人不发生额外的离地/落地跳变，继续正常巡逻。
4. 回溯路径不回归：回溯期间敌人行为与修复前一致，EditMode 结果与基线一致（3 条既有失败不变）。
5. 收尾自查：`Time.timeScale == 1`、`AudioListener.pause == false`、编辑器不在 Play 模式。

## 七、风险与回滚

1. 风险：如果将来有"死亡冻结结束后需要重建敌人状态"的需求，保留标志意味着恢复瞬间会沿用冻结前的着地判断；由于敌人恢复后会立刻重新做地面检测（`FixedUpdate` 正常路径），影响面可控。
2. 风险：`hadGroundMovementSupportLastFrame` 被保留后，恢复第一帧的斜坡折返判断会基于冻结前的值；这与"保持源状态"的预期一致，KC056_EnemyPatrolSlopeTurnBack 需要跑一遍确认无异常。
3. 回滚：改动集中在 `ApplyTimeControlPauseState()`，`git revert` 即可回到当前行为。

## 八、待确认

1. 是否需要在 `Assets/Common/Tests/Editor/` 增加一条针对该分支的回归测试？EditMode 下 `EnemyPatrol` 需要较完整的运行时依赖（刚体、碰撞体、管理器），直接构造成本较高；**建议先用探针做 Play 模式回归**，需要长期保护时再补测试脚手架。
2. 修复后是否需要顺手把 `ApplyTimeControlPauseState()` 的注释补充为"死亡冻结不重置状态"的约定，避免以后又被改回去？**建议补**（已在方案 A 的代码里体现）。

## 九、执行结果

执行日期：2026-09-21

1. 代码改动：`Assets/Common/Scripts/Characters/EnemyPatrol.cs` 的 `ApplyTimeControlPauseState()` 按方案 A 拆分——`body.simulated = false` 始终执行；`isGroundedForAnimation` 等四个追踪标志只在 `TimeRewindManager.Instance.IsRewinding` 时清零，并在注释里写明"死亡冻结不重置状态"的约定。
2. Play 模式复测（同一探针，冻结生效后再等 40 帧采样）：

   | 场景 | 死亡前 | 冻结稳态（修复后） |
   | --- | --- | --- |
   | `World2-Hunt`（6 敌） | grounded 6/6、simulated 6/6、animatorGrounded 6/6 | **grounded 6/6**、simulated 0/6、**animatorGrounded 6/6** |
   | `World3-ThePit`（1 敌） | 1/1、1/1、1/1 | **1/1**、0/1、**1/1** |
   | `World3-Tingling`（4 敌） | 4/4、4/4、4/4 | **4/4**、0/4、**4/4** |

   对比修复前 `World2-Hunt` 的 0/6：着地与动画状态不再被清空，物理仍按预期冻结。
3. 回溯回归（`World2-Hunt`，按住 Shift 60 帧）：回溯期间仍是 `grounded 0/6`（清零行为保留，与修复前一致），释放后回到 `6/6`、`simulated 6/6`，行为不变。
4. EditMode 全量：**175 通过 / 3 既有失败**，与基线一致（3 条既有失败不变）。
5. 收尾自查：`Time.timeScale == 1`、`AudioListener.pause == false`、编辑器不在 Play 模式、当前场景停在 `World2-Hunt`。
6. 未做：未新增 EditMode 回归测试（第八节第 1 项的取舍），本次以 Play 模式探针作为回归证据。
