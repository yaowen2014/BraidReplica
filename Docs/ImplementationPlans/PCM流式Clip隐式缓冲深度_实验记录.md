# PCM 流式 Clip 的隐式缓冲深度：实验记录（400 ms）

日期：2026-09-23
状态：结论已用两组独立数据交叉验证；**构建版是否相同未验证**（本轮只在 Editor 内测试，用户决定）
关联：

- `Docs/ImplementationPlans/PCM流式音效回调节流_执行计划.md`（本文为该计划第 3 步"架构调整"的直接依据）
- `Docs/ImplementationPlans/PCM音效延迟排查_诊断报告.md`（更早的延迟分段测量）
- `Assets/KnowledgeChecks/Checks/KC063_PCMStreamMixerRewind/ONE_SHOT_LATENCY_CHECK.md`（KC063 最简实验场景）
- 原始日志：`问题相关.log`（用户在 `KC063OneShotLatencyProbe.OnPcmRead` 里加调试输出后产生）

## 一、结论摘要

Unity 的流式 AudioClip（`AudioClip.Create(..., stream: true, OnPcmRead)`）内部维护一段**约 400 ms 的前置缓冲**，并且**不是按固定帧数、而是按固定时间（400 ms）**维护的：

| clip 采样率 | 稳态每波帧数构成 | 一波总量 | 折算时间 | 启动那一波 |
| --- | --- | ---: | ---: | ---: |
| 44,100 Hz（KC063 探针） | 8 × 2048 + **1256** | 17,640 帧 | **400.0 ms** | 35,280 帧 = 800 ms |
| 48,000 Hz（对照实验） | 9 × 2048 + **768** | 19,200 帧 | **400.0 ms** | 38,400 帧 = 800 ms |

推论：

1. `17,640` 不是配置项，只是 `44,100 × 0.4 s` 的换算结果；换个采样率数字就变，**时间恒定 400 ms**；
2. 补货粒度是 **2048 帧**（= 8 × 256，256 是 Project Settings → Audio 里的 DSP buffer 长度），一波中最后一笔是"补到 400 ms 目标还差多少"的余数（44.1 kHz → 1256；48 kHz → 768）；
3. 启动时是**双倍预填充（800 ms）**；
4. 这个深度**不在我们代码里、也不在 Project Settings 里**，`AudioClip.Create` 与 `AudioSettings.Reset` 都没有对应参数 ⇒ **只能观测，不能配置**；
5. 因此短音效走这条路径的延迟下限就是这 400 ms（写入的采样排在队列尾部，0–400 ms 才被播出），而原生 `PlayOneShot` 不经过该队列，所以同素材、同设备下"`F` 立刻响、`空格` 慢半拍"。

## 二、实验环境

| 项 | 值 |
| --- | --- |
| 宿主 | Unity Editor（Play 模式），Windows |
| Device DSP buffer | 256 samples × 4 buffers = **21.3 ms** @ 48000 Hz |
| 设备采样率 | 48,000 Hz |
| 探针 clip | `cannon_fire_monstar1`，44,100 Hz，8067 帧，预载 `state=Loaded` |
| 时钟 | `System.Diagnostics.Stopwatch`，`Frequency = 10,000,000` ⇒ **1 tick = 100 ns**（即 10,000 tick = 1 ms） |

## 三、方法与原理

### 3.1 数据来源一：探针回调日志（`问题相关.log`）

探针在 `OnPcmRead` 开头打了一行：

```
Regular Write Callback: <callbackStartTicks> <frames>
```

- `callbackStartTicks` = 回调进入时的 `Stopwatch.GetTimestamp()`（原始 tick，除以 `Frequency` 才是秒）；
- `frames` = `data.Length / 2`，即 Unity 本次要求我们填充的帧数。

解析方法（按时间顺序取相邻两条求差，再按"间隔 > 100 ms 视为换波"分组）：

```bash
# 逐条列出间隔
awk '/^Regular Write Callback:/ {t=$4+0; f=$5+0; n++; if(prev>0){d=t-prev;
  printf "#%3d frames=%5d delta=%9d ticks (%8.3f ms)\n", n, f, d, d/10000.0} prev=t}' 问题相关.log

# 总量与交付率
awk '/^Regular Write Callback:/ {t=$4+0; f=$5+0; n++; total+=f; if(first==0) first=t; last=t}
  END{span=(last-first)/10000.0; printf "records=%d frames=%d span=%.3f s delivered=%.0f frames/s\n",
  n, total, span/1000.0, total/(span/1000.0)}' 问题相关.log
```

### 3.2 数据来源二：对照实验（换采样率）

REPL 脚本 `.codex_tmp/kc063_rate_compare.cs` 的 `Kc063RateCompare.BurstPattern(seconds)`：新建一个**设备采样率（48 kHz）**的静音流式 clip（`volume = 0`，只关心 Unity 何时来取数据），记录每次回调的帧数与时间戳，然后按同样的规则分组打印。

```bash
./Packages/com.lambda-labs.unity-repl/repl.sh -f .codex_tmp/kc063_rate_compare.cs
./Packages/com.lambda-labs.unity-repl/repl.sh -e 'Kc063RateCompare.BurstPattern(2.5f)'
```

对照组与探针的唯一差别是 clip 采样率（48 kHz vs 44.1 kHz），其余（波形内容、loop、volume、场景、会话）完全一致。

## 四、原始数据

### 4.1 探针日志（clip 44.1 kHz）

总量：171 条回调、335,160 帧、跨度 7,115 ms（含启动预填充）。

稳定期的一个完整周期（接着上面连续两条记录）：

| 记录 | frames | 距上一条 |
| --- | ---: | --- |
| 波首 | 2048 | **397.6 ms**（等上一波播完） |
| 波内第 2–8 条（7 条） | 2048 ×7 | 0.044–0.18 ms |
| 波内最后一条 | **1256** | 0.046 ms |

```
8 × 2048 + 1256 = 17,640 帧
17,640 ÷ 44,100 Hz = 400.0 ms     ← 与"波间隔 400 ms"一致
```

稳态换波间隔（16 个样本）：394.7 / 397.6 / 397.9 / 398.1 / 398.2 / 398.5 / 398.8 / 399.1 / 399.5 / 399.5 / 399.7 / 399.7 / 400.0 / 400.3 / 401.1 / 407.3 ms（median ≈ 399.5 ms）。

启动那一波：**35,280 帧 = 800.0 ms**（44,100 × 0.8），波内间隔最大 2.1 ms，其余 0.06–0.2 ms。

### 4.2 对照实验（clip 48 kHz）

```
device rate = 48000 Hz, clip rate = 48000 Hz, callbacks = 79
  #  1 frames= 2048 delta=1465 ticks (0.147 ms)
  #  2 frames= 2048 delta=  10 ticks (0.001 ms)
  #  3 frames= 2048 delta=   7 ticks (0.001 ms)
  ...（波内约 7–39 tick，即 0.7–3.9 µs）
  burst#1 callbacks=19 frames=38400 (= 800.0 ms @48000)
  burst#2 callbacks=10 frames=19200 (= 400.0 ms @48000)
  burst#3 callbacks=10 frames=19200 (= 400.0 ms @48000)
  ...（此后每波都是 19,200 帧 = 400.0 ms）
```

即 48 kHz 下：`9 × 2048 + 768 = 19,200 帧 = 400.0 ms`，启动波 `19 × 2048 = 38,400 帧 = 800.0 ms`。

## 五、分析过程

1. **先算"每波总量 ÷ 采样率"**：17,640 ÷ 44,100 = 400.0 ms，恰好是整数毫秒 ⇒ 怀疑目标是**固定时间**而不是固定帧数；
2. **换采样率做对照**：48 kHz 下每波 19,200 帧，19,200 ÷ 48,000 = 400.0 ms ⇒ 假设成立，"固定 16,384 帧（2^14）"之类的猜测被否掉；
3. **解释余数 1256 / 768**：补货粒度固定为 2048 帧，一波的最后一笔只补到目标为止——44.1 kHz 差 1256 帧、48 kHz 差 768 帧，两者对应的**时间**都是把缓冲补到 400 ms；
4. **解释启动双倍**：第一波是 800 ms（44.1 kHz 35,280 帧 / 48 kHz 38,400 帧），之后回落到 400 ms 稳态；
5. **排除"是我们配置的"**：
   - `AudioClip.Create(name, lengthSamples, channels, frequency, stream, callback)` 没有任何缓冲深度参数；
   - `AudioSettings.Reset(AudioConfiguration)` 只能改 `sampleRate / numRealVoices / numVirtualVoices / speakerMode / dspBufferSize`；
   - Project Settings → Audio 的 DSP Buffer Size 当前是 `256 × 4 = 21.3 ms`，比 400 ms 小 19 倍，量级与形态都不符（它是设备侧混音块，不是流式队列）。
6. **自洽性检查**：
   - 交付率 = 17,640 帧 ÷ 400 ms = 44,100 帧/秒 = clip 采样率 100% ⇒ 供给没问题，**不是"回调次数不够"**；
   - 与 KC063 HUD 的独立读数一致（每波间隔 median 400 ms、交付率 100%）；
   - 也解释了 HUD 早期"18 次/秒 / 36 次/秒"的跳变：那是同一 burst 信号在 0.5 s 窗口下的混叠，而不是两个真实速率。

## 六、结论与影响

1. **机制**：Unity 的流式 clip 在内部维护约 400 ms 的前置缓冲，按 2048 帧的粒度一波波补齐（启动 800 ms），补完就静默到缓冲被消耗到阈值；回调"平时 500 tick 一次、每 9 次一个 1256、然后隔 4,000,000 tick"三种现象都是这一条机制的不同侧面。
2. **延迟**：任何写进回调的采样都排在队列尾部 ⇒ 听到的时间 = 队列里已有的量，即 **0–400 ms**（实践中偏 200–400 ms，与用户听感一致）。原生 `PlayOneShot` 不经过该队列，所以没有这段延迟。
3. **不可配置**：改 clip 采样率（两种都是 400 ms）、改 DSP Buffer Size 都动不了它；没有公开 API。
4. **修复方向**：短音效不应走流式回调；把解码后的 PCM 用 `AudioClip.Create(stream: false, data)` 做成常驻 clip、用 `PlayOneShot`/`PlayScheduled` 播放（回溯所需的倒放版本可按 `BackgroundMusicRewindPlayer` 的先例预生成）；BGM 继续走流式（400 ms 缓冲对长曲无害）。
5. **口径更正**：游戏内 HUD 的 Δ（入队 → 首次写进 DSP 缓冲，实测 58–86 ms）量的是"我们写进去"的时刻，**不含这 400 ms 队列**；所以"管线 58 ms"与"耳朵 300–500 ms"可以同时成立。

## 七、未验证项

1. **构建版是否同样是 400 ms**：本轮按用户决定只在 Editor 内测试，未做构建版对照；若以后在真机验收，需要重新量一次（同一脚本即可）；
2. **400 ms 这个常数在 Unity 文档中的出处**：本文是实测反推，没有找到官方文档或设置项与之对应；
3. 是否与平台/驱动（WASAPI 共享/独占）相关，未验证。
