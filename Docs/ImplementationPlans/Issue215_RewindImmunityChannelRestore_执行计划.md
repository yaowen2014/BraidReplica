# Issue #215 修复执行计划：免疫表面上的玩家状态仍被回溯恢复

日期：2026-09-21
状态：**待确认**——用户确认后执行
关联：GitHub Issue [#215](https://github.com/yaowen2014/BraidReplica/issues/215)

## 一、结论

根因在回溯**恢复侧**：`TimeRewindManager.RestoreGlobalFrameworkChannels()` 把历史帧写回实体时没有做免疫过滤，玩家身上的 Transform / Rigidbody2D / Animator 通道照常被写回历史值。脚本侧的免疫判定（`IsRewindingFor` / `ShouldAdvanceWorldSimulation`）是生效的，所以现象是：玩家自己的逻辑不回退，但状态仍被历史值覆盖。

## 二、实测证据（KC044 场景，Play 模式探针）

场景：`Assets/KnowledgeChecks/Checks/KC044_RewindImmunitySupportSurface/Scenes/KC044_RewindImmunitySupportSurface.unity`

探针流程：玩家站在受保护的 `SolidObstacle` 顶部（表面白色粒子已出现）→ 读取状态 → 调用 `TimeRewindManager.TryRestoreGlobalFrame(最早保留帧)` → 再读状态。

```
retained=2891 oldest=0 current=2899 immune=True
BEFORE pos=(-8.00, -0.22) rot=0 gravity=0    anim=2081823275@31.368 isRewindingFor=False
AFTER  restored=True       pos=(-8.00, 0.40) rot=0 gravity=1.86 anim=2081823275@0.000
posDelta=(0.00, 0.62)  immuneAfter=True  isRewindingFor=False
```

读数说明：

1. `immune=True` 且 `IsRewindingFor(player)=False`——免疫判定确实生效。
2. 但恢复一帧后玩家 `Rigidbody2D.position` 由 -0.22 变成 0.40、`gravityScale` 由 0 变成 1.86、Animator 归一化时间由 31.37 归零——历史值确实被写到玩家身上。
3. 补充实测：按住 Shift 回溯 40 帧时，因为 `UpdateRewindImmunitySupportRider()` 每帧把 Y 拉回表面并把纵向速度归零，位置只抖了 0.01，肉眼几乎看不出。这解释了 Issue 里"站着不动时状态仍被回溯"的隐蔽性——表面位置被兜住，其余状态仍来自历史帧。

## 三、根因

1. 免疫链路（脚本侧）：`RewindImmunitySupportSurface` → `PlayerController.RefreshRewindImmunitySupportSurface()` 置位 → `TimeRewindManager.ShouldIgnoreDuringTimeControl()`（`TimeRewindManager.cs:1539`）→ `IsRewindingFor()` / `ShouldAdvanceWorldSimulation()`，脚本逻辑据此跳过回溯。
2. 玩家对象带着一整套框架通道：`PlayerController.EnsureCentralizedRewindEntity()`（`PlayerController.cs:1764-1771`）调用 `RewindFrameworkChannelBootstrap.EnsureRigidbody2DChannel(gameObject)`，挂上 `RewindEntity + RewindTransformStateChannel + RewindRigidbody2DStateChannel + RewindAnimatorStateChannel`。
3. 恢复侧漏了过滤：`RestoreGlobalFrameworkChannels()`（`TimeRewindManager.cs:976-1012`）只判断实体是否存在，随后逐通道 `ApplyFullState()`，没有 `ShouldAlwaysIgnore` / `IsRewindingFor` 判断。
4. 同一文件里的 `ProcessRewindToImmuneCollisions()`（`TimeRewindManager.cs:1119-1121`）用的正是 `ShouldAlwaysIgnore(sourceEntity) || !IsRewindingFor(sourceEntity)`，说明"恢复侧按实体过滤"是既有约定；通道恢复这一处漏掉了。

## 四、修复方案

### 方案 A（推荐）：在通道恢复循环里补同一套实体级过滤

```csharp
if (!restoredEntity.IsExist || !entityRegistry.TryGetEntity(restoredEntity.EntityId, out var entity))
{
    continue;
}

// 免疫对象在时间控制期间保持当前状态，不写回历史值。
// 直接用 ShouldIgnoreDuringTimeControl 而不是 !IsRewindingFor，避免依赖
// "恢复一定发生在 isRewinding == true 时" 这个隐含前提。
if (ShouldIgnoreDuringTimeControl(entity))
{
    continue;
}
```

好处：

1. 语义单一——一个实体要么整帧恢复，要么整帧不恢复。`ProcessRewindToImmuneCollisions()`（`TimeRewindManager.cs:1121`）用的是等价写法 `ShouldAlwaysIgnore(sourceEntity) || !IsRewindingFor(sourceEntity)`，该方法开头有 `if (!isRewinding) return;` 守卫，所以两者在那里等价；通道恢复循环没有这个守卫，因此这里直接调用 `ShouldIgnoreDuringTimeControl(entity)` 更稳妥（`TryRestoreGlobalFrame` 虽然在恢复前会 `SetRewinding(true)`，但不值得把这个隐含前提写进新代码）。
2. 一次覆盖玩家全部通道（Transform / Rigidbody2D / Animator / 嵌套 Animator 播放），不需要按通道类型逐个打补丁。
3. 判定传实体本身（`RewindEntity` 与玩家同 GameObject），`ShouldIgnoreDuringTimeControl()` 里 `component.gameObject == player.gameObject` 的条件天然成立，不必新增接口。
4. 采集侧保持不动：免疫期间世界仍记录玩家真实状态，回溯结束后的下一帧采集自然抹平分歧。

### 免疫判定的三层覆盖情况（修复前后对照）

| 路径 | 常驻免疫（`IgnoreTimeRewind`） | 条件免疫（玩家站在免疫表面上） |
| --- | --- | --- |
| 采集历史 | 排除（`TimeRewindManager.cs:632`、`:669`） | **不排除**，且是有意为之：免疫是暂时的，离开表面后要能继续按历史回退（KC044 用例 5） |
| 恢复状态 | 无需过滤（历史里没有它） | 修复前**没有过滤**（本 Issue），修复后由实体级过滤跳过 |
| 脚本查询（`IsRewindingFor` / `ShouldAdvanceWorldSimulation`） | 返回 ignore | 返回 ignore，但只对玩家生效（判定里硬编码了 `player`） |
| 生命周期还原（`RestoreGlobalEntityLifecycle`） | 不涉及（没有生命周期记录） | 不涉及（玩家在回溯中不会新建/销毁） |
| 回溯期物理冻结、时间控制通知 | 跳过（`:1492`、`:1514`） | 不跳过：玩家仍被 `simulated = false` 冻结，表面上的位移由 `UpdateRewindImmunitySupportRider()` 接管 |

结论：最终策略是"**常驻免疫不进历史；条件免疫照常进历史，但恢复时跳过**"。过滤器收敛到管理器一处，不需要为某个具体游戏物体在角色脚本里逐通道改回状态。

### 方案 B（不推荐）：在 `PlayerController` 里把被写回的状态每帧改回来

玩家脚本拿不到"这一帧被写回的历史值"，只能按自己的规则覆盖，动画/速度/旋转仍会闪；而且每新增一个通道就要在角色脚本里补一次，规则会散落。

## 五、执行步骤（确认后）

1. 修改 `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`：在 `RestoreGlobalFrameworkChannels()` 的实体循环里加入上面 3 行过滤。
2. 新增 EditMode 测试 `Assets/Common/Tests/Editor/Rewind/RewindImmunityChannelRestoreTests.cs`：
   1. 构造带 `Rigidbody2D`、`Collider2D`、`PlayerController` 的实体（`PlayerController.OnEnable` 会自动挂上 `RewindEntity` 与各通道）；
   2. 用 `SerializedObject` 把 `isStandingOnRewindImmunitySupportSurface` 置为 true；
   3. 采集两帧（中间移动 `Rigidbody2D`），再用 `TryRestoreGlobalFrame` 回到第一帧；
   4. 断言免疫时位置/`gravityScale` 保持第二帧的值；把免疫标志置回 false 后同样的恢复会写回历史值，作为对照组。
3. 运行 EditMode 测试并与基线比较（近期基线：157 通过 / 3 既有失败）。
4. Play 模式回归 KC044 五个用例，重点用例 1、3、5；并用第二节探针复测，期望 `posDelta≈(0,0)`、`gravityScale` 不变、Animator 时间不回退。
5. 提交：`fix(rewind): 免疫表面上的玩家不再被回溯通道写回历史状态 (#215)`，正文写根因、取舍、验证结论，长文引用本计划。

## 六、验收标准

1. KC044 五个用例全部通过。
2. 探针：免疫状态下无论 `TryRestoreGlobalFrame` 还是按住 Shift 回退，玩家的 `body.position`、`gravityScale`、Animator 归一化时间都不变化；离开免疫表面后同样的操作能正常把玩家带回历史位置。
3. 新测试在修复前失败、修复后通过；EditMode 结果与基线一致。
4. 收尾自查：`Time.timeScale == 1`、`AudioListener.pause == false`、编辑器不在 Play 模式。

## 七、风险与回滚

1. 免疫实体在回溯期间不再被恢复。若将来出现"只恢复部分通道"的需求需要重新设计；当前没有这种实体，`IgnoreTimeRewind` 实体本来就不进入采集。
2. 离开免疫表面的瞬间玩家会跳到历史位置——这是 KC044 用例 5 的预期行为，不是回归。
3. 回滚：改动集中在 `RestoreGlobalFrameworkChannels()` 一个判断，`git revert` 即可回到当前行为。

## 附录 A：复现与复测探针

把下面内容存成临时 `.cs` 文件（例如 `.codex_tmp/issue215_probe.cs`），通过 Unity REPL 载入后调用即可。它不改场景、不注入输入，只用管理器的诊断入口 `TryRestoreGlobalFrame` 命中与回溯循环相同的恢复路径。

```csharp
public static class Issue215Probe3
{
    public static System.Collections.IEnumerator Run()
    {
        var manager = TimeRewindManager.Instance;
        var player = GameObject.FindFirstObjectByType<PlayerController>();
        if (manager == null || player == null)
        {
            yield return "FAILED: manager or player missing";
            yield break;
        }

        var body = player.GetComponent<Rigidbody2D>();
        var animator = player.GetComponent<Animator>();
        var lines = new System.Text.StringBuilder();

        // 等玩家在免疫表面上停稳，同时积累回溯历史
        for (var i = 0; i < 90; i++)
        {
            yield return null;
        }

        var retained = new System.Collections.Generic.List<long>();
        manager.CopyRetainedTimelineFrameIds(retained);
        var currentFrame = manager.CurrentTimelineFrameId;
        var oldestFrame = retained.Count > 0 ? retained[0] : -1;
        lines.AppendLine($"retained={retained.Count} oldest={oldestFrame} current={currentFrame} immune={player.IsStandingOnRewindImmunitySupportSurface}");

        var posBefore = body.position;
        var gravityBefore = body.gravityScale;
        var animBefore = animator != null ? $"{animator.GetCurrentAnimatorStateInfo(0).shortNameHash}@{animator.GetCurrentAnimatorStateInfo(0).normalizedTime:F3}" : "none";
        lines.AppendLine($"BEFORE pos={posBefore} gravity={gravityBefore} anim={animBefore} isRewindingFor={manager.IsRewindingFor(player)}");

        var restored = manager.TryRestoreGlobalFrame(oldestFrame);
        lines.AppendLine($"AFTER restored={restored} pos={body.position} gravity={body.gravityScale} anim={(animator != null ? $"{animator.GetCurrentAnimatorStateInfo(0).shortNameHash}@{animator.GetCurrentAnimatorStateInfo(0).normalizedTime:F3}" : "none")}");
        lines.AppendLine($"posDelta={body.position - posBefore} immuneAfter={player.IsStandingOnRewindImmunitySupportSurface} isRewindingFor={manager.IsRewindingFor(player)}");

        yield return lines.ToString();
    }
}
```

判定标准：修复前，`AFTER` 的位置/重力/动画时间与 `BEFORE` 不同（本次实测 `posDelta≈(0,0.62)`、`gravity 0→1.86`、动画时间 `31.37→0`）；修复后应当完全一致。

## 附录 B：复现用的 REPL 命令

```bash
# 1. 打开 KC044 场景并进入 Play 模式
./Packages/com.lambda-labs.unity-repl/repl.sh -e 'EditorSceneManager.OpenScene("Assets/KnowledgeChecks/Checks/KC044_RewindImmunitySupportSurface/Scenes/KC044_RewindImmunitySupportSurface.unity"); SceneManager.GetActiveScene().name'
./Packages/com.lambda-labs.unity-repl/repl.sh -e 'EditorApplication.isPlaying = true; "play"'

# 2. 载入探针并执行（Play 模式会触发域重载，必须先载入再调用）
./Packages/com.lambda-labs.unity-repl/repl.sh -f .codex_tmp/issue215_probe.cs
./Packages/com.lambda-labs.unity-repl/repl.sh --timeout 120 -e 'Issue215Probe3.Run()'

# 3. 收尾：退出 Play 模式，并恢复原先打开的场景
./Packages/com.lambda-labs.unity-repl/repl.sh -e 'EditorApplication.isPlaying = false; "stop"'
./Packages/com.lambda-labs.unity-repl/repl.sh -e 'EditorSceneManager.OpenScene("Assets/KnowledgeChecks/Checks/KC053_GoldenHighlightMaterialLab/Scenes/KC053_GoldenHighlightMaterialLab.unity"); SceneManager.GetActiveScene().name'
```

收尾自查：`EditorApplication.isPlaying == false`、`UnityEngine.Time.timeScale == 1`、`AudioListener.pause == false`、当前场景为原先打开的场景。

## 附录 C：按住 Shift 的补充实测

若要在真实玩法路径上复测（而不只是诊断入口），用输入 ability 按住回溯键 40 帧：

```csharp
LambdaLabs.UnityAgentInput.InputAbility.PressKey(UnityEngine.InputSystem.Key.LeftShift);
// 期间采样 body.position / body.linearVelocity / manager.CurrentTimelineFrameId
LambdaLabs.UnityAgentInput.InputAbility.ReleaseKey(UnityEngine.InputSystem.Key.LeftShift);
LambdaLabs.UnityAgentInput.InputAbility.ClearAllInput();
```

本次未修复前的读数：帧号从 2068 退到 2060（世界确实在回溯），玩家位置从 `(-8.00, -0.22)` 只抖到 `(-8.00, -0.23)`——因为 `UpdateRewindImmunitySupportRider()` 每帧把表面位置兜住，所以必须结合附录 A 的探针才能看到状态仍被写回。
