# 项目音频迁移到 PCMStreamMixer（voice 模型）可行性分析

日期：2026-09-20
状态：**分析完成，待决策**（尚未确定迁移范围，也未开始实施）

关联文档：

- `ImplementationPlans/音频Voice模型迁移执行计划.md`（KC063 里 voice 模型的实施记录与实测数据）
- `Docs/Audio_VoiceModel_Architecture.md`（voice 模型架构原理）
- `Docs/Audio_Resampling_Basics.md`（变速播放与重采样原理）
- `ImplementationPlans/KC063BGM跳帧杂音诊断与修复方案.md`（KC063 问题的诊断留档）

本文回答一个问题：**能不能把当前项目的音频播放（BGM + 音效）改成基于 KC063 那套 PCMStreamMixer / voice 模型？**

## 结论摘要

| 范围 | 结论 | 理由 |
| --- | --- | --- |
| **BGM** | **推荐迁移**，且现在是成本最低的时机 | 现实现为了"倒放 + 变速"维护了 5 个运行时 clip 与一整套时间映射；迁移后这些复杂度整体消失。关卡场景目前**还没有接 BGM**，属于"选实现"而不是"替换在跑的系统" |
| **音效（58 个）** | **不建议整体迁移** | 迁移面覆盖 12 个 prefab + 11 个脚本 + 编辑器工具，而音效当前**没有回溯需求**，迁移不修任何 bug，只增加风险 |
| **两者关系** | 可以共存、可回退 | 自定义流本质就是"一个 AudioSource + 一个自定义 clip"，普通 SFX 仍是普通 AudioSource，两条都会混进同一条输出 |

## 一、现状盘点（实测）

### 1.1 BGM

| 项 | 现状 |
| --- | --- |
| 实现 | `Assets/Common/Scripts/Audio/BackgroundMusicRewindPlayer.cs`，约 500 行 |
| 运行方式 | 运行时**生成 5 个 clip**：正放、4 倍速、8 倍速、倒放、4 倍倒放、8 倍倒放；再用播放时间映射 + `AudioSource.time` seek + `pitch` 切换 |
| 与回溯的关系 | 实现 `IRewindEntityStateChannel` / `IRewindPostRestore` / `IRewindTimeControlListener`，把 `cumulativePlaybackSeconds` 写进每一帧回溯状态 |
| 资产 | `Assets/Common/Audio/BGM/bgm.wav`：44100 Hz、立体声、16 bit、**9.6 秒**（短循环）；`Assets/Audios/Maps/BGMs/downstream.ogg`：44100 Hz、立体声、**396.87 秒** |
| 接入面 | `Assets/Common/Prefabs/Audio/BackgroundMusic.prefab` 被 **0 个关卡场景**引用，运行时也没有任何代码实例化它 |
| 长曲导入设置 | `downstream.ogg` 为 `loadType: 0`（DecompressOnLoad）+ Vorbis → 一旦加载即 ≈**70 MB PCM 常驻**（396×44100×2ch×2B 估算） |

### 1.2 音效

| 项 | 现状 |
| --- | --- |
| 规模 | 58 个 wav + 1 个 ogg，`Assets/Audios` 合计 16 MB |
| 触发点 | **17 处 `AudioSource.PlayOneShot`**，分布在 **11 个脚本**（PlayerController、EnemyPatrol、KeyPickup、KeyDoor、LevelDoor、DeadlySurface、Collectible、LeverSwitch2D、CannonSpawner、ProjectileCannonSpawner、CloudPlatformCannonSpawner） |
| 承载对象 | **12 个 prefab** 自带 AudioSource（Player、PatrolEnemy、Key、Door、Collectible、Cannon 系列、DeadlySurface、PipePlantEnemy 等） |
| 空间化 | `SfxSpatialProfile`（ScriptableObject，自定义衰减曲线 + spatialBlend）+ `SfxSpatialProfileBinding`；默认档位在 `Assets/Common/Resources/Audio/DefaultSfxSpatialProfile.asset` |
| 回溯 | **完全没有 rewind 逻辑**，属于 fire-and-forget |

### 1.3 全局音频环境

| 项 | 现状 | 含义 |
| --- | --- | --- |
| AudioManager | DSP 缓冲 1024；`RealVoiceCount = 32`、`VirtualVoiceCount = 512` | 当前实时混音上限本来就是 32；但自定义流会失去"虚拟化"这层保护 |
| AudioMixer 资源 | **不存在**（`find Assets -name "*.mixer"` 为空） | 迁移不会丢失 mixer group / snapshot / 效果器 |
| 暂停 | `GamePauseService` 用 `AudioListener.pause = true/false` | 自定义流必须把暂停/恢复当成一次"传输切换"处理 |
| 解码能力 | 已内置 `Assets/Plugins/NVorbis/NVorbis.dll`；当前唯一使用方是 KC063 的 `OggPcmChunkDecoder` | "按块解码 OGG"这半边已经具备 |

## 二、迁移能拿到的收益（以 BGM 为主）

1. **一套播放头取代一大堆补丁**：倒放不再需要"预生成反转音频 + 切 clip + seek + 改 pitch"，而是播放头按 `-rate` 连续推进——真正连续、无接缝。
2. **任意变速**：不再是"只有 4 倍/8 倍有专用 clip"，任何回溯速度都能自动匹配，且不需要额外的加速 clip。
3. **位置语义由近似变精确**：`sourceFrame = 时间轴位置 − 事件起点`；回溯开始/结束自动精确对齐。现实现依赖累计秒数、容差映射（`AudioSeekToleranceSeconds`）与环路检测（`LoopDetectionToleranceSeconds`）。
4. **长曲内存可控**：分块流式 + 常驻块上限，避免"整段解压常驻"。9.6 秒的 BGM 以 float32 常驻只需约 3.7 MB。
5. **停止的是整类问题**：KC063 的"唱片跳帧"杂音在 voice 模型下由构造消除（常态播放期间不移动播放头，`DriftSeekCount` 实测为 0）。

> 补充判断：**"倒放 + 任意变速 + 长曲"这三个需求叠加时，AudioSource 路线没有便宜解法。** 把长曲改成 Streaming 会失去反向 seek（反向 seek 需要重新解码，必然卡顿），而想反向就必须先把整段 PCM 拿到手——这正是当前实现要生成 5 个运行时 clip 的根本原因。

## 三、迁移后必须自己补的能力

| 现在由 Unity 提供 | 自定义流下 | 风险 |
| --- | --- | --- |
| 距离衰减 + 声像（`SfxSpatialProfile` 曲线） | 自己算 `gain = curve(d / maxDistance)` + 等功率声像 | 中：曲线可移植，HRTF / 多声道 / Doppler 需自研（本项目当前未使用） |
| 语音虚拟化（32 实时 / 512 虚拟） | 自己定优先级抢占策略（现有实现只有"抢最旧"） | 中：密集触发时会真的抢掉可听声音 |
| AudioMixer / 效果器 | 自己做 DSP | 低：当前项目没有 mixer 资源 |
| `AudioSource` 的 `time` / `timeSamples` / `pitch` / `loop` / `PlayOneShot` | 自己实现（播放头、速率、循环已在 KC063 实现） | 低-中 |
| 暂停 / 失焦 / 设备切换 | **必须当成一次传输切换**；采样率变化必须重建流 | **高** |
| Profiler 的音频统计 | 只能看自建计数器 | 低 |

## 四、风险清单（按严重度排序）

1. **全有或全无的失效模式（最高）**
   所有音频挤在一条流里，缓存缺块就导致整段静音——KC063 实测出现过 0.4 秒缺口。
   缓解：常驻预解码 + 缺块降级（不打断其它 voice）+ 缺块告警读数。
2. **音频线程是硬实时**
   一次分配就会出现咔哒/GC，一次异常可能导致永久静音。KC063 已把音频线程分配压到 0 B（每次回调实测 `CallbackAllocatedBytes = 0`），但**任何后续改动**（LINQ、装箱、字符串、闭包）都会破坏这个性质。
   缓解：0 分配护栏测试 + 回调内 try/catch + 代码审查规则。
3. **时间轴与音频时钟的耦合**
   实测：编辑器在重活之后会一次性补齐固定步，**单帧时间轴跳变达 615,360 采样（12.8 秒）**，瞬时速率也会漂移。
   必须明确语义为"不跟随跳变、只在传输切换时精确重对齐"，否则会周期性出现重定位跳音。
   KC063 实施中已经踩过三个同类坑：命令通道丢失 `Start`、漂移控制器符号反了（变成正反馈）、seek 连锁。
4. **暂停 / 恢复 / 窗口失焦 / 切换音频设备**
   `GamePauseService` 用 `AudioListener.pause`；编辑器后台运行会让音频停滞后突发补齐。
   这些都必须走"传输切换"路径重新对齐，否则 BGM 会与时间轴失步。设备采样率变化还要重建流。
5. **失去虚拟化保护**
   现在 Unity 允许触发几百个音源而只实时混 32 个；自定义流下超限就是真的抢占。需要按"优先级 + 音量 + 年龄"的淘汰策略。
6. **实验代码不能直接上线**
   KC063 目前是知识验证场景的代码：含诊断 UI（`KC063CannonWaveformDisplay`）、面板（`KC063PcmMixerDiagnostics`）、测试桥钩子、波形抓取、每帧主线程分配（`new PcmCacheSnapshot`、LINQ、命令数组）、StreamingAssets 路径约定、以及在 `Assets/KnowledgeChecks/` 下的归属。
   生产化需要：抽成运行时库、去掉诊断路径、主线程零分配、明确 API 与生命周期。
7. **包体与资源管线**
   播放源要么放 StreamingAssets（重复一份 16 MB 源），要么继续用导入后的 clip + `GetData`（长音频整段常驻）。需要先定"每关音频内存预算"。
8. **单点故障与长期维护**
   全游戏音频都经过自研代码，属于持续维护成本；必须有可回退开关。
9. **音效迁移的工作量（若选全量）**
   12 个 prefab + 11 个脚本 + `SpatialSfxAudioAudit` 等编辑器工具 + 文档同步，且当前收益接近于零。
10. **平台差异（条件性）**
    若将来要出移动端 / WebGL，风险等级上调：float32 PCM 内存、单流解码 CPU 占用、无虚拟化、以及音频中断/焦点切换的平台差异都要单独处理。

## 五、建议路线

### A. 只迁移 BGM（推荐，约 3–5 天）

1. 把 KC063 核心抽成运行时库：`PcmVoiceMixer`（voice 结构 + 混音核心 + 命令队列）+ 一个 `BgmStreamService`，剥掉诊断 UI、测试桥、波形抓取。
2. BGM 建模为事件日志里的**常驻 loop 事件**（`sourceId` + `startTimelineSample` + `loop`），回溯即负 `Rate × TransportRate`。
3. 暂停 / 失焦 / 设备采样率变化 → 统一走"传输切换重新对齐"。
4. `BackgroundMusic.prefab` 换成新实现，保留 `usePcmBgm` 开关可回退到 `BackgroundMusicRewindPlayer`。

验收判据：

| 项 | 判据 |
| --- | --- |
| 常态播放 5 分钟 | `DriftSeekCount = 0`（不发生重定位） |
| 按住 Shift 倒放 | 抓波形无静音段；播放头方向为负、速率随回溯速度变化 |
| 暂停 → 恢复 / 切窗口 / 换音频设备 | 位置仍与时间轴一致（走传输切换重对齐） |
| 音频线程 | 每次回调 `CallbackAllocatedBytes = 0`，无异常 |
| 内存 | 增量 < 8 MB（9.6 秒立体声常驻） |

### B. A + 少数标志性音效纳入时间轴（若需要 Braid 式倒放音效，约 1 周）

只把踩头 / 跳跃 / 开门 / 钥匙 等 **5–8 个**音效写进事件日志，其余保持 `PlayOneShot`。这样"能被听见倒放"的只有玩家最熟悉的几个音，风险与工作量都可控。

### C. 全量迁移音效（不推荐，约 2–3 周）

需要先设计：空间化（距离 + 声像 + 可选 HRTF）、优先级与抢占、包体与内存预算、设备变化策略、以及编辑器工具链同步。建议等路线 A 稳定运行完一个世界之后再评估。

## 六、明确"现在不要做"的事

- 不要把 58 个音效一次性搬进自定义混音器。
- 不要把 KC063 那份实验代码直接接进游戏场景（含诊断 UI、每帧主线程分配、测试钩子）。
- 不要在"缺块降级"和"采样率变化重建流"完成之前把它放进可发布构建。
- 不要为了迁移而先改造 `SfxSpatialProfile` 与 12 个 prefab——那是路线 C 的工作量。

## 七、待决策问题

1. **BGM 的形态**：跨场景常驻一首，还是每关可换曲？决定事件日志的组织方式与资源加载策略（尤其 396 秒长曲是否要分块流式）。
2. **音效是否要倒放**：这决定音效是否要进事件日志，也就是路线 B 与 C 的分界。

## 八、证据与出处

| 结论 | 出处 |
| --- | --- |
| BGM 现实现与 5 个运行时 clip | `Assets/Common/Scripts/Audio/BackgroundMusicRewindPlayer.cs` |
| BGM 未被任何关卡场景引用 | `BackgroundMusic.prefab`（guid `10b894214d713b44e97e44015ed69520`）与播放器脚本 guid `de30d0d8a9063ab4ea6adf007a8dfd8b` 在 `Assets/Scenes/**.unity` 中命中数为 0 |
| BGM 时长与格式 | `ffprobe Assets/Common/Audio/BGM/bgm.wav` → 44100 Hz / 2ch / 16 bit / 9.60 s；`downstream.ogg` → 44100 Hz / 2ch / 396.87 s |
| 长曲整段解压的内存估算 | `Assets/Audios/Maps/BGMs/downstream.ogg.meta` → `loadType: 0`、`compressionFormat: 1`（Vorbis），396×44100×2×2B ≈ 70 MB |
| 音效规模与触发点 | `find Assets/Audios -name "*.wav"` 共 58 个；`rg -n "PlayOneShot" --glob "*.cs" Assets` 共 17 处 / 11 个脚本 |
| 承载音效的 prefab | `rg -l "AudioSource" Assets/Common/Prefabs --glob "*.prefab"` 共 12 个 |
| 音效无回溯逻辑 | `rg -n "IsRewinding" Assets/Common/Scripts` 在音频相关脚本中仅命中 `BackgroundMusicRewindPlayer` |
| 实时/虚拟语音上限 | `ProjectSettings/AudioManager.asset` → `m_DSPBufferSize: 1024`、`m_RealVoiceCount: 32`、`m_VirtualVoiceCount: 512` |
| 无 AudioMixer 资源 | `find Assets -name "*.mixer"` 为空 |
| 暂停走 `AudioListener.pause` | `Assets/Common/Scripts/SystemMenu/GamePauseService.cs` |
| 已有 OGG 解码能力 | `Assets/Plugins/NVorbis/NVorbis.dll`；使用方 `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/Scripts/OggPcmChunkDecoder.cs` |
| 时间轴单帧跳变 12.8 秒 | `ImplementationPlans/音频Voice模型迁移执行计划.md`「实施结果与实测数据」第 5 条 |

## 九、KC063 现有实现的可复用度

| KC063 组件 | 迁移时 | 说明 |
| --- | --- | --- |
| `PcmVoiceMixer.cs`（voice 结构、混音核心、命令环形队列） | **直接复用** | 已含 Hermite 插值、`\|rate\| > 2` 抗混叠、循环回绕、负速率、缺失帧统计 |
| `PcmStreamMixerRewindController.cs`（voice 表 + 命令消费 + 时间轴发布） | 复用并精简 | 去掉诊断快照回读中的非必要部分，保留 seqlock 与计数器 |
| `PcmMixerAudioExperiment.cs`（事件日志 + 活动集 + 漂移控制） | 复用并重构 | 拆出"资源加载 / 缓存调度 / 传输控制"，去掉炮弹专用逻辑 |
| `PcmVoiceMixerTests.cs`（15 个 Edit 用例） | **直接复用** | 连续回调一致性、正负速率、循环回绕、缺失帧、30 voice 求和等 |
| `KC063PcmMixerDiagnostics.cs` / `KC063CannonWaveformDisplay.cs` | 不进生产 | 仅作知识验证与调参工具 |
| 每帧 `new PcmCacheSnapshot` / LINQ / `FindFirstObjectByType` | 需清理 | 主线程稳态零分配是生产化的硬要求 |
