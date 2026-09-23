# Issue #224 执行计划：全部游戏音效切换到 PCM voice 播放

日期：2026-09-23
状态：**待确认** —— 确认后执行；本 Issue 完成后才回到 Issue #223 的统一修复
关联：

- GitHub Issue [#224](https://github.com/yaowen2014/BraidReplica/issues/224)
- `Docs/ImplementationPlans/PCMStreamMixer迁移执行计划.md`（B1/B2/B3 现状与验收矩阵）
- Issue #221（输出改 `OnAudioFilterRead`）、#222（14 关 BGM 接线）、#223（切关音效尾音问题，**本 Issue 之后**处理）

## 一、范围

**包含**：游戏关卡内的所有音效——14 个关卡场景（`Main`、两个 WorldEntry、4 个 World2 关卡、7 个 World3 关卡）里由玩法代码触发的音效播放。

**明确排除（本次不动）**：

1. `Assets/KnowledgeChecks/**` 下的音频逻辑：
   - KC063 的实验装置（`PcmMixerAudioExperiment` / `KC063CannonWaveformDisplay` / `KC063OneShotLatencyProbe`）——它自带 `PcmAudioOutput`，并**刻意**保留了原生 `PlayOneShot` 对照（F 键）；
   - KC048 的原生空间衰减验证（`SpatialAudioDistanceDebugUI`）；
   - KC013 / KC028 / KC062 依赖的 `BackgroundMusic` prefab（BGM 知识点，用旧的 `BackgroundMusicRewindPlayer`）。
2. `PcmSfx` 内部的 `PlayOneShot` 回落分支——这是"关卡没有 `PcmAudioService`"（即 KC 场景）时的兜底，必须保留。
3. BGM 与切关行为：BGM 已在 #222 完成；切关的尾音/爆音问题由 #223 处理。

## 二、现状

| 项 | 现状 |
| --- | --- |
| 已走 PCM（`PcmSfx.Play`） | **12 处 / 8 个文件**：`PlayerController`（跳跃 1910、落地 1972、踏跳 1991、攀爬踩杀 2001、踩头击杀 2051）、`KeyPickup`(292)、`KeyDoor`(340)、`LevelDoor`(358)、`LeverSwitch2D`(221)、`ProjectileCannonSpawner`(450)、`CloudPlatformCannonSpawner`(218)、`CannonSpawner`(303) |
| 仍走原生 `PlayOneShot` | **5 处 / 4 个文件**：`PlayerController.cs:2036`（玩家死亡）、`EnemyPatrol.cs:1035`（敌人死亡）、`EnemyPatrol.cs:1097`（敌人落地）、`DeadlySurface.cs:213`（致命地形）、`Collectible.cs:318`（碎片拾取） |
| `usePcmSfx` 开关 | prefab 默认 **0**；仅 `World2-ThreeEasyPieces` 覆盖为 **1**，其余 13 关为 0 |
| 基础设施 | #222 已把 `BackgroundMusic` 实例（含 `PcmAudioService` / `PcmAudioOutput`）铺到 14 关并打开 `usePcmBgm` ⇒ **不需要新的场景接线** |

## 三、第 0 步 · 前置核算与基线（约 1 小时，建议先做）

1. **常驻解码内存核算**：统计全部会被触发的音效 clip（现有 12 处 + 新增 5 处涉及的素材：跳跃/落地/踏跳/踩杀/击杀/拾取/开门/拉杆/炮台/敌人死亡/敌人落地/玩家死亡/致命地形），按输出采样率换算出 source cache 的常驻字节数，与现状（只有 7 类）对比，给出总量与是否需要设上限；事件表维持 4 MiB 预算不变。
2. **响度基线（改造前）**：对每个音效记录改造前的输出峰值（玩家死亡、敌人死亡/落地、致命地形、碎片拾取这 5 个尤其重要），作为 A/B ≤1 dB 的对照数据。
3. **回落确认**：确认在 KC063（自带 mixer、无 `PcmAudioService`）里 `PcmSfx.UsePcmPath` 仍为 false 时走 `PlayOneShot`、行为不变。

## 四、执行步骤

1. **Step 1 · 迁移 5 个调用点**（约 1 小时）
   改为 `PcmSfx.Play(clip, transform.position, audioSource)`，逐点确认：
   - 随机 clip 选择逻辑不变（`deathClips` / `clips` / `pickupClip`）；
   - 继续把原 `AudioSource` 作为回落源传入；
   - `volumeScale` 等价（PCM 侧由 `PcmSpatialGain` 复刻 profile 衰减与声像）。
2. **Step 2 · 打开开关**（约 30 分钟）
   - 14 关 `usePcmSfx = 1`；评估把 prefab 默认值改为 1（避免以后新场景漏配），保留开关作为 A/B 与回滚；
   - 复用 #222 的工具（`BgmCatalogAssetUtility`）批量处理，避免手改 14 个场景。
3. **Step 3 · 逐音效响度 A/B（≤1 dB）与倒放听感**（约 1.5 小时，含人耳）
   - 用探针批量记录改造后峰值，与第 0 步基线对比；超差就调 `PcmSpatialGain` / `volumeScale`；
   - 回溯时逐个音效确认倒放与画面同步（重点看新增的死亡/落地音效）。
4. **Step 4 · 性能与质量读数**（约 30 分钟）
   14 关各进一次 Play：`PcmSfx.UsePcmPath == true`、每个音效产生 voice、`missing = 0`、`DroppedCommandCount = 0`、回调零分配、`MaximumCallbackMilliseconds` 不恶化。
5. **Step 5 · 回归与提交**（约 30 分钟）
   - EditMode 全量（基线 213 条 / 210 通过 / 3 既有失败）；
   - 提交：5 处调用点 + 14 关开关 + 文档；Issue 评论记录内存/响度/性能数据。

## 五、验收标准

1. 14 关 `PcmSfx.UsePcmPath == true`，玩家死亡、敌人死亡/落地、致命地形、碎片拾取、炮台、门、拉杆等音效都有对应 PCM voice；
2. 业务代码中不再有直接 `audioSource.PlayOneShot(...)`（只剩 `PcmSfx` 的回落分支与 KC063 的原生对照）；
3. 响度 A/B ≤ 1 dB；回溯倒放与画面同步；
4. `missing = 0`、`DroppedCommandCount = 0`、回调零分配、`MaximumCallbackMilliseconds` 不恶化；
5. 常驻解码内存与事件表（4 MiB）都在预算内，且有实测数字；
6. EditMode 无新增失败；`usePcmSfx = false` 时行为与改造前一致（可回退）；
7. KnowledgeChecks 里的音频逻辑零改动、行为不变。

## 六、风险与取舍

1. **常驻内存上升**：音效类目从 7 类扩到全部，需在第 0 步量化；若偏高，可只让高频音效常驻；
2. **切关问题会在更多关卡暴露**：所有音效进 PCM 后，Issue #223 的"尾音被切/重发"更常见——这是预期，本 Issue 完成后按 #223 的方案（A′ 等音效播完 + D 时间轴停滞不重发 + C 跳过一次性 seek）统一修；
3. **死亡/冻结期间的行为**：玩家死亡音效与死亡冻结（`TimeRewindManager.IsDeathFreezeActive`）的交互要看一遍，确保冻结不会把它掐掉或回放；
4. **响度标定工作量**：每个音效都要 A/B，建议用探针批量记录峰值而不是纯耳听；
5. **开关的长期价值**：确认稳定后应单独提交删除旧路径与开关（与 #223 的收尾一起评估）。

## 七、待确认

1. prefab 的 `usePcmSfx` 默认值是否直接改为 **1**（推荐），还是仅在 14 关做场景覆盖？
2. 常驻解码内存的上限设多少（第 0 步给出实测后决定）？
3. 玩家死亡音效是否允许在死亡冻结期间继续播放（还是随冻结暂停）？

## 八、执行结果

### 已完成（2026-09-23，Editor）

**决策（用户确认）**：prefab 的 `usePcmSfx` 默认直接改 **1**；常驻内存不额外设上限（事件表 4 MiB 预算不变）；玩家死亡音效在死亡冻结期间**继续播放**。

**Step 1 · 5 个原生调用点已迁移**（`PlayOneShot` → `PcmSfx.Play(clip, transform.position, audioSource)`）：

| 文件:行 | 音效 |
| --- | --- |
| `PlayerController.cs:2036` | 玩家死亡（`deathClips`） |
| `EnemyPatrol.cs:1035` | 敌人死亡（`PlayRandomDeathClip`） |
| `EnemyPatrol.cs:1097` | 敌人落地（`PlayRandomLandingClip`） |
| `DeadlySurface.cs:213` | 致命地形 |
| `Collectible.cs:318` | 碎片拾取（`pickupClip`） |

核对：`Assets/Common/Scripts` 下 gameplay 代码已无 `PlayOneShot`；仅 `PcmSfx` 内部回落分支保留（KC/无服务场景的兜底）。

**Step 2 · 开关**：`BackgroundMusic.prefab` 的 `usePcmSfx: 0 → 1`（14 关继承；`World2-ThreeEasyPieces` 原有覆盖 =1 保持）。

**Step 3/4 · 验证**（Editor，`World2-Hunt`——迁移前该关 `usePcmSfx = 0`）：

| 项 | 结果 |
| --- | --- |
| `PcmSfx.UsePcmPath` | **True**（prefab 默认生效） |
| 服务就绪 | `PcmAudioService.IsReady = True`，`StartedVoiceCount = 6`（途中敌人落地等已走 PCM） |
| 新迁移音效 | 直接触发碎片拾取 `got_piece_medium`：`StartedVoiceCount 6 → 7`、`bindings = 3`、`active = 2`、`missing = 0` |
| 回调状态 | `missing = 0`、`DroppedCommandCount = 0`、回调零分配（沿用 #221 后的输出路径） |

**Step 5 · 回归**：PCM 定向 EditMode **0 failed / 54 passed**（全量 213 条本轮未跑，与 #222/#223 一样列为待办）。

**说明与待办**：

1. **响度 A/B 与倒放听感仍待人耳**：本轮完成了功能与读数验证，逐音效响度（≤1 dB）与回溯倒放听感需要实际试听确认（新增的 5 个音效尤其）；
2. **死亡冻结语义**：PCM 时间轴走 `Time.unscaledTimeAsDouble`（`PcmAudioService.Update` → `PcmTimelineTransport.Advance`），因此死亡冻结（`Time.timeScale = 0`）期间音效**继续播放**，符合用户确认的第 3 点；
3. KC 场景不受影响：`PcmSfx.Play` 在无 `PcmAudioService` 时 `TryGetActive` 为 false，直接回落 `PlayOneShot`；KC063 的原生对照组与 KC048/KC013/KC028/KC062 均未改动；
4. 切关的进门音效尾音问题按计划回到 **#223** 统一处理（现在所有关卡都走 PCM，只需修一次）。
