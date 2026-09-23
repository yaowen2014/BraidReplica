# PCMStreamMixer 迁移执行计划（A + B）

日期：2026-09-20
状态：**实施中** —— §七 决策点已确认；A0 已完成，A1 进行中（见“实施进度”）
修订：**2026-09-21** —— 音效事件表的容量模型改为「内存预算驱动」（默认 4 MiB，服务“单关连续游玩 60 分钟仍可完整回放音效”的目标），取消固定条数上限与按时间窗口裁剪；见 §3.11 与 §七决策 8。
修订：**2026-09-22** —— 补 §3.14「BGM 的源指定（方案 C：场景实例 + `BgmCatalog`）」，并据此更新 A2 / A4、§六 验收矩阵、§七 决策 9 与 §八 工作量。

关联文档：

- `Docs/Audio_PCMStreamMixer_MigrationAnalysis.md`（可行性、风险、建议路线——本计划的上游依据）
- `音频Voice模型迁移执行计划.md`（KC063 里 voice 模型的实施记录与实测数据）
- `Docs/Audio_VoiceModel_Architecture.md`（voice 模型架构原理）
- `Docs/Audio_Resampling_Basics.md`（变速播放与重采样原理）

## 实施进度

| 阶段 | 状态 |
| --- | --- |
| A0 抽库 | ✅ 已完成（`bb48451`）：4 个纯逻辑文件移入 `Assets/Common/Scripts/Audio/Pcm/`；KC063 Play 34 s 读数 voices=1 / seek=0 / missing=0 / alloc=0 / dropped=0 / rate=1.000 |
| A1 生产运行时 | ✅ 已完成（`PcmAudioOutput` 更名 + `PcmSourceCache` / `PcmTimelineTransport` / `PcmVoiceScheduler` 四个生产组件）：23 条 Edit 用例（含主线程零分配与缺块降级断言），EditMode 198 条 195 通过 / 3 既有失败，KC063 场景 Play 36 s 读数与 A0 基线逐项一致 |
| A2 BGM 组件 | 🟡 进行中：`BgmPcmVoicePlayer` 已实现（常驻短循环 + `usePcmBgm` 开关 + 复用 `PcmAudioOutput` 的时间轴/回溯速率），前向播放实测 voices=1 / missing=0 / alloc=0 / blocks=1 / 无 seek，EditMode 202 条 199 通过 / 3 既有失败；`BgmCatalog` 解析在 A4、长曲流式在 A5、淡入淡出待 B0 的 SetGain |
| A3 双实现 A/B 对比 | 🟡 客观项已完成：KC063 场景内独立 rig 实测（前向 6 s → 按住 Shift 回溯 7 s → 松开 6 s → 强制重对齐），回溯期 `reverse=True / rate=-0.996`、播放头 375081→260259 连续反向、每次传输切换恰好 +1 次 transport seek、`driftSeek=0`、同一 voice id（无重启）、`missing=0`、`alloc=0`；主观听感对比（与旧路径同段试听）留待 A4 接关卡后用 `usePcmBgm` 开关人工确认 |
| A4 接入关卡与 BGM 源指定 | 🟡 已完成接线：`BgmCatalog`（mapId/scenePath 解析 + 四条 Edit 用例）、`Assets/Common/Resources/Audio/BgmCatalog.asset`（`world2_three_easy_pieces` → `Audio/BGM/downstream.ogg`，StreamingOgg）、`BackgroundMusic.prefab` 加上 `PcmAudioOutput` + `BgmPcmVoicePlayer`（`usePcmBgm` 默认关闭）、`World2-ThreeEasyPieces` 放入实例、校验器 `Tools/Braid Replica/Audio/Validate Bgm Catalog` 通过（1 条 1 警告：流式源待 A5 落到 StreamingAssets）；主观听感与流式播放待 A5 |
| A5 长曲流式 BGM | 🟡 已实现并部分验证：`downstream.ogg` 复制到 `Assets/StreamingAssets/Audio/BGM/`；解码器 `OggPcmChunkDecoder` 与生产适配器 `OggPcmSourceDecoder` 移入 `Assets/Common/Scripts/Audio/Pcm/`（KC063 复用同一实现）；`BgmPcmVoicePlayer` 支持流式源（块 30 s、预取余量 5 s、常驻 2 块 = 60 s 窗口、双向预取），并按计划采用"首块就绪再建 voice"。实测：前向 6 s / 回溯 8 s / 恢复 6 s 三段 `blocks=2`、`missing=0`、`alloc=0`、无 drift seek，单块解码约 183–237 ms（8× 回溯下每块 3.75 s 预算内，余量约 18×），`decodeReq` 随方向切换推进（2→3→4）证明双向预取生效；**待做**：-2/-4/-8 档回溯、曲首↔曲尾跨块回绕、多分钟连续播放与主观听感 |
| B0 混音核心扩展 | ✅ 已完成：每声道增益（`PcmVoice.GainLeft/GainRight`，未设置时保持原单声道行为）、`PcmVoiceCommandKind.SetGain` + 调度器侧节流（`TryUpdateVoiceGain`，epsilon 抑制）、抢占策略改为"最低优先级 → 最旧"且**不允许抢占同等或更高优先级**（`PcmVoiceMixer.TrySelectSlot`，被拒的 Start 计入 `RejectedVoiceCount`），BGM 注册为 `SoundEntityTimeline.BgmPriority`；新增 5 条 Edit 用例，EditMode 211 条 208 通过 / 3 既有失败 |
| B1 7 个音效事件化 | ✅ 已完成：① `PcmAudioService`（每关一份）持有 output + 一个 scheduler + 一个 cache + transport，负责每帧管线与切换重对齐；② `PcmSfx.Play(...)` 统一入口，**每关开关默认关**，关闭/无服务/无法解码时回落 `PlayOneShot`；③ `PcmSpatialGain` 复刻 profile 距离衰减与声像并冻结进 `SoundEntity.GainLeft/GainRight`，11 个触发点已替换（`PlayerController` 跳跃/落地/踏跳/攀爬踩杀/踩头击杀、`KeyPickup`、`KeyDoor`、`LevelDoor`、`LeverSwitch2D`、三个炮台 spawner），其余 51 个保持原路径；④ 事件日志升级到 **β 语义**：id 由 `(sourceId, startTimelineSample)` 派生（重复追加去重）、回溯结束继续前进时**分叉丢弃**未来记录、**4 MiB 内存预算**回收最旧并告警（替换原 60 秒窗口）。EditMode 213 条 210 通过 / 3 既有失败。**待做（属 B2/B3）**：打开 `usePcmSfx` 后的响度 A/B（≤1 dB）与倒放听感 |
| B2 倒放语义验证 | 🟡 客观验证通过（并修掉一个真 bug）：原先分叉丢弃在**回溯开始**那一帧就执行，把"正要倒放经过"的 SFX 记录提前删掉（探针表现为 SFX 永远拿不到播放头、`started=4/stopped=3`）。按计划改为**只在回溯结束、继续播放时**执行（回溯方向由 `transportRate < 0` 判定）。修复后实测（`World2-ThreeEasyPieces`，`usePcmSfx` 临时打开、真实 clip 走 `PcmSfx.Play`）：正放 0.4 s `playhead=19200`（=0.4 s×48 kHz）→ 按住 Shift 回溯 1.8 s `playhead` 递减到 0 并在退到事件起点后自动停用（`playheadDelta=-19200`，即完整倒放了一遍）→ 松开 Shift 后重新进入事件、`playhead=36480` 再次触发；全程 `missing=0 / alloc=0 / 无 reclaim`。**待做（需人耳）**：7 个音效逐项听感确认（倒放与画面同步）与响度 A/B ≤1 dB |
| B3 验收与文档 | ⏳ 未开始（含 A5 遗留长测：-2/-4/-8 档回溯、曲首↔曲尾跨块回绕、多分钟连续播放） |

### B2 补充：PCM 音效延迟定位（2026-09-22）

#### 执行计划（待确认）：起跳/落地的“触发 → 首次写进 DSP 缓冲”延迟测量

目标：量出 `World2-ThreeEasyPieces` 里**起跳音**与**落地音**从触发到“`OnPcmRead` 的 `data` 首次出现非 0 采样”的毫秒值，给出每类的 min/median/max，并把延迟拆成可解释的三段。测量代码全部只留在工作区，不提交。

**第 0 步 · 隔离环境（对应修正 ①）**

1. 只关 BGM 的**源**，不动实例：Play 模式下用 `SerializedObject` 把 `BgmPcmVoicePlayer.usePcmBgm = false`；`PcmAudioService.usePcmSfx = true` 保持打开。**保留 `BackgroundMusic` 实例、`PcmAudioService`、`PcmAudioOutput`**，否则 `PcmSfx.Play` 会回落 `PlayOneShot`，测到的就不是 PCM 路径。
2. 自检（不通过就停止）：`CallbackCount` 持续增长；`ActiveVoiceCount == 0`；连续 ≥3 块全 0（说明没有残留声音）。
3. 全程保持编辑器/Game 视图在前台，并同时打印 `CallbackCount` 速率（用于识别节流）。

**第 1 步 · 探针（对应修正 ②③）**

在 `PcmAudioOutput` 末尾（`OnPcmRead` 收尾处）加一个**块级非零扫描器**（预分配、无 LINQ、零分配）：

1. 扫描 `data`，取首个 `Mathf.Abs(x) > 1e-4f` 的采样索引；记录 `(callbackIndex, firstNonZeroSampleIndex, peakAbs)`；
2. 记录**上一块是否全 0**（用于污染判定）；连续 2 块非零才认为“真正开始”，避免 denormal 误判；
3. 对“按 source 判定”复用现有捕获通路：触发前 `SetCaptureSourceId(sourceId)`，用 `CopyCaptureHistory()` 判断这次非零是不是**该音效自己**的贡献（`player_jump*` 与 `lands*`/`chomp` 各自一套）；
4. 新增只读读数：`TryGetLastBlockAudibility(out long callbackIndex, out int firstNonZeroSample, out float peakAbs, out bool previousBlockSilent)`；
5. 自检：探针不得引入分配（`CallbackAllocatedBytes` 必须仍为 0）。

**第 2 步 · 触发与记录（对应修正 ②③）**

探针脚本（`.codex_tmp/`，收尾删除）：

1. 固定节奏：每 1.6 s 触发一次 Space，共 8 次（不用真随机，便于统计抖动）；
2. 每次触发前记录 `triggerCallbackCount`、`triggerTimelineSample`、并确认 `PcmSfx.LastCallUsedPcm == true`（否则本次作废）；
3. 触发后等到该类音效的捕获贡献非零（超时 1 s）；记录
   `延迟 = (非零块序号 − 触发回调序号) × 块时长 + 块内首个非零采样索引 / 采样率`；
4. 有效样本条件（任一不满足即作废并重测）：`previousBlockSilent == true`、`MissingCachedFrames` 增量为 0、`PendingCommandCount` 未堆积、`DroppedCommandCount == 0`；
5. 起跳/落地分别统计：靠 `PcmSfx.LastCallClipName` 区分（起跳 `player_jump*`，落地 `lands*`/`chomp`）；
6. 输出：每类 min/median/max，以及三段构成（触发→命令入队帧数、入队→首次非零块的回调数、块内偏移 ms）。

**第 3 步 · 端到端 ground truth（对应修正 ④）**

内部测得的只是“触发 → 首次写进 DSP 缓冲”，**不含输出/设备缓冲**：

1. 同一次会话里录屏 3 次起跳，量“画面起跳帧”与“音频波形起始点”的差值，和内部数字相减，得到本机“缓冲 + 设备”经验值（用于校验那条“+40 ms”假定）；
2. 若暂时不录屏，则结论中显式标注“不含输出/设备缓冲”，并注明编辑器通常 20–40 ms、构建版 Best latency 通常 5–15 ms。

**第 4 步 · 判定标准与产出**

1. 预期（2048 帧块）：触发→入队 ≤1 帧；入队→首次非零块 ≤1 块；块内偏移 0~块时长 ⇒ 合计 **40–60 ms**；把 Project Settings → Audio 调到 Best latency 后预期降到 **6–10 ms** 量级；
2. 若实测远大于块时长：立即看 `CallbackCount` 速率与 `PendingCommandCount`，按“音频回调被节流”结论处理（属环境问题，不改代码）；
3. 产出（**均不提交**）：探针脚本、`PcmAudioOutput` 的诊断读数、本节内容与测量结果表；等用户确认修复方案后，再决定哪些读数随修复一起提交、哪些删除。

用户报告"换成 PCM 的音效比动作晚 300–500 ms"。按要求先测量定位（只加探针、不改行为），在 `World2-ThreeEasyPieces` 用真实素材经 `PcmSfx.Play` 触发 3 次，记录：触发时刻的音频回调序号、Start 命令携带的播放头、该 voice 首次真正出声的回调序号与播放头、以及 BGM 漂移读数。

| 场景 | 读数 |
| --- | --- |
| 编辑器窗口**在前台** | 每次 `startPlayhead = 0`（voice 从 clip 起点开始，调度不晚）、首次出声 `firstRenderPlayhead = 2048 帧 = 0.043 s`、`pending` 1–14、`restarted`/`rejected` 0；BGM 漂移在 −0.007~+0.105 s 之间，`bgmRate` 一度顶在 +1.5% 上限 |
| 编辑器窗口**在后台** | 音频回调计数 339 → 349（约 **3 次/秒**，前台时同一段时间是 6299 → 6309，约 **47 次/秒**）、`pending` 涨到 17、SFX 要等几百毫秒才被排空 ⇒ **可复现用户的 300–500 ms** |

**结论**：PCM 管线自身的延迟是"1 帧调度 + 最多一个回调块（实测 2048 帧 ≈ 43 ms）"，与 KC063 的既有限制一致；300–500 ms 出现在**音频回调被饿死**的场景（编辑器后台被节流时实测 3 次/秒），此时 Start 命令只能在 ring 里等，加上音频落后时间轴 0.1–0.2 s，主观上就是"音效晚半秒"。
**补充测量（真实起跳路径，2026-09-22）**：在 `PlayerController` 第 393 行（起跳执行帧）触发的 `PcmSfx.Play` 上记录触发时刻，并在音频回调里跟踪该 voice 的播放头：

| 次 | `startPlayhead` | `firstRenderPlayhead` | 音频回调是否健康 | 结论 |
| --- | --- | --- | --- | --- |
| #0 | 0 fr（0 ms，从 clip 开头开始） | 2048 fr = **42.7 ms** | 是（`pending=7`、回调序号与触发一致） | **端到端 ≈ 42.7 ms ≈ 2–3 帧，满足"5 帧以内"** |
| #1/#2 | 0 fr | 未再渲染（`pending` 涨到 9、回调序号停在 139） | 否（音频回调被饿死） | 命令只能在 ring 里等 ⇒ 主观上几百毫秒 |

即：**管线自身延迟 = 一个 Unity 请求的音频块（实测 2048 帧 ≈ 42.7 ms）**，voice 从 clip 开头开始、`missing=0`、无重启；而"400 ms 以上"只在音频回调被饿死时出现（编辑器非前台/被其它重负载应用抢占时实测回调从 47 次/秒掉到 3 次/秒）。要压掉那 42.7 ms 的块粒度，正确的杠杆是 Project Settings → Audio 的 DSP Buffer Size / 延迟档位（实测 Unity 对 streamed clip 按 2048 帧取块），而不是内部 20 ms 的 chunk 常数。

修复方向按此分两类：① 环境/设置（试听时保持编辑器或 Game 视图在前台；真机 build 不受节流；必要时把 DSP/缓冲设成低延迟）；② 代码侧兜底（把 `InternalChunkMilliseconds` 20→10 ms 减少最坏等待；如需进一步压缩，可给新建 SFX voice 加可配"前导"，代价是吃掉 clip 开头的同等时长）。

**更正（2026-09-22，以 `Docs/ImplementationPlans/PCM音效延迟排查_诊断报告.md` 为准）**：改用 `Stopwatch` 绝对时间戳 + 块内帧索引复测后确认——Unity 请求的块大小**不固定**（常态 768 帧 = 16.0 ms，音频系统追赶时 2048 帧 = 42.7 ms），故上文"固定按 2048 帧取块""前台约 47 次/秒"的表述作废（与 2048 帧对应的是 23–25 次/秒）；`pending` 涨到 9、回调序号停在 139 那两条读数的成因也已重新归因为"编辑器未在前台"，详细方法与数据见该报告。

## 一、范围

| 阶段 | 范围 | 状态 |
| --- | --- | --- |
| **A** | BGM 走 voice 模型，替代 `BackgroundMusicRewindPlayer` 的"5 个运行时 clip + 时间映射 + 回溯状态通道" | 本次执行 |
| **B** | 7 个标志性音效进入时间轴事件日志，获得真正连续的倒放音效 | 本次执行 |
| **C** | 58 个音效全量迁移 | **不在本次范围**，A+B 验证通过后再评估（前置条件见第五节） |

明确不做：把音效全量搬进自定义混音器；把 KC063 实验代码（诊断 UI / 每帧主线程分配 / 测试钩子）直接接进游戏。

## 二、继承的设计定案（来自分析文档，不再重新讨论）

| 项 | 取值 | 作用 |
| --- | --- | --- |
| 常态播放 | **不移动播放头** | 连续播放期间不产生任何跳样 |
| 漂移收敛 | 比例速率控制 `rate = 1 + drift/(2s × transportRate)`，上限 ±1.5% | 常态收敛手段，听不出来 |
| 漂移测量 | 0.5 秒低通 | 过滤时间轴整帧量化与快照延迟造成的锯齿 |
| 时间轴跳变 | 单帧 > 1 秒视为跳变，累加成偏移量并从音频时钟扣除 | 音频不跟随 Unity 补固定步造成的跳变 |
| 传输切换 | 回溯开始/结束、暂停/恢复、失焦、采样率变化 → **无条件重对齐** | 位置一致性的唯一保证 |
| seek 静默窗 | 0.5 秒（只抑制漂移 seek） | 防止 seek 连锁 |
| 硬边界 | 20 秒（最后手段） | 只在病态情况下重新定位 |
| voice 启动宽限 | 0.5 秒（丢失/被抢占后重发） | 命令丢失只会延迟发声，不会静音 |
| 命令通道 | 无锁 SPSC 环形队列，容量 1024，满则下一帧重试 | 不静默丢命令 |
| voice 上限 | 32（对应 30 音源 + 2 余量） | 与 AudioManager 的 `RealVoiceCount = 32` 一致 |
| 音频线程 | 零分配 / 零锁 / 零 I/O / 零日志；回调整体 try/catch，异常时填静音并计数 | 硬实时约束 |
| 缺块处理 | **降级输出，绝不等待、绝不在回调里补数据** | 缺块只丢内容，不破坏同步 |

## 三、本工程特有的关键决策（已按仓库实测数据给出推荐值）

### 3.1 回溯历史深度由内存预算决定（原「600 秒」口径已作废）

> **2026-09-20 更新（Issue #210 已执行）**：`rewindDurationSeconds` 与 `BufferCapacity` 已被**删除**，回溯深度改由 `rewindMemoryBudgetMiB`（默认 128 MiB）决定，**不再有时间上限**（实测 26.5 分钟历史仍可退到关卡第 0 帧；128 MiB ≈ 79 分钟，见 `回溯整关历史执行计划.md` §九）。KC063 知识验证场景改用 `rewindMemoryBudgetMiB = 2`。
>
> 本节以下关于"600 秒"的描述保留为**改造前**的状态记录；音频侧的结论在 **2026-09-21 修订**为：不再跟随 `OldestTimelineFrameId` 裁剪，而是与 `TimeRewindManager` 同构——**唯一上限是自己的内存预算**（音效事件表默认 4 MiB，服务“单关 60 分钟”目标），超预算按最老端回收并告警（见 3.11）。

`Assets/Common/Prefabs/Systems/TimeRewindManager.prefab` → `rewindDurationSeconds: 600`。

配置来源核对（2026-09-20）：该值**只在预制体上**，44/45 个场景引用这个预制体，**没有任何场景覆盖它** → 游戏内实际生效 600 秒。注意两处容易混的值：

| 来源 | 值 | 说明 |
| --- | --- | --- |
| `TimeRewindManager.prefab` | **600 s** | 游戏关卡实际生效值（`BufferCapacity = 600 / 0.02 = 30,000 帧`） |
| `TimeRewindManager.cs` 字段默认值 | 10 s | 只在"手工挂组件、不经预制体"时生效——所以 600 是**配置**而不是代码保证 |
| KC063 场景（builder 设置） | 30 s | 知识验证场景，不要与游戏值混用 |

另外，`600 秒`是**容量上限**，实际能回溯多久还受两件事限制：① 进入关卡后已游玩的时间（刚进关卡只有几秒历史）；② 它计的是**仿真时间**（FixedUpdate 帧数），主线程卡顿时帧比墙钟走得慢（KC063 实测启动阶段时间轴落后真实时间约 4.4 秒）。上面这段是**改造前**的口径；Issue #210 之后画面侧已改为内存预算驱动，音频侧同样改成内存预算（默认 4 MiB），二者不再靠"秒数"对齐。

含义：

- 事件表**不设时间保留范围、也不按回溯窗口裁剪**：保留多久完全由**内存预算**决定（默认 **4 MiB**，见 3.11）。按“单关 60 分钟”目标、最坏 5 个事件/秒估算，3600 × 5 × 64 B ≈ **1.15 MB**，4 MiB 有 3.6× 余量（可支撑 60 分钟 @ 约 18 次/秒）。
- 倒放时播放头会沿整段历史持续回扫，**解码吞吐必须能跟上最大回溯速率**，这一点在 3.2 里算。
- 两笔预算相互独立：画面侧 128 MiB（帧快照）+ 音效事件表 4 MiB；BGM 的 PCM 滑动缓存是第三笔（KC063 现行 2 × 30 s 块 ≈ 20.2 MiB，见 A5）。

### 3.2 资源策略：短循环常驻，长曲流式（分两步）

| 资产 | 时长 | float32 立体声常驻 | 结论 |
| --- | --- | --- | --- |
| `Assets/Common/Audio/BGM/bgm.wav` | 9.6 s | ≈ 3.7 MB | **全常驻**（零缺块风险） |
| `Assets/Audios/Maps/BGMs/downstream.ogg` | 396.9 s | ≈ 70 MB | 不可常驻，必须分块流式 |
| 整关 60 分钟历史全常驻（假如） | 3600 s | ≈ 1.27 GB | 不可能，只能滑动窗口 |

推荐（已按决策 1/2 调整）：

1. **短循环（≤ 30 秒）走全常驻**：加载时一次性解成 float32 常驻，彻底消除缺块风险（当前口径下没有这类资产，但接口保留）。
2. **长曲走分块流式**（本轮必须做，见 A5）：块 30 秒 + 双向预取 + 缺块降级；先实测解码速率与 8 倍回溯吞吐（PCM 需求 ≈ **3.07 MB/s**）。
3. 预取余量按墙钟而非固定秒数定义：`余量采样 = 墙钟余量 × |rate| × 采样率`（KC063 已有的做法），保证任何速率下都有相同的墙钟反应时间。

### 3.3 采样率与设备变化

- 源是 44100 Hz，设备是 48000 Hz。**重采样放在加载期**（主线程），不要放在音频线程。
- 加载到"设备当前采样率"（`AudioSettings.outputSampleRate`），并实现 `AudioSettings.OnAudioConfigurationChanged`：采样率变化 → 重建流、重新加载、按时间轴重对齐。
- 不要依赖"设备永远是 48 kHz"。

### 3.4 代码归属：抽成共享运行时，KC063 变成消费方

把三个**纯逻辑/通用**文件从知识验证目录移动到生产目录（保持类名与 GUID 不变，因此场景与 prefab 引用不受影响）：

| 文件 | 从 | 到 |
| --- | --- | --- |
| `PcmVoiceMixer.cs` | `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/Scripts/` | `Assets/Common/Scripts/Audio/Pcm/` |
| `PcmStreamCacheModel.cs` | 同上 | 同上 |
| `PcmStreamMixerRewindController.cs` | 同上 | 同上 |
| `SoundEntityTimeline.cs`（含 `SoundEntity`、`SoundEntityKind`、`IsActiveAt`） | 同上 | 同上 |

KC063 继续引用这些类型（全局命名空间、同一程序集），因此**知识验证场景仍然可运行**，而生产代码不再依赖 `Assets/KnowledgeChecks/`。

### 3.5 B 阶段需要两处混音核心扩展

| 扩展 | 原因 | 影响面 |
| --- | --- | --- |
| **每个声道独立增益**（`GainL`/`GainR`，或 `Pan`） | 音效是空间音效（`spatialBlend = 1`），需要在主线程算好距离衰减与声像后下发 | `PcmVoice` 加字段、`PcmVoiceMixer` 逐声道乘增益、加 Edit 用例 |
| **voice 优先级**（Start 命令带 `Priority`） | 音效数量上来后必须有抢占策略，且 **BGM 不能被抢占** | 抢占顺序改为"最低优先级 → 最旧"；加 Edit 用例 |

空间化统一放在**主线程**每帧计算（距离增益 + 声像），音频线程只做混音——这也是 Unity 自己的做法，避免在硬实时线程里做坐标运算。

### 3.6 跨场景与生命周期

- `TimeRewindManager` **不是** `DontDestroyOnLoad`（每关一份，来自 `Assets/Common/Prefabs/Systems/TimeRewindManager.prefab`）。
- 因此 BGM/音频服务**按"每关一份"起步**；"跨场景常驻一首 BGM"留到明确需要时再做（届时可挂在 `LevelTransitionManager` 这类常驻对象上）。
- BGM 的源指定方式（哪一关播哪首）见 3.14：由关卡场景里的 `BackgroundMusic` 实例 + `BgmCatalog` 目录资产共同决定。

### 3.7 回退开关

`BgmPcmVoicePlayer` 与旧的 `BackgroundMusicRewindPlayer` **并存于同一个 prefab**，由序列化开关 `usePcmBgm` 决定启用哪个，默认 **false**（即默认仍走旧路径）。验证通过后再由你确认打开。

### 3.8 空间位置与增益的归属（回答"SoundEntity 要不要带位置"）

**结论：`SoundEntity` 不带位置对象引用，也不承担空间计算。** 它必须保持"时间轴上的纯记录"这一性质（能在整段回溯历史里被重放、可复制、无生命周期依赖）；一旦持有 `Transform` 或对象引用，就会出现"对象销毁/池化复用后引用失效"和"同一记录在不同时刻算出不同结果"两个问题。

三层职责划分：

| 层 | 是否含位置 | 职责 |
| --- | --- | --- |
| 事件日志 `SoundEntity` | 只含**纯数据** | 何时播、播什么源、多长、基础增益、空间模式、位置快照 |
| 主线程空间锚点表（新增） | 含 `Transform` / 位置 | 只对**当前活跃**的 voice 每帧算距离衰减与声像 |
| 音频线程 `PcmVoice` | 只含增益（B 阶段起为左右声道增益） | 混音；**不做任何坐标运算** |

`SoundEntity` 需要新增两个纯数据字段（构造签名会变，调用点 `AddEvent` / `PcmSfx.Play` 要同步改）：

| 字段 | 说明 |
| --- | --- |
| `SpatialMode`（`None` / `Fixed` / `Follow`） | `None` = BGM/UI；`Fixed` = 门、开关、钥匙等静态物；`Follow` = 敌人、炮台、移动平台等会动的源 |
| `AnchorPosition`（`Vector2`） | 触发瞬间的位置快照，仅用于"锚点对象不存在时"兜底 |

`Gain` 的语义明确为**基础增益**（不含距离衰减）；最终 voice 增益 = `Gain × distanceGain`，并按声像分配到左右声道。

混音侧的扩展（原 3.5 的补充）：

1. `PcmVoice` 与 Start 命令增加 `GainL` / `GainR`（声像）；
2. 新增 `PcmVoiceCommandKind.SetGain`，用于播放期间更新增益/声像，**带节流阈值（建议 0.5 dB）**，避免每帧为每个 voice 发命令。

空间计算的约定：

1. **监听者 = 主相机**（`AudioListener` 挂在相机上），相机是正交 2D，因此用 **XY 平面距离、忽略 Z**；不要用屏幕距离或 orthographic size 换算。
2. 距离与声像用与 `SfxSpatialProfile` **完全相同的参数与曲线**（`spatialBlend` / `minDistance` / `maxDistance` / 自定义 rolloff 曲线），`spatialBlend` 在"单声道全量"与"按声像分声道"之间线性插值——这样响度才与旧路径一致（B1 验收判据 ≤ 1 dB）。
3. **回溯期间直接重算**：回溯时世界状态本身就是历史状态，锚点当时的位置就是"当时的位置"，衰减自然一致，不需要特殊分支；仅当锚点对象已被销毁或未重建时回退到 `AnchorPosition` 快照。
4. 锚点表**只保留活跃事件**，避免整段历史里的数千条记录各自持有 `Transform`。

分两步落地，压低复杂度：

1. **层次 1（B1 先做）**：触发瞬间算一次增益并冻结进 `SoundEntity.Gain`（等价于 `SfxSpatialProfile` 的输出）。满足"按位置算音量"，日志保持纯数据、无新表、无每帧命令。代价是播放期间玩家跑远音量不更新——对 0.2–0.7 秒的短音效不可辨。
2. **层次 2（B2 按需启用）**：只给确实需要跟随的源（炮台、移动平台、持续音）打 `Follow`，启用锚点表 + `SetGain` 命令；静态物保持 `Fixed` 快照。

这样即使层次 2 出问题，也不会影响已通过验收的 7 个短音效。

### 3.9 `SoundEntityKind` 的用途边界

现状（KC063）：`SoundEntityKind` 只有 `Bgm` / `CannonFire` 两个取值，**没有任何运行时逻辑依赖它**——

- 唯一的生产用途是统计（`RetainedCannonEventCount` 喂给诊断面板）；
- BGM 的隔离靠的是"独立字段 `bgmEntity` + 不进 `eventLog`"，不是靠 `Kind`；
- 剪枝 `PruneEventLog` 只看时间与数量，不看 `Kind`。

因此本计划规定：

1. **`Kind` 只作可观测性用途**（统计、日志、调试窗口分类）；生产代码中**禁止用 `switch (Kind)` 决定行为**。
2. 行为策略一律用显式字段表达：`Loop`（是否常驻）、`Priority`（能否被抢占）、`SpatialMode`（空间行为）。
   理由：类别与策略不是一一对应——静态门与移动平台同属音效但空间模式不同；BGM 与持续环境音都可能循环但优先级不同。
3. 生产化时把 `CannonFire` 泛化为 `Sfx`（或 `OneShot`），`Bgm` 保留；改动点约为枚举定义 + 5 处引用 + 2 个测试用例。

替代方案（若希望业务侧完全不出现这个概念）：删除 `Kind`，语义完全由 `Loop` / `Priority` / `SpatialMode` 覆盖；代价是以后"按类别统计或分组"需要另找键。选择见第七节决策点 6。

### 3.10 音频与时间回溯系统的关系（对"用现有 TimeRewind 实现 SoundEntity 回溯"建议的评估）

来源：`临时需求.md`（2026-09-20 的建议）——让 SoundEntity 复用现有时间回溯：逐帧记录 `IsExist` 生命周期与播放头；回溯期间不写回播放头，仅在速率/方向变化时按当前帧记录对齐。

**结论：原则采纳，实现方式修正。**

采纳的部分：

1. **一套历史语义**：帧 id 与**分支丢弃**统一由回溯系统定义，音频不再自己维护保留时长——这同时消除了 3.1 里"`eventLogRetentionSeconds` 必须与 `rewindDurationSeconds` 手动对齐"的隐患。*（2026-09-21 修订：音频事件表的保留长度改由自身内存预算决定，见 3.11；继承的只是"帧 id 时钟"与"分叉丢弃"。）*
2. **`IsExist` 是合适的生命周期表达**：音效"出生 True / 播完 False"本就是布尔状态；而且其中多数可由已有实体状态的翻转推导（见下表）。
3. **回溯期间不写回播放头、只在传输切换时对齐**：这与已验证的 `TransportSeek` 语义完全一致，直接采纳。

修正的部分：

1. **播放头不逐帧快照。** 它是派生量（`播放头 = 时间轴位置 − 事件起点`，漂移由控制器收敛）。逐帧记录会：① 冗余（起点已知即可计算）；② 把漂移控制产生的历史抖动固化，某次恢复时用它会把抖动重新注入；③ 与"不写回播放头"自相矛盾——记录的绝大多数帧根本不会被用到。
2. **音效不注册为"可 materialize 的回溯实体"。** 现有捕获粒度是"每帧 × 每个已注册实体 × 每个通道 → 一份 payload"，且动态实体需要 `IRewindEntityFactory` 才能在回溯时重建（`TimeRewindManager` 的 materialize 路径）。整段历史下的量级对比（示例口径：3,000 个音效 / 600 秒）：

   先说口径：**不能按"并发数 × 全部帧"估**（那会把 1 秒以内的音效当成常驻），而应按"每个声音存活的那几十帧"估（1 秒 @50 Hz ≈ 50 帧）。但按后者重算，量级仍远大于稀疏方案，原因是三条机制：

   - **对比基准是关键帧基线，不是上一帧**：存储的是"相对该段关键帧的绝对值"（`CollectChannelsDifferentFromBaseline`，注释原文 *payload is absolute value relative to its segment keyframe*），所以一条通道**一旦与基线不同就会每帧持续写入**，直到下一个关键帧刷新基线（`keyframeIntervalFrames = 120` = 2.4 秒）。
   - **每个声音有两个通道**（`IsExist` + `playhead`），两条都写；音效播完后 `IsExist = false` 与"创建时的基线"仍不同 → 仍每帧写，最多 120 帧。
   - **关键帧是"所有已注册实体的完整快照"**：关键帧分支遍历全部 live 实体、每个实体全通道各写一份。若采用"永久注册 + `IsExist` 通道"的形态，已注册实体数会随会话累积增长。

   | 项（3,000 个音效 / 600 秒，平均 1 秒/个，2 通道） | 公式 | 记录数 |
   | --- | --- | --- |
   | 存活期 delta（`playhead` 每帧变） | 3,000 × 50 帧 × 2 通道 | 300,000 |
   | 播完后到下次关键帧的残留 | 3,000 × 平均 60 帧 × 2 通道 | 360,000 |
   | 关键帧完整快照 | 250 个关键帧 × N（N 随会话增长） | ≈ 375,000 |
   | **合计** | | **≈ 100 万条** |
   | 稀疏事件（β 方案） | 每个声音 1 条 | **3,000 条**（60 分钟 @ 5 次/秒时为 **18,000 条 ≈ 1.15 MB**） |

   若改成"每个声音注册/注销"以避免关键帧全量项，成本约为每声音 50×2 + 2 条生命周期 ≈ 102 条 → 3,000 个 ≈ 30 万条（仍是稀疏方案的约 100 倍），而且需要工厂。

   比数字更硬的一条：`RewindEntity` 是 **MonoBehaviour**（注释原文 *Marks one logical GameObject as the unit of rewind identity and lifecycle*），捕获路径还要读 `entity.gameObject.activeSelf`——把音效注册为回溯实体，等于**每个音效一个 GameObject 加上生命周期 / materialize 机制**，在每秒数个音效的量级下不现实。此外捕获循环对每个已注册实体、每个通道**每帧都 `new byte[]`**（不论是否变化），GC 压力同样随已注册实体数增长。
3. **音频走"派生参与者"通道，而不是状态通道。** 系统里已有两处现成入口：`IRewindPostRestore.SynchronizeRewindDerivedState()`（恢复后回调）与 `IRewindTimeControlListener`（回溯开始/结束）。旧 BGM 组件同时用了状态通道与派生同步，新方案**只用派生通道**。

推荐形态（一套语义 + 零快照负载）：

```text
时间回溯系统（只有一套：帧 id / 裁剪 / 分叉）
├─ RewindGlobalTimeline：游戏状态快照（不改动）
└─ 音频服务：注册为「零快照负载的派生参与者」
    ├─ IRewindTimeControlListener → 回溯开始/结束 = 传输切换（重对齐的唯一发生点）
    ├─ IRewindPostRestore         → 恢复后重同步（需要时）
    ├─ 播放头：永远推导，绝不快照
    └─ 事件记录：一张按 frameId 索引的稀疏表
        └─ 生命周期：分支丢弃继承回溯系统（DiscardAfter）；保留长度由音频侧内存预算决定（不另建时间窗口）
```

记录形态二选一（本轮默认 β）：

| | α：可推导优先 | β：稀疏事件兜底（**推荐默认**） |
| --- | --- | --- |
| 做法 | 可推导的音效由"状态翻转"推导，只有不可推导的才记录 | 7 个音效统一记录一条稀疏事件（按 frameId 索引；生命周期见 3.11） |
| 优点 | 额外存储几乎为零；与游戏状态天然一致 | 实现简单、无覆盖漏洞、无隐式耦合 |
| 代价 | 需处理多帧恢复合并、幂等、映射集中维护；通道字段语义变化会静默影响音效 | 多一份记录（60 分钟 @ 5 次/秒 ≈ 18,000 条 / 1.15 MB，可忽略） |
| 建议 | 作为后续可选演进（当记录量真正成为问题，或需要与状态严格一致时） | **本轮采用** |

可推导性清单（留作将来切 α 的依据）：

| 音效 | 可推导来源 | 结论 |
| --- | --- | --- |
| 落地 | `PlayerController.RewindState` → `isGrounded` False→True | 可推导 |
| 抓梯开始/结束 | 同上 → `isClimbing` 翻转 | 可推导 |
| 拾取钥匙 | `KeyPickup.RewindState` → `isCollected` 翻转 | 可推导 |
| 开门 | `KeyDoor.RewindState` → `isOpen` 翻转 | 可推导 |
| 拉杆开关 | `LeverSwitch2D.RewindState` → `currentDirection` / `hasBeenUsed` | 可推导 |
| 踩头击杀 | 无对应状态通道（`PatrolEnemy` 未生成 RewindState） | **必须记录** |
| 炮台发射 | 由定时/触发驱动，无状态通道 | **必须记录** |

若将来启用 α，实现注意点：

1. 恢复是"每物理步可能多帧"（8 倍速 = 每步 8 帧）→ 必须处理跨帧合并与顺序，否则会漏翻转或重复触发；
2. 翻转只给"起点"，终点靠源长度 → 对循环音、被提前终止的音不适用（那时才需要真正的状态通道）；
3. "翻转 → 音效"的映射必须**集中登记**，不能散落在恢复代码里（否则通道语义一变，音效会静默失效）；
4. 必须**幂等**：来回扫动会反复观察到同一翻转，同一事件 id 只能入集一次；
5. 覆盖不全：`PatrolEnemy`、炮台等没有状态通道的实体只能靠记录。

### 3.11 稀疏事件记录（β）的实现细节

回答"事件记录放在哪里、何时回收、分叉怎么处理"。

**存放位置：不放进 `RewindHistoryStore`，而是音频侧的一张按帧 id 有序的小表；“何时该丢”由两条规则决定——分叉丢弃继承回溯系统，容量回收由音频侧内存预算（默认 4 MiB）触发。**

不塞进 `RewindHistoryStore` 的三个理由：

1. 帧记录是"每实体 × 每通道 → payload"，要塞进去就得为音频挂 `RewindEntity`（MonoBehaviour），并牵连关键帧全量快照（量级见 3.10）；
2. store 的通道语义是"**绝对相对关键帧基线**"，一条通道一旦偏离基线就会每帧重复写（最多 2.4 秒），而事件记录需要的是"稀疏、只写新增"的语义；
3. 我们只需要它的**帧 id 时钟与分叉语义**（这两样用两个已公开的边界值就能拿到：`CurrentTimelineFrameId` 与 `OnRewindTimeControlEnded`），保留长度则由音频侧自己的内存预算（默认 4 MiB）决定，不必借用它的存储形态与窗口裁剪。

**数据结构**

```csharp
public readonly struct PcmSoundEventRecord
{
    public readonly ulong Id;               // 由 (SourceId, StartFrameId) 派生 → 幂等
    public readonly ulong SourceId;         // 读哪份 PCM
    public readonly long  StartFrameId;     // 起点，使用回溯系统的帧 id 时钟
    public readonly long  SourceFrameCount; // 源长度（帧）
    public readonly int   SourceChannels;
    public readonly float BaseGain;         // 3.8 层次 1：已含距离衰减的冻结值
    public readonly float GainL, GainR;     // 3.8 层次 2 才需要（声像）
    public readonly int   Priority;         // B0 的抢占策略
    public readonly SoundEntityKind Kind;   // 仅统计
    public readonly SpatialMode SpatialMode;// 3.8 层次 2 才需要
}
```

存储：**可增长数组（倍增）+ head 游标 + count**，**按 `StartFrameId` 单调递增**（事件只在时间前进时追加；回溯后继续前进时新事件的起点仍然更大，单调性保持）。每个元素即上面的 `PcmSoundEventRecord`，约 64 B（去掉 `SoundEntityKind` 后 56 B）。**没有固定条数上限**：容量由内存预算换算（默认 **4 MiB** ≈ 65,536 条 @ 64 B，见本节末尾），二分查询只在 `[head, count)` 上做。

**帧长度与活跃判定**

- `samplesPerFrame = round(Time.fixedDeltaTime × outputRate)`（本工程 = 960）
- `frameLength = ceil(SourceFrameCount / samplesPerFrame)`（0.415 秒的炮弹 = 21 帧）
- **精确判定用采样**：`IsActiveAt` 比较的是"当前采样 < 起点采样 + SourceFrameCount"（避免 20 ms 的帧量化误差）；帧长度只用于**缩小扫描窗口**
- 消费方式：**游标优先 + 二分兜底**（两种等价做法，成本都不是瓶颈）：
  1. **游标（主路径）**：把每条记录看成"在起点 +1、在终点 −1"的**区间事件**，维护游标（正向递增、回溯递减）。时间轴每移动一帧，只处理"被跨过的那些事件"（典型 0–1 条）→ 加入 / 移出活跃集并下发 Start / Stop。**摊还 O(1)**，与历史长度无关。
  2. **二分 + 窗口（兜底）**：时间轴**跳跃**时（实测出现过单帧跳 12.8 秒）或档位一次跨多帧，游标不再连续，必须在当前帧重建一次活跃集——二分定位窗口 `[当前帧 − maxEventFrames, 当前帧]` 再逐条判定。
  3. 无论走哪条，**精确判定都用采样**（`当前采样 < 起点采样 + SourceFrameCount`），帧只用于定位。
  4. **离开**也可以只查绑定表（`voiceBindings`，≤ voice 上限 30 条）跑同一个区间判定：为假即 `Stop` 解绑。这一条同时覆盖"越过终点"和"回溯到起点之前"。
  5. **长音不进这张表**：若某事件长度超过 `maxEventFrames`（持续环境音、循环音），按"常驻事件"单独持有（同 BGM 的处理方式），否则它会长期滞留在窗口里。`maxEventFrames` 取**设计上限**（例如 2 秒 = 100 帧），不是全表最大值。
- **窗口大小 `maxEventFrames` 是怎么定的**：窗口就是"按起点排序的帧范围" `[当前帧 − L, 当前帧]`，而 `L = 表里允许的最长事件长度`。推导：活跃要求 `起点 ≤ now < 起点 + 长度`；若表内所有记录长度 ≤ `L`，则活跃记录的 `起点 ≥ now − L`，因此活跃记录必落在该窗口内。所以**窗口大小由"最长事件"决定**，是"不遗漏任何活跃记录"的最小安全窗口。
  - 用全局常量 `L` 而不是"每条记录各自的长度"：后者无法给出单一二分边界，会退化成全表扫描。
  - 实测（`Assets/Audios` 全部 58 个 wav）：24 个 < 0.5 s、18 个 0.5–1 s、10 个 1–2 s、**6 个 ≥ 2 s**（都是 `got_piece_*`，最长 4.55 s）。B 阶段的 7 个音效里最长约 **1.72 s**（`lever_*_on`），其余 ≤ 1.48 s → 取 **`L = 2 秒 = 100 帧`**。
  - 若将来把 `got_piece_*`（最长 4.55 s）也纳入，`L` 必须提到 **5 秒 = 250 帧**，窗口内候选数按比例增长（5 次/秒时约 25 条）——仍属微秒级，但这就是"长音不进表 / 走常驻路径"这条规则的来历。
  - **正确性依赖不变量：进表的每条记录长度必须 ≤ `L`**。否则会出现"起点在窗口外但仍活跃"的漏检（音效不响）。做法：插入时校验，超长则改走常驻路径并告警；Debug 构建加断言。
  - 窗口的两个边界作用不同：**下界（`now − L`）用于排除不可能活跃的记录**（正确性相关），**上界（`now`）用于提前结束扫描**（有序表的优化；回溯时表里会有"起点在未来"的记录，靠它跳过）。
- **为什么不是"记录 birth 与 death 两条事件"**：死亡在绝大多数情况下是**派生**的（`end = start + 长度`），写成两条只是把同一信息存两份、条目翻倍（3,000 → 6,000），换来的额外表达力只有"被游戏逻辑提前终止"这一种情形。所以保持**一条记录 = 一个声音**（`StartFrameId` + 源长度，游标按"起点加入 / 终点移出"消费）；若将来真出现被提前终止的音效（门关停环境音、载具销毁停引擎音），给记录补一个显式 `EndFrameId` 字段即可，不必改成两条。
  对照：回溯系统对**实体**的生死确实用 `Created / Destroyed / Deactivated` 事件——因为实体的生死由游戏逻辑决定；而音效"播完"是时长派生的，这是两者的本质区别。
- **二分成本与窗口条数（含估算口径）**：
  - 二分步数 = `⌈log₂(记录数)⌉`，与记录数几乎无关：

    | 记录数 | 比较次数 |
    | --- | --- |
    | 300 | 9 |
    | 3,000 | 12 |
    | 30,000 | 15 |
    | 300,000 | 19 |
  - 窗口内条数 ≈ `触发速率（次/秒） × maxEventFrames（秒）`。`maxEventFrames = 2 秒` 时：

    | 触发速率 | 窗口内条数 |
    | --- | --- |
    | 0.5 次/秒 | 1 |
    | 1 次/秒 | 2 |
    | 5 次/秒 | 10 |
    | 20 次/秒 | 40 |
  - 注意两件事：① 这个条数只是"每帧要被看一眼"的数量（每条 2–3 次比较），**真正新建 voice 的只有"新进入活跃集"的 0–1 条**；② 它与 §3.1 的"最坏 5 个事件/秒"口径要对齐——按那个口径应是 **约 10 条**，不是 0–5 条（早期草稿里的 0–5 对应 0–2.5 次/秒，已修正）。
  - 量级：单帧约 `12 + k×3` 次 `long` 比较（k = 10 时约 42 次），亚微秒级；60 fps 下每秒约数微秒 CPU。相比之下 KC063 现在每帧的 `new PcmCacheSnapshot` / LINQ / 命令数组构造是每秒数 MB 分配与 GC 压力——**两者差三到四个数量级，所以查找代价不是选型理由**。
  - 这两个数字都**可由实测替换**：在 `PcmSfx.Play` 里统计触发次数、在窗口扫描循环里统计条数（均值与最大值），在真实关卡跑 1–2 分钟即可得到该关的真实分布。
**生命周期（两条，全部来自回溯系统已公开的边界）**

| 时机 | 动作 | 依据 |
| --- | --- | --- |
| 回溯结束、继续前进（**分叉丢弃**，语义必需） | 丢弃"起点帧 > 当前帧"的记录 | `IRewindTimeControlListener.OnRewindTimeControlEnded` + `CurrentTimelineFrameId` |
| 超过内存预算（**回收 + 告警**） | 从最老端按帧区间批量回收（一次裁到预算 90%），累计计数并写一次 Warning / 玩家提示 | 与 `TimeRewindManager` 同构（`rewindMemoryBudgetMiB` 的做法） |

**注意**：不再有"时间前进时按 `OldestTimelineFrameId` 裁剪窗口"这一条。去掉它的代价只是表里会留一些"画面已经回不到"的旧记录（查询用的 `[now − L, now]` 窗口永远匹配不到它们），换来的是与画面侧完全同构的模型：**唯一上限 = 内存预算**。

**关于"能重放多久"**：音频事件表**不设独立时间上限、也不跟随回溯窗口**，唯一上限是内存预算（默认 **4 MiB**，可配）。按“单关连续游玩 60 分钟”的目标定值：

| 峰值触发速率 | 60 分钟需要 | 4 MiB（≈65,536 条 @64 B）是否够 |
| --- | --- | --- |
| 5 次/秒 | 18,000 条 ≈ 1.15 MB | 够（3.6× 余量） |
| 10 次/秒 | 36,000 条 ≈ 2.3 MB | 够 |
| 18 次/秒 | 64,800 条 ≈ 4.15 MB | 临界 |
| 36 次/秒 | 129,600 条 ≈ 8.3 MB | 不够（约 30 分钟处开始丢最老） |

- **换算公式**：`预算 = 目标秒数 × 实测峰值速率 × 安全系数 × 每条字节数`（每条 64 B，去掉 `SoundEntityKind` 后 56 B）。接入 A/B 时在真实关卡用探针统计 1–2 分钟的峰值触发速率，再按此回填。
- **为什么默认 4 MiB 而不是 20 MiB**：60 分钟 @ 5 次/秒只要 1.15 MB，20 MiB 是约 5 倍浪费；4 MiB 同时覆盖了"20 次/秒这种密集关卡"，且只占画面侧 128 MiB 预算的 1/32。
- **与画面侧的对应关系**：画面 128 MiB 实测可退到关卡第 0 帧约 79 分钟，音效 4 MiB 覆盖 60 分钟 @ 约 18 次/秒——两边都能覆盖 60 分钟关卡，不会出现"画面回得去、声音回不去"。
- **回收实现**：按帧区间批量丢（head 游标 O(1) 前进，**禁止**逐条 `RemoveAt(0)`——`TimeRewindManager` 就是因为这个才改成按段批量回收），一次裁到预算 90%；保留 `RetainedBytes` / `DroppedEventCount` / `WarningCount` 统计口径，作为验收读数。

**幂等与确定性 id（最容易踩的坑）**

- 今天的实现用 `nextEventId++`（序号）分配 id：回溯分叉后重新经过同一位置时，重建的事件会拿到**不同的 id**，同一逻辑事件被当成两条（重复播放、重复记录）。
- β 形态改为**由起点派生的确定性 id**：`Id = 派生(SourceId, StartFrameId)`。重复追加天然去重（写入前先查 id），分叉后重建的结果与原分支一致。

**与 KC063 现有实现的差异清单**

| 项 | 今天（KC063） | 迁移后（β） |
| --- | --- | --- |
| 时钟 | `StartTimelineSample`（采样） | `StartFrameId`（帧 id）；换算：帧 × samplesPerFrame = 采样 |
| 保留 | `eventLogRetentionSeconds = 60`（自己配） | 唯一上限是**内存预算**（默认 4 MiB，可配）；不按时间窗口裁剪 |
| 分叉 | 无处理 | 回溯结束时丢弃"起点帧 > 当前帧"的记录 |
| id | `nextEventId++`（序号） | 由 `(SourceId, StartFrameId)` 派生（幂等） |
| 容量 | 无上限（会一直增长） | 内存预算 4 MiB + 超预算回收最老 + 告警 |
| 结构 | `List<SoundEntity>` 线性遍历 | 可增长数组（倍增）+ head 游标，按 `StartFrameId` 有序 + 二分查询窗口 |
| BGM | 独立字段，不进表 | 不变 |

**注意：迁移只改"怎么找活跃集"与"生命周期归属"，不改"怎么判定"**——两者的活跃判定都是同一句区间包含（`起点 ≤ 当前 < 起点 + 长度`）。当前 KC063 的实现就是"每渲染帧对全表线性扫描 + 区间判定 + 绑定 diff"，只是 N 只有几十条所以不用二分；迁移后 N 会上万条（60 分钟 @ 5 次/秒 ≈ 18,000 条），才需要换成"游标优先 + 二分兜底"。

**为什么这仍然不是"第二套历史系统"**：这张表只记住三件事——① 哪个声音在哪个帧开始；② 播什么源、多长、基础增益；③ 支持幂等查询。它不保存历史状态，也不自己决定"什么时候该删"（删除时机完全由回溯窗口与分叉边界决定）。所以它是"一套语义 + 一张索引表"。

### 3.12 回溯期间音效是怎么"回放"的

**原理：不是倒带音频数据，而是用当前时间轴位置重新推导"此刻该响哪些声音"，再让混音器以负速率倒序读取。**

每帧的链路（主线程 → 音频线程）：

1. **帧时钟**：回溯由 `TimeRewindManager` 逐帧恢复世界状态，`CurrentTimelineFrameId` 一路减小；音频服务每帧读它，换算成采样（`帧 × samplesPerFrame`）。
2. **活跃集推导**：求出"区间覆盖当前采样"的事件记录集合（精确判定用采样，窗口定位用帧，见 3.11）。
3. **集合变化 → 命令**：新进入的 `Start`、离开的 `Stop`（KC063 已有的 `voiceBindings` diff 逻辑）。
4. **播放头推导**：`playhead = 当前采样 − 事件起点采样`，**永不从快照恢复**。回溯时进入区间的那一刻，播放头天然落在"中间或末尾"，所以是从那个位置开始倒放。
5. **负速率混音**：`advance = voice.Rate × transportRate`，回溯时 `transportRate < 0` → 播放头每输出帧递减 → 采样倒序读出。非循环 voice 一旦 `playhead < 0` 就自动停用，因此倒放到事件起点会自然结束。
6. **对齐只发生在传输切换**：回溯开始/结束时按时间轴重算一次（`TransportSeek`）；回溯**过程中**绝不移动播放头，速率变化（-1/-2/-4/-8 档位）只改变推进速度。

举例（0.415 秒炮弹 = 19,899 采样，起点 = 帧 1000）：

| 阶段 | 时间轴位置 | 行为 |
| --- | --- | --- |
| 正向播放 | 帧 1000 起 | 进入活跃集 → `Start`，播放头 0；播放头每输出帧 +1 |
| 正向结束 | 采样 ≥ 起点 + 19,899 | 离开活跃集 → `Stop` |
| 回溯（按住 Shift） | 时间轴退回该区间 | 重新进入活跃集 → `Start`，播放头 = 当前采样 − 起点 ≈ 19,200（末尾）；1 倍速下每输出帧 −1 → 退到起点时 `playhead < 0` → 自动停用：**听到完整的倒放炮弹声** |
| 8 倍速回溯 | 同上 | `advance = −8` → 19,200 采样在 2,400 输出帧（约 50 ms 墙钟）内退完：听感是极短促的"倒带声"，分辨不出原始音色（时间压缩的物理结果，非实现问题） |
| 回溯中途松手 | 停在区间中段 | `transportRate` 转正 → 播放头从**当前中间位置继续正放**，与时间轴一致 |

三条需要记住的语义：

- **只读事件记录、不重演触发逻辑**：回溯不会重新执行"玩家踩头"这类判定，因此不会重复触发游戏事件。
- **未纳入事件记录的音效不参与**：B 阶段之外的 51 个音效仍走 `PlayOneShot`，它们既不会倒放也不会重放（这是现状行为，也是 B 阶段只选 7 个音效的原因）。
- **BGM 用完全相同的机制**，只因它是常驻循环事件，倒放表现为"整首歌倒着走"。

### 3.13 回溯到达历史边界时的音频行为（发现的缺陷与修法）

**边界行为（已核对代码）**：`TimeRewindManager.ApplyTimeControlStep` 在回溯到底时执行

```csharp
if (currentTimelineFrameIndex <= 0) { currentTimeSpeed = 0; break; }   // 时间轴冻结
```

但 `isRewinding` 仍是 `true`（只有松开 Shift 才会 `SetRewinding(false)`）→ `IsRewinding == true`，而时间轴已经不动了。

**当前音频侧会出的问题**：`UpdateTransport` 里

```csharp
var rate = rewinding ? -Math.Max(MinimumRewindRate, Math.Abs(lastMeasuredRate)) : 1d;   // MinimumRewindRate = 0.5
```

时间轴冻结时 `measured ≈ 0` 不会更新 `lastMeasuredRate`，于是音频**继续以至少 0.5 倍速倒放**：时间轴不动、播放头继续退 → 漂移以 ≥0.5 秒/秒增长 → 约 40 秒后撞上 20 秒硬边界 → 一次 `Seek` 拉回 → 再继续退 → **周期性重定位（约每 40 秒一次可闻跳音）**。

**修法（必须做）**：把"回溯中但时间轴未移动"当作**暂停**处理：

1. 首选：`rewinding && measured ≈ 0` 持续若干帧 → `transportRate = 0`；同时让混音器在 `advance == 0` 时对该 voice **输出静音**（否则播放头不动会输出恒定采样值，形成 DC 偏移而非静音）。
2. 备选：检测到"时间轴连续 N 帧未移动且处于回溯"时下发 `StopAll`，直接静音。

**验收项**：按住 Shift 一直退到历史边界，音频应**停止倒退**（不是继续倒放），且 `DriftSeekCount` 不再增长。

### 3.14 BGM 的源指定（方案 C：场景实例 + `BgmCatalog`）

回答"某个关卡要播放什么 BGM 该怎么指定"。旧实现（`BackgroundMusicRewindPlayer`）只有一个 `[SerializeField] AudioClip bgmClip`，这条路径对长曲不成立（3.2 / A5：长曲必须走 `StreamingAssets` 分块流式，且不能被 `AudioClip` 引用），因此新方案把**"这一关有没有 BGM、音量与淡入淡出"留在场景里**，把**"播哪首"放进一张目录资产**。

**两份配置的分工**

| 位置 | 负责 | 字段 |
| --- | --- | --- |
| 关卡场景里的 `Assets/Common/Prefabs/Audio/BackgroundMusic.prefab` 实例 | 这一关**有没有** BGM；音量/淡入淡出的场景级微调；可选的源覆盖 | `sourceIdOverride`（空 = 查目录）、`volumeOverride`、`fadeInSeconds` / `fadeOutSeconds`（负值 = 用目录默认）、`usePcmBgm`（3.7 的回退开关） |
| `Assets/Common/Resources/Audio/BgmCatalog.asset`（新建，`BgmCatalog` ScriptableObject） | 全局总览：哪个关卡播哪首 | 条目 = key（`mapId`，兜底 `scenePath`）→ `sourceId` + 源类型（`ResidentAudioClip` / `StreamingOgg`）+ `audioClip` 或 `streamingRelativePath` + 默认 `volume` / `fadeInSeconds` / `fadeOutSeconds` / `loop` / `priority` |

目录资产放在 `Assets/Common/Resources/` 下，与 `SceneFlowCatalog`、`FragmentCollection`、`InteractHintCatalog` 的既有风格一致（`Resources.Load` + 编辑器校验器）。

**解析顺序（优先级明确、可测）**

1. 实例上的 `sourceIdOverride` 非空 → 直接用它（这一关临时换一首，或特殊场景）；
2. 否则用 `SceneManager.GetActiveScene().path` 查 `SceneFlowCatalog.TryGetMapForScenePath` 拿 `mapId`，再按 `mapId` 查 `BgmCatalog`；
3. `mapId` 查不到时用 `scenePath` 兜底（覆盖 Main / 非关卡场景）；
4. 都查不到 → **本关没有 BGM**：不报错、不播放；编辑器下给一条 info 级提示，方便发现"忘了配"。

解析时机放在 `BgmPcmVoicePlayer.OnEnable`（场景里的实例自己解析），不额外引入常驻服务——与 3.6"每关一份"一致；`sourceId` 同时作为 `PcmSourceCache` 的注册键（3.4 / A5）。

**源的两条路径**

- `ResidentAudioClip`：短循环（≤ 30 s，例如 `bgm.wav` 9.6 s）在加载期 `GetData` → float32 常驻 + 重采样到设备采样率（3.2 第 1 条）。
- `StreamingOgg`：长曲（`downstream.ogg` 396.9 s）源放 `Assets/StreamingAssets/Audio/BGM/`，由 `PcmSourceCache` 分块流式 + 双向预取（A5）；**该文件不允许被任何 `AudioClip` 字段引用**。

**校验与测试**

编辑器菜单 `Tools/Braid Replica/Audio/Validate Bgm Catalog` + Edit 用例：

1. 每条 catalog 条目的 key 都能在 `SceneFlowCatalog` 里解析到（`mapId` 或 `scenePath`）；重复 key 报错；
2. `StreamingOgg` 条目的 `streamingRelativePath` 必须位于 `Assets/StreamingAssets/Audio/BGM/` 下，且全仓不存在以 `AudioClip` 引用该文件的地方（A5 第 2 条）；
3. 配了 BGM 的关卡场景必须存在 `BackgroundMusic.prefab` 实例（否则运行时没人播）；反之"场景有实例、目录无条目"时给出提示；
4. 解析函数单测：`mapId` 命中、`scenePath` 兜底、实例覆盖优先、无配置时返回"无 BGM"且不抛异常。

**跨关语义（保持现状）**：BGM 每关一份、进关从头播；"跨场景无缝续播"不在本轮范围（3.6）。因此目录只需要回答"这一关播哪首"，不需要表达"从哪一秒接上"。将来若要做，需要把"是否重置播放位置"做成配置项，并在 `LevelTransitionManager` 一侧处理。

## 四、阶段拆解

### A0 · 抽库与回归基线（约 0.5 天）

1. 移动 3.4 里的三个文件（`.cs` + `.meta` 一起移动，保持 GUID）。
2. 不改任何逻辑、不改字段名。

验收：

- 编译通过（`scriptCompilationFailed = false`）；
- 打开 KC063 场景 Play 30 秒：`SeekCommandCount = 0`、`MissingCachedFrames = 0`、`CallbackAllocatedBytes = 0`；
- Edit 模式测试 150 通过 / 3 既有失败（基线不变）。

回退：移动可逆（git 层面是 rename）。

### A1 · 生产运行时（从实验代码里抽出可复用部分，约 1.5 天）

在 `Assets/Common/Scripts/Audio/Pcm/` 新增：

| 组件 | 职责 |
| --- | --- |
| `PcmAudioOutput`（即 3.4 移过来的控制器） | 流输出、voice 表、命令消费、时间轴发布、诊断计数 |
| `PcmSourceCache` | 资源注册、解码调度、常驻/滑动窗口、双向预取、缺块降级 |
| `PcmTimelineTransport` | 时间轴 → 传输速率、跳变扣除、传输切换重对齐、漂移控制 |
| `PcmVoiceScheduler` | 事件日志 → 活动集 → Start/Stop/Seek/SetRate 命令（含重试） |

从 KC063 实验代码里剥离（**不进生产**）：诊断 UI、波形显示、测试钩子、炮弹专用逻辑、每帧 `new PcmCacheSnapshot`、LINQ、`FindFirstObjectByType`。

验收：

- 新增 Edit 测试：调度（活动集进出）、传输（跳变扣除 / 传输切换）、优先级抢占、缺块降级、命令队列满时重试；
- 主线程稳态零分配（用 `GC.GetAllocatedBytesForCurrentThread` 断言）；
- KC063 场景改用生产组件后行为不变（同一套读数）。

回退：纯新增文件，删掉即回到 A0 状态。

### A2 · BGM 组件 `BgmPcmVoicePlayer`（约 1 天）

- 加载：常驻短循环（`GetData` → float32，加载期重采样到设备采样率）。
- 源解析：按 3.14 的顺序（实例 `sourceIdOverride` → `BgmCatalog` 按 `mapId` → `scenePath` 兜底 → 无 BGM），解析结果作为 `PcmSourceCache` 的注册/加载键；解析失败只提示、不抛异常。
- 播放语义：BGM 是事件日志之外的**常驻 loop 事件**（与 KC063 一致），`Play/Stop/SetVolume`。
- 回溯：负 `Rate × TransportRate`，可听到连续倒放。
- 暂停/恢复/失焦/采样率变化 → 走传输切换重对齐。

验收：

- Edit 测试：loop 回绕、速率映射、传输切换对齐；
- KC063 场景里以 BGM 形态连续播放 5 分钟：`DriftSeekCount = 0`、`MissingCachedFrames` 增量 0、`CallbackAllocatedBytes = 0`；
- 按住 Shift 倒放 20 秒：抓 1 秒输出非零帧 > 99%、播放头方向为负、速率随回溯速度变化。

回退：`usePcmBgm = false`。

### A3 · 双实现 A/B 对比（约 0.5 天）

同一个 prefab 上切换 `usePcmBgm`，对同一段 BGM 做对比：

- 常态播放听感（无跳针、无接缝）；
- 回溯倒放听感（是否连续、是否与时间轴一致）；
- 回溯结束恢复正放时是否有接缝；
- 暂停→恢复、切窗口、切音频设备后的位置一致性。

### A4 · 接入关卡与 BGM 源指定（约 1 天）

1. `Assets/Common/Prefabs/Audio/BackgroundMusic.prefab` 换用新实现（`usePcmBgm` 默认关闭，见 3.7），并加上 3.14 的实例字段（`sourceIdOverride` / `volumeOverride` / 淡入淡出覆盖）。
2. 新建 `Assets/Common/Resources/Audio/BgmCatalog.asset`（类型与条目结构见 3.14）；按决策 1 先配一个条目：`World2-ThreeEasyPieces`（`mapId`），源 = `downstream.ogg` 的 `StreamingOgg`。
3. 在 `Assets/Scenes/Main/World2/Levels/World2-ThreeEasyPieces.unity` 放一个 `BackgroundMusic.prefab` 实例；其余关卡本轮不放，保持"未配置 = 静音且不报错"（见决策 9）。
4. 接入编辑器校验器 `Tools/Braid Replica/Audio/Validate Bgm Catalog` 与 3.14 的四条 Edit 用例。
5. 不做跨关无缝续播（3.6、3.14）。

### A5 · 长曲流式 BGM（本轮确认执行，约 1.5 天）

**本轮确认执行**（决策 1 使用 `downstream.ogg` 396.9 s，决策 2 支持长曲），因此它从"可选"变成主路径的一部分。

1. **资源位置**：源放 `Assets/StreamingAssets/Audio/BGM/`（现有副本在 `Assets/StreamingAssets/KC063/downstream.ogg`，属知识验证目录，不复用）。包体增量约 9.2 MB。
2. **导入设置**：`Assets/Audios/Maps/BGMs/downstream.ogg` 目前是 `DecompressOnLoad`——一旦被当 AudioClip 加载就是 ≈70 MB 内存。走 PCM 路径后必须确保没有任何地方再按 AudioClip 引用它（不引用则不进包）。
3. **机制**：分块流式（建议块 30 s，与 KC063 一致）+ 双向预取（前进与回溯都预取）+ 缺块降级（静音/尾音淡出，不在回调里补数据）。KC063 已在**同一份素材**上跑通"流式 + 倒放"，机制风险低于初版评估。
4. **必须先实测两项**（面板已有 `AverageDecodeMilliseconds` 读数）：单块解码耗时；8 倍回溯下的反向连续解码吞吐——需求约 8 × 48000 × 2ch × 4B ≈ **3.07 MB/s** PCM。
5. **专项验收**：① 各档回溯（-1/-2/-4/-8）下 `MissingCachedFrames` 增量 = 0；② **回绕跨块**（曲首 ↔ 曲尾）不产生缺块（这是缺块风险最高的场景）；③ 多分钟连续播放无缺块；④ 首块就绪前决定"等就绪再建 voice"（KC063 做法，代价是进关后约 0.1–0.5 s 静音）还是"淡入"。

### B0 · 混音核心扩展（每声道增益 + 优先级，约 1 天）

见 3.5。验收：新增 Edit 用例（声像左右独立、抢占顺序、30 voice + BGM 时 BGM 不被抢）。

（3.8 补充：本阶段同时新增 `PcmVoiceCommandKind.SetGain`，用于播放期间更新增益/声像；验收含"节流生效"。）

### B1 · 7 个标志性音效进入事件日志（约 1.5 天）

选定音效（玩家动作驱动、短促、有明确画面对应）：

| # | 音效 | 触发点 |
| --- | --- | --- |
| 1 | 踩头击杀 | `PlayerController`（enemyKill / climbingStomp） |
| 2 | 玩家跳跃 | `PlayerController`（jump 系列） |
| 3 | 落地 | `PlayerController`（bounce / lands） |
| 4 | 拾取钥匙 | `KeyPickup` |
| 5 | 开门 | `LevelDoor` / `KeyDoor` |
| 6 | 拉杆开关 | `LeverSwitch2D` |
| 7 | 炮台发射 | `CannonSpawner` / `ProjectileCannonSpawner` / `CloudPlatformCannonSpawner` |

新增播放 API（形如 `PcmSfx.Play(clip, worldPosition, profile)`）：主线程算距离增益与声像 → 写一条**稀疏事件记录**（按 frameId 索引）→ 下发 Start 命令。每个触发点替换 `PlayOneShot`，但**保留 `SfxSpatialProfile` 的曲线**（增益算法与旧路径一致，保证响度不跳变）。

与回溯系统的关系按 **3.10 / 3.11** 执行：事件记录使用回溯系统的帧 id 时钟与**分叉丢弃**语义（音频侧不另建保留时长，保留长度由自身内存预算 4 MiB 决定）；**播放头永不快照**，只在传输切换时按时间轴重算。本轮采用 3.10 的 **β 形态**（7 个音效统一记录稀疏事件）。

本阶段按 3.8 的**层次 1** 实现：增益在触发瞬间算好后冻结进 `SoundEntity.Gain`，不引入锚点表与每帧增益更新。

验收：

- 每个音效触发正确、响度与旧路径 A/B 对比差值 ≤ 1 dB；
- 同帧密集触发（例如连踩 3 个敌人）不抢占 BGM；
- 30 秒内不出现 `MissingCachedFrames` 增长。

### B2 · 倒放语义验证（约 1 天）

语义确认（Braid 式）：**回溯时这些音效以负速率播放，即听到音效倒放**；回溯中重新经过同一位置会再次触发。

若确认需要"播放期间音量随距离变化"（3.8 的**层次 2**），则在此引入空间锚点表与 `SetGain` 命令，并且只对 `Follow` 类音源启用。

验收：

- 抓波形：倒放期间对应音效的贡献非静音、方向为负；
- 听感：倒放音效与画面动作一致（不早不晚）；
- 与 7 个音效逐项确认。

### B3 · B 阶段验收与文档（约 0.5 天）

- 跑完整验收矩阵（第六节）；
- 更新 `Docs/Audio_PCMStreamMixer_MigrationAnalysis.md`（把"已验证/已缓解"标出来）和本计划的状态；
- 按仓库的 Commit Message Rule 提交（标题 `type(scope): 可观察结果`，正文三段以内，细节指向本文档）。

### C 阶段前置条件（不在本次范围）

等 A+B 验证通过后再评估，届时需要先解决：

1. 完整的空间化（距离 + 声像 + 可选 HRTF / 多声道）；
2. 虚拟化替代（Unity 现在允许触发数百音源只实时混 32 个）；
3. 包体与内存预算（16 MB 源是否进 StreamingAssets）；
4. 平台差异（移动端 / WebGL 的音频中断、焦点切换、解码 CPU）；
5. 编辑器工具链同步（`SpatialSfxAudioAudit`、12 个 prefab、11 个脚本）与 30 voice 上限的优先级实测。

## 五、横切护栏（每个阶段都必须满足）

1. **音频线程零分配**：Edit 测试断言 + 读数监控（`CallbackAllocatedBytes`）。
2. **回调 try/catch**：异常时整块填静音并计数，绝不让异常逃出回调。
3. **缺块降级**：缺块时保持静音或尾音淡出，**不在回调里补数据**。
4. **命令不丢**：入队失败必须下一帧重试；`DroppedCommandCount` 必须为 0。
5. **读数常驻**：`MissingCachedFrames` / `CallbackAllocatedBytes` / `MaximumCallbackMilliseconds` / `SeekCommandCount` / `DriftSeekCount` / `TransportSeekCount` / `TimelineJumpCount` / `RestartedVoiceCount`。
6. **回退开关可用**：任一阶段都能一键回到旧路径。

## 六、验收矩阵

### A 阶段（BGM）

| 项 | 判据 | 方法 |
| --- | --- | --- |
| 常态播放连续 | 5 分钟 `DriftSeekCount = 0`，`MissingCachedFrames` 增量 0 | 编辑器运行 + 读数采样 |
| 无跳帧杂音 | 抓 1 秒 BGM 单独输出，非零帧 > 99%，无成段静音 | 诊断波形抓取 |
| 倒放可闻且连续 | 倒放 20 秒，抓 1 秒非零帧 > 99%，播放头方向为负 | 按住 Shift + 波形抓取 |
| 回溯速率正确 | `TransportRate` 与回溯档位一致（-1/-2/-4/-8） | 读数 |
| 传输切换对齐 | 回溯开始/结束各恰好 +1 次 transport seek；恢复后 `\|drift\| < 50 ms` | 读数 |
| 暂停 / 失焦 / 设备变化 | 恢复后位置与时间轴一致，无异常 | 手动 + 读数 |
| 回溯到历史边界 | 时间轴冻结时音频**停止倒退**、无周期性 seek（`DriftSeekCount` 不增长，见 3.13） | 按住 Shift 退到底 |
| 音频线程 | 每次回调 `CallbackAllocatedBytes = 0`，`MaximumCallbackMilliseconds` 远低于预算 | 读数 |
| 内存 | BGM 常驻增量 < 8 MB | Profiler |
| BGM 源解析 | 目标关卡按 `BgmCatalog` 解析到 `downstream.ogg`；实例 `sourceIdOverride` 优先；未配置的关卡静音且无报错 | 编辑器运行 + Edit 用例（3.14） |
| 长曲引用约束 | `downstream.ogg` 不被任何 `AudioClip` 字段引用（校验器通过，A5 第 2 条） | `Validate Bgm Catalog` |
| 可回退 | `usePcmBgm = false` 时行为与改造前一致 | A/B 对比 |

### B 阶段（7 个音效）

| 项 | 判据 |
| --- | --- |
| 触发正确 | 7 个音效逐项触发成功，无吞音 |
| 响度一致 | 与旧路径 A/B 对比 ≤ 1 dB |
| 倒放语义 | 回溯时听到倒放，且与画面动作同步 |
| 不抢占 BGM | 密集触发时 `StolenVoiceCount` 不包含 BGM |
| 缺块 | 30 秒内 `MissingCachedFrames` 增量 0 |
| 与旧路径共存 | 未迁移的 51 个音效仍走 `PlayOneShot`，互不干扰 |
| 回溯重放 | 倒放时 7 个音效逐项都能听回来，方向与画面动作一致 |
| 幂等 | 回溯来回扫动时，同一事件不会被重复叠加播放 |
| 记录生命周期 | 回溯后继续玩：未来事件记录被丢弃（与游戏状态分叉一致）；预算内的事件记录仍在（默认 4 MiB，60 分钟 @ 5 次/秒 ≈ 1.15 MB） |
| 长关卡回放完整 | 连续游玩 60 分钟（仿真时间）后退到第 1 秒：`WarningCount = 0`（未触发回收），且该区间内触发过的音效逐项都能倒放回来 |

## 七、待你确认的决策点

1. **哪几关放 BGM**：关卡目前完全没有引用 `BackgroundMusic.prefab`。是先只接一个世界（例如 World3）验证，还是本轮就接全部关卡？
2. **长曲是否现在启用**：396.9 秒的 `downstream.ogg` 是否要在本轮支持？如果支持，需要先做 A5 的吞吐实测。
3. **倒放音效语义**：确认采用 Braid 式（回溯时听到音效倒放），而不是"回溯时保持正放"。
4. **B 阶段音效清单**：第 B1 节的 7 个是否同意？要多要少？
5. **默认开关**：接入后 `usePcmBgm` 默认保持 false（需要你验证后再打开），还是直接默认 true？
6. **`SoundEntityKind` 的去留**（见 3.9）：保留但只作统计/诊断标签（推荐，零成本），还是直接删掉、语义由 `Loop` / `Priority` / `SpatialMode` 表达？
7. **B 阶段事件记录形态**（见 3.10）：采用 **β**（7 个音效统一记录稀疏事件，推荐）还是 **α**（可推导优先，只记录"踩头击杀 / 炮台发射"两个）？
8. **音效事件表的内存预算**（见 3.11）：默认 **4 MiB**（按“单关 60 分钟”目标、可见 60 分钟 @ 约 18 次/秒），还是按真实关卡实测峰值速率另定？
9. **BGM 的指定方式**（见 3.14）：采用 **方案 C**（关卡场景放 `BackgroundMusic` 实例 + `BgmCatalog` 目录资产，实例覆盖优先），还是方案 A（纯场景内引用）/ 方案 B（纯目录）？

决策
1. **哪几关放 BGM**：当前先在 Assets/Scenes/Main/World2/Levels/World2-ThreeEasyPieces.unity 中接入，音频素材使用 `downstream.ogg`
2. **长曲是否现在启用**：支持
3. **倒放音效语义**：确认采用 Braid 式（回溯时听到音效倒放）
4. **B 阶段音效清单**：就用当前第 B1 节的 7 个
5. **默认开关**：接入后 `usePcmBgm` 默认保持 false（需要你验证后再打开）
6.  **`SoundEntityKind` 的去留**：去除
7.  **B 阶段事件记录形态**（见 3.10）：采用 **β**（7 个音效统一记录稀疏事件，推荐）
8.  **音效事件表的内存预算**（见 3.11）：默认 **4 MiB**，服务“单关连续游玩 60 分钟仍可完整回放音效”；不设固定条数上限、不按时间窗口裁剪，超过预算按最老端回收并告警，接入时按真实关卡实测峰值速率回填
9.  **BGM 的指定方式**（见 3.14）：采用 **方案 C** —— 关卡场景放 `BackgroundMusic.prefab` 实例负责“这一关有没有 BGM + 音量/淡入淡出 + 可选源覆盖”，“播哪首”由 `Assets/Common/Resources/Audio/BgmCatalog.asset` 按 `mapId`（兜底 `scenePath`）解析；优先级为“实例 `sourceIdOverride` > 目录 > 无 BGM（静音、不报错）”

## 八、工作量估算

| 阶段 | 估算 |
| --- | --- |
| A0 抽库 | 0.5 天 |
| A1 生产运行时 | 1.5 天 |
| A2 BGM 组件 | 1 天 |
| A3 A/B 对比 | 0.5 天 |
| A4 接入关卡与 BGM 源指定（场景实例 + `BgmCatalog` + 校验器，见 3.14） | 1 天 |
| A5 长曲流式（本轮确认执行） | 1.5 天 |
| **A 合计** | **约 6 天** |
| B0 混音扩展 | 1 天 |
| B1 音效事件化 | 1.5 天 |
| B2 倒放验证 | 1 天 |
| B3 验收与文档 | 0.5 天 |
| **B 合计** | **约 4 天** |
| **A + B 合计** | **约 10 个工作日**（含 A5 长曲流式与 A4 的 `BgmCatalog`，不含 C 阶段） |

## 九、风险与本计划的对应措施

引用 `Docs/Audio_PCMStreamMixer_MigrationAnalysis.md` 的前三条风险：

| 风险 | 触发条件 | 本计划的措施 |
| --- | --- | --- |
| 1. 缺块导致内容跳过（不可补播） | 未请求 / 解码中 / 已解码未发布 / 被淘汰 | A 阶段用**全常驻短循环**彻底规避；长曲必须双向预取 + 缺块降级；`MissingCachedFrames` 作为验收判据之一 |
| 2. 音频线程硬实时 | 分配 / 锁 / I/O / 日志 / 异常 | 零分配护栏 + Edit 断言 + 回调 try/catch + 禁止在回调里补数据 |
| 3. 时间轴与音频时钟耦合 | 主线程卡顿补固定步（实测单帧跳 12.8 s）、暂停/失焦、速率抖动 | 不跟随跳变 + 比例速率控制 + 传输切换无条件重对齐 + seek 静默窗；用 `DriftSeekCount`/`TimelineJumpCount` 验收 |
| 4. 音频历史与回溯历史"两套语义"（保留时长、分叉规则各自为政） | 音频自己维护保留时长、自己处理回溯后继续玩的分叉 | 3.10 / 3.11：帧 id 与分叉规则统一由回溯系统定义，音频只做"零快照负载的派生参与者"；保留长度改用与 `TimeRewindManager` 同构的**内存预算 + 回收最旧 + 告警**（默认 4 MiB） |

另外注意本工程特有的两点：回溯历史深度由**内存预算**决定（画面侧默认 128 MiB，实测可退到关卡第 0 帧约 79 分钟），音效事件表按 **4 MiB / 60 分钟** 目标设计、解码吞吐按最大回溯速率设计；`TimeRewindManager` **不跨场景常驻**（BGM 生命周期按每关一份起步）。
