# Issue #245：AmbushRabbit 攻击/死亡/正常跳/小跳音效接入——执行计划

## 目标

让伏击兔的四个动作各播放对应的动作音效；同一动作有多个片段时，每次触发在**非空片段**之间等概率随机挑一个：

| 动作 | 片段 | 数量 |
| --- | --- | --- |
| 攻击 | `mimic_attack1..4.wav` | 4 |
| 死亡 | `mimic_dying1..6.wav` | 6 |
| 攻击大跳 | `mimic_leap1..2.wav` | 2 |
| 小跳 | `mimic_small_hop.wav` | 1 |

> **后续变更（#252，2026-09-26）**：`mimic_leap*` 原本接在"地面普通跳"上，现已改到"攻击大跳"（`LaunchAttackJump()`）触发，地面普通跳不再出声；字段 `jumpClips` 同时改名为 `attackJumpClips`。下面"触发点/字段"两张表已按新语义更新，本文档末尾的历史执行记录保持当时的实测原样。

片段目录：`Assets/Audios/Characters/AmbushRabbit/`（共 13 个 wav，已加入工作区）。

## 现状与关键约束

1. `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs` 目前**没有任何音频代码**；基类 `CommonEnemyBehaviour` 只有 `IsDead` / `MatchesInteractionCollider` / `Die` 三个抽象成员，不提供音频能力，因此 AudioSource 与片段数组都要加在 `AmbushRabbitEnemy` 自己身上（与 `EnemyPatrol` 一致）。
2. `Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab` 目前**没有 AudioSource**；对照 `Assets/Common/Prefabs/Characters/PatrolEnemy.prefab`：带 AudioSource（`PlayOnAwake = 0`、`Loop = 0`、`MinDistance 10` / `MaxDistance 25` / `rolloffMode 2`），并已给 `deathClips` / `landingClips` 配好片段。
3. 既有约定（本次沿用）：`EnemyPatrol.PlayRandomDeathClip()`（`EnemyPatrol.cs:1003`，调用点 `:487`）＝ 统计非空片段 → `Random.Range(0, availableClipCount)` 等概率 → `PcmSfx.Play(clip, transform.position, audioSource)`；AudioSource 在 `EnsureReferences()` 里取或补，并设 `playOnAwake = false` / `loop = false` + `SpatialSfxAudio.Apply(audioSource)`（`EnemyPatrol.cs:1136-1150`）。仓库没有任何 `AnimationEvent` 驱动的音效，全部是代码驱动。
4. **KC038 的 builder 会从零重建这个 prefab**：`KC038AmbushRabbitEnemyBuilder.BuildOrRebuildPrefab()` 里 `new GameObject("AmbushRabbitEnemy")` → `PrefabUtility.SaveAsPrefabAsset(root, "Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab")`（`:145` 起、`:218`），随后 `NormalizePrefabColliderSetup()` 再定向改一次。也就是说：**只改 prefab 资产，下次运行 KC038 重建就会被抹掉**，所以 builder 必须同步更新。
5. 回溯相关：`FixedUpdate` 已用 `TimeRewindManager.Instance.ShouldAdvanceWorldSimulation(this)` 门禁（`:152-157`），回溯期间状态机不推进；`currentState` 是 `[RewindField]` 快照字段，回溯直接还原、不会重走 `Die()`。尽管如此，播放前仍显式加同一守卫，避免任何时间控制窗口内的补播。

## 实施步骤

### 1. `AmbushRabbitEnemy.cs`

1. 新增序列化字段（放在现有参数区，命名与玩法一致）：

```csharp
[SerializeField] private AudioSource audioSource;
[SerializeField] private AudioClip[] attackClips;
[SerializeField] private AudioClip[] deathClips;
[SerializeField] private AudioClip[] jumpClips;
[SerializeField] private AudioClip[] smallHopClips;
```

2. `EnsureReferences()` 中补 AudioSource 解析与初始化（照 `EnemyPatrol.EnsureReferences()` 写法）：取组件，`playOnAwake = false`、`loop = false`，再 `SpatialSfxAudio.Apply(audioSource)`。

3. 新增私有方法，集中处理「非空片段等概率随机 + 时间控制守卫」：

```csharp
private void PlayRandomClip(AudioClip[] clips)
{
    if (clips == null || clips.Length == 0)
    {
        return;
    }

    var manager = TimeRewindManager.Instance;
    if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
    {
        return;
    }

    var available = 0;
    for (var i = 0; i < clips.Length; i++)
    {
        if (clips[i] != null) available++;
    }

    if (available == 0)
    {
        return;
    }

    var pick = Random.Range(0, available);
    for (var i = 0; i < clips.Length; i++)
    {
        var clip = clips[i];
        if (clip == null) continue;
        if (pick-- == 0)
        {
            PcmSfx.Play(clip, transform.position, audioSource);
            return;
        }
    }
}
```

4. 四个触发点：

| 动作 | 触发点 | 说明 |
| --- | --- | --- |
| 死亡 | `Die()`（`:252`）在 `IsDead` 早退之后 | 死亡瞬间播一次；与 EnemyPatrol 一致 |
| 攻击 | 进入 `State.AttackWindup` 的调用点（`:372`） | 前摇开始播一次；`AttackJump`（`:420`）不再播，避免一击两声 |
| 攻击大跳 | `LaunchAttackJump()`（`:487`，前摇结束进入 `State.AttackJump` 时调用） | 播 `attackJumpClips`（#252 由 `jumpClips` 改名而来） |
| 小跳 | 同上 | 传参为 `State.SmallHorizontalJump`（`:389`）时播 `smallHopClips` |

> 地面普通跳（`State.HorizontalJump`）自 #252 起不再触发任何音效。

放在 `LaunchGroundJump` 内部而不是两个调用点，保证以后新增调用点也自动带上音效，且不会重复播放。

### 2. `Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab`（定向修改，不重建）

用 `PrefabUtility.LoadPrefabContents` / `SaveAsPrefabAsset` / `UnloadPrefabContents` 走编辑器 API：

1. 根对象上补 `AudioSource`（`playOnAwake = false`、`loop = false`、`SpatialSfxAudio.Apply`），仅当缺失时添加。
2. 把 `AmbushRabbitEnemy.audioSource` 指向该组件；按下表写入 4 组片段（只在字段为空时写入，遵守 Builder Preservation：不覆盖已作者化的值）。
3. 不改动其它已作者化字段（Rigidbody2D/Collider/Animator/子对象排序等一律不动）。

| 字段 | 片段（数组顺序） |
| --- | --- |
| `attackClips` | `mimic_attack1..4.wav` |
| `deathClips` | `mimic_dying1..6.wav` |
| `attackJumpClips` | `mimic_leap1..2.wav` |
| `smallHopClips` | `mimic_small_hop.wav` |

### 3. `KC038AmbushRabbitEnemyBuilder.cs`（保证重建不丢配置）

在 `BuildOrRebuildPrefab()` 中，与现有 `SerializedObject` 写法保持一致地补：

1. `root.AddComponent<AudioSource>()` + `playOnAwake = false` / `loop = false` / `SpatialSfxAudio.Apply(...)`。
2. `rabbitSerialized.FindProperty("audioSource").objectReferenceValue = audioSource;`
3. 用 `SerializedProperty.arraySize` + `GetArrayElementAtIndex(i).objectReferenceValue` 写入 4 组片段；片段按**文件名前缀**从 `Assets/Audios/Characters/AmbushRabbit/` 枚举（`mimic_attack` / `mimic_dying` / `mimic_leap` / `mimic_small_hop`，按路径排序），缺失时报错并中止。执行时把「显式列出」改成前缀枚举：以后往目录里补片段，重跑 KC038 重建即可自动带上，不必再手改列表（prefab 侧仍是同规则下的当前 13 个片段）。

本次**不运行** `Tools/KC038/Build Or Rebuild Ambush Rabbit Enemy Validation Scene`：完整重建会重新生成动画资产并重建验证场景，产生与需求无关的改动。builder 与 prefab 的一致性用代码核对 + 静态比对（字段名、数组长度、片段 guid）确认；如需实测重建，单独确认后再做。

### 4. 编译与静态检查

`AssetDatabase.Refresh()` 后确认 `EditorUtility.scriptCompilationFailed == False`；再读回 prefab 校验 4 个数组长度（4/6/2/1）与片段 guid。

## 受影响文件

| 文件 | 变更 |
| --- | --- |
| `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs` | 新增 AudioSource/片段数组字段、音频初始化、`PlayRandomClip`、4 处触发 |
| `Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab` | 新增 AudioSource；写入 4 组片段引用 |
| `Assets/KnowledgeChecks/Checks/KC038_AmbushRabbitEnemy/Editor/KC038AmbushRabbitEnemyBuilder.cs` | 重建时同步产出 AudioSource 与片段数组 |
| `Docs/ImplementationPlans/Issue245_AmbushRabbit_ActionSfx_ExecutionPlan.md` | 本执行计划（与实现同一次提交） |

`Assets/Scenes/**` 无需改动：KC038 场景与关卡都是 `AmbushRabbitEnemy.prefab`（guid `55f0d2958974a7043ba0c3cdf82051db`）的实例，prefab 里的音频配置会自动生效。

## 验证

### A. 静态

1. 编译无错误；prefab 读回：`audioSource` 已连、4 个数组长度 = 4 / 6 / 2 / 1，且每个元素指向 `Assets/Audios/Characters/AmbushRabbit/` 下的片段。
2. builder 代码与 prefab 结果逐字段比对（字段名、数组顺序、片段路径一致）。

### B. Play Mode（KC038 场景）＋一次性探针

在 `PlayRandomClip` 里临时插入一行「片段名 + 触发动作」的日志（探针，验证后删除），驱动真实动作并核对：

1. 攻击：走到兔子附近让它进入 `AttackWindup`，连续触发 ≥8 次，记录到 ≥3 种不同 `mimic_attack*`；每次攻击只有 1 条记录（`AttackJump` 不重复播）。
2. 死亡：踩踏或危险接触击杀，记录到 1 条 `mimic_dying*`；同一尸体不再重复播。
3. 正常跳 / 小跳：分别制造水平距离较大与纵向差较小的情形，确认分别只出 `mimic_leap*` 与 `mimic_small_hop`，且每次跳跃 1 条记录。
4. 回溯：回溯期间不产生任何新记录；回溯结束恢复后不补播、不叠加。
5. `Hidden` / `Activating` / `ActiveIdle` / `AttackRecovery` 期间不产生记录。

### C. 真实关卡抽查

在 `Assets/Scenes/Main/World3/Levels/World3-IReservable.unity`（或 `World3-TightChannel.unity`）Play Mode 中打一次兔子，确认死亡音效正常、随机性存在。

### D. 收尾

删除探针与临时日志；确认退出 Play Mode、`Time.timeScale == 1`、`AudioListener.pause == false`、当前场景仍是执行前打开的场景。

## 风险与回退

| 风险 | 说明 | 处置 |
| --- | --- | --- |
| KC038 重建覆盖配置 | builder 从零重建 prefab | 已把 builder 同步纳入改动；将来重建仍会带上音频配置 |
| 攻击音效过密 | 贴身时攻击由 `attackCooldownRemaining`（默认 0.55s）限流 | 验收时听感确认；若仍偏密，调 cooldown 属玩法改动，需单独确认 |
| 回溯期补播 | 状态还原路径可能触发状态变化 | `PlayRandomClip` 内 `ShouldAdvanceWorldSimulation(this)` 守卫 + 验证 B4 |
| 片段留空 | 数组里可能有空槽 | 随机只在非空片段间进行，全空时静默不报错 |
| 回退 | 改动集中在 1 个脚本 + 1 个 prefab + 1 个 builder | 单次 revert 即可；prefab 可用 git 恢复 |

## 非目标

1. 不抽取公共「数组随机播放」helper（同样逻辑在 `PlayerController`、`EnemyPatrol`、`ProjectileCannonSpawner`、`LevelDoor`、`CloudPlatformCannonSpawner` 共 5 处重复）——属可选重构，需单独 Issue。
2. 不改其它敌人/角色的音效，不动 wav 资源与导入设置。
3. 不运行 KC038 全量重建，不产出动画/场景的无关改动。

## 落地约定

1. 提交信息：`feat(audio): AmbushRabbit 攻击/死亡/正常跳/小跳接入随机音效 (#245)`，正文三段（改动 / 取舍 / 验证），带 `Fixes #245`。
2. 逐项验证数据（各动作的片段命中记录、随机分布、回溯前后对比）写入 Issue #245 评论，提交正文只写结论。

## 执行记录（2026-09-25）

实现：`AmbushRabbitEnemy.cs` 4 处触发 + `PlayRandomClip`；`AmbushRabbitEnemy.prefab` 定向补 AudioSource 与 4 组片段（读回校验 `attackClips=4 / deathClips=6 / jumpClips=2 / smallHopClips=1`，`audioSource` 已连）；`KC038AmbushRabbitEnemyBuilder.cs` 同步产出同样的配置（前缀枚举）。

验证在 `KC038_AmbushRabbitEnemy.unity` 的 Play Mode 中完成，探针记录「触发点 + 命中的片段名」：

| 动作 | 触发次数 | 命中分布 |
| --- | --- | --- |
| 攻击 | 15（3 次 AI 实战 + 12 次直接采样） | `mimic_attack1`×4、`attack2`×1、`attack3`×8、`attack4`×2（4/4 覆盖） |
| 正常跳 | 5 | `mimic_leap1`×2、`mimic_leap2`×3（2/2 覆盖） |
| 小跳 | 2 | `mimic_small_hop`×2 |
| 死亡 | 7（1 次实际击杀 + 6 次采样） | `mimic_dying4`×4、`mimic_dying6`×3 |

> 上表是 #245 落地当时的实测记录（当时 `mimic_leap*` 确实挂在正常跳上）；#252 已把该归属改到攻击大跳，这里的数字按历史原样保留，不再代表当前行为。

其它核对结果：

1. 每次触发只产生 1 条记录：`AttackJump` 不重复播、`LaunchGroundJump` 只有 1 处调用点、`Die()` 的 `IsDead` 早退让重复击杀不再出声（实测连续两次 `Die()` 只记录 1 条）。
2. 回溯：`SetRewinding(true)` 持续 3 秒期间新增记录 **0** 条；停止回溯后再次击杀能正常播放死亡音效。
3. 附带确认了守卫的实际效果：测试中兔子把玩家打死触发死亡冻结后 `ShouldAdvanceWorldSimulation(this)` 变为 false，动作音效随之停止（符合设计，不是缺陷）。
4. 收尾：删除探针、退出 Play Mode、把编辑器场景恢复为执行前的 `World3-IReservable.unity`、`Time.timeScale == 1`。
