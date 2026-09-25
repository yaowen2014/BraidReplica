# Issue #246：炮弹命中音效接入——执行计划

## 目标

按命中类型播放新增音效（`Assets/Audios/Projectiles/CannonProjectiles/`，共 6 个 wav）：

| 命中类型 | 片段 | 数量 | 播放要求 |
| --- | --- | --- | --- |
| 炮弹命中炮弹 | `bullet_hits_bullet` | 1 | 固定片段，**一次碰撞只播一次** |
| 炮弹命中玩家 | `bullet_hits_player` | 1 | 固定片段 |
| 炮弹命中墙 | `bullet_hits_wall1..3` | 3 | **非空片段间等概率随机** |
| 命中其他（巡逻敌人等） | `bullet_hits_other` | 1 | 固定片段 |

### 执行参数（2026-09-25 已确认）

| 决策点 | 结论 |
| --- | --- |
| 播放源 | **方案 A**：走 `PcmSfx.Play(clip, 命中点, 常驻 fallback 源)`——PCM 路径生成 `SoundEntity`（不创建 AudioSource、不依赖炮弹生命周期），legacy 回落用炮台的常驻 `fireAudioSource` |
| 片段配置位置 | **炮弹 `CannonProjectile.prefab`**（2026-09-25 追加确认）：命中效果与飞行道具本身绑定；炮台可能发射不同飞行道具，配置不放在炮台上 |
| 炮弹 vs 炮弹 | **只播一次**：由「先处理这次碰撞」的那一发播放；另一发会因为 `otherProjectile.IsActiveInTimeline == false` 在 `:131` 处提前返回，天然去重，无需额外标志 |
| 回溯期免疫击杀 | **出声一次**（`ApplyRewindToImmuneCollision` 是回溯期间真实发生的击杀，不是历史重放） |
| 墙命中片段 | **`bullet_hits_wall1..3` 三选一等概率随机** |

## 现状与关键约束

1. `Assets/Common/Scripts/Projectiles/CannonProjectile.cs` 目前**没有任何音频代码**；`Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab` **没有 AudioSource**。炮弹不在场景里，由 `ProjectileCannonSpawner` 运行时 `Instantiate(projectilePrefab, ...)`（`ProjectileCannonSpawner.cs:175`）。
2. 命中分类在 `CannonProjectile.OnTriggerEnter2D`（`:113`）里已经存在：

   | 命中类型 | 判定 | 命中时处理 | 待插入播放点 |
   | --- | --- | --- | --- |
   | 炮弹 vs 炮弹 | `TryGetProjectile`（`:650`） | 双方 `DeactivateLifecycle()`（`:135-136`） | 该分支，**一次碰撞只播一次** |
   | 炮弹 vs 墙 | `IsSolidObstacle`（`:656`，`SolidObstacleMarker`） | `DeactivateLifecycle()`（`:147`） | 该分支，3 选 1 随机 |
   | 炮弹 vs 玩家 | `TryGetPlayer`（`:644`） | `player.Die()` | `TryApplyImpactToTarget`（`:604`）玩家分支，击杀成功时 |
   | 炮弹 vs 其他（敌人） | `TryGetEnemy`（`:648`，`CommonEnemyResolver`） | `enemy.Die()` | 同上，敌人分支 |

3. **关键约束：命中即销毁炮弹，因此播放不能依赖炮弹自身的生命周期**
   `DeactivateLifecycle()`（`:328`）对 factory 生成的炮弹直接 `Destroy(gameObject)`（`:354`）。所以「炮弹 prefab 上放 AudioSource + 用自身 audioSource 播 one-shot」会被同帧销毁、声音被截断；采用既有 PCM 路径（`SoundEntity`，与 GameObject 解耦）或由炮台常驻音源播放都能解决这一点。
4. 仓库既有做法与可复用的先例：
   - 所有音效都走统一入口 `PcmSfx.Play(clip, worldPosition, source)`（`PcmSfx.cs:20-52`）：
     - PCM 打开时：`PcmSpatialGain.Evaluate(...)` 按 `worldPosition` 算增益/声像 → `PcmAudioService.TryPlaySfx(...)` → `scheduler.Add(SoundEntityKind.Sfx, ...)`，**生成一条 `SoundEntity`**（`PcmAudioService.cs:283-302`），由 PCM voice mixer 播放——不需要 AudioSource，也不依赖触发对象的生命周期；`SoundEntityKind.Sfx` 已存在；
     - PCM 关闭/服务不可用/无法解码时：回落 `source.PlayOneShot(clip)`（因此回退源必须是常驻对象）。
   - 开关：`PcmAudioService.usePcmSfx`（序列化）→ `PcmSfx.UsePcmPath`（`PcmAudioService.cs:122`），**按关卡配置、当前默认关闭**；目前带该开关的关卡是 `World2-ThreeEasyPieces`，KC063 有 PCM 回溯验证场景与读数（`PcmMixerAudioExperiment`）。
   - 已有的 11 个 PCM 触发点（玩家跳跃/落地、KeyPickup、KeyDoor、LevelDoor、LeverSwitch2D、三个炮台 spawner）都是「常驻对象自身 position + 自身 AudioSource 作 fallback」的写法；本次沿用同一入口，只是把 position 换成命中点。
   - 「生成瞬态对象、用后自销毁」已有先例：`ProjectileCannonSpawner.muzzleSmokeEffectPrefab` → `CannonMuzzleSmokeEffect` 自己计时后 `Destroy(gameObject)`（`:76`/`:84`）。
   - 目前**没有**现成的"一次性空间音效发射器"或音效池；本方案也不需要新增。
5. 回溯相关：
   - `OnTriggerEnter2D` 已在入口算好 `shouldAdvanceProjectileSimulation`（`:121-122`），炮弹/墙分支直接复用即可，回溯中的普通命中天然不播；
   - `ApplyRewindToImmuneCollision`（`:310`）是**回溯期间真实发生**的击杀（#226：免疫敌人不参与回溯），它会走 `TryApplyImpactToTarget(..., requireImmuneTarget: true)`。

## 方案选择

### 方案 A（已采用）：走 `PcmSfx` 统一入口，由 PCM 路径生成 `SoundEntity`

**不创建 AudioSource、不新增组件、也不新增 SoundEntity 类型**，直接复用现有实现：

```csharp
PcmSfx.Play(clip, hitPosition, persistentFallbackSource);
```

- **PCM 打开（`PcmSfx.UsePcmPath`，来自每关 `PcmAudioService.usePcmSfx`）**：`PcmSfx.Play` 会用 `PcmSpatialGain` 按命中点算出增益/声像，再调 `PcmAudioService.TryPlaySfx(...)`；后者在调度器里 `scheduler.Add(SoundEntityKind.Sfx, ...)` 生成一条 **`SoundEntity`**（纯数据：sourceId、起始时间轴采样、长度、增益），由 PCM voice mixer 播放。
  - 播放**不依赖任何 GameObject**：炮弹命中后立刻 `Destroy` 也不会截断（这正是 #246 第 1 条要解决的问题）；
  - `SoundEntity` 进的是时间轴事件日志，回溯/seek 语义由现有 PCM 时间轴负责（不新增回溯逻辑）；
  - `SoundEntityKind.Sfx` 已存在（`SoundEntityTimeline.cs`），无需扩展枚举。
- **PCM 关闭（当前默认）**：`PcmSfx.Play` 回落 `fallbackSource.PlayOneShot(clip)`，因此 fallback 必须是**常驻**音源——用炮台已有的 `ProjectileCannonSpawner.fireAudioSource`（不新建 AudioSource，炮弹销毁也不影响它正在播的 one-shot）。
- 位置：PCM 路径用传入的**命中点**计算空间增益；legacy 回落路径从炮台位置发声（A/B 开关打开前的临时差异，已记入遗留项）。

为什么不用「新建 AudioSource 的一次性发射器」：PCM 路径本来就不需要 AudioSource，新建它只服务即将被替代的 legacy 回退，且每次命中都要创建/销毁对象；用常驻炮台音源即可覆盖回退路径。

### 方案 B（未采用）：命中点新建一次性 AudioSource 发射器

位置在两条路径上都正确，但 PCM 路径用不到它，等于为过渡期的回退路径长期维护一份新组件与新对象生命周期；与"复用现有 PCM 流播放"的方向相反。

### 方案 C（未采用）：命中后延迟销毁炮弹到音效播完

会改动炮弹存在时间，而炮弹生命周期参与回溯回放与碰撞判定（`lifecycleEndedFrameId`、factory 重建等），风险明显高于收益。

## 实施步骤（按方案 A）

1. `CannonProjectile.cs`（片段配置与命中效果都绑定在飞行道具上，已确认）新增 4 组片段与命中播放：

```csharp
[SerializeField] private AudioClip[] hitProjectileClips;
[SerializeField] private AudioClip[] hitPlayerClips;
[SerializeField] private AudioClip[] hitWallClips;
[SerializeField] private AudioClip[] hitOtherClips;
```

   新增私有 `PlayHitSound(HitKind kind, Vector2 hitPosition)`：按 kind 选数组 → 非空片段等概率随机（沿用 #245 / `EnemyPatrol` 写法，墙命中 3 选 1）→ `PcmSfx.Play(clip, hitPosition, ResolveFallbackSource())`。
2. 常驻回退源：炮弹不持有 AudioSource，命中时解析 `ownerRoot` 上的 `ProjectileCannonSpawner`，取其已有的常驻 `fireAudioSource`（`ownerRoot` 在 rewind 恢复路径也会按 entity id 还原，见 `:219`）。为此在 `ProjectileCannonSpawner` 暴露一个只读属性（例如 `public AudioSource SfxFallbackSource => fireAudioSource;`）；解析不到时传 `null`（PCM 打开仍可正常播放，legacy 路径静默）。

```csharp
private AudioSource ResolveFallbackSource() { ... }   // ownerRoot → ProjectileCannonSpawner.SfxFallbackSource
```

3. 四个播放点：
   - 炮弹 vs 炮弹分支：必须放在 `:131` 的 `!otherProjectile.IsActiveInTimeline` 早退**之后**、`DeactivateLifecycle()` 之前播放 `hitProjectileClips`——先处理碰撞的那一发会把双方 `isLifecyclePresent` 置 false，另一发的处理函数随即早退，因此一次碰撞只会播 1 次（已确认「只播一次」）；
   - 墙命中分支（`:147` 附近）：播放 `hitWallClips`；
   - `TryApplyImpactToTarget`（`:604`）敌人分支击杀成功后：`hitOtherClips`；
   - 同方法玩家分支击杀成功后：`hitPlayerClips`。
   播放位置取命中点（`other.ClosestPoint(transform.position)` 或炮弹当前 `transform.position`，实现时二选一并记录在 Issue）。
4. **不要**把播放放进 `DeactivateLifecycle()`：它也被「射程耗尽」路径调用（`:99`），那不是命中。
5. 回溯语义按现有门槛执行：炮弹/墙分支复用 `shouldAdvanceProjectileSimulation`；`TryApplyImpactToTarget` 两处只在**真的击杀**（返回 true）时播放，因此回溯中的免疫击杀会响一次、且不会重复。
6. 片段配置落盘：定向写入 `Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab`，只设置这 4 个数组、不改动其它已作者化字段。

## 受影响文件

| 文件 | 变更 |
| --- | --- |
| `Assets/Common/Scripts/Projectiles/CannonProjectile.cs` | 新增 4 组命中片段、`PlayHitSound(kind, hitPosition)`、常驻回退源解析，以及 4 个命中播放点 |
| `Assets/Common/Scripts/Devices/ProjectileCannonSpawner.cs` | 暴露只读属性 `SfxFallbackSource`（复用已有常驻 `fireAudioSource`，不新建 AudioSource） |
| `Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab` | 写入 4 组命中片段引用（1 / 1 / 3 / 1） |
| `Docs/ImplementationPlans/Issue246_CannonProjectileHitSfx_ExecutionPlan.md` | 本执行计划（与实现同一次提交） |

## 决策点结论

见文首「执行参数（2026-09-25 已确认）」：播放源取方案 A；炮弹互撞只播一次；回溯期免疫击杀出声一次；墙命中三片段随机。

## 验证

### A. 静态

1. 编译无错误；prefab 读回 4 个数组内容与预期一致（1 / 1 / 3 / 1）。
2. 确认播放点没有落在 `DeactivateLifecycle()` 等非命中路径上。

### B. Play Mode（KC029 / KC016 / KC020 + 真实关卡 `World3-TightChannel`、`World3-Tingling`）

**PCM 侧硬读数（推荐主证据）**：在 PCM 打开的关卡（带 `PcmAudioService` 的场景，例如 `Assets/Scenes/Main/World2/Levels/World2-ThreeEasyPieces.unity`，或 KC063 的 `PcmMixerAudioExperiment`）上，用 `PcmAudioService` 的公开读数验证每次命中**恰好生成 1 条 `SoundEntity`**：

- `LastSfxEntityId` 在命中后变化、`Scheduler.CountRetainedEvents(SoundEntityKind.Sfx)` 增量 = 1；
- 需要时用 `TryGetVoicePlayhead(entityId, out playheadFrames)` 确认真的在播；
- 同一发炮弹的一次命中不应产生第 2 条记录（对照决策点 2「只播一次」）。

**听感/探针核对**（一次性探针记录「命中类型 + 命中片段名 + 命中点 + `UsePcmPath`」），逐项核对：

1. 炮弹打炮弹：命中瞬间**只播放 1 次** `bullet_hits_bullet`（两发炮弹都触发回调的情况下也只有 1 条播放记录），音效**完整播完不被截断**。
2. 打到玩家：`bullet_hits_player`；玩家死亡逻辑不变。
3. 打到墙：`bullet_hits_wall*`，多次命中能听到不同片段（3 选 1）。
4. 打到巡逻敌人等「其他」：`bullet_hits_other`；敌人死亡逻辑不变。
5. 非命中路径静音：炮弹射程耗尽（`:99`）、回溯结束回收、场景切换清理时不出现命中音效记录。
6. 回溯：普通命中期间（回溯中炮弹扫过）零播放记录；`ApplyRewindToImmuneCollision` 的真实击杀播放 1 次且不重复。
7. 两条播放路径都验证：
   - PCM 打开：命中生成 `SoundEntity`（上面硬读数），炮弹对象同时在命中帧被销毁，音效仍完整播完（这正是 `SoundEntity` 与 GameObject 解耦的意义）；
   - PCM 关闭（`usePcmSfx = false`，当前默认）：回落 `fireAudioSource.PlayOneShot`，音效同样完整播完（常驻源不随炮弹销毁），且听感位置来自炮台——确认这是已记录的临时差异，不是缺陷。

### C. 收尾

删除探针与临时日志；确认退出 Play Mode、`Time.timeScale == 1`、`AudioListener.pause == false`、编辑器场景恢复为执行前的场景。

## 风险与回退

| 风险 | 说明 | 处置 |
| --- | --- | --- |
| 音效被截断 | 命中即销毁炮弹 | PCM 路径与 GameObject 解耦；legacy 回落用炮台常驻源；验证 B1/B7 |
| legacy 路径位置来自炮台 | `PlayOneShot` 只用 source 的位置 | A/B 开关打开后由 PCM 路径按命中点计算；列为遗留项，可接受 |
| 服务不可用 | 该关卡没有 `PcmAudioService` 或无法解码片段 | `PcmSfx.Play` 自动回落 `fireAudioSource`，不会静音；验证 B7 |
| 回溯重复播放 | 免疫击杀路径可能在多帧被调用 | 只在 `TryApplyImpactToTarget` 返回 true（目标未死→击杀）时播放，验证 B6 |
| 回退 | 改动为炮台脚本 + 炮弹脚本 + 炮台 prefab | 单次 revert 即可 |

## 非目标

1. 不改开炮音效（`fireClips` / `cannon_fire_bullet*`）与其它设备音效。
2. 不改 `PcmSfx.UsePcmPath` 迁移开关、不新增 `SoundEntityKind`、不改 PCM 音频子系统（本方案只调用既有 `PcmSfx.Play` / `SoundEntityKind.Sfx` 路径）。
3. 不新建 AudioSource、不引入音效池/公共随机播放 helper（若实现时想抽公共 helper，需单独确认）。
4. 不改炮弹的命中判定、伤害或销毁语义。

## 落地约定

1. 提交信息：`feat(audio): 炮弹按命中类型播放音效，墙命中多片段随机 (#246)`，正文三段（改动 / 取舍 / 验证），带 `Fixes #246`。
2. 逐项探针数据（命中类型、片段分布、回溯前后对比）写入 Issue #246 评论，提交正文只写结论。

## 执行记录（2026-09-25）

实现：

- `CannonProjectile.cs`：新增 `hitProjectileClips` / `hitPlayerClips` / `hitWallClips` / `hitOtherClips`、`PlayHitSound(HitKind, Vector2)`（非空片段等概率随机）、`ResolveSfxFallbackSource()`（`ownerRoot` → `ProjectileCannonSpawner.SfxFallbackSource`），并在四个命中分支插入播放点；炮弹互撞分支改为「`otherProjectile == this` 早退」+「`!otherProjectile.IsActiveInTimeline` 早退」两段，播放点落在两者之后。
- `ProjectileCannonSpawner.cs`：新增只读属性 `SfxFallbackSource`（复用已有常驻 `fireAudioSource`）。
- `CannonProjectile.prefab`：写入 4 组片段（读回校验 1 / 1 / 3 / 1，炮弹自身不新增 AudioSource）。

验证（Play Mode，`World3-TightChannel`，真实炮弹碰撞；探针记录 kind / 片段名 / `PcmSfx.UsePcmPath` / fallback 是否解析 / `advance` / `rewinding`）：

| 命中类型 | 记录数（PCM 打开） | 片段 |
| --- | --- | --- |
| 炮弹 vs 炮弹 | 40 | `bullet_hits_bullet` ×40，**无一条「对方已失效」跳过记录** → 一次碰撞只播一次 |
| 炮弹 vs 墙 | 258 | `wall1` ×84、`wall2` ×86、`wall3` ×88（三片段随机） |
| 炮弹 vs 其他（敌人） | 68 | `bullet_hits_other` |
| 炮弹 vs 玩家 | 1 | `bullet_hits_player`（用 `Initialize` 手动生成的炮弹直撞玩家复现） |

其它结论：

1. **走的是 PCM 路径，不是 AudioSource**：所有记录均为 `pcm=True`；对 6 个片段逐个调用 `PcmSfx.Play` 全部返回 `true`（即 `PcmAudioService.TryPlaySfx` 成功），炮弹自身没有 AudioSource。
2. **legacy 回落可用**：把 `PcmSfx.UsePcmPath` 置 false 后仍有 69 条记录（`pcm=False fallback=True`），说明回落使用的是炮台常驻音源（炮弹销毁不会截断）。
3. **回溯行为**（实测 + 代码定位）：普通炮弹在回溯期间 `ShouldAdvanceWorldSimulation` 为 false → 不播命中音；但本场景里 `ProjectileCannon@(113.4,-2.8)` 被标记了 `IgnoreTimeRewind`，它发射的炮弹通过 `IgnoreTimeRewindInheritanceUtility.ApplyFromSpawner` 继承该标记，回溯期间仍真实推进并命中 → 这些记录显示 `advance=True rewinding=True` 并照常出声，符合决策点 3「真实发生的命中出声一次」。
4. **观察到的 PCM 环境限制（非本改动缺陷）**：本次编辑器会话里 `PcmAudioOutput.PublishedTimelineSample` 不推进（PCM 输出未发布），因此事件日志按 `(sourceId, startTimelineSample)` 去重后，事件计数不能用于逐次核对；「每次命中一条 `SoundEntity`」由 `PcmSfx.Play → TryPlaySfx` 返回 true 佐证，建议在有音频输出的环境下补一次实体日志复核。
5. 非命中路径（射程耗尽 :99、回溯结束回收）不调用 `PlayHitSound`：探针只插在四个命中分支内，整场记录中没有出现超出这四类的条目。
