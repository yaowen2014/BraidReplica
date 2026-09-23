# PCM 音效延迟排查_诊断报告

- 日期：2026-09-22
- 状态：**草稿（未提交）**。按 `.agent/rules.md` 的「问题排查与提交约定」，本文、探针脚本以及 `PcmAudioOutput` / `PcmSfx` / `PcmAudioService` 上的诊断读数都只留在工作区；等修复方案确认后，再决定哪些读数随修复一起提交、哪些删除。
- 关联文档：`Docs/ImplementationPlans/PCMStreamMixer迁移执行计划.md`（A/B 阶段实施记录）。该文档 §四「B2 补充」里的延迟结论（“Unity 固定按 2048 帧取块”“前台约 47 次/秒”）**以本报告为准**，本报告是对它的实测修正。
- 复现场景：`Assets/Scenes/Main/World2/Levels/World2-ThreeEasyPieces.unity`，`PcmAudioService.usePcmSfx = true`
- 现象来源：用户主观听感——把该关的 BGM 与音效切到 PCM 路径后，**起跳、落地音效比动作晚 300–500 ms**

## 一、现象与诉求

1. 期望：音效从触发到能听到，应控制在 **≤5 帧**（60 fps 约 83 ms）以内。
2. 排查目标：给出「触发 → 声音真正写进音频缓冲」的**实测延迟**，并把它拆成可量化的段，用以判断瓶颈在代码管线、音频回调调度，还是输出/设备缓冲。
3. 约束：排查阶段只加探针、不改行为；一切结论都要有读数支撑，不靠推测。

## 二、排查方法

### 2.1 延迟的定义（拆成 3 段可测 + 1 段外部）

| 段 | 含义 | 测量方式 | 本报告是否覆盖 |
| --- | --- | --- | --- |
| ① 触发 → Start 命令入队 | `PcmSfx.Play` 被调用，到调度器把 `Start` 命令写进命令环 | 主线程 `Stopwatch` 时间戳 + 命令环读数（`PendingCommandCount`） | 覆盖 |
| ② 入队 → voice 首次混入 | 音频线程排空命令、`Mix` 第一次把该 voice 写进 DSP 缓冲 | 回调内锁存「静音 → 非静音」边沿（块序号 + 时间戳） | 覆盖 |
| ③ 块内偏移 | 边沿块里第一个超过听阈的采样位置 | 回调内扫描本块 `data`，取首个 `\|x\| > 1e-4` 的帧索引 | 覆盖 |
| ④ 写进缓冲 → 耳朵听到 | 输出缓冲 + 设备缓冲 + 硬件 | **进程内测不到**，只能录屏对比 | 不覆盖（见 §6） |

延迟 = ① + ② + ③（本报告口径），④ 必须单独叠加。测量的终点统一取"数据已写进 DSP 缓冲"这一刻。

**为什么不用「块数 × 块时长」**：Unity 请求的块大小会变（§3.2），用块数换算会把误差放大到整个块长；所以 ② 用 `Stopwatch` 绝对时间戳、③ 用块内帧索引，二者都与块大小无关。

### 2.2 测量点的代码锚点

| 位置 | 符号 | 作用 |
| --- | --- | --- |
| `Assets/Common/Scripts/Audio/Pcm/PcmSfx.cs` | `LastCallStopwatchSeconds` / `LastCallRealtimeSeconds` | 最近一次 `PcmSfx.Play` 的触发时间戳（段 ① 的起点） |
| 同上 | `LastCallClipName` / `LastCallUsedPcm` | 本次是哪个音效、是否真的走了 PCM 路径（不走就是回落 `PlayOneShot`，样本作废） |
| 同上 | `LastCallTimelineSample` / `LastCallCallbackCount` | 触发时刻的关卡时间轴样本与音频回调序号 |
| `Assets/Common/Scripts/Audio/Pcm/PcmAudioService.cs` | `LastSfxEntityId` / `LastSfxTriggerTimelineSample` / `LastSfxTriggerCallbackCount` | 服务侧记录的音效实体 id 与触发回调序号（用于把「事件」和「声音」对上） |
| 同上 | `TryGetVoicePlayhead(entityId, out playheadFrames)` / `ActiveVoiceCount` | 读取某实体对应 voice 的播放头与当前活跃 voice 数（隔离自检用） |
| `Assets/Common/Scripts/Audio/Pcm/PcmAudioOutput.cs` | `ScanBlockAudibility(data, frameCount)`（`OnPcmRead` 收尾调用） | 块级非零扫描器，阈值 `1e-4f`，产出块内首个超阈帧与峰值；零分配 |
| 同上 | `LastBlockFirstNonZeroFrame` / `LastBlockPeakAbs` / `LastBlockPreviousSilent` / `LastBlockFrameCount` / `LastBlockSeconds` / `BlockScanCount` | 最近一块的可读快照 |
| 同上 | `LastEdgeBlockIndex` / `LastEdgeFirstNonZeroFrame` / `LastEdgePeakAbs` / `LastEdgeSeconds` | 锁存的「静音 → 非静音」边沿（段 ②③ 的终点） |
| 同上 | `StopAllVoices()` | 隔离用：停掉已绑定的 voice（REPL 的 C# 编译器不支持 `in` 参数传值，所以单独暴露这个方法） |
| 同上 | `TracedStartPlayheadFrames` / `TracedFirstRenderCallbackCount` / `TracedFirstRenderPlayheadFrames` | 早一轮的真实路径探针：Start 命令携带的播放头、该 voice 首次渲染的回调与播放头 |

计算式（探针里实际用的）：

```
延迟 = LastEdgeSeconds − LastCallStopwatchSeconds + LastEdgeFirstNonZeroFrame / SampleRate
```

### 2.3 边沿为什么必须"锁存"

「静音 → 非静音」这个边沿**只存在一个块**（16 ms）。主线程按帧轮询会因为帧率与回调频率的混叠而频繁漏采，取到的往往是两三块之后的值。因此在音频回调里直接**锁存**（块序号 + 块内首帧 + 峰值 + 时间戳），主线程只读最后一个锁存结果。

静音基线用「上一块是否全 0」（`LastBlockPreviousSilent`）判定，而不是"峰值是否小于某阈值"，避免把上一个音的尾巴误判成新边沿。

### 2.4 隔离步骤（踩过的坑，必须按这个顺序）

1. **只关 BGM 的源不够。** 把 `BgmPcmVoicePlayer.usePcmBgm` 置 `false` 只是把播放交回旧播放器；**已经注册进调度器的 BGM voice 仍在 PCM 流里继续发声**（实测 `voices=1`、缓冲永不静音，探针永远看不到静音基线）。
2. 正确顺序：
   1. `usePcmBgm = false`（用 `SerializedObject` 改，**保留** `BackgroundMusic` 实例、`PcmAudioService`、`PcmAudioOutput`——保留实例是必须的，否则 `PcmSfx.Play` 会回落 `PlayOneShot`，测到的就不是 PCM 路径）；
   2. `PcmAudioService.Scheduler.Reset()`（丢掉 BGM 事件）；
   3. `PcmAudioOutput.StopAllVoices()`（停掉已绑定的 voice）；
   4. 反复等到出现 **连续 3 块全 0**（实测 `voices=0 / quietBlocks=3`）。
3. `PcmAudioService.usePcmSfx` 必须为 `true`。
4. 全程保持编辑器/Game 视图在**前台**：后台会把音频回调从数十次/秒降到约 3 次/秒（§3.4），测出来的就不是管线延迟。

### 2.5 触发与采样流程

探针脚本 `.codex_tmp/edge_latency_probe.cs`（任务收尾时删除），每轮：

1. 先等缓冲回到静音（最多 200 帧），保证接下来的边沿属于本次触发；
2. `PressKey(Space)` → 下一帧 `ReleaseKey(Space)`，触发一次跳跃；
3. 依次捕获随后的 **2 次** `PcmSfx` 调用（起跳、落地）：等 `PcmSfx.LastCallRealtimeSeconds` 变化 → 记录 `clip 名 / 是否走 PCM / 触发时间戳 / 触发时块序号 / missing / pending`；
4. 若 `LastCallUsedPcm == false`（回落旧路径）→ 该样本标记作废；
5. 等 `LastEdgeBlockIndex > 触发时块序号`（超时 300 帧），命中后按 §2.2 公式算延迟；
6. 有效性判据（代码里实际的）：`missingDelta == 0 && pendingDelta <= 1`；
7. 等 60 帧让本次声音放完，再进入下一轮；
8. 按 clip 名归类（`player_jump*` → 起跳；`lands*` / `chomp` / `player_bounce*` → 落地），输出每次的原始读数与每类的 min / median / max。

探针默认跑 5 次按键，同时打印隔离状态行与收尾的健康读数（`callbacks / allocBytesPerCallback / missing / dropped / restarted / maxCallbackMs`）。

### 2.6 怎么跑（REPL）

```bash
# 1) 打开场景进 Play：World2-ThreeEasyPieces
# 2) 载入探针类（域重载后必须重新载入，比如每次重新进 Play）
./Packages/com.lambda-labs.unity-repl/repl.sh -f .codex_tmp/edge_latency_probe.cs
# 3) 跑 5 次按键测量（REPL 会把 IEnumerator 驱动到结束再返回结果）
./Packages/com.lambda-labs.unity-repl/repl.sh -e 'EdgeLatencyProbe.Run(5)'
```

注意：编辑器窗口若不在前台，先把它激活（此前用的是 `powershell AppActivate`），否则回调会被节流，读数没有意义。

## 三、实测数据

### 3.1 管线自身健康（全部采样期间）

| 读数 | 实测 | 说明 |
| --- | --- | --- |
| `MissingCachedFrames` | 0 | 没有缺块 |
| `DroppedCommandCount` | 0 | 没有丢命令 |
| `RestartedVoiceCount` | 0 | 没有宽限期重发 |
| `CallbackAllocatedBytes` | 0 | 音频回调零分配，探针没污染测量 |
| `MaximumCallbackMilliseconds` | 1.1–1.6 ms | 远小于块时长（16 ms / 42.7 ms） |
| `PendingCommandCount` | 无堆积（增量为 0 或负） | `Start` 命令在下一块就被排空 |

⇒ **没有"命令丢失 / 重发 / 缺块 / 回调超时"这类代码级延迟。**

### 3.2 更正：Unity 请求的块大小不是固定的

| 状态 | 块大小 | 折算 |
| --- | --- | --- |
| 常态 | 768 帧 | 16.0 ms |
| 音频系统追赶时 | 2048 帧 | 42.7 ms |

⇒ 之前记录里「Unity 固定按 2048 帧取块」「前台约 47 次/秒」的说法**不成立**：与 2048 帧对应的回调量级是 23–25 次/秒，与 768 帧对应的是 60 次/秒量级。块大小随音频系统状态变化，这正是本报告改用绝对时间戳 + 块内帧索引的原因。

### 3.3 触发 → 首次写进 DSP 缓冲（**归因待补**，见 §5）

块大小按当时请求值标注（16.0 ms = 768 帧，42.7 ms = 2048 帧）：

| 类别 | 样本（ms） | 当时块大小 | 可信度 |
| --- | --- | --- | --- |
| 起跳 `player_jump*` | 74.3 / 81.0 / 152.4 | 16.0 ms | 74–81 一档最接近"纯管线延迟"（约 4–5 块） |
| 起跳 `player_jump*` | 777 / 778 | 42.7 ms | 高度可疑（见 §5） |
| 落地 `lands*` | 16.1 | 16.0 ms | 可用 |
| 落地 `lands*` | 216.3 / 320.9 | 未逐条标注 | 可疑（见 §5） |

同一时段 `pending` 无堆积、`missing=0`，说明这些数字**不是**命令积压或缺块造成的。高值样本（150 ms 以上、以及 42.7 ms 块对应的 700 ms 量级）**很可能是探针抓到了下一个声音（落地）的边沿**——这正是 §5 要修的方法缺陷。

### 3.4 回调速率：前台 vs 后台（解释 300–500 ms 的来源）

| 状态 | 音频回调速率 | 现象 |
| --- | --- | --- |
| 编辑器 / Game 视图在前台 | 数十次/秒（768 帧块约 60 次/秒量级） | `startPlayhead = 0`，命令下一块即被排空 |
| 编辑器在后台 / 被重负载应用抢占 | 约 3 次/秒 | 命令环堆积（实测 `pending` 涨到 17），音效等几百毫秒才出声 |

⇒ 用户报告的「300–500 ms」在**音频回调被饿死**的环境下可复现（不是代码路径丢了命令）。

### 3.5 早期真实路径探针的结论（已被 §3.2 修正版取代）

真实起跳路径上曾测到：`startPlayhead = 0`（调度不晚）、voice 首次渲染的播放头 `2048 帧`、`missing = 0`。当时据此得出的"管线延迟 = 一个 2048 帧块 = 42.7 ms"现在应改述为：**管线延迟 = 一个 Unity 当前请求的音频块**，常态是 16.0 ms、追赶时 42.7 ms。

## 四、当前能确认的结论

1. **PCM 管线本身没有几百毫秒级的延迟**：无丢命令、无缺块、无重发、回调零分配且耗时 1.1–1.6 ms；命令在下一个回调块就被消费。
2. **管线延迟的量级 = 一个音频块 + 块内偏移**：常态块 16.0 ms 下实测最接近的一档是 74–81 ms（4–5 块，含块内偏移与调度抖动）。
3. **300–500 ms 属于音频回调被节流的环境效应**：后台约 3 次/秒、命令环堆积，可稳定复现。
4. **尚不能确认**：起跳/落地各自确切的 min/median/max。当前探针的边沿归属有缺陷（§5），高值样本的来源未定；必须修掉归属问题后重测才能下结论。
5. **尚未测量**：段 ④（输出缓冲 + 设备），本报告的所有数字都不含这一段。

## 五、当前方法的已知缺陷与修法（下一步）

**缺陷**：边沿判定依赖"上一块是静音"这条全局条件，而锁存本身**不区分是哪个 voice 出的声**。当前一声还在收尾（例如起跳音的尾巴）或两次音效重叠时，条件不成立，锁存不会更新，探针就会**顺延捕获下一个边沿**——很可能来自落地音，于是把"起跳 → 落地"的间隔误当成起跳延迟。这正是 §3.3 里高值样本的来源。

**修法（按 source 归因，约 1 小时）**：

1. 在 `PcmVoiceMixer.Mix` 里锁存"本块**首个真正渲染（采样非缺块）**的 voice 的 `SourceId`、块序号、块内首帧"；
2. 探针只接受 `SourceId == PcmSourceId.FromClip(PcmSfx.LastCallClipName)` 的边沿；
3. 这样即使前一声还在响、两次音效重叠，也能精确量到"这一次"的延迟；
4. 重跑 ≥5 次起跳，给出 min / median / max，并按「是否满足 ≤5 帧」下判定。

> 落地方式与更完整的实时显示方案见 `Docs/ImplementationPlans/PCM音效延迟实时HUD_执行计划.md`：不再按 `SourceId` 归因，而是**按 voiceId 归因**（每次 `Start` 都拿到新 voiceId，天然区分两次触发），并在游戏内实时显示 T0（Start 入队）/ T1（写进 DSP 缓冲）/ Δ。

## 六、端到端 ground truth（含设备缓冲，段 ④）

进程内只能测到"数据写进 DSP 缓冲"，第 ④ 段需要外部测量：

1. 同一会话里录屏 3–5 次起跳，量"画面起跳帧"与"音频波形起始点"的时间差；
2. 减去探针给出的内部数字，得到本机"输出缓冲 + 设备"的经验值（编辑器通常 20–40 ms，构建版 Best latency 通常 5–15 ms）；
3. 结论里必须注明内部数字**不含**这一段，避免把设备延迟算到代码账上。

## 七、复现步骤（给后续验证用）

1. 打开 `Assets/Scenes/Main/World2/Levels/World2-ThreeEasyPieces.unity`，进入 Play；
2. 按 §2.4 完成隔离，自检通过（`voices = 0`、连续 3 块全 0、`missing` 不增长）；
3. 按 §2.6 载入并运行探针，每轮触发一次跳跃，记录起跳与落地两条调用；
4. 按 §2.2 的公式算延迟；`missing` 增长、`pending` 堆积、`LastCallUsedPcm == false` 的样本标记作废；
5. 全程保持编辑器 / Game 视图在前台，并记录回调速率用于识别节流；
6. 需要与构建版对比时，在构建版里重复 1–5，同样保持窗口在前台；
7. 任务收尾按约定清理：退出 Play、`timeScale` 复原、探针脚本随 `.codex_tmp/` 一并删除，除非确认要长期保留读数。

## 八、涉及的工作区改动（均未提交）

| 文件 | 改动 |
| --- | --- |
| `Assets/Common/Scripts/Audio/Pcm/PcmAudioOutput.cs` | 块级非零扫描器 `ScanBlockAudibility` + 边沿锁存 + 只读读数 + `StopAllVoices()` + 早期延迟探针字段 |
| `Assets/Common/Scripts/Audio/Pcm/PcmSfx.cs` | 最近一次调用的时间戳 / clip / 时间轴样本 / 是否走 PCM |
| `Assets/Common/Scripts/Audio/Pcm/PcmAudioService.cs` | 最近一次音效触发的实体 id / 时间轴样本 / 回调序号，`TryGetVoicePlayhead`、`ActiveVoiceCount` |
| `Docs/ImplementationPlans/PCMStreamMixer迁移执行计划.md` | §四「B2 补充」的延迟定位执行计划与测量记录 |
| `.codex_tmp/edge_latency_probe.cs` | 隔离 + 触发 + 边沿测量的探针（任务收尾时删除） |

## 九、实时 HUD 实测（2026-09-22，取代 §3.3 的样本表）

按 `Docs/ImplementationPlans/PCM音效延迟实时HUD_执行计划.md` 实现了游戏内实时 HUD（`Assets/Common/Scripts/Debugging/SfxLatencyOverlay.cs`，默认隐藏、`F8` 唤出、`F9` dump），归因方式从"静音 → 非静音边沿"改为**按 voiceId**，因此 §5 的归属缺陷已消除，§3.3 的样本表作废。

**实测（编辑器前台，`World2-ThreeEasyPieces`，`usePcmSfx = true`）**：

| 样本 | Δ = T1−T0 | 入队→回调开始 | 回调内混音 | 块大小 |
| --- | --- | --- | --- | --- |
| `player_jump4` | 58.0 ms | 57.2 ms | 0.9 ms | 42.7 ms |
| `cannon_fire_monstar2` | 86.0 ms | 85.2 ms | 0.8 ms | 42.7 ms |
| `cannon_fire_monstar3/4` | 75.5 ms | 74.1 ms | 1.3 ms | 42.7 ms |
| `player_jump6` | 2.8 ms | 2.0 ms | 0.8 ms | 42.7 ms |

`MissingCachedFrames = 0`、`CallbackAllocatedBytes = 0`、`RejectedVoiceCount = 0`；Δ 的主体是"等下一个音频回调块"，混音本身只有 1 ms 量级。可听延迟还需叠加块内相位（一次性音效恒为 0，见计划书 §三）与设备缓冲（§6）。

**同一轮发现的新问题（未修复）**：另有一条 `player_jump*` 与一条 `lands*` 完全没有混音记录，退出码为 **3 = Start 入队后还没渲染就被 Stop 抢先**，当时 `PendingCommandCount` 维持在 9–11。即：音频线程落后时，短音效的 `Start` 与 `Stop` 会在同一次 `DrainCommands()` 里被一起消费，voice 一帧都没写就被关掉，表现为**音效整段丢失**（不是单纯变晚）。这与 §3.4 的"回调被饿死"是同一根因的两个后果，修法见实时 HUD 计划书 §八。

## 十、回调节流（2026-09-22 后续测量，待确认）

按 KC063 最简实验场景的测量结果：在这个 Editor 会话里，流式 `OnPcmRead` 回调呈**每约 400 ms 一波的 burst**（间隔 median 400.2 ms，最长空档 402 ms），而同一个设备上的原生 `PlayOneShot` 毫无延迟；主循环 281 fps、`dspTime` 与真实时间 1:1，排除主线程与声卡问题。这条"取货"节奏正是 Space 延迟 200–400 ms 的直接来源。

> 更正：此处曾写"交付帧率 28,250 vs 需要 44,100，持续饿死"，那是用"采样到的块长 × 回调次数"估算的结果。改为在回调内精确累加后实测 **44,046 帧/秒 ≈ clip 采样率的 100%**，**"饿死"结论作废**——平均供给够，问题在取货的时间粒度（400 ms 一波）。

结论、决定性实验（Windows Development Build 复测）与三条修复路径见 `Docs/ImplementationPlans/PCM流式音效回调节流_执行计划.md`。
