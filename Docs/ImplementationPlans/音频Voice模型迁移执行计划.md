# 音频 Voice 模型迁移执行计划

关联文档：

- `KC063BGM跳帧杂音诊断与修复方案.md`（本次问题的诊断、实测数据与止血方案 A/B/C）
- `Docs/Audio_VoiceModel_Architecture.md`（voice 模型架构参考资料）
- `Docs/Audio_Resampling_Basics.md`（变速播放与重采样参考资料）
- `Docs/Audio_PCMStreamMixer_MigrationAnalysis.md`（把这套实现推广到项目 BGM/音效的可行性、风险与建议路线）

## 状态

- 方案设计：已完成
- 需求结论：已确认（见下表「需求结论」）
- 执行：**阶段 1–5 已全部实施并验证**（2026-09-19）；阶段 0 按计划跳过
- 实测结果与对原设计的六处修正：见文末「实施结果与实测数据」——**实施中发现的真实问题都以该节记录，本节以下的原设计文本保留原样，便于对照**

## 需求结论（已确认）

| # | 问题 | 结论 |
| ---: | --- | --- |
| 1 | 回溯是"持续倒放"还是"跳转"？ | **持续倒放** |
| 2 | 倒放时是否需要听到声音倒放？ | **需要，倒放声音必须能听到且连续** |
| 3 | 同时最多几个音源？ | **最多 30 个** |
| 4 | 音效起始精度要求？ | **40ms 量化可接受** |

第 1、2 条意味着回溯期间音频必须**连续推进且方向为负**——这正是 voice 模型最擅长的场景。

## 设计定案

**核心策略：常态自由推进（漂移用速率微调而非位置跳转），只在传输状态变化或超出硬边界时对齐。**

| 状态 | 行为 |
| --- | --- |
| 正常播放 | 每个 voice 的播放头按 `rate = +1` 自由推进，**永不因漂移校正** |
| 持续倒放 | 每个 voice 按 `rate = −N` 连续后退（N 由时间轴速度推导），**可听到倒放声音** |
| 传输变化（开始/结束回溯、暂停、跳转） | 一次性把每个 voice 的播放头 seek 到 `时间轴位置 − 事件起点` |
| 事件新进出活动集 | 主线程补发 Start / Stop 命令 |
| 常态漂移（< 1 秒） | **速率微调**（rate chasing，`rate` 调整 ±0.1% 量级）缓慢收敛，**不移动位置**；听不出来（0.1% ≈ 1.7 音分，且只持续数秒） |
| 常态漂移（≥ 硬边界 1–2 秒） | 做一次 seek。正常游玩中不应触发；若触发，通常与游戏本身的大跳变（如加载）同时发生 |

**设计目标：常态播放期间零不连续。** 也就是说，`seek / realign` 计数在正常游玩中应恒为 0——这是"跳样问题在构造上不再存在"的客观判据（见「回归清单」）。

关键点：**rate 由时间轴速度推导**（`rate = Δ时间轴采样 / 输出帧数`），而不是硬编码 `1.0` 或 `−1.0`。这样无论回溯是 2 倍还是 8 倍，音频速率自动匹配，方向切换时也不需要特殊分支。

## 阶段 0（可选）：先止血（约半小时）

先修掉当前 BGM 跳帧杂音，再做架构迁移。做法：诊断文档的方案 A —— 把 `correctionSlewDivisor` 提到极大，使每次校正只移动 1–2 个采样（也可选方案 B：连续内容播放时不做校正 + 硬边界保护）。止血代码在阶段 5 会被删除。

**为什么它是可选的**：阶段 1–5 完成后，周期性移动渲染位置这个根因在架构上不存在，杂音会自然消失。所以阶段 0 不是最终正确性的必要条件，只在下面这些情况下值得做：

| 你的情况 | 是否需要阶段 0 |
| --- | --- |
| 打算连续执行 1–5（不中断） | **可以跳过**，接受这期间场景仍有杂音（预期内，不是新问题） |
| 中间会停顿，或用这个场景做别的验证（调音效、验证按需炮弹） | **建议做**，避免杂音干扰判断 |
| 想留"旧路径 vs 新路径"的听感对照 | 建议做，顺便验证"杂音确实来自周期性校正"这一结论 |

- 验证：`SlewCorrectionSampleTotal ÷ SlewCorrectionCount` 从约 120 降到 1–2；静听 BGM 无跳帧。

> 待确认：执行则采用方案 A（最小改动，推荐）还是方案 B；直接跳过也完全可以。

## 阶段 1：voice 数据结构与混音核心（不接线，约 1 天）

目标：先把"每 voice 一个播放头"的混音能力做出来，且不影响现有行为。

1. 新增 `PcmVoice`：
   `VoiceId / SourceId / PlayheadFrames(double) / Rate(double) / Channels / Loop / Gain / Active`
2. 新增 `PcmVoiceMixer.Mix(dest, channels, voices, count, cache, out missing)`：
   - 每个输出帧：读源 `playhead`（插值）→ 混入 → `playhead += rate`
   - 支持循环回绕、负速率、缓存缺失静音
   - 插值默认 Hermite/三次；`|rate| > 2` 时启用简单抗混叠低通（可配置）
3. 新增 Edit 模式单元测试：块边界连续性、正/负速率、循环回绕、缺失帧计数、30 voice 混音正确性
4. **不动 `OnPcmRead`**，线上行为零变化

验证：新单元测试全绿；现有测试与基线一致。

## 阶段 2：音频线程改为 voice 驱动（约 1.5 天）

1. `PcmStreamMixerRewindController` 新增：
   - **固定容量 voice 表**（32 = 30 + 2 余量），只由音频线程读写
   - **命令队列**：主线程发布不可变命令数组 + 递增序号；音频线程每回调消费一次，执行 Start / Stop / Seek / SetTransport
   - `OnPcmRead` 改为：消费命令 → 推进各 voice 播放头 → 调用 `PcmVoiceMixer.Mix`
2. 保留 `PublishedTimelineSample`、`DiagnosticSourceId` 与既有诊断通道
3. 停用 `audioCursorSample` 及其校正逻辑（`MoveToward`、相位阈值、`safetyFrames`）；已加入的计数器改名为 **voice realign 计数**继续使用
4. 并发契约：**voice 状态只有音频线程能写，主线程只发命令**（与本工程的 Movement Authority 同一原则）

验证：音频线程分配 0 B；命令队列无丢失；30 voice 同时播放无爆音。

## 阶段 3：主线程事件模型改为"事件日志 + 活动集"（约 1.5 天）

1. `PcmMixerAudioExperiment`：
   - 维护**事件日志**（确定性炮弹 + 玩家触发音效 + BGM：来源、起点、长度、增益、是否循环），保留范围 ≥ 回溯历史深度（至少 60 秒）
   - 每帧计算 `timelineVelocity` 并发布 `SetTransport(velocity)`
   - 每帧求"当前时间轴位置下应当活跃的事件集合"，与音频线程回读的 voice 状态对比 → 补发 Start / Stop
   - **漂移对齐策略（本阶段的核心）**：常态播放时**不 seek**，只用速率微调（`rate` ±0.1% 量级）收敛偏移；只有偏移超过硬边界（1–2 秒）或传输状态变化时才 seek。目标是常态播放期间 `seek` 计数恒为 0
   - 30 voice 上限：超限时淘汰"最早开始且增益最低"的 voice，并计数上报
2. `SoundEntityTimeline.Build` 语义调整：由"窗口内事件"改为"给定时间轴位置返回应活跃事件"，供 rewind / seek 重建使用

验证：持续倒放期间 voice 集合随时间轴正确增减；松开再按回溯无错音。

## 阶段 4：预取改为跟随活跃 voice（约 0.5 天）

1. `ScheduleForPlaybackCursor` 的驱动源从单一 `PublishedTimelineSample` 改为**所有活跃 voice 的 `sourceFrame` 区间并集**
2. 预取阈值按 `max(|rate|)` 放大（对应"5 秒余量在 8 倍速下只剩 0.625 秒墙钟"的问题）

验证：持续倒放 30 秒，`missingCachedFrames` 增量为 0。

## 阶段 5：清理与回归（约 1 天）

1. 删除旧的时间线推导渲染路径（`PcmMixerCore.MixStreams`）与相关字段
2. 迁移/重写 `Assets/Common/Tests/Editor/Audio/PcmMixerCoreTests.cs`
3. 更新三份文档，标注已实施项

## 回归清单

| 验证项 | 判据 |
| --- | --- |
| BGM 连续播放 | 无跳帧；抓取波形无静音段、无跳变 |
| **连续播放 5 分钟** | `seek / realign` 计数 **= 0**（这是"跳样问题在构造上不再存在"的客观判据） |
| 按需炮弹 | 起始误差 ≤ 40ms；无吞音 |
| **持续倒放（按住 Shift）** | 能听到倒放声音、连续无断裂；`rate` 随回溯速度变化 |
| **回溯中松开再按** | voice 重建正确，声音与时间轴位置一致 |
| 30 voice 同时播放 | 无分配、无爆音，淘汰计数符合预期 |
| 缓存 | 播放与倒放期间 `missingCachedFrames` 增量为 0 |
| 音频线程分配 | 始终 0 B |
| Edit 模式测试 | 与基线比对（当前 151 通过 / 3 既有失败） |

## 默认取值（实施后的实际取值）

| 项 | 实际默认 | 说明 |
| --- | --- | --- |
| 插值方式 | Hermite | 成本低、质量好；整数播放头下与线性读取逐样一致（有测试） |
| 抗混叠低通 | `\|rate\| > 2` 才启用 | 回溯速度不高时 Hermite 的混叠可接受，避免无谓开销 |
| 漂移对齐方式 | 比例速率控制 | `rate = 1 + drift / (2s × transportRate)`，上限 ±1.5%（≈26 音分）；只在漂移变化超过 0.1% 时才下发命令 |
| 漂移测量低通 | 0.5 秒 | 过滤时间轴整帧量化与播放头快照延迟造成的锯齿噪声 |
| seek 静默窗 | 0.5 秒 | 只抑制"漂移 seek"；传输切换一定 seek |
| 漂移硬边界 | 20 秒 | 最后手段的安全网。seek 会重新定位音频，所以只有在偏差远超任何正常情况时才用 |
| 时间轴跳变阈值 | 单帧 1 秒 | 超过则视为 Unity 固定步追赶造成的跳变，累加成偏移量并从音频时钟中扣除 |
| voice 上限 / 淘汰 | 32 个，淘汰最早开始的 voice | 对应 30 音源上限；`StolenVoiceCount` 上报 |
| 命令队列容量 | 1024 | 队列满时 `TryEnqueue` 返回 false，调用方下一帧重试，不静默丢命令 |
| 事件日志范围 | 60 秒 | 与回溯历史深度对齐；BGM 常驻事件不进日志，单独持有 |
| 迁移期间旧路径 | 阶段 2 之前完全不动 | 已在阶段 5 删除 |

## 风险与注意

1. **并发契约**：本次改动横跨音频线程与主线程，每一步都必须保持"单写入者"。这是最容易引入难查缺陷的地方。
2. **回溯重建 voice 是正确性核心**：必须用真实回溯场景验证（长时间按住 Shift、中途松开再按、快速反复切换）。
3. **过渡期两套渲染路径并存**：阶段 2 之前不动旧路径，阶段 5 才删除，保证可回退。
4. **旧测试会失效**：删除 `PcmMixerCore.MixStreams` 会使 `PcmMixerCoreTests` 中若干用例失去意义，需同步改写；工作量已计入阶段 5。

## 待办

- [x] 确认阶段 0 是执行（方案 A 或 B）还是跳过 → **跳过**（阶段 1–5 完成后根因在架构上不复存在）
- [x] 阶段 1：`PcmVoice` + `PcmVoiceMixer` + 单元测试（15 个新用例）
- [x] 阶段 2：音频线程改为 voice 驱动（无锁命令队列 + 固定容量 voice 表）
- [x] 阶段 3：事件日志 + 活动集 + 传输速度驱动（比例漂移控制）
- [x] 阶段 4：预取跟随活跃 voice
- [x] 阶段 5：清理旧路径（删 `PcmMixerCore.cs`）、改写测试、更新文档
- [x] 全部完成后按「回归清单」验证（结果见文末）

## 实施结果与实测数据（2026-09-19）

### 各阶段实际产出

| 阶段 | 产出 | 说明 |
| --- | --- | --- |
| 1 | `Scripts/PcmVoiceMixer.cs`（新增） | `PcmVoiceCommand` / `PcmVoiceCommandQueue` / `PcmVoice` / `PcmVoiceMixer.Mix`；混音核心不依赖 Unity，可被 Edit 模式测试覆盖 |
| 1 | `Assets/Common/Tests/Editor/Audio/PcmVoiceMixerTests.cs`（新增） | 15 个用例：连续回调与单次渲染逐样一致、Hermite 在整数播放头精确、分数播放头插值、负速率反向、传输速率缩放、循环回绕（正/反向）、一次性收尾计数、缺失帧按帧计数、30 voice 求和与限幅、抗混叠多抽头平均、诊断缓冲独立限幅、非活跃 voice、活跃区间判定、重采样 |
| 2 | `PcmStreamMixerRewindController.cs`（重写） | voice 表（32 槽）只由音频线程读写；主线程只入队命令；删除 `audioCursorSample`、`MoveToward`、相位阈值与 `MixStreams` 路径 |
| 3 | `PcmMixerAudioExperiment.cs`（重写） | 事件日志（BGM + 按需/网格炮弹）+ 活动集 + 传输速率 + 比例漂移控制 + voice 生命周期 |
| 4 | 同上 `ScheduleForPlaybackCursor` | 预取驱动源从"时间轴游标"改为"活跃 voice 的播放头"，余量按 `max(\|rate\|)` 放大 |
| 5 | 删除 `PcmMixerCore.cs`（+meta）、`PcmMixerCoreTests.cs`（+meta） | 旧时间线推导渲染路径与 `PcmSoundEvent`/`PcmStreamEvent`/`PcmPlaybackDirection` 一并移除 |

### 实施中发现并修正的六个真实问题

这六条都是**先用读数确证、再改代码**的，不是预判：

1. **命令通道不能是"最新批次覆盖"**。原阶段 2 写的是"发布不可变数组 + 递增序号，音频线程每回调消费一次"。实测：主线程每帧发布（约 100+ 次/秒），音频回调约 45 次/秒，`Start` 命令在被读取前就被下一个空批次覆盖，`startedVoiceCount` 永远是 0、BGM 完全不发声。改为**单生产者/单消费者无锁环形队列**（容量 1024，`TryEnqueue` 返回 false 表示队列满，调用方下一帧重试，不静默丢命令）。
2. **漂移控制必须是比例控制，而且符号要跟随传输方向**。原设计的"±0.1% 速率微调"追不上真实偏差（实测音频时钟与游戏时钟的时间轴速率差会被固定步追赶放大若干倍）。改为 `rate = 1 + drift / (T × transportRate)`，`T = 2s`，上限 ±1.5%；除以 `transportRate` 是因为**倒放时方向反转**：落后的 voice 要倒得更快。第一版没除，符号反了，控制器变成正反馈，把漂移推到硬边界，20 秒里触发 181 次 seek。
3. **漂移测量必须先低通**。时间轴按固定帧量化（960 采样/步），voice 播放头是连续的，主线程读到的播放头快照还有一次回调的延迟，实测原始漂移是 ±150ms 的锯齿/跳变。直接反馈会让速率以几十赫兹抖动、每秒下发约 60 条 `SetRate`。加 0.5s 低通后，稳态漂移读数收敛到约 1–30ms。
4. **传输切换必须无条件重对齐**。加 seek 静默窗（防止 seek 连锁）之后发现：回溯结束那一次重对齐被静默窗吞掉，BGM 会带着约 10 秒的偏差继续播。静默窗现在只抑制"漂移 seek"，传输切换一定 seek。
5. **游戏时间轴会单帧跳变，音频不能跟随**。逐帧探针实测：单帧内时间轴跳了 **615,360 采样 = 12.8 秒**（Unity 在重活之后一次性补齐固定步）。跟随这种跳变就等于重新定位音乐。现在把 >1 秒的单帧跳变累加成偏移量，从"音频跟随的时钟"里扣除，`TimelineJumpCount` 上报。
6. **硬边界要留得足够远**。seek 本身就是"重新定位"，是可闻的损伤；原设计的 1–2 秒边界在编辑器环境里会被上述跳变频繁触发。现在 20 秒仅作为最后手段的安全网，位置一致性交给比例控制和传输切换重对齐。

### 回归清单实测

测量环境：Unity 6000.3.12f1 编辑器，`KC063_PCMStreamMixerRewind` 场景，48000 Hz，OGG 源 44100 Hz/2ch/396.87s，炮弹 0.415s 单声道。回溯用 PlayerLoop 钩子在 `PreUpdate` 阶段模拟按住 Shift（编辑器窗口失焦时真实按键状态每帧会被重置）。

| 验证项 | 判据 | 实测 |
| --- | --- | --- |
| BGM 连续播放 | 无静音段、无跳变 | 抓 1 秒 BGM 单独混音输出：48000 帧中 47972 帧非零（99.94%），峰值 0.15 |
| 常态播放 seek | 计数恒为 0 | 前向 56s：`seek=0`（transport=0, drift=0）；此前另有一次 3.5 分钟前向采样同样全程 0 |
| 按需炮弹 | 起始误差 ≤ 40ms；无吞音 | 连打 3 发：`fired=3`、`LastStartedVoiceSourceFrame=0`（3/3 头部完整）、`seek=0`、`missing=0` |
| 持续倒放 | 能听到倒放声音、连续无断裂；速率随回溯速度变化 | 倒放 20s：`IsReverseTransport=True`、`TransportRate=-0.996`（时间轴慢下来时读到 -0.5，音频跟随）、倒放中抓 1 秒：47990/48000 非零；播放头 7.2 秒内后退 7.13 秒（≈1× 实时，方向正确） |
| 回溯中松开 | voice 重建正确、与时间轴一致 | 松开后 `TransportRate=1.000`，播放头立刻按绝对时间轴重对齐，`transportSeek` 恰好 +1，`driftSeek` 全程 0 |
| 30 voice 上限 | 无分配、无爆音 | 场景内无法同时产生 30 个音源（BGM + ≤2 炮弹），由 `PcmVoiceMixerTests.Mix_ThirtyVoices_SumsEveryContributionAndClamps` 覆盖：30 路求和后限幅、`stopped=0`、`missing=0` |
| 缓存 | 播放与倒放期间 `missingCachedFrames` 增量为 0 | 上述所有采样中 `missing=0`（唯一一次非零 19200 帧出现在"BGM 语音在第一个缓存块到达前启动"的旧版本，已改为等首块就绪） |
| 音频线程分配 | 始终 0 B | 每次采样 `CallbackAllocatedBytes=0`，包括倒放与命令密集期 |
| 命令通道 | 不丢命令 | `DroppedCommandCount=0`、`PendingCommandCount=0`；`RestartedVoiceCount=0`（只在 Start 真的丢失/被抢占后 0.5s 才重发） |
| Edit 模式测试 | 与基线比对 | 150 通过 / 3 既有失败（`GroundConnectivity2DContactTests`、`RewindEntityLifecycleIntegrationTests`、`TyndallLightShaftBatchTests`，与改动前一致） |

### 诊断面板新增读数

```
Timeline: … | Transport: FORWARD/REWIND x{rate}
Events: {log} logged ({cannon} cannon), {active} active | Last shot: …
Voices: {mixed} mixed of 32 slots, {bound} bound
Voice commands: applied {applied}, started {started}, stopped {stopped}, stolen {stolen}, queued {queued}, dropped {dropped}
Voice restarts: {restarts}
Seek commands: {seeks} applied (transport {t}, drift {d}); drift seeks must stay 0 in normal playback
Timeline frames with no valid rewind frame: {invalid} (sample holds its last value on those frames)
BGM drift: {drift}s at rate x{rate} (controller T=2.0s, max ±1.5%; seek only past 20.0s)
Missing cached frames: {missing} | Served: {served}
```

## 相关文件（实施后）

- `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/Scripts/PcmVoiceMixer.cs`（voice 数据结构、命令环形队列、混音核心）
- `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/Scripts/PcmStreamMixerRewindController.cs`（voice 表 + 命令消费 + 时间轴发布 + 诊断回读）
- `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/Scripts/PcmMixerAudioExperiment.cs`（事件日志、活动集、传输速率、漂移控制、预取）
- `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/Scripts/PcmStreamCacheModel.cs`（PCM 缓存块与快照）
- `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/Scripts/SoundEntityTimeline.cs`（事件描述与活跃判定）
- `Assets/Common/Tests/Editor/Audio/PcmVoiceMixerTests.cs`（Edit 模式单元测试）
