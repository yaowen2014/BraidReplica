# Issue #204：PCM 流混音与时间回溯验证执行计划

- GitHub Issue：[验证：全量自研 20ms PCM 流混音与时间回溯可行性（KC063）](https://github.com/yaowen2014/BraidReplica/issues/204)
- 状态：已实施并完成原型验证
- 范围：仅创建隔离的 KnowledgeCheck 原型；不迁移现有玩法音效或 BGM。

## 1. 目标与结论边界

创建 `KC063_PCMStreamMixerRewind`，验证以下技术链路是否能在 Unity 的真实 DSP 回调约束下稳定运行：

1. 一个输出 `AudioSource` 驱动多个 PCM 声部的实时混音；
2. 声音事件根据统一时间轴计算生命周期和播放位置；
3. 时间回溯可以恢复声音事件的存在性、偏移和播放方向；
4. 音频回调无托管分配、锁、阻塞或 Unity 主线程 API 调用。

本原型的目的不是替换项目当前音频系统，而是得出可全量推广、只适合特殊效果，或不建议采用三者之一的工程结论。

## 2. 非目标

本次不处理：

- 迁移既有 `AudioSource.PlayOneShot` 调用；
- 替换现有 `BackgroundMusicRewindPlayer`；
- 3D 空间化、AudioMixer 效果链、ducking、优先级抢占；
- 压缩/流式大音频解码、资源导入管线、任意时间拉伸；
- 生产级音频总线和存档。

## 3. 目录与职责

新增以下隔离目录：

```text
Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/
  Editor/KC063PCMStreamMixerRewindBuilder.cs
  Scripts/PcmMixerCore.cs
  Scripts/PcmStreamMixerRewindController.cs
  Scripts/KC063PcmMixerDiagnostics.cs
  Scenes/KC063_PCMStreamMixerRewind.unity
```

可按测试组织需要新增 `Assets/Common/Tests/Editor/Audio/` 下的 Editor 测试文件，但不会修改其他 KnowledgeCheck。

| 文件 | 职责 |
| --- | --- |
| `PcmMixerCore` | 纯 C# 混音核心：按给定样本范围叠加声部，不依赖 Unity 场景状态。 |
| `PcmStreamMixerRewindController` | 主线程控制器：管理音频输出、测试事件、时间回溯桥接及不可变渲染快照发布。 |
| `KC063PcmMixerDiagnostics` | 显示 DSP、callback、GC、声部数和预算风险。 |
| `KC063PCMStreamMixerRewindBuilder` | 可重复构建和保存 KC 场景。 |

## 4. 实施步骤

### 阶段 A：建立可测试的 PCM 混音核心

实现不继承 `MonoBehaviour` 的 `PcmMixerCore`。它接收预解码 `float[]` PCM、采样率、声道数、不可变声音事件和目标输出 buffer，直接输出混合样本。

最小声音事件字段：

```csharp
EventId, Samples, SourceChannels, StartSample,
Loop, Gain, Bus, PlaybackDirection, LogicalLifetime
```

要求：

- 支持至少两个同时活跃的不同频率声部；
- 支持单次音效的结束、循环和双声道输出；
- 对混合结果实施硬限制，避免超过 `[-1, 1]`；
- 支持 `PlaybackDirection.Forward` 与 `PlaybackDirection.Reverse`；
- 不能在混音路径分配数组、字符串或集合。

### 阶段 B：定义线程边界与渲染快照

主线程从 `TimeRewindManager` 读取当前时间控制，并构造完整的、预分配的 `MixerRenderSnapshot`。通过双缓冲/原子引用发布给音频线程。

音频线程只读取快照和已预解码 PCM，绝不访问：

- `TimeRewindManager`；
- `AudioClip`、`GameObject`、`Transform`、UI；
- 锁、I/O、资源加载或阻塞同步原语。

声音实体不因自然播放结束而物理删除。其活跃性由当前时间轴与 `StartSample`、持续时间、循环标志推导；仅在超出可回溯历史窗口后，才允许主线程回收其槽位。

### 阶段 C：接入单输出流式播放器

控制器创建一个输出 `AudioSource` 和 `AudioClip.Create(..., stream: true)`。`PCMReaderCallback` 将 Unity 实际请求的 buffer 交给 `PcmMixerCore` 填充。

20ms 在 48kHz 下相当于 960 frames，但只能作为内部事件/预缓冲粒度。实现必须正确处理 Unity 请求的任意 callback 长度（至少覆盖 256、512、1024 frames 的纯核心测试），不能假设 callback 恰好等于 20ms。

### 阶段 D：构造确定性音频与回溯场景

使用运行时生成的合成 PCM，避免导入设置和外部素材干扰。

| 事件 | 行为 | 验证目的 |
| --- | --- | --- |
| A | 从 0 秒起循环 | 长时连续播放、循环边界。 |
| B | 第 1 秒触发的一次性音效 | 自然结束与回溯后复活。 |
| C | 第 2 秒触发且与 A/B 重叠 | 并发混音与饱和保护。 |
| D | 非对称波形 | 样本顺序可验证的真倒放。 |

运行序列：正向推进至 B/C 触发；回溯至 B 前验证 B/C 失活；回溯至 B 中段验证 B 按历史偏移重现；恢复正向验证不会因同一事件 ID 产生重复实例；进入反向模式验证 D 的 PCM 样本以相反顺序输出。

“seek 到更早位置后继续正播”不计为倒放验证通过。

### 阶段 E：自动化测试

为纯核心新增 Editor 测试，覆盖：

1. 多声部叠加的精确样本值和饱和行为；
2. 单次音效边界、循环回绕和任意 callback 长度；
3. 反向读取的精确样本序列；
4. 给定时间轴时事件活跃性和播放偏移；
5. 回溯前后同一事件 ID 的幂等性。

场景级验证使用现有 `TimeRewindManager`，确认 `IsRewindingFor` 和时间控制监听的实际接入行为。

### 阶段 F：运行时诊断与性能验证

诊断 UI 显示：

- 输出采样率、DSP buffer 大小、每次 callback 的 frames；
- 活跃声部数和内部 20ms block 数；
- callback 平均/最大耗时；
- callback 内托管分配字节数；
- 超出预算时的 underrun 风险提示。

性能门槛：每个 callback 的托管分配必须为零；无锁、无阻塞和无 Unity 主线程 API；最坏 callback 耗时低于对应 DSP buffer 时长的 25%。

## 5. 验收清单

- [ ] 一个输出播放器能稳定混合多个 PCM 声部。
- [ ] DSP callback 长度不等于 20ms 时，样本连续、无越界、无错位。
- [ ] 正向、单次结束与循环行为正确。
- [ ] 回溯正确恢复实体存在性与历史播放偏移。
- [ ] 从回溯恢复正向后，同一事件不重复创建或叠加。
- [ ] 反向 PCM 读取产生可通过精确样本测试验证的真倒放。
- [ ] callback 无 GC 分配、锁、阻塞和主线程 Unity API。
- [ ] 最坏 callback 耗时低于 DSP buffer 时长的 25%，诊断无风险告警。
- [ ] Editor 自动化测试通过，KC 场景可复现关键行为。

## 6. 完成后的决策报告

实施完成后记录目标开发机上的采样率、DSP buffer、并发声部数、平均/最大 callback 耗时及分配数据，并与“统一调度层 + `AudioSource` 池”比较：

| 维度 | PCM 流混音 | AudioSource 池 |
| --- | --- | --- |
| 可控的真倒放 | 待 KC063 验证 | 通常需预烘焙反向资源或专用实现 |
| 既有 Unity 音频能力 | 需自行补齐 | 原生保留 |
| 实现和维护成本 | 待 KC063 验证 | 较低 |
| 回溯事件一致性 | 待 KC063 验证 | 需统一调度层补足 |

最终结论必须明确选择：全量推广、限定特殊音效使用，或不采用。

## 7. KC063 原型实测结果（2026-09-18）

已完成隔离场景、PCM 混音核心、回溯桥接、诊断面板和 Editor 自动化测试。

### 自动化结果

- `PcmMixerCoreTests`：6 项通过、0 项失败、0 项跳过。
- 覆盖多声部饱和、循环回绕、反向样本读取，以及 256/512/1024-frame callback 长度。

### 运行时结果

在开发机 Unity 6000.3.12f1 的 KC063 场景中测得：

| 指标 | 结果 |
| --- | --- |
| 输出格式 | 48,000 Hz、双声道 |
| Unity DSP callback | 1,024 frames，21.3333 ms |
| 内部调度块 | 960 frames，20 ms |
| 最大 callback 耗时 | 0.4054 ms |
| callback 预算占比 | 约 1.9%（阈值为 25%） |
| callback 托管分配 | 0 B（最后 callback 采样） |
| 回溯起点行为 | 帧 0、样本 0，反向状态下循环声仍保持活跃 |
| 恢复正向行为 | 释放回溯后时间轴恢复推进，未出现重复声部 |

### 当前结论

基础技术链路可行：一个流式输出 `AudioSource` 能在 Unity 实际 callback 长度与 20ms 内部粒度不一致的情况下，完成多声部 PCM 混音、反向样本读取和时间回溯位置恢复，且 callback 观测到零托管分配。

该结论仅覆盖预解码的 2D PCM 原型。它不足以支持“立刻全量替换”现有音频系统：空间化、AudioMixer 效果、压缩长音频、并发抢占、资源内存预算和跨平台设备测试仍未验证。下一阶段应先将此实现限定为真倒放等特殊音效的候选方案，只有补齐这些专项验证后才评估全量推广。

## 8. Inspector 音频实验对象

KC063 现包含 `PCM Audio Experiment` 场景对象。其 `PcmMixerAudioExperiment` 组件在 Inspector 提供 `Clips` 数组，每项可配置 `AudioClip`、启用状态、开始时间、循环、音量和诊断名称。该对象不带 `AudioSource`；唯一输出仍是 `PCM Stream Mixer` 上的流式 `AudioSource`。

进入 Play Mode 时，实验对象会在主线程使用 `AudioClip.GetData` 预解码配置资源，并在必要时重采样至当前设备输出采样率，再将不可变 PCM 数据交给混音器。若导入设置使 `GetData` 不可用（常见于 Streaming），诊断和 Console 会提示改用 `Decompress On Load`。音频 callback 不访问 `AudioClip`。

实测将 `player_jump1.wav` 与 `player_bounce_low1.wav` 配置到数组后，两项均从 44.1 kHz/单声道成功预解码并重采样到 48 kHz；场景中检测到的 `AudioSource` 总数仍为 1。此配置下 callback 最大耗时为 0.3145 ms（DSP buffer 为 21.3333 ms），最后 callback 的托管分配为 0 B。包含重采样测试在内的 `PcmMixerCoreTests` 为 7 项通过、0 项失败。
