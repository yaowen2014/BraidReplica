# PCM 音效延迟实时 HUD 执行计划

日期：2026-09-22
状态：**已执行（未提交）**——HUD 已实现并自测通过；诊断代码按 `.agent/rules.md` 留在工作区，等结论确认后再决定去留
关联文档：

- `Docs/ImplementationPlans/PCM音效延迟排查_诊断报告.md`（前一轮测量方法与已知缺陷，本计划是它的第 5 节"按 source 归因"的落地）
- `Docs/ImplementationPlans/PCMStreamMixer迁移执行计划.md`（A/B 阶段实施记录）

## 一、目标

让用户**自己在游戏里跳跃**时，实时看到每次音效的三个数字：

1. **T0**：音效触发、`Start` 命令入队的时间点；
2. **T1**：该音效在 `PcmAudioOutput.OnPcmRead` 里完成混音、写进 DSP 缓冲的时间点；
3. **Δ = T1 − T0**：延迟，并按段拆分，便于判断瓶颈。

前一轮测量（见诊断报告）只能靠"静音 → 非静音"的边沿猜归属，两次音效重叠时会把落地音的边沿算到起跳头上。本计划改为**按 voiceId 归因**：每次 `Start` 都会分到一个新的 voiceId（`PcmVoiceScheduler.nextVoiceId++`），所以"这个 voice 第一次产出采样"就是这次音效的 T1，连续跳跃、起跳未放完就打落地也能分清。

## 二、三个时间点的定义与取法

| 点 | 含义 | 取在哪里 | 怎么取 |
| --- | --- | --- | --- |
| T0 · Start 命令入队 | 主线程把 `Start` 命令写进命令环成功的那一刻 | `Assets/Common/Scripts/Audio/Pcm/PcmVoiceScheduler.cs` 的 `StartEventVoice()`，`TryEnqueueVoiceCommand(BuildStartCommand(...))` 成功后 | 记 `Stopwatch.GetTimestamp()`，存进该实体的 `PcmVoiceBinding`（新增 `EnqueuedAtSeconds` 字段）；voiceId 在这里已经确定 |
| T1 · 完成混音并写进 DSP 缓冲 | 该 voice 的**第一个采样被写进本块缓冲**的那一刻 | `Assets/Common/Scripts/Audio/Pcm/PcmVoiceMixer.cs` 的 `Mix()` 写样循环 | 每个 voice 记录"本块内首次写入的帧号"；`PcmAudioOutput` 对每个 voiceId **只锁存第一次** |
| 辅助 · 回调开始 | 音频线程进入本次 `OnPcmRead` 的时刻 | `Assets/Common/Scripts/Audio/Pcm/PcmAudioOutput.cs` 的 `OnPcmRead()` 入口 | 一个时间戳，用来把 Δ 拆成"入队 → 回调开始"和"回调内混音耗时" |

拆分口径：

```
Δ            = T1 − T0
① 入队 → 回调开始 = 回调开始时间戳 − T0
② 回调内混音     = T1 − 回调开始时间戳（正常应在 1 ms 量级）
块内相位      = firstFrameInBlock / SampleRate（一次性音效恒为 0，见 §三 说明）
```

**为什么还要单列"块内相位"**：T1 只表示"数据已经交给 Unity 的音频系统"，而这块缓冲里排在第 `k` 帧的采样，要等设备把这一块按顺序播到第 `k` 帧才出声。所以主观可听延迟约为

```
可听延迟 ≈ Δ + 块内相位 + 设备缓冲（编辑器通常 20–40 ms，构建版低延迟档 5–15 ms）
```

HUD 会把"块内相位"和 Δ 分列显示，避免把设备与相位部分记到代码账上。

## 三、HUD 显示内容

**默认隐藏**：进 Play 时 HUD 不显示，按 `F8` 唤出（再按一次隐藏），`F9` 把当前表格 dump 到 Console 与 `.codex_tmp/sfx_latency_dump.txt`。位置固定在左上角、字号 15–18、米白底深色字（为了玩的时候能一眼扫到）：

```
player_jump4         58.0ms   57.2 / 0.9 /  0.0ms   16.0ms   0  -12
player_jump3         未混音：Start 后被 Stop 抢先
lands2              86.0ms   85.2 / 0.8 /  0.0ms   42.7ms   0   -7
```

- 每行：序号 / 音效 clip 名 / Δ / 三段拆分 / 当时的块大小 / `missing`、`pending` 增量；
- 该 voice 始终没有混音记录时，不再显示"等待混音"，而是给出原因：`起播即越界结束`(1) / `voice 无效`(2) / `Start 后被 Stop 抢先`(3) / `Start 未入队`；
- 底部：最近 20 条里 `player_jump*` 与 `lands*` 各自的 **min / median / max**，以及当前音频回调速率；
- 回调速率 < 20 次/秒时显示红字提醒"窗口可能不在前台"（这是能把 Δ 抬到几百毫秒的环境因素，见诊断报告 §3.4）；
- `F8` 唤出 / 隐藏 HUD；`F9` dump，方便贴回给排查者。

**关于"块内首帧"列**：`Start` 命令是在回调开头被统一排空并生效的，所以新起播的一次性音效总是从本块的**第 0 帧**开始写，这一列通常为 `0.0ms`。块量化带来的等待体现在 Δ 里（等下一个回调块），不要把这列理解成"额外相位"。

## 四、执行步骤（确认后）

### Step 1 · 触发侧记录（约 20 min）

1. `PcmAudioService.TryPlaySfx()` 目前只留"最后一次"的 `LastSfx*` 读数；改成 32 条环形缓冲，每条存 `{entityId, sourceId, clip 名, 时间轴样本, 请求时刻}`。
2. `PcmVoiceBinding` 新增 `EnqueuedAtSeconds`，在 `StartEventVoice()` 入队成功后写入，作为 T0。
3. 队列满导致 `Start` 被拒的分支不写 time stamp（那条不会产生 voice），避免把无效样本喂给 HUD。

### Step 2 · 混音侧记录（约 30 min）

1. `PcmVoiceMixer.Mix()` 增加一组**可选**输出（`ulong[] voiceIds` + `int[] firstFrames`，容量 = `MaxVoices`，由 `PcmAudioOutput` 预分配），只记录"本块内首次写入的帧号"，不改动任何混音行为；不传这组数组时行为与现在完全一致，保证既有 EditMode 测试不受影响。
2. T1 的默认口径是**首帧写入缓冲**，不是"首个非零采样"：落地音开头若有极短静音，用"非零"会把这段算进延迟。HUD 同时算"首个非零"作为附注，两者差异大时说明素材本身有前导静音。
3. `PcmAudioOutput` 把结果写进 32 条环形缓冲 `MixStamp{voiceId, blockIndex, firstFrameInBlock, callbackIndex, stopwatchSeconds}`，并且**每个 voiceId 只锁存第一次**。
4. 回调内保持零分配；每 voice 每块只多一次比较和一次时间戳，对当前 `MaximumCallbackMilliseconds`（1.1–1.6 ms）的影响可忽略。

### Step 3 · 配对与统计（约 20 min）

1. HUD 每帧按 `voiceId` 把 `MixStamp` 与触发记录配对（voiceId 唯一，无需猜边沿）；
2. 计算 Δ 与三段拆分；
3. 无效样本判定：`MissingCachedFrames` 增长、`PendingCommandCount` 堆积、两次回调间隔 > 100 ms（窗口不在前台）——标黄并单独计数，不计入统计。

### Step 4 · HUD 脚本（约 30 min）

1. 新增临时脚本 `Assets/Common/Scripts/Audio/Diagnostics/SfxLatencyOverlay.cs`，用 `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]` 在进 Play 时自动挂到 `PcmAudioService` 所在对象上——**不改场景、不用手动拖组件**；
2. 用 IMGUI（`OnGUI`）绘制，不引入 Canvas / TMP 依赖；
3. 实现 F8 隐藏、F9 dump；dump 用 `File.AppendAllText` 在主线程写，不在回调里做 IO。

### Step 5 · 自测与交付（约 15 min）

1. 先用 REPL 触发 5 次跳跃，确认 HUD 数字与上一轮量级一致（16 ms 块下 74–81 ms 那一档），且起跳 / 落地各自归因正确；
2. 交回给用户：进 Play、自己跳，直接读 HUD；
3. 结果补进 `Docs/ImplementationPlans/PCM音效延迟排查_诊断报告.md`（新增"实时 HUD 实测"小节），替换掉报告 §3.3 里"归因待补"的样本表。

## 五、验收标准

1. 每次音效触发后 1 帧内 HUD 出现对应行，行里的 clip 名与刚触发的音效一致（起跳归起跳、落地归落地，不串行）；
2. 连续两次跳跃、起跳音未播完就落地时，两行仍各自归因正确；
3. 编辑器前台时，`player_jump*` 的 Δ 落在 1 个块 + 混音耗时的量级（16 ms 块下 70–85 ms 一档）；统计给出 min / median / max；
4. 判定口径：可听延迟 ≈ Δ + 块内相位 + 设备缓冲，结论里必须分开写"管线内"和"设备段"，不混为一谈；
5. 探针不得引入回调分配（`CallbackAllocatedBytes` 保持 0），不得改变既有 EditMode 测试结果。

## 六、风险与取舍

1. **HUD 只在编辑器前台准**：后台回调被节流到约 3 次/秒，Δ 会飙到几百毫秒——这本身就是用户最初听到 300–500 ms 的场景，HUD 会明确标注而不是让人误判成代码问题；
2. **不含设备缓冲**：进程内测不到"写进 DSP 缓冲 → 耳朵听到"，需要录屏对比才能补齐（诊断报告 §6 已给出方法）；
3. **诊断代码不提交**：Step 1/2 改的是 `PcmVoiceScheduler` / `PcmVoiceMixer` / `PcmAudioOutput` 三个生产文件，Step 4 是新增临时脚本，全部只留工作区；按 `.agent/rules.md` 的"排查/定位阶段不产生提交"约定，等结论确认后再决定哪些读数随修复一起落地、哪些删除；
4. **素材前导静音**：如果某个音效素材开头自带静音，"首帧写入"与"首个非零"会差出这段长度——HUD 两个都显示，不替用户下结论。

## 七、待确认

1. HUD 位置左上角、中文文案、字号 16–18，是否合适？（可改位置 / 字号 / 是否只显示最近 6 行）
2. 键位 `F8` 隐藏 / `F9` dump 是否可用？（若与其他快捷键冲突请指定）
3. T1 口径默认"首帧写入缓冲"、附注"首个非零"，是否认可？

预计总工作量：**约 1.5 小时**。

## 八、执行结果（2026-09-22）

已按计划实现并自测：

| 步骤 | 落地 | 已验证 |
| --- | --- | --- |
| Step 1 触发侧 | `PcmAudioService` 32 条 `SfxTriggerStamp` 环形缓冲 + `ResolvePendingSfxTriggers()`（Start 入队后回填 voice id 与 T0） | 触发后 1 帧内解析到 voice，一次性音效放完、binding 被回收也不会丢记录 |
| Step 1 T0 | `PcmVoiceBinding.EnqueuedAtSeconds`，在 `PcmVoiceScheduler.StartEventVoice()` 入队成功后写入 | 与 `TracedStartPlayheadFrames = 0` 相互印证 |
| Step 2 混音侧 | `PcmVoiceMixer.Mix` 新增可选 trace 数组（首帧写入 / 首个非零 / 退出码），`PcmAudioOutput` 按 slot 只锁存一次并发布 `MixStamp` 环形缓冲 | 回调零分配（`CallbackAllocatedBytes = 0`），既有 EditMode 调用点无需改动（参数可选） |
| Step 3/4 HUD | `Assets/Common/Scripts/Debugging/SfxLatencyOverlay.cs`，`[RuntimeInitializeOnLoadMethod]` 自动挂载，默认隐藏、`F8` 唤出、`F9` dump | Game 视图截图确认渲染与数据 |
| 顺带修 | 新增 `ExitStamp`（1 越界即结束 / 2 voice 无效 / 3 Start 后被 Stop 抢先）与 `StopCommandVoiceCount`，用于解释"没有混音记录"的行 | 见下 |

**自测数据**（编辑器前台，`World2-ThreeEasyPieces`，`usePcmSfx = true`）：

| 样本 | Δ | 入队→回调 | 混音 | 块 |
| --- | --- | --- | --- | --- |
| `player_jump4` | 58.0 ms | 57.2 ms | 0.9 ms | 42.7 ms |
| `cannon_fire_monstar2` | 86.0 ms | 85.2 ms | 0.8 ms | 42.7 ms |
| `cannon_fire_monstar3/4` | 75.5 ms | 74.1 ms | 1.3 ms | 42.7 ms |
| `player_jump6`（上一轮） | 2.8 ms | 2.0 ms | 0.8 ms | 42.7 ms |

同时 `missing = 0`、`CallbackAllocatedBytes = 0`、`RejectedVoiceCount = 0`。

**回归**：EditMode 定向跑 `PcmVoiceMixerTests` / `PcmVoiceSchedulerTests` / `BgmPcmVoicePlayerTests` / `PcmSfxTests` —— **0 failed / 32 passed**。全量 213 条本轮未跑（前一轮基线为 210 通过 / 3 既有失败）。

**新发现（未修复，需要单独确认）**：同一批样本里有 3 条 `player_jump*`/`lands*` 根本没有混音记录，`ExitStamp` 给出的退出码是 **3 —— Start 入队之后、还没被渲染就被 Stop 抢先**。当时的 `PendingCommandCount` 维持在 9–11：音频线程一旦落后（编辑器不在前台或被重负载抢占），短音效（0.17–0.22 s）的 `Start` 与紧随其后的 `Stop` 会在同一次 `DrainCommands()` 里被一起处理，voice 一帧都没写就被关掉，结果是**音效整段丢失**而不是仅仅变晚。这解释了"有时听起来晚半秒、有时干脆没有"。

候选修法（待确认，不在本次范围）：调度器对"还没有渲染过任何一帧"的 voice 不立即 `Stop`，而是把停止请求推迟到它至少渲染过一次之后，或把 stop 条件从"事件已结束"改成"事件已结束且该 voice 已渲染过"。需要连同 EditMode 用例与 `StoppedVoiceCount` 语义一起评估。
