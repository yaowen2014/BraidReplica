# Issue240 回溯速度 0 时音频同步冻结 执行计划

关联：[Issue #240](https://github.com/yaowen2014/BraidReplica/issues/240)

相关既有资料：

- `Docs/PRD/` 与 KC063（PCM 流混音与时间回溯）
- `Assets/Common/Tests/Editor/Audio/PcmTimelineTransportTests.cs`、`PcmVoiceMixerTests.cs`、`PcmVoiceSchedulerTests.cs`
- `Assets/Common/Scripts/Audio/BackgroundMusicRewindPlayer.cs`（旧路径，`CurrentTimeSpeed == 0` 时 `Pause()`）

## 已确认的语义

1. `CurrentTimeSpeed == 0`（回溯会话内的时间冻结）时，BGM **播放头不推进**，即传输速率 `Rate = 0`。
2. 由同一传输速率驱动的 SFX 一起冻结，不做"只冻结 BGM"的特例。
3. `DefaultMinimumRewindRate` 的处理方式待确认，见下文「决策点 D1」。

## 当前链路与问题点

```
TimeRewindManager.CurrentTimeSpeed / IsRewindingFor(component)
    ↓ (PcmAudioOutput.Update)
publishedTimelineSample / publishedReverseTransport        ← 只发布会话级反向标记
    ↓ (PcmAudioService.Update)
PcmTimelineTransport.Advance → Rate                        ← 从采样差反推，且有 0.5 下限
    ↓ output.SetTransportRate
PcmVoiceMixer：advance = voice.Rate * transportRate        ← 速率不为 0 就继续推进播放头
PcmVoiceScheduler：漂移修正 / Start / Stop / Seek
```

三处导致"速度为 0 时 BGM 仍正常播放"：

1. `PcmTimelineTransport.ComputeRate` 为 `rewinding ? -Math.Max(0.5, |measuredRate|) : 1`，回溯期间速率**不可能为 0**。
2. `measuredRate` 仅在 `|measured| >= 0.02` 时刷新，时间轴冻结时**保留冻结前的速度**（例如从 `x -1` 降到 `x 0` 时保留 ≈1）。
3. `publishedReverseTransport` 表达的是"是否处于回溯会话"，`x 0` 时仍为真，传输层无法区分"在回溯且时间在走"和"在回溯但时间停住"。

## 改动清单

### 1. `PcmAudioOutput`：把权威速度一并发布

在现有 `Update()` 里随 `publishedReverseTransport` 一起发布 `publishedTimeSpeed`：

- `manager != null ? manager.CurrentTimeSpeed : 0`；
- 语义：**会话中**的离散命令速度（`-8..8`），`0` 表示时间冻结；不在会话中时也为 `0`，由反向标记区分"正常时间"与"冻结"。

### 2. `PcmTimelineTransport`：命令决定停与方向，测量只决定幅度

`Advance(...)` 增加 `commandedSpeed` 入参，`ComputeRate` 改为：

1. `!rewinding` → `+1`（正常时间流，行为不变）；
2. `rewinding && commandedSpeed == 0` → `0`（本 Issue 的核心修复）；
3. 其余 → `sign(commandedSpeed) * Math.Max(floor, |measuredRate|)`。

配套：命令速度发生变化（含从 0 恢复）时重置测量窗口并用命令速度播种 `measuredRate`，使 `x 0 → x -2` 立刻按 2 倍速恢复，而不是先沿用冻结前的旧幅度再在 0.3 s 后跳变。

### 3. `PcmVoiceMixer`：速率为 0 时冻结播放头并输出静音

`advance = voice.Rate * transportRate`，速率为 0 时播放头自然不再推进。但直接把同一帧写满整个缓冲区会输出**直流保持**（听感上是咔哒/闷响，不是静音），因此：

- `transportRate == 0` 时输出静音、播放头保持不变；
- voice 保持 `Active`，不 Stop、不 Seek、不改 `Rate`，恢复后从原位置继续。

### 4. `PcmVoiceScheduler`：冻结期间只做记账

`Update(...)` 增加 frozen 入参（由 service 传入 `rewinding && commandedSpeed == 0`）：

- 冻结时仍更新 `lastAbsoluteTimelineSample` / `timelineAdvancing`，避免恢复时被误判为"时钟停滞后重启"；
- 跳过 Start / Stop / Seek / SetRate 与漂移修正，避免 SFX 在冻结期间重启、抖音或误判"事件已过"；
- 现有 `timelineAdvancing` 守卫已覆盖"停滞时钟不重启一次性音效"，本次把冻结变成显式状态而不是依赖副作用。

### 5. `PcmSourceCache`：保持现状（实施时调整）

原计划是"速率为 0 时跳过预取"。实施时改为不改动：`SchedulePrefetch` 同时负责刷新 `source.ReadingBlock`，而驻留窗口 `TrimResidentWindow` 依赖它，提前返回会让这块记账停止更新；冻结期间按前向预取一个块的开销可忽略，解冻后仍由既有逻辑接管。

### 6. 单元测试补充

- `PcmTimelineTransportTests`：`commandedSpeed == 0` 时 `Rate == 0`；`±1/±2/±8` 的幅度与符号；冻结期间 `measuredRate` 保持但 `Rate` 为 0；解除冻结后立即按新命令取值。
- `PcmVoiceMixerTests`：`transportRate == 0` 时播放头不变、输出为静音、voice 不被停止。
- `PcmVoiceSchedulerTests`：frozen 期间不发生 Start / Stop / Seek / SetRate。

## 决策点 D1：`DefaultMinimumRewindRate = 0.5` 要不要收紧

先解释这两个说法本身：

- **保留兜底**：留下一道下限。当测量出的速率低于下限时，用下限值代替真实测量值（现在就是 `max(0.5, 实测)`）。
- **收紧**：把下限调小（例如 0.1）或直接去掉（0），让音频速率更忠实于测量结果。

这道下限的来历写在注释里："Rewind is never slower than this; a frozen timeline must not turn into a crawl." 即：时间轴是逐帧量化的，**一次测量窗口可能读到接近 0 的速率，但并不代表时间真的停了**；如果如实采用，声音会变成一顿一顿的爬行。下限就是用来把这个测量噪声兜住的。

关键变化是：修复后"真的停了"由权威命令判定，不再依赖测量；而命令速度是离散的 `0/±1/±2/±4/±8`，非 0 档的最小幅度就是 1。于是：

| 方案 | 行为 | 影响 | 建议 |
| --- | --- | --- | --- |
| A 保留兜底（下限 0.5，作用域限定为"命令非 0"） | 命令非 0 时，若测量值低于 0.5 仍按 0.5 播放 | 保留原有抗测量噪声能力；由于非 0 档最小是 1，下限不会限制任何真实速度，只在测量失真时兜住 | **推荐**，改动最小、风险最低 |
| B 收紧（下调到 0.1 或去掉） | 测量值多低就播多低 | 测量噪声会直接变成可听的爬行/顿挫，正是当初加下限要避免的现象；换取的收益（更忠实于实测）在离散速度下几乎不存在 | 不建议 |
| C 把下限换成命令幅度 | 命令非 0 时一律按 `\|命令\|` 播放，测量只用于漂移修正 | 响应最"稳"、与 UI 档位完全一致；但会掩盖真实的耗时差异（例如掉帧导致时间轴实际走得更慢），漂移由控制器兜 | 可选的后续优化，不并入本次 |

结论：修复后 `0` 由命令直接决定，A 只在"命令非 0"时兜底，因此**建议选 A**。若你更希望音频严格跟随实测（例如将来接入连续的水平位移时间轴），那才需要 B 或 C，并应同步重新评估漂移控制器的参数。

## 附带发现（需要单独确认，默认不并入本次）

1. **正速度档的音频方向是反的**：`publishedReverseTransport` 只表达"是否在回溯会话"，而回溯会话内 `x +1..+8` 表示时间**向前**快进；`ComputeRate` 在该状态下仍返回负速率，于是世界前进、音频却在倒放。本次改动会让符号由命令决定，天然修掉这一条，但会改变 `+` 档的现有听感，需要你确认是否一并纳入。
2. **死亡冻结时 PCM BGM 不停**：`IsDeathFreezeActive` 时 `IsRewindingFor` 为假 → 速率为 `+1`，BGM 继续正常播放；旧路径 `BackgroundMusicRewindPlayer` 会 `Pause()`。是否要统一，属于新的语义决策。

## 验证方案

### 1. EditMode 单测（纯逻辑，确定性证据）

按上面的补充用例运行 `PcmTimelineTransportTests` / `PcmVoiceMixerTests` / `PcmVoiceSchedulerTests`，并通过 REPL 调用 Unity Test Runner API 抓取结果，重点断言：`commandedSpeed == 0 → Rate == 0`、冻结期间播放头不变、输出静音、恢复后立即按新命令。

### 2. 播放态探针（REPL，`World2-ThreeEasyPieces`）

1. 进入 Play Mode，确认 `BgmPcmVoicePlayer.IsPcmActive == true`。
2. `TimeRewindManager.Instance.SetRewinding(true)`，把 `currentTimeSpeed` 设为 `-1`，采样数帧 `BgmPcmVoicePlayer.TransportRate` / `BgmRate` / `TryGetBgmPlayhead`。
3. 把 `currentTimeSpeed` 设为 `0`，再采样数帧：**修复前**速率仍 ≈ `-1`、播放头持续变化；**修复后**速率 `= 0`、播放头逐帧不变。
4. 设回 `-2`：速率 `= -2`、播放头反向推进。
5. 结束回溯（`SetRewinding(false)`）：速率回到 `+1`。
6. 收尾：退出 Play Mode，确认 `Time.timeScale == 1`、`AudioListener.pause == false`、场景仍是打开前的那个。

### 3. 手工听觉回归

正常播放、`x -1/-2/-4/-8`、`x 0`、从 `x 0` 恢复、`x +1/+2`（若纳入附带发现 1）、死亡冻结、关卡切换、暂停/恢复焦点。

## 实施与验证结果

实现落在 5 个运行时文件（`PcmAudioOutput` / `PcmTimelineTransport` / `PcmAudioService` / `PcmVoiceMixer` / `PcmVoiceScheduler`）与 3 个测试文件（`PcmTimelineTransportTests` / `PcmVoiceMixerTests` / `PcmVoiceSchedulerTests`）。

Unity Test Runner（EditMode）运行 PCM 音频相关测试类：**57 / 57 通过**，其中 7 项为本次新增：

1. `ZeroCommandedSpeed_FreezesTheTransport`：命令 0 → `Rate == 0`，冻结期间保留上一次实测速度。
2. `ResumingFromFreeze_UsesTheNewCommandImmediately`：从 0 恢复到 -2 立即按 -2 输出。
3. `CommandedSpeedChange_SeedsTheRateBeforeTheWindowSettles`：换挡不等测量窗口。
4. `ForwardCommand_PublishesForwardRateInsideARewindSession`：会话内 `x +2` 输出正速率（附带发现 1）。
5. `ZeroTransportRate_FreezesThePlayheadAndEmitsSilence`：速率为 0 → 播放头不动、输出全 0、voice 不停止。
6. `ResumingAfterAFreeze_ContinuesFromTheFrozenFrame`：解冻后从冻结帧继续，无跳帧/重复。
7. `FrozenTransport_HoldsEveryVoiceWithoutIssuingCommands`：冻结期间不产生 Start / Stop / Seek / SetRate。

与计划的偏差：`PcmSourceCache.SchedulePrefetch` 未改动（理由见「改动清单」第 5 条）。

播放态端到端探针（`World3-TightChannel`，按住 `LeftShift` 进入回溯后把 `CurrentTimeSpeed` 置 0，逐 tick 采样 `TransportRate` 与 BGM 播放头）：

| 状态 | 修复前 | 修复后 |
| --- | --- | --- |
| `x -1` | `rate=-1.000`，`reverse=True` | `rate≈-1.01`，`reverse=True` |
| `x 0` | `rate=-0.500`，播放头 846107.4 → 819374.6 → 793146.2（持续后退） | `rate=0.000`，播放头 2309400.5 三次采样完全不变 |
| 回到 `x -2` | — | `rate=-2.020` 立即生效，播放头反向推进 |

修复前的 `-0.500` 正是 `DefaultMinimumRewindRate` 兜底生效的结果（时间轴冻结后沿用旧测量值、再被下限顶到 0.5），说明"保留兜底但限定在命令非 0"这一取舍是必要的；修复后冻结态速率为 0、播放头不动，SFX 复用同一速率因而一起冻结。

探针收尾已确认：`Time.timeScale == 1`、`AudioListener.pause == false`、当前场景仍为用户原本打开的 `World3-TightChannel`、已退出 Play Mode。

验证数据与偏差说明已写入 Issue #240：[实施与单测评论](https://github.com/yaowen2014/BraidReplica/issues/240#issuecomment-5824942259)、[播放态探针评论](https://github.com/yaowen2014/BraidReplica/issues/240#issuecomment-5825007049)。

## 风险与对策

1. **冻结瞬间的爆音**：冻结采用"播放头不动 + 输出静音"，从任意相位硬切到静音可能有一声轻微 click。先按硬切实现并实测；若可闻，再在输出层加 5–20 ms 的去咔哒斜坡（不改变播放头语义）。
2. **调度器误判**：`transportRate == 0` 会让 `rewinding = transportRate < 0` 变成 false，可能误触"分支丢弃"或漂移修正；用显式 frozen 入参短路这些分支，并以单测覆盖。
3. **恢复时的漂移**：冻结期间世界时间也停住，理论上不产生漂移；恢复后由既有漂移控制器接管，验证项包含"恢复无跳帧、无重播"。
4. **执行顺序**：`PcmAudioOutput.Update` 发布、`PcmAudioService.Update` 消费，与现有 `publishedTimelineSample` 同一模式，不新增时序假设（最多一帧延迟）。

## 交付物

1. `PcmAudioOutput` / `PcmTimelineTransport` / `PcmVoiceMixer` / `PcmVoiceScheduler` / `PcmSourceCache` 的改动与单测。
2. Issue #240 评论：单测结果 + 播放态探针读数（修复前速率与播放头 vs 修复后）。
3. 修复与本文档同一次提交，提交信息草案：

```
fix(audio): 回溯速度 0 时音频与时间轴一起冻结 (#240)

根因：传输速率只从时间轴采样差反推，回溯期间强制下限 0.5，且时间轴冻结时保留上一次测得的速度，
于是 x 0 时 BGM/音效仍按正常速度播放。
取舍：停与方向改由离散命令速度决定（0 即冻结），测量只决定非 0 档的幅度；冻结时播放头不推进并输出静音，
避免直流保持带来的闷响；DefaultMinimumRewindRate 保留为"命令非 0"时的兜底。
验证：PCM 音频相关 EditMode 单测 57/57 通过（含 7 项新增：命令 0 冻结、解冻即生效、
播放头冻结且输出静音、冻结期间不下发任何 voice 命令）；播放态探针：x 0 时传输速率 0 且 BGM 播放头
三次采样不变，修复前同一状态为 -0.5 且播放头持续后退。
详见 Docs/ImplementationPlans/Issue240_BgmZeroSpeedFreeze_ExecutionPlan.md
Fixes #240
```

## 不在本次范围

1. 连续时间轴（Braid 式水平位移驱动）的速率平滑策略。
2. 时间减速环（`Docs/ImplementationPlans/TimeDilationRing_ImplementationPlan.md`，尚未实现）。
3. BGM 淡入淡出曲线重做。
