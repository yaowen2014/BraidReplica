# Issue #221 执行计划：PCM 输出通道改用 AudioSource + OnAudioFilterRead

日期：2026-09-23
状态：**待确认** —— 用户确认后执行
关联：

- GitHub Issue [#221](https://github.com/yaowen2014/BraidReplica/issues/221)（本计划对应其"方案要点"）
- `Docs/ImplementationPlans/PCM流式Clip隐式缓冲深度_实验记录.md`（400 ms 隐式缓冲的实测与推导）
- `Docs/ImplementationPlans/PCM流式音效回调节流_执行计划.md`（诊断与三条修复路径对比）
- `Docs/ImplementationPlans/PCM音效延迟排查_诊断报告.md`
- `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/ONE_SHOT_LATENCY_CHECK.md`（三路对照实验场景）

## 一、目标

把 `PcmAudioOutput` 的输出通道从"流式 `AudioClip` + `OnPcmRead`"改为"`AudioSource` + `OnAudioFilterRead`"，从而消除 Unity 流式 clip 的 **400 ms 内部前置缓冲**；混音、调度、缓存、时间轴、回溯逻辑保持不变。

实测依据（KC063 三路对照）：

| 路径 | 按键 → 写入 | 节奏 |
| --- | --- | --- |
| 流式 PCM（现状） | 360 ms（单样本） | 每波间隔 median 397 ms |
| 原生 `PlayOneShot` | ≈0 | — |
| `AudioSource + OnAudioFilterRead` | min 1.28 / median 11.99 / max 22.38 ms | 块 1024 帧，47 次/秒，无 400 ms 波 |

## 二、现状与关键约束

现状（`Assets/Common/Scripts/Audio/Pcm/PcmAudioOutput.cs`）：

- `CreateOutput()`（L388）解析输出源：`outputSourceOverride != null ? override : GetComponent<AudioSource>()`，然后创建流式 clip（L405 `AudioClip.Create(..., stream: true, OnPcmRead)`）并赋值；
- 音频线程入口是 `OnPcmRead(float[] data)`（L438），内部依次做：`DrainCommands()` → 读 cache snapshot / transport rate → `PcmVoiceMixer.Mix(...)` → 诊断采样与发布；
- 时间轴与反向标记由主线程 `PublishTimelineSample()`（L355–373）发布，音频线程只读；
- `OnDestroy()`（L375）停止输出源并销毁流式 clip。

关键约束（KC063 实测）：

1. **`OnAudioFilterRead` 只会被"持有该 AudioSource 的同一个 GameObject 上的组件"收到**。第一次实现把 AudioSource 放在子物体、回调写在父物体上，结果是 `filterCallbacks = 0`（完全不触发）。因此回调必须与被使用的 AudioSource 同物体；
2. 音频线程约束不变：零分配、不调用 Unity API、命令环无锁（`Interlocked` / `Volatile` 用法沿用现状）；
3. 该 GameObject 上不应有其它正在发声的 AudioSource——filter 收到的是"该物体上 AudioSource 混音后的块"，我们整块覆写，会把同物体的其它音源一起吃掉。现有 prefab 里 PCM 输出用的是**独立子物体** `PcmStreamSource` 的 AudioSource（`outputSourceOverride`），这一点天然满足，但改造后需要在代码/文档里明确；
4. **音量语义待验证**：现在 `outputSource.volume = masterGain`（0.25，L401）。改成 filter 后，我们整块覆写数据——如果 `volume` 是在 filter **之前**生效，masterGain 将被覆写掉，导致响度升高约 4 倍。必须在第 0 步实测确认，再决定 masterGain 放哪里。

## 三、改造设计

1. **新增桥接组件** `Assets/Common/Scripts/Audio/Pcm/PcmFilterReadBridge.cs`：
   - 一个只做转发的 `MonoBehaviour`：`private void OnAudioFilterRead(float[] data, int channels) => output.FillOutputBlock(data, channels);`
   - 运行时由 `PcmAudioOutput.CreateOutput()` 用 `outputSource.gameObject.AddComponent<PcmFilterReadBridge>()` 挂到**输出源所在物体**上（不改场景/prefab，不需要手拖）；
   - 避免重复添加：先 `GetComponent` 再 `AddComponent`。
2. **`PcmAudioOutput` 改造**：
   - 把 `OnPcmRead` 的主体原样搬进新的 `public void FillOutputBlock(float[] data, int channels)`（供桥接调用，也便于 EditMode 用合成块直接测混音输出）；
   - `CreateOutput()` 里把流式 clip 换成**极短静音 clip**（`AudioClip.Create(name, sampleRate, OutputChannels, sampleRate, false)`，1 秒静音，非流式，约 384 KiB），`loop = true` 保持不变；静音 clip 只是让 source 一直"在播"，不构成缓冲；
   - `OnDestroy()` 改为销毁静音 clip（保留停止 source 的行为）；
   - 处理 `channels` 不等于 `OutputChannels` 的情况（单声道时左右求平均），与 KC063 探针一致。
3. **回退开关**：新增 `[SerializeField] private bool useFilterReadOutput = true;`。关闭时走原来的流式 clip 路径（保留 `OnPcmRead` 与 `streamClip` 代码），这样可以在同一个场景里 A/B、也可快速回滚；确认稳定后可单独提交删除旧路径。
4. **不动的部分**：`IPcmVoiceOutput` 接口、`PcmVoiceScheduler`、`PcmVoiceMixer`、`PcmSourceCache`、`PcmTimelineTransport`、`PcmSfx`、`BgmPcmVoicePlayer`、`PcmAudioService` 的调用序列一律不改。`HasDedicatedSource`、`DspBufferFrames`、`CallbackCount`、`TriggerCallbackCount`、`MissingCachedFrames`、`PublishedTimelineSample`、`IsReverseTransport` 等对外读数保持含义。
5. **设备变化**：`PcmAudioService` 在 `OnAudioConfigurationChanged` 里会重建 cache 并把 `sampleRate` 换掉；改造后静音 clip 也要按新的 `sampleRate` 重建并重新 `Play()`（现在的实现是同一条路径，只是 clip 类型变了）。

## 四、执行步骤

### 第 0 步 · 前置验证（约 30 分钟，只改 KC063 临时探针，不动生产代码）

1. **音量语义**：给探针的输出源播放一个已知幅度的测试信号，在 filter 回调里读 `data[0]`，分别在 `volume = 1` 与 `volume = 0.25` 下记录幅值——
   - 若回调**收到**被衰减的数据 ⇒ `volume` 在 filter 之前生效，masterGain 必须移进 mixer（否则改造后响度会变）；
   - 若回调收到的数据与 volume 无关 ⇒ 保持 `outputSource.volume = masterGain` 即可。
2. **回调存活条件**：确认 filter 回调在"编辑器失焦""`AudioListener.pause = true`""音频设备切换"下的行为，记录到 Issue（这决定生产环境是否需要额外兜底）。

### 第 1 步 · 输出层改造（约 2 小时）

1. 新增 `PcmFilterReadBridge.cs`；
2. `PcmAudioOutput`：`OnPcmRead` → `FillOutputBlock`；`CreateOutput()` 按 `useFilterReadOutput` 分支（静音 clip + 桥接 / 原流式 clip）；`OnDestroy` 相应调整；
3. 编译并跑 EditMode 定向用例（`PcmVoiceMixerTests` / `PcmVoiceSchedulerTests` / `BgmPcmVoicePlayerTests`），确认接口层无回归。

### 第 2 步 · 场景内验证（约 1.5 小时）

1. **`World2-ThreeEasyPieces`**（真实游戏路径）：
   - 进 Play，`usePcmBgm = 1` / `usePcmSfx = 1`；
   - 跳跃/落地，读 `SfxLatencyOverlay`：Δ 应从 200–400 ms 量级降到"≤ 一个 DSP 块"；"取货节奏"从每波 ~400 ms 变成每块 ≈ 块长，交付率仍 ≈100%；
   - BGM 正常播放，按住 Shift 回溯时 BGM 与音效都能倒放，松开后恢复；响度与改造前一致（先耳听，再用同一段素材 A/B）。
2. **`KC063_PCMStreamMixerRewind`**（聚合验证场景）：跑一遍迁移计划里既有的前向/回溯读数（`missing=0`、`alloc=0`、`driftSeek`、voice id 稳定等），确认改造没有影响 mixer 的既有行为。
3. **A/B**：用 `useFilterReadOutput` 开关在同一场景来回切，比较延迟与响度（这是保留开关的主要目的）。

### 第 3 步 · 回归与文档（约 1 小时）

1. EditMode 全量（基线 213 条 / 210 通过 / 3 既有失败）；
2. 更新 `Docs/ImplementationPlans/PCMStreamMixer迁移执行计划.md` 的实施进度，把本次改造记为一个阶段；
3. `ONE_SHOT_LATENCY_CHECK.md` 与 `PCM流式Clip隐式缓冲深度_实验记录.md` 补一条"结论已落地到生产路径"的链接；
4. Issue #221 补评论：改造前后的实测对照（游戏内 Δ、KC063 三路对照、响度 A/B、EditMode 结果）。

## 五、验收标准

1. 游戏内 `SfxLatencyOverlay`：跳跃/落地 Δ ≤ 一个 DSP 块（当前 DSP 档位 1024 帧则为 ≤ 21.3 ms）+ 设备缓冲估算；"取货节奏"不再出现 400 ms 波；
2. 功能不回退：BGM 播放/回溯、7 个音效正放与倒放、优先级抢占、逐 voice 增益、`usePcmSfx` 回落 `PlayOneShot` 全部与改造前一致；
3. 质量：响度与改造前 A/B ≤ 1 dB，无爆音/削波；`CallbackAllocatedBytes = 0`；
4. `useFilterReadOutput = false` 时行为与改造前逐项一致（可回退）；
5. EditMode 全量无新增失败；
6. 代码/文档：`PcmFilterReadBridge` 有"必须与 AudioSource 同 GameObject"的注释，执行计划与 Issue 都记录实测数据。

## 六、风险与取舍

1. **音量归属未定**（第 0 步解决）：`outputSource.volume` 与 filter 的先后顺序会直接改变响度，必须先测再改；
2. **同物体约束**：输出源所在物体不能有别的正在发声的 AudioSource，否则会被整块覆写吃掉；现有 prefab 用独立子物体满足要求，但需要在代码注释与文档里写明，必要时在 `CreateOutput()` 里检测并报错；
3. **DSP 档位决定下限**：filter 块 = DSP buffer 长度，当前工程是 `1024 × 4 = 85.3 ms`（设备侧 85.3 ms 对三条路径都生效）。改造后若仍觉得慢，杠杆只有 Project Settings → Audio 的 DSP Buffer Size；
4. **仅 Editor 验证**（用户决定不做构建版对比）：构建版行为需在后续真机验收时复测；
5. **保留旧路径的成本**：`useFilterReadOutput` 双路径会短期增加代码面积与分支覆盖成本，确认稳定后应单独提交删除；
6. 诊断代码（`MixStamp` / `ExitStamp` / `ScanBlockAudibility` / `SfxLatencyOverlay`）仍按"排查阶段不提交"的约定处理，逐步确认去留。

## 七、待确认

1. 先执行第 0 步（音量语义 + 回调存活条件，只动 KC063 临时探针）？
2. 是否保留 `useFilterReadOutput` 回退开关（推荐保留一个迭代周期）？
3. 验证场景是否按"`World2-ThreeEasyPieces` + `KC063_PCMStreamMixerRewind`"两组来跑？
4. 是否顺带把 DSP Buffer Size 调到 Best latency 再验收（会影响三条路径的可听延迟，但不改代码）？

确认项

1. 先执行第 0 步
2. 保留 `useFilterReadOutput`
3. 验证场景按"`World2-ThreeEasyPieces`
4. 不用把 DSP Buffer Size 调到 Best latency 再验收，我后面有需要自己调，现在 Default 挺好的

## 八、执行结果

### 已完成（2026-09-23，全部在 Editor 内；生产代码已改，未提交）

**第 0 步 · 音量语义**：改为"绕开该问题"而不是依赖测量——filter 路径把 `outputSource.volume` 设为 1，并在 `FillBlock` 末尾用 `ApplyMasterGain()` 施加 `masterGain`（在 mixer 的 clamp 之后，因此不可能削波），与旧的"音量挂在 source 上"净电平一致。旧路径仍然由 `outputSource.volume = masterGain` 负责，两条路径互不影响。

**第 1 步 · 输出层改造**（新增 1 文件、改 1 文件）：

| 改动 | 内容 |
| --- | --- |
| `Assets/Common/Scripts/Audio/Pcm/PcmFilterReadBridge.cs`（新增） | 只做转发的 `MonoBehaviour`，`OnAudioFilterRead → PcmAudioOutput.FillOutputBlock`；由输出层在运行时挂到 AudioSource 所在物体 |
| `PcmAudioOutput.CreateOutput()` | `useFilterReadOutput = true`（默认）时：`volume = 1`、创建 1 秒**常驻静音 clip**、`EnsureFilterReadBridge()`；`false` 时保留原流式 clip 路径 |
| `PcmAudioOutput.OnPcmRead` | 变为 `FillBlock(data, OutputChannels, applyMasterGain: false)` 的一行转发（旧路径） |
| `PcmAudioOutput.FillOutputBlock(data, channels)` | 新增公开入口：`FillBlock(..., applyMasterGain: true)`，供桥接调用 |
| `FillBlock(...)` | 原 `OnPcmRead` 主体；`destinationChannels` 参数化（mono 时跳过硬编码为立体声的诊断），`stereoLayout` 门控 `ScanBlockAudibility` / `LatchMixStamps` / `CaptureDiagnosticHistory` |
| `ScanBlockAudibility` | 增加 `channels` 参数（块内首帧索引不再写死 2 声道） |
| `ApplyMasterGain()`（新增） | filter 路径的增益，位于 mix 之后 |
| `OnDestroy()` | 同时销毁 `filterSilenceClip` 与 `streamClip` |

**第 2 步 · 场景内验证**（`World2-ThreeEasyPieces`，DSP buffer 1024 × 4）：

| 项 | 结果 |
| --- | --- |
| 输出回调 | `CallbackCount` 持续增长，块 **1024 帧**（= DSP buffer 长度），`PendingCommandCount = 0` |
| 回调分配 | `CallbackAllocatedBytes = **0**`（全程） |
| 桥接位置 | `bridgeOnSource = True`（挂在 `PcmStreamSource` 子物体上，即输出源所在物体） |
| 音效延迟（enqueue → 首次混音） | `player_jump1` **0.53 ms**、`cannon_fire_monstar3` 3.61 ms、`cannon_fire_monstar2` 14.20 ms（全部 ≤ 一个 DSP 块 21.3 ms；改造前同口径为 58–360 ms） |
| 回调内混音耗时 | 0.22–0.40 ms |
| BGM（运行时临时注入 catalog 路径） | `registered = True`、`cachedBlocks = 2`、voice 5、速率 **48,055 帧/秒 ≈ 48 kHz**（`dspTime` 同步 2.005 s），`timeline` 同步 |
| 回溯 | 按住 Shift：`reverseTransport = True`、`TransportRate = -0.999`、`missing = 0`、`alloc = 0` |
| 回退开关 | `useFilterReadOutput = false`（仅内存切换、未保存场景）：块变回 **768 帧**、`streamClip = KC063_PCM_Stream`、`outputSource.volume = 0.25`、`alloc = 0` —— 旧路径完好，可回退 |

**第 3 步 · 回归**：PCM 相关 EditMode 定向用例 **0 failed / 54 passed**（`PcmVoiceMixer*` / `PcmVoiceSchedulerTests` / `BgmPcmVoicePlayerTests` / `PcmSourceCacheTests` / `PcmTimelineTransportTests` / `BgmCatalogTests`）。全量 213 条本轮未跑。

### 后续清理（用户确认，2026-09-23）

按"只保留 filter-read 改造"的要求，排查阶段的探针读数与游戏内 HUD 已移除：

- `PcmAudioOutput` / `PcmAudioService` / `PcmSfx` / `PcmVoiceMixer` / `PcmVoiceScheduler` 五个文件恢复到 HEAD~1 的干净版本，然后**只重新施加 filter-read 改造**（桥接、`FillOutputBlock`/`FillBlock`/`ApplyMasterGain`、静音常驻 clip、`useFilterReadOutput` 开关）；
- 删除 `Assets/Common/Scripts/Debugging/SfxLatencyOverlay.cs`（运行时自动挂载的延迟 HUD）；
- 保留 KC063 三路对照场景（空格/F/G）、`ONE_SHOT_LATENCY_CHECK.md` 与本系列文档；
- KC063 面板依赖的既有读数（`LastStartedVoiceId` 等）与波形捕获钩子（`SetCaptureSourceId` / `CopyCaptureHistory`）未动。

清理后实测：`callbacks` 持续、`dspBufferFrames = 1024`、`pending = 0`、`missing = 0`、`alloc = 0`、`AverageCallbackMilliseconds = 0.217`；BGM `registered = True` / `cachedBlocks = 2`；回溯 `reverse = True` / `rate = -0.990`；定向 EditMode 54/54 通过。

### 未完成 / 待办

1. 全量 EditMode 跑一次（基线 210 通过 / 3 既有失败）；
2. `KC063_PCMStreamMixerRewind` 场景的既有读数（`missing` / `driftSeek` / voice id 稳定性）复跑；
3. 响度 A/B 需人耳确认（本轮只保证"按构造同电平"：0.25 × clamp 后的混音）；
4. 回调存活条件（`volume = 0` / 编辑器失焦 / `AudioListener.pause`）尚未逐项测；
5. 未提交：`PcmFilterReadBridge.cs`（新）+ `PcmAudioOutput.cs` 改动 + 之前的诊断代码，按约定留工作区。

### 注意（与本次改造无关的既有状态）

`Assets/Common/Resources/Audio/BgmCatalog.asset` 里的 `streamingRelativePath` 已被清空（`git diff` 可见），所以场景里 `usePcmBgm = 1` 时 BGM 会因"streaming source '' is missing"而静默——这是此前为"测量音效时不放 BGM"做的配置，本次验证用运行时临时注入路径完成，未改动该文件。
