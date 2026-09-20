# 音频 voice 模型架构（参考资料）

本文是通用架构参考资料，讨论"每个音源自己持有播放头"的 voice 模型是否适用于本项目。问题背景与本次修复方案见 `ImplementationPlans/KC063BGM跳帧杂音诊断与修复方案.md`。

> **状态（2026-09-19）**：本模型已在 KC063 落地（阶段 1–5 完成），实测数据见 `ImplementationPlans/音频Voice模型迁移执行计划.md`。本文末尾「相关代码」指的是落地前的旧路径，落地后的实际文件是 `PcmVoiceMixer.cs`（voice 结构 + 无锁命令队列 + 混音核心）、`PcmStreamMixerRewindController.cs`（voice 表 + 命令消费）、`PcmMixerAudioExperiment.cs`（事件日志 + 活动集 + 漂移控制）；`PcmMixerCore.cs` 已删除。
>
> **把它用到项目正式音频（BGM / 音效）的可行性与风险**：见 `Docs/Audio_PCMStreamMixer_MigrationAnalysis.md`（结论：BGM 推荐迁移，音效不建议整体迁移）。

## 结论

**可行，而且是行业主流做法。** Unity 的 `AudioSource`、任何 DAW、FMOD/Wwise 的 voice 系统，都是"每个 voice 自己一个播放头"。它能把"为了对齐而跳样"这类问题从架构上消除。但对本项目（回溯游戏）而言，代价集中在**回溯一致性**上，需要一次性把三件事做对。

## 现有设计的本质

```text
SoundEntity = (sourceId, StartSample, FrameCount, Loop, Gain)   ← 无状态，不含播放头
渲染：sourceFrame = 时间线位置 − StartSample
```

它不是"每个声音记着自己的进度"，而是"**给定时间线位置，音频是纯函数**"（代码注释原文：*stores no mutable playback cursor: source position is always derived from timeline time*）。

这个性质换来的是：回溯时只需移动一个变量，所有声音（包括已播完的和尚未开始的）位置全部自动重算，不需要倒带 N 个播放头，也不会有累积误差。这正是它被设计成这样的原因。

## 能拿到的收益

| 收益 | 说明 |
| --- | --- |
| **跳样从根上消失** | 每个 voice 的播放头每次回调严格 +`frameCount`，不存在"为对齐而跳过 120 采样"这件事，同类杂音在架构上不可能发生 |
| 混音循环更简单 | 不需要"按绝对时间查找事件"，直接遍历活跃 voice 累加，代码量与心智负担都下降 |
| 触发音效延迟与抖动更小 | 不需要"提前 0.1 秒放置"这类补偿，voice 建好就开始推数据 |
| 单 voice 变速与倒放天然支持 | 播放头加减即可，做慢动作或加速的音乐效果很自然（实现细节见 `Audio_Resampling_Basics.md`） |

## 必须一起做对的三件事

### 1. 回溯一致性（最关键）

现在"回溯到第 N 帧 → 音频与第一次播放逐采样一致"是**免费**的。改成 voice 模型后该性质消失，必须显式补回来：

- **时间控制事件（暂停 / 回溯 / 跳转）发生时，按时间线重新推导每个 voice 的播放头**（等价于一次 seek）。即：常态不校正，只在游戏明确改变时间时才对齐。
- **重建在目标时刻应当存在、但已被淘汰的 voice**。这需要保留一条**事件日志**（谁在第几帧创建、来源、长度）。`SoundEntityTimeline` 已具备雏形（炮弹按固定网格确定性生成），玩家触发的音效则需要真正记录下来。
- 若不做这两条，回溯时会听到"音乐不在原来的位置"，或者该响的声音不响。

### 2. 起始点量化带来的抖动

当前设计里音效可以**从块中间的某一采样**精确开始（这正是 `firstSourceFrame = 0` 所检查的）。voice 模型下触发发生在主线程，音频线程可能正在渲染当前块，因此 voice 只能从**下一个块**开始：抖动 0–40ms。

缓解：统一加一个固定提前量（例如 2 个块），把随机抖动变成固定延迟——与当前按需炮弹的做法本质相同，只是延迟约为一半。

### 3. 缓存预取要跟随"所有活跃 voice"

现在预取只盯一个游标；voice 模型下要盯住所有活跃 voice 播放头的并集。逻辑不复杂，但要重写，并需定义 voice 上限（同时最多几个音源）与淘汰策略。

## 推荐形态：两者合体

> **voice 播放头常态自由推进（永不因漂移而校正），只在游戏显式改变时间（暂停 / 回溯 / 跳转）时按时间线统一 seek。**

这样同时得到：常态零跳样、回溯仍然精确（seek 依据仍是时间线）、起始精度与固定延迟可调。

一个关键论据来自时钟模型：**音频设备由自己的晶振驱动，与游戏循环的时钟存在实测约 0.7% 的速率差**（见诊断文档的实测数据）。因此"用游戏时间线推导音频位置"必然需要周期性校正，而任何校正对连续音频都是可听损伤；voice 模型让音频跟自己的时钟走，在物理上更正确。

另一个值得注意的关系：诊断文档中的**修复方案 B（连续内容播放时不做校正 + 硬边界保护）本质上就是这个方向的第一步**，区别只是它保留"单一游标"，而 voice 模型是"每 voice 一个播放头"。在"不跳样"这一点上两者等价；voice 模型的额外收益是更简单、起始更精确、可独立变速。

## 建议演进路径（分三步，每步可单独验证）

1. **先修校正止血**：实施方案 A 或 B，改动小、当天可验证。
2. **再把 `SoundEntity` 升级为带 `Playhead` 的 voice**：时间线仍作为 seek 依据，常态自由推进。
3. **最后把缓存预取改为跟随活跃 voice**。

每步都保留回溯能力，避免一次性大改导致回溯退化。

## 需要先明确的四个问题

| # | 问题 | 为什么它决定方案 |
| ---: | --- | --- |
| 1 | 回溯是"持续倒放"还是"跳转"？ | 持续倒放要求每个 voice 能以负速度平滑推进；跳转只需 seek |
| 2 | 倒放时是否需要听到声音倒放？ | 若倒放期间静音（只有画面倒放），seek 的实现可以大幅简化 |
| 3 | 同时最多几个音源？ | 决定 voice 上限、淘汰策略与预取范围 |
| 4 | 音效起始精度要求？ | 采样级精确（当前做法）还是 40ms 量化可接受（引擎常见做法） |

我的确认
1. 回溯时 "持续倒放“
2. 倒放时需要听到声音倒放
3. 同时最多几个音源: 最多 30 
4. 音效起始精度要求: 40ms 量化可接受

## 相关代码

- `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/Scripts/SoundEntityTimeline.cs`（事件模型与发布窗口）
- `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/Scripts/PcmMixerCore.cs`（按绝对时间定位并混音）
- `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/Scripts/PcmStreamMixerRewindController.cs`（游标推进与校正）
- `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/Scripts/PcmStreamCacheModel.cs`（可滑动 PCM 缓存）
