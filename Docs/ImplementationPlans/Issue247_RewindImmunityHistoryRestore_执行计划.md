# Issue #247 修复执行计划：离开免疫表面后回溯无法重新获得免疫

- GitHub Issue：[#247 【回溯免疫】离开 RewindImmunitySupportSurface 后回溯会回到踩上平台之前的位置](https://github.com/yaowen2014/BraidReplica/issues/247)
- 实机复现数据：[#247 实机复现评论](https://github.com/yaowen2014/BraidReplica/issues/247#issuecomment-5836701363)
- 状态：**待讨论（未实施）**——本文只作方案与步骤记录，待用户确认后再执行
- 前置修复：[Issue #215](https://github.com/yaowen2014/BraidReplica/issues/215)（同一子系统的上一次修复）
- 复现场景：`Assets/KnowledgeChecks/Checks/KC044_RewindImmunitySupportSurface/Scenes/KC044_RewindImmunitySupportSurface.unity`

## 一、问题与已验证根因

### 1.1 现象

玩家曾经站在 `RewindImmunitySupportSurface` 顶部获得回溯免疫，离开表面后再按住回溯：玩家会被一路写回，回到踩上平台之前的位置（实测从 `x=9.903` 回到出生位置 `x=-8`），而不是在回溯经过"当时站在平台上"的时间线时重新获得免疫。

### 1.2 探针读数（每物理步采样，单次运行 1639 步）

| 阶段 | 操作 | 步数 | x 变化 | 时间线帧 | `immune=true` 步数 |
| --- | --- | --- | --- | --- | --- |
| A | 出生位置停留 5s | 250 | -8 → -8 | 354→603 | 250 |
| B | 按住 `D` 向右走 | 150 | -8 → 1.876 | 604→753 | 58 |
| C | 站在保护移动平台上回溯 3s | 150 | 1.944 → 2.004 | 754→606 | 150 |
| C_after | 仍在平台上 | 50 | 2.004 → 1.947 | 606→804 | 50 |
| D | 按住 `D` 离开平台 | 117 | 1.947 → 9.579 | 805→921 | 117 |
| D_settle | 停在平台外（x≈9.9） | 50 | → 9.903 | 922→971 | 0 |
| E | 再次回溯 | 822 | **9.903 → -8** | 972→2 | **0** |
| E_after | 恢复正常时间 | 50 | -8 → -8 | 1→1021 | 38 |

E 阶段另有 **163 步的还原位置几何上正处于保护移动平台顶面**（`y=-0.403`、脚底与平台顶面齐平、`grounded=true`、x 落在平台碰撞体范围内），但 `immune` 全程为 false：

```
tf=797 x=1.947 y=-0.403 immune=False geomOnPlatform=True grounded=True speed=-1
tf=780 x=1.947 y=-0.403 immune=False geomOnPlatform=True grounded=True speed=-1
tf=760 x=1.947 y=-0.403 immune=False geomOnPlatform=True grounded=True speed=-1
tf=606 x=-7.993 y=-0.221 immune=False geomOnPlatform=False grounded=True speed=-1
tf=603 x=-8 y=-0.221 immune=False geomOnPlatform=False grounded=True speed=-1
```

对照组：回溯结束、恢复正常时间后，站在左侧受保护障碍物上的玩家 `immune=true` 达到 38/50 步——判定功能本身没有失效。

### 1.3 根因（已实机验证）

1. 条件免疫是**实时条件**而不是按帧记录的状态：`TimeRewindManager.ShouldIgnoreDuringTimeControl()`（`TimeRewindManager.cs:1603`）在恢复玩家通道时读取 `player.IsStandingOnRewindImmunitySupportSurface`。
2. 该标志只在 `PlayerController.FixedUpdate()` 末尾 `:425` 由 `RefreshRewindImmunitySupportSurface()`（`:1292`）刷新；而同一个 `FixedUpdate()` 在 `:264-:270` 就提前返回（`manager.IsRewindingFor(this)` → `return`）。**玩家正在被回溯期间，刷新点一次都不会执行**，标志恒等于"开始回溯那一刻"的值。
3. 采集侧不记录免疫信息：`TryCaptureEntityChannels()` 只跳过 `ShouldAlwaysIgnore`（`IgnoreTimeRewind`）的实体，条件免疫照常采集，历史帧里没有"该帧是否免疫"的字段。
4. 于是恢复侧逐帧把玩家通道写回历史值，直到回溯窗口最早帧，中途没有任何一步会因为"该帧玩家当时站在免疫表面上"而跳过设置。

### 1.4 与 #215 的关系

#215 确立了"**常驻免疫（`IgnoreTimeRewind`）不进历史；条件免疫（站在免疫表面上）照常进历史，但恢复时跳过**"的约定，实测至今仍然正确（C 阶段站在平台上回溯 3s，免疫 150/150 步、玩家 x 基本不变）。本 Issue 是该约定的补集：条件免疫的判定必须在**回溯推进过程中持续生效**，而当前实现只在开始回溯那一刻取了一次值。

## 二、目标与期望语义

修复后，KC044 的新增用例应满足：

1. 玩家曾站在免疫表面上（历史帧里 `免疫 = true`）→ 离开表面 → 触发回溯；
2. 回溯往回到达这些历史免疫帧时，玩家**重新获得免疫**：不再被写回，停在当时的位置（在本例是保护移动平台顶面），而不是继续被写回到出生位置；
3. 重新获得免疫后继续按住回溯：玩家保持在原地，世界（含平台自身）继续按历史回退；
4. 本次回溯**没有**经过任何历史免疫帧时，行为与现状一致（玩家正常被回溯）；
5. #215 的既有行为、KC044 现有 5 条用例全部回归通过。

## 三、方案设计

### 方案 A（推荐，最小改动）：回溯期间持续刷新条件免疫判定

> 实施补充（2026-09-26）：实际落地时发现方案 A 需要三部分才成立，其中的实测依据见 §10.1。
> 1. 回溯期间允许**重新搜索**支撑表面（原实现只校验缓存表面，无法重新获得免疫）；
> 2. 增加一条**不依赖物理查询**的包围盒兜底：被回溯的支撑平台在时间控制期间
>    `Rigidbody2D.simulated = false`，物理查询看不到它的碰撞体；
> 3. 回溯期间**只获得、不解除**免疫：回溯会把支撑平台按其自身历史抽走，这不等同于玩家离开表面。

把"条件免疫"的判定从"进入回溯时取一次"改成"回溯推进时持续刷新"：

1. `PlayerController`：让 `RefreshRewindImmunitySupportSurface()` 在回溯期间也会执行——例如把刷新调用移到 `FixedUpdate()` 的 `:264`/`:270` 两处提前返回之前，或在 `:270` 的返回分支里先刷新再返回；
2. `TimeRewindManager`：在恢复完一帧、写入 `body.position` 之后调用 `Physics2D.SyncTransforms()`，再让玩家刷新一次免疫判定（`ProcessRewindToImmuneCollisions()` 已有同样处理，说明"恢复后同步物理"是本项目既有做法）；
3. 判定结果随后被 `RestoreGlobalFrameworkChannels()`（`:976`，跳过点 `:998`）用于下一帧的恢复决策。

优点：改动集中、复用既有判定与既有过滤；不需要新的回溯负载字段；与 #215 的约定完全一致。

需要注意的时序细节：

- 判定发生在恢复之后，因此存在"**一帧延迟**"：重新获得免疫后，下一帧才开始跳过恢复。探针显示玩家在平台上连续停留 40+ 步（`tf 797→756`），一帧延迟不会破坏期望结果，但要在实现时用数据确认。
- `TryFindRewindImmunitySupportSurfaceBelow()`（`:1456`）依赖射线与碰撞体位置，恢复直接写 `body.position`，必须 `Physics2D.SyncTransforms()` 之后判定，否则读到的仍是上一帧的位置。
- 回溯存在"跨段跳变"（本次数据里从 `tf=756` 直接到 `tf=606`）。若希望在跳变发生时也停在平台上，需要确认"跳变前最后一次判定为免疫"是否足以阻止写回（实现后必须用探针复测这一段）。

### 方案 B（严格语义）：把条件免疫状态按帧写进回溯负载

让"当时是否免疫"成为历史数据本身：为玩家增加一个免疫状态通道（`[RewindState("game.player-rewind-immunity/v1")] + [RewindField]` 走既有代码生成器，或新增一个 `MonoBehaviour, IRewindEntityStateChannel` 组件），恢复时用**该帧记录的**免疫值决定是否跳过玩家通道。

优点：语义最严格——与"历史帧当时是否免疫"完全一致，不依赖实时几何/射线，也不受平台自身回溯、还原帧与物体位置对齐的影响；采集侧本来就在记录玩家状态，天然有位置可放。

代价：新增通道意味着回溯负载格式变化（`ChannelId`/`Version` 需要与既有约定一致），要覆盖玩家预制体与 `RewindFrameworkChannelBootstrap` 的挂载路径，测试面更大。

### 方案 C（不采用）：纳入 `IRewindToImmuneCollisionSource` 机制

该机制（`TimeRewindManager.cs:1108`）解决的是"回溯中的实体（`CannonProjectile`、`DeadlySurface`）撞上 `IgnoreTimeRewind` 目标"的 target-side 效果，且要求目标带 `IgnoreTimeRewind`；KC044 的保护平台只有 `RewindImmunitySupportSurface`、没有 `IgnoreTimeRewind`，且本问题不是"撞上目标"而是"玩家自身是否应被写回"。不采用。

### 方案对比

| 维度 | 方案 A | 方案 B |
| --- | --- | --- |
| 语义严格度 | 依赖实时几何判定，回溯期间持续修正 | 与历史帧记录完全一致 |
| 改动面 | `PlayerController` 调用位置 + 管理器一次同步调用 | 新增通道 + 负载格式 + 挂载路径 |
| 平台自身回溯的对齐风险 | 存在（还原帧与平台帧需重合才判定成功） | 不存在 |
| 测试成本 | 低（复用现有 EditMode + KC044） | 中（新增通道测试 + 版本兼容） |
| 建议 | **先实施并验证** | 若 A 在跨段/平台移动场景下不稳定，再升级到 B |

## 四、方案 A 实施步骤（确认后执行）

### 阶段 A：测试先行

1. `Assets/Common/Tests/Editor/Rewind/RewindImmunityChannelRestoreTests.cs` 增加用例：先采集"玩家在免疫表面上"的帧，再让免疫标志变为 false（模拟离开表面），恢复到该免疫帧时断言玩家通道**不被写回**（当前位置保持）；并断言未经过免疫帧时仍正常写回。
2. 明确该用例只覆盖"恢复决策"，不依赖真实场景，先确认它在当前代码上失败。

### 阶段 B：实现

1. `PlayerController.FixedUpdate()`：调整 `RefreshRewindImmunitySupportSurface()` 的调用位置，使"正在被回溯"时也能刷新（`isStandingOnRewindImmunitySupportSurface` 的语义不变）。
2. `TimeRewindManager`：在恢复路径写入 `body.position` 之后、判定下一帧之前补 `Physics2D.SyncTransforms()`（若 `PlayerController` 侧刷新即已足够，可只保留一处，避免重复开销）。
3. 保持"常驻免疫不进历史、条件免疫进历史"的 #215 约定不变，不修改采集侧。

### 阶段 C：探针复跑（必须给出前后对照）

用本文附录 A 的探针在 KC044 复跑同一流程，期望：

- E 阶段在跨过 `tf≈797..756`（玩家当时站在平台顶面）之后 `immune=true`，玩家 x 停在平台附近（约 `x≈1.95`），
- 不再出现"一路写回 `x=-8`"，
- C 阶段（站台上回溯）与 E_after 读数与本次基线一致。

### 阶段 D：KC044 场景用例

1. 回归现有 5 条用例（README 第 1–5 条）。
2. 新增第 6 条用例并写入 README：**离开免疫表面后回溯，应在跨过历史免疫帧时重新获得免疫并停在该位置；继续按住回溯时世界继续回退、玩家不再被回退。**

### 阶段 E：回归与真实关卡

1. EditMode 全量测试与基线比较（不新增失败项）。
2. 正式关卡 `Assets/Scenes/Main/World3/Levels/World3-Tingling.unity` 实机抽查同一流程（该关卡含 `RewindImmunitySupportSurface`）。
3. 收尾自查：退出 Play Mode、`Time.timeScale == 1`、`AudioListener.pause == false`、活动场景恢复为维护者原本打开的场景、无临时脚本/临时存档残留。

### 阶段 F：文档与提交

1. 本计划文档补充"实施记录 / 验证数据"章节，KC044 README 增加第 6 条用例。
2. 提交信息（示例）：`fix(rewind): 回溯经过历史免疫帧时玩家重新获得免疫 (#247)`，正文写根因、取舍、验证结论，长文引用本计划与 Issue。

## 五、受影响文件（方案 A）

| 文件 | 改动 |
| --- | --- |
| `Assets/Common/Scripts/Characters/PlayerController.cs` | 免疫判定刷新时机（`:264-:270`、`:425`） |
| `Assets/Common/Scripts/Rewind/TimeRewindManager.cs` | 恢复路径刷新/同步（`:595`、`:976-:1015`） |
| `Assets/Common/Tests/Editor/Rewind/RewindImmunityChannelRestoreTests.cs` | 新增 EditMode 用例 |
| `Assets/KnowledgeChecks/Checks/KC044_RewindImmunitySupportSurface/README.md` | 新增第 6 条用例 |
| `Docs/ImplementationPlans/Issue247_RewindImmunityHistoryRestore_执行计划.md` | 实施记录与验证数据 |

## 六、验证方案

| 层级 | 手段 | 通过标准 |
| --- | --- | --- |
| 单元/EditMode | 新增"跨过历史免疫帧"用例 + 现有 2 个用例 | 修复前失败、修复后通过；全量基线不回归 |
| 场景（KC044） | 现有 5 条 + 新增第 6 条 | 全部通过 |
| 数据 | 附录 A 探针复跑 | E 阶段跨过历史免疫帧后 `immune=true`、玩家不再回到出生位置；C 阶段与 E_after 与本次基线一致 |
| 真实关卡 | `World3-Tingling` 实机走一遍 | 与 KC044 结论一致 |

## 七、风险与回滚

1. **一帧延迟/时序**：判定放在恢复之后，个别极短免疫窗口（只有 1–2 帧）可能来不及生效。需要在探针里确认，必要时把判定提前到恢复前（用上一帧位置）或升级到方案 B。
2. **跨段跳变**：回溯在时间线分段边界会跳帧，若跳变跨过整个免疫窗口，玩家可能仍被写到更早位置。实现后必须专门复测这一段，必要时在跳变前做一次免疫判定。
3. **性能**：回溯期间每帧多做一次表面判定（射线/重叠查询）。需要确认对回溯帧率无可见影响（判定的查询次数与 `RefreshRewindImmunitySupportSurface()` 现有实现一致，不新增查询类型）。
4. **不与 Movement Authority Rule 冲突**：本改动不新增位置写入方，只改变"是否跳过恢复"的判定时机；`UpdateRewindImmunitySupportRider()` 的既有所有权不变。
5. **回滚**：改动集中在调用时机与一次物理同步，`git revert` 即可回到当前行为。

## 八、非目标

1. 不改变"常驻免疫不进历史"（`IgnoreTimeRewind`）与"条件免疫进历史"的既有约定。
2. 不修改 `RewindImmunitySupportSurface` 的表面判定几何、粒子表现，也不改 `SolidMovingPlatform` 的运动参数。
3. 不处理 KC044 目录外的其它免疫地形设计问题（除非回归中暴露）。

## 九、待讨论的决策点

1. **方案选择**：先做方案 A（最小改动、用探针与 KC044 验证）并仅在不满足时升级方案 B？还是直接做方案 B 以严格对齐"历史免疫帧"语义？
2. **重获免疫后的停止语义**：期望是"玩家停在平台上、世界继续回溯"，还是"回溯被截断、连世界也停下"？（前者与 KC044 用例 3 的既有语义一致。）
3. **跨段跳变时的期望**：回溯碰到分段边界且该段起点早于免疫窗口时，玩家应停在免疫窗口内（不得被跨段带走）——确认这一条写进验收标准。
4. **历史分支**：重获免疫后玩家松开回溯并继续前进时，旧未来帧直接覆盖即可，还是需要额外裁切/清理？（当前实现是覆盖，建议保持不变。）
5. **是否记录历史免疫**：如果产品希望"免疫地形不能通过回溯被跳过"这一约束长期稳定，方案 B 更合适；若只是需要"回溯被免疫地形拦住一次"，方案 A 足够。请确认期望语义归属。
6. **KC044 场景布局**：本次复现依赖把中间平台加宽、平台顶面对齐（当前是工作区未提交改动）。这条布局改动是否随修复一起提交、还是作为独立改动先行落地？

## 附录 A：复现/复测探针（Play 模式）

本次实机复现使用的探针脚本，原样保留，便于修复后复跑对比（跑完已从工作区删除）。要点：

1. `Begin()`：抓 `PlayerController` / `TimeRewindManager` / 玩家 `Rigidbody2D` / 玩家主碰撞体 / `Protected_SolidMovingPlatform` 的非触发碰撞体；
2. 每个物理步 `Capture(phase)`：记录 `TimeRewindManager.CurrentTimelineFrameId`、`body.position`、`linearVelocity`、`player.IsStandingOnRewindImmunitySupportSurface`、`player.IsGrounded`、`CurrentTimeSpeed`，以及"脚底与平台顶面齐平且 x 落在平台范围内"的几何判定；
3. `RunAll()` 把 A→E 全流程放在同一次协程调用里（避免调用之间游戏继续运行）；
4. `Report()` 输出各阶段概览、E 阶段免疫窗口附近的逐帧明细与稀疏采样。

用法（先载入类，再执行入口；`kc044_run.cs` 首行写 `//!timeout=300s`，内容为 `KC044Probe.RunAll()`）：

```bash
./Packages/com.lambda-labs.unity-repl/repl.sh -f .codex_tmp/KC044Probe.cs
./Packages/com.lambda-labs.unity-repl/repl.sh --timeout 300 -f .codex_tmp/kc044_run.cs
```

```csharp
using System.Collections;
using System.Collections.Generic;
using System.Text;
using LambdaLabs.UnityAgentInput;
using UnityEngine;
using UnityEngine.InputSystem;

public static class KC044Probe
{
    public sealed class Sample
    {
        public int Step;
        public string Phase;
        public long TimelineFrame;
        public float X;
        public float Y;
        public float Vx;
        public bool Immune;
        public bool Grounded;
        public int Speed;
        public bool GeomOnPlatform;
    }

    private static readonly List<Sample> Samples = new List<Sample>();
    private static PlayerController Player;
    private static TimeRewindManager Manager;
    private static Rigidbody2D Body;
    private static Collider2D PlayerCollider;
    private static Collider2D PlatformCollider;

    private static int StepsFor(float seconds)
    {
        return Mathf.Max(1, Mathf.RoundToInt(seconds / UnityEngine.Time.fixedDeltaTime));
    }

    private static void EnsureRefs()
    {
        if (Player == null) Player = UnityEngine.Object.FindFirstObjectByType<PlayerController>(FindObjectsInactive.Exclude);
        if (Manager == null) Manager = TimeRewindManager.Instance;
        if (Body == null && Player != null) Body = Player.GetComponent<Rigidbody2D>();
        if (PlayerCollider == null && Player != null)
        {
            var colliders = Player.GetComponentsInChildren<Collider2D>(true);
            for (var i = 0; i < colliders.Length; i++)
            {
                if (!colliders[i].isTrigger) { PlayerCollider = colliders[i]; break; }
            }
        }
    }

    private static void Capture(string phase)
    {
        var sample = new Sample();
        sample.Step = Samples.Count;
        sample.Phase = phase;
        sample.TimelineFrame = Manager != null ? Manager.CurrentTimelineFrameId : -1;
        var position = Body != null ? Body.position : Vector2.zero;
        sample.X = position.x;
        sample.Y = position.y;
        sample.Vx = Body != null ? Body.linearVelocity.x : 0f;
        sample.Immune = Player != null && Player.IsStandingOnRewindImmunitySupportSurface;
        sample.Grounded = Player != null && Player.IsGrounded;
        sample.Speed = Manager != null ? Manager.CurrentTimeSpeed : 0;
        if (PlatformCollider != null)
        {
            var bounds = PlatformCollider.bounds;
            var centerX = PlayerCollider != null ? PlayerCollider.bounds.center.x : position.x;
            var feetY = PlayerCollider != null ? PlayerCollider.bounds.min.y : position.y;
            sample.GeomOnPlatform =
                centerX >= bounds.min.x && centerX <= bounds.max.x &&
                feetY >= bounds.max.y - 0.12f && feetY <= bounds.max.y + 0.12f;
        }

        Samples.Add(sample);
    }

    private static string Row(Sample sample)
    {
        var sb = new StringBuilder();
        sb.Append("tf=").Append(sample.TimelineFrame)
          .Append(" x=").Append(sample.X.ToString("0.###"))
          .Append(" y=").Append(sample.Y.ToString("0.###"))
          .Append(" vx=").Append(sample.Vx.ToString("0.##"))
          .Append(" immune=").Append(sample.Immune)
          .Append(" geomOnPlatform=").Append(sample.GeomOnPlatform)
          .Append(" grounded=").Append(sample.Grounded)
          .Append(" speed=").Append(sample.Speed);
        return sb.ToString();
    }

    public static IEnumerator RunAll()
    {
        Samples.Clear();
        Player = null; Manager = null; Body = null; PlayerCollider = null; PlatformCollider = null;
        InputAbility.ClearAllInput();
        EnsureRefs();
        var platformObject = GameObject.Find("Protected_SolidMovingPlatform");
        if (platformObject != null)
        {
            var colliders = platformObject.GetComponentsInChildren<Collider2D>(true);
            for (var i = 0; i < colliders.Length; i++)
            {
                if (!colliders[i].isTrigger) { PlatformCollider = colliders[i]; break; }
            }
        }

        if (Player == null || Manager == null || Body == null) { yield return "ABORT: missing refs"; yield break; }

        var stepsPerSecond = StepsFor(1f);
        var notes = new StringBuilder();
        notes.Append("RunAll start: startX=").Append(Body.position.x.ToString("0.###"))
             .Append(" startY=").Append(Body.position.y.ToString("0.###"))
             .Append(" immune=").Append(Player.IsStandingOnRewindImmunitySupportSurface);

        // A: 出生位置停留 5s
        for (var i = 0; i < 5 * stepsPerSecond; i++) { Capture("A_idle"); yield return new WaitForFixedUpdate(); }

        // B: 向右走到受保护的移动平台上
        InputAbility.PressKey(Key.D);
        var reached = false;
        for (var i = 0; i < 20 * stepsPerSecond; i++)
        {
            Capture("B_walkRight");
            yield return new WaitForFixedUpdate();
            if (Player.IsStandingOnRewindImmunitySupportSurface && Samples[Samples.Count - 1].GeomOnPlatform) { reached = true; break; }
        }

        InputAbility.ClearAllInput();
        notes.Append("\nB reachedProtectedMovingPlatform=").Append(reached)
             .Append(" x=").Append(Body.position.x.ToString("0.###"));

        // C: 立刻按住回溯 3s（免疫期间玩家不应被回退）
        var cStartX = Body.position.x;
        var cStartTimeline = Manager.CurrentTimelineFrameId;
        InputAbility.PressKey(Key.LeftShift);
        for (var i = 0; i < 3 * stepsPerSecond; i++) { Capture("C_rewindWhileImmune"); yield return new WaitForFixedUpdate(); }
        InputAbility.ClearAllInput();
        notes.Append("\nC rewind-while-immune: x ").Append(cStartX.ToString("0.###")).Append(" -> ").Append(Body.position.x.ToString("0.###"))
             .Append(" tf ").Append(cStartTimeline).Append(" -> ").Append(Manager.CurrentTimelineFrameId)
             .Append(" immune=").Append(Player.IsStandingOnRewindImmunitySupportSurface);

        for (var i = 0; i < stepsPerSecond; i++) { Capture("C_after"); yield return new WaitForFixedUpdate(); }

        // D: 向右离开移动平台（走不掉时再尝试向左）
        var dStartX = Body.position.x;
        InputAbility.PressKey(Key.D);
        var leftPlatform = false;
        for (var i = 0; i < 5 * stepsPerSecond; i++)
        {
            Capture("D_leave");
            yield return new WaitForFixedUpdate();
            if (!Player.IsStandingOnRewindImmunitySupportSurface) { leftPlatform = true; break; }
        }

        if (!leftPlatform)
        {
            InputAbility.ClearAllInput();
            InputAbility.PressKey(Key.A);
            for (var i = 0; i < 5 * stepsPerSecond; i++)
            {
                Capture("D_leaveLeft");
                yield return new WaitForFixedUpdate();
                if (!Player.IsStandingOnRewindImmunitySupportSurface) { leftPlatform = true; break; }
            }
        }

        InputAbility.ClearAllInput();
        for (var i = 0; i < stepsPerSecond; i++) { Capture("D_settle"); yield return new WaitForFixedUpdate(); }
        notes.Append("\nD leftPlatform=").Append(leftPlatform)
             .Append(" x ").Append(dStartX.ToString("0.###")).Append(" -> ").Append(Body.position.x.ToString("0.###"))
             .Append(" y=").Append(Body.position.y.ToString("0.###"))
             .Append(" immune=").Append(Player.IsStandingOnRewindImmunitySupportSurface)
             .Append(" dead=").Append(Player.IsDead);

        // E: 离开平台后再次回溯
        var eStartX = Body.position.x;
        var eStartTimeline = Manager.CurrentTimelineFrameId;
        InputAbility.PressKey(Key.LeftShift);
        var eSteps = 0;
        for (var i = 0; i < 25 * stepsPerSecond; i++)
        {
            Capture("E_rewindOffPlatform");
            yield return new WaitForFixedUpdate();
            eSteps = i;
            if (Manager.CurrentTimelineFrameId <= 1) break;
        }

        InputAbility.ClearAllInput();
        for (var i = 0; i < stepsPerSecond; i++) { Capture("E_after"); yield return new WaitForFixedUpdate(); }
        notes.Append("\nE rewind-after-leave: steps=").Append(eSteps)
             .Append(" x ").Append(eStartX.ToString("0.###")).Append(" -> ").Append(Body.position.x.ToString("0.###"))
             .Append(" tf ").Append(eStartTimeline).Append(" -> ").Append(Manager.CurrentTimelineFrameId);
        notes.Append("\n").Append(Report());
        yield return notes.ToString();
    }

    public static string Report()
    {
        var report = new StringBuilder();
        report.Append("totalSamples=").Append(Samples.Count);

        // 当前时间线内"玩家站在保护移动平台上"的最后一段连续帧（排除回溯期间本身）
        var lastImmuneIndex = -1;
        for (var i = Samples.Count - 1; i >= 0; i--)
        {
            if (Samples[i].Immune && Samples[i].GeomOnPlatform && Samples[i].Phase != "C_rewindWhileImmune") { lastImmuneIndex = i; break; }
        }

        long windowMin = -1;
        long windowMax = -1;
        if (lastImmuneIndex >= 0)
        {
            windowMin = Samples[lastImmuneIndex].TimelineFrame;
            windowMax = windowMin;
            for (var i = lastImmuneIndex - 1; i >= 0; i--)
            {
                if (!Samples[i].Immune || !Samples[i].GeomOnPlatform || Samples[i].Phase == "C_rewindWhileImmune") break;
                windowMin = Samples[i].TimelineFrame;
            }
        }

        report.Append("\n免疫窗口(当前时间线内玩家站在受保护移动平台上): tf=[").Append(windowMin).Append("..").Append(windowMax).Append("]");

        var phases = new List<string>();
        for (var i = 0; i < Samples.Count; i++) { if (!phases.Contains(Samples[i].Phase)) phases.Add(Samples[i].Phase); }
        report.Append("\n阶段概览:");
        for (var p = 0; p < phases.Count; p++)
        {
            Sample first = null;
            Sample last = null;
            var count = 0;
            var immuneCount = 0;
            for (var i = 0; i < Samples.Count; i++)
            {
                if (Samples[i].Phase != phases[p]) continue;
                if (first == null) first = Samples[i];
                last = Samples[i];
                count++;
                if (Samples[i].Immune) immuneCount++;
            }

            report.Append("\n  ").Append(phases[p]).Append(" steps=").Append(count)
                  .Append(" x=").Append(first.X.ToString("0.###")).Append("->").Append(last.X.ToString("0.###"))
                  .Append(" tf=").Append(first.TimelineFrame).Append("->").Append(last.TimelineFrame)
                  .Append(" immuneSteps=").Append(immuneCount);
        }

        var eCount = 0;
        var eImmune = 0;
        var eGeomOnly = 0;
        Sample eFirst = null;
        Sample eLast = null;
        for (var i = 0; i < Samples.Count; i++)
        {
            var sample = Samples[i];
            if (sample.Phase != "E_rewindOffPlatform") continue;
            eCount++;
            if (eFirst == null) eFirst = sample;
            eLast = sample;
            if (sample.Immune) eImmune++;
            if (sample.GeomOnPlatform && !sample.Immune) eGeomOnly++;
        }

        if (eFirst != null)
        {
            report.Append("\n\nE 阶段: steps=").Append(eCount)
                  .Append(" x=").Append(eFirst.X.ToString("0.###")).Append("->").Append(eLast.X.ToString("0.###"))
                  .Append(" tf=").Append(eFirst.TimelineFrame).Append("->").Append(eLast.TimelineFrame)
                  .Append("\n  E 阶段 immune=true 的步数=").Append(eImmune)
                  .Append("；几何位置已在平台上但 immune=false 的步数=").Append(eGeomOnly);
        }

        report.Append("\n\nE 阶段回溯经过免疫窗口 [").Append(windowMin).Append("..").Append(windowMax).Append("] 附近逐物理步:");
        for (var i = 0; i < Samples.Count; i++)
        {
            var sample = Samples[i];
            if (sample.Phase != "E_rewindOffPlatform") continue;
            if (sample.TimelineFrame < windowMin - 3 || sample.TimelineFrame > windowMax + 3) continue;
            report.Append("\n  ").Append(Row(sample));
        }

        report.Append("\n\nE 阶段稀疏采样(每 25 步):");
        var index = 0;
        for (var i = 0; i < Samples.Count; i++)
        {
            var sample = Samples[i];
            if (sample.Phase != "E_rewindOffPlatform") continue;
            if (index % 25 == 0) report.Append("\n  ").Append(Row(sample));
            index++;
        }

        return report.ToString();
    }
}
```

## 附录 B：REPL 操作注记（踩坑记录）

1. **`ReleaseKey` 对修饰键无效**：实测 `InputAbility.ReleaseKey(Key.LeftShift)` 之后 `TimeRewindManager.IsRewinding` 仍为 true，回溯不会停止；必须用 `InputAbility.ClearAllInput()` 结束回溯（`ReleaseKey(Key.D)` 正常）。第一次复现就是因为这个坑，导致后续阶段全程处于回溯状态而数据不可用。
2. **不要把流程拆成多次 REPL 调用**：调用之间游戏仍在实时运行（移动平台会把玩家带走），必须把整段流程放在同一次协程调用里。
3. **长流程要放宽超时**：整段流程约 25–30 s；把 `//!timeout=300s` 放在被求值的脚本文件首行、并用 `--timeout 300` 调用，避免被默认 60 s 服务端超时中断（被中断时按键状态会残留，需要先 `ClearAllInput()`）。
4. **帧号不是物理步**：`CurrentTimelineFrameId` 的增速与渲染帧率相关，不能按物理步 1:1 解读；统计免疫步数时以采样步为准。

## 十、实施记录（2026-09-26，方案 A 已落地）

### 10.1 实际改动

| 文件 | 改动 |
| --- | --- |
| `Assets/Common/Scripts/Characters/PlayerController.cs` | 回溯期的免疫判定：保留缓存校验（改为不清空的谓词 `IsCachedRewindImmunitySupportSurfaceStillValid`）→ 物理搜索 → **包围盒兜底搜索** `TryFindRewindImmunitySupportSurfaceBelowIgnoringPhysics`；回溯期间不再解除免疫；骑乘逻辑补 `rewindImmunitySupportCollider` 空引用保护 |
| `Assets/Common/Scripts/Rewind/TimeRewindManager.cs` | `RestoreGlobalFrameworkChannels()` 末尾新增 `RefreshPlayerConditionalRewindImmunity()`：回溯时每次还原帧之后 `Physics2D.SyncTransforms()` 并让玩家重新判定条件免疫 |
| `Assets/Common/Scripts/Environment/RewindImmunitySupportSurface.cs` | 新增启用实例表 `ActiveSurfaces`（OnEnable/OnDisable 维护）与不发起物理查询的顶面判定 `TryGetTopSupportColliderBelow(...)` |
| `Assets/Common/Tests/Editor/Rewind/RewindImmunityChannelRestoreTests.cs` | 新增 2 个用例（跨历史免疫帧重新获得免疫；包围盒兜底判定命中/不命中） |
| `Assets/KnowledgeChecks/Checks/KC044_RewindImmunitySupportSurface/README.md` | 新增用例 6 |

### 10.2 实测依据（为什么需要包围盒兜底）

在 KC044 的 Play 模式里按住回溯、平台进入时间控制后实测：

```
NORMAL TIME : immune=True  playerSimulated=True  platformBody=True
DURING REWIND: isRewinding=True playerSimulated=False platformSimulated=False
  playerCollider.Cast(down) hits=1 [Protected_SolidObstacle]   ← 静态障碍物（无 Rigidbody2D）仍可查到
  OverlapBox(platform top)  count=0                            ← 移动平台碰撞体已不在物理世界
  static obstacle: body=<none> colliders=1
```

即：静态受保护表面在回溯期间仍能被物理查询命中（这也是修复前玩家只在回到出生点附近才重新免疫的原因），而被回溯的移动平台不能。

### 10.3 验证结果

1. **新增用例先红后绿**：`ImmunityIsRegainedWhenRewindCrossesHistoricalImmuneFrames` 在改动前失败于
   `回溯跨过历史免疫帧后必须重新获得免疫（#247）`，改动后通过；`BoundsFallbackFindsSupportSurfaceWithoutPhysicsQueries` 覆盖兜底判定的命中与不命中。
2. **EditMode 全量回归**：改动前基线 249 例 / 241 通过 / 8 既有失败；改动后 251 例 / 243 通过 / **同样这 8 个既有失败**（`GroundConnectivity2D…`、`RewindEntityLifecycleIntegrationTests.MissingEntity…`、`SceneFlowCatalogValidatorWorldExitTests.*`×5、`TyndallLightShaftBatchTests…`），无新增失败。
3. **KC044 端到端（同一探针、同一流程）**：

   | 阶段 | 修复前 | 修复后 |
   | --- | --- | --- |
   | E 阶段免疫步数 | 0 / 822 | **680 / 730** |
   | E 阶段结束位置 | x = **-8**（出生点） | x ≈ **9.51**（保护移动平台上） |
   | 玩家是否被一路写回出生点 | 是 | 否 |

   修复后玩家在回溯开始后很快重新获得免疫并在整段回溯中保持不动（世界继续回退），回溯结束后恢复正常时间再按当时的真实落地情况重新判定。

### 10.4 需要确认的语义

1. **回溯期间免疫只获得、不解除**：这是让"重获免疫后不再被写回"成立的关键。实测（2026-09-26，KC044 Play 模式，逐物理步采样）表明影响面比最初估计的小：
   - **方向键**：骑乘逻辑会把 `Rigidbody2D.linearVelocity.x` 设为输入速度（实测 `vx=3.4`），但时间控制期间玩家 `Rigidbody2D.simulated = false`，速度不会被积分，位置不变（实测 `x 2.132 → 2.132`）。因此"回溯期间用方向键走下平台"这一场景并不成立，免疫不会被方向键输入带走。
   - **跳跃（`Space`）**：骑乘逻辑的跳跃分支会**显式**解除免疫（实测 `immune True→False`、`vy=6.1`），但 `simulated = false` 时同样不产生位移，要等回溯结束、物理恢复后才真正生效（实测回溯结束后 `immune=True`、`simulated=True`）。
   - 因此实际会解除免疫的路径是：正常时间里玩家离开表面（KC044 用例 5）与回溯期间的跳跃分支。若希望跳跃分支在回溯期间也不解除免疫，需要单独确认。
2. 平台被回溯抽走后玩家停在原地，回溯结束时可能悬空，随后按正常重力下落——这是"免疫期间玩家状态不被回溯"的直接推论，符合 KC044 用例 3/5 的既有语义。

### 10.5 复现前的场景布局前提

KC044 的中间平台曾存在无法直接跨过的缺口（复现时靠维护者加宽/对齐后补上）。该布局改动属于维护者的未提交改动，与本修复分开处理。
