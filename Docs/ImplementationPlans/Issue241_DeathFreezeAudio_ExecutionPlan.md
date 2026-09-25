# Issue241 死亡冻结期间音频同步冻结 执行计划

关联：[Issue #241](https://github.com/yaowen2014/BraidReplica/issues/241)；前置：[#240](https://github.com/yaowen2014/BraidReplica/issues/240)（回溯速度 0 时音频冻结）与 `Docs/ImplementationPlans/Issue240_BgmZeroSpeedFreeze_ExecutionPlan.md`。

## 目标

让死亡冻结（`TimeRewindManager.IsDeathFreezeActive`）在 PCM 音频路径下与旧路径听感一致：冻结期间 BGM 不推进（静音），解冻后从原位置继续；不影响回溯、回溯冻结（`x 0`）与正常播放。

## 现状与根因

1. 死亡冻结不是回溯会话：`isRewinding == false`、`CurrentTimeSpeed == 0`。
2. `PcmAudioOutput.Update` 只发布 `publishedReverseTransport = manager.IsRewindingFor(this)` 与 `publishedTimeSpeed`；冻结期间前者为 false。
3. `PcmTimelineTransport.ComputeRate` 在 `rewinding == false` 时恒返回 `+1`，与时间轴是否暂停无关 → BGM 继续正常播放。
4. 旧路径 `BackgroundMusicRewindPlayer.Update` 在 `IsDeathFreezeActive` 时 `PauseForWorldFreeze()`（静音、位置保持），解冻后 `ResumeAfterWorldFreeze()`。

死亡与解冻的流程（决定了实现约束）：

1. 玩家死亡 → `PlayerController.ApplyDeathState()`（`isDead` 是 `[RewindField]`，尸体继续下落）；
2. `PlayerDeathWorldFreezeController` 在尸体下边缘接近屏幕下边缘时 `SetDeathFreezeActive(true)`，该控制器在 `manager.IsRewinding` 为真时不会触发冻结；
3. 玩家通过**回溯**撤销死亡：回溯恢复 `isDead == false` → 控制器 `ResetFreezeState()` → `SetDeathFreezeActive(false)`。

因此本 Issue 不引入"死亡后自动重开"的路径，冻结的解除要么是回溯、要么是场景切换。

## 改动清单

### 1. `PcmAudioOutput`：发布冻结状态（会话外才算冻结）

新增 `publishedTimelineFrozen`：

```
manager != null && manager.IsDeathFreezeActive && !manager.IsRewindingFor(this)
```

必须排除回溯会话：冻结后玩家按回溯键撤销死亡时，`IsDeathFreezeActive` 仍会短暂为 true，而音频应当立刻交给回溯传输（倒放），而不是继续保持静音。

### 2. `PcmTimelineTransport`：冻结输入优先于其它分支

`Advance(...)` 增加 `timelineFrozen` 入参，`ComputeRate` 判定顺序改为：

1. `timelineFrozen` → `0`；
2. `!rewinding` → `+1`；
3. `rewinding && commandedSpeed == 0` → `0`（#240 的回溯冻结，保持现状）；
4. 其余 → 符号取命令、幅度取 `max(DefaultMinimumRewindRate, 实测)`。

同时在**冻结状态发生变化时重置测量窗口**：冻结期间运动时钟停住，若不重置，解冻后第一个测量窗口会把冻结时长算进分母，实测速率被算成"1 / 冻结秒数"，进而被 0.5 下限顶成半速播放。解冻时用正常时间速率（+1）重新播种。

### 3. `PcmAudioService`：把冻结状态喂给传输层

与 `rewinding` / `commandedSpeed` 并列传入 `output.PublishedTimelineFrozen`；`transportChanged` 的语义不变。

### 4. 不需要改动的部分

- `PcmVoiceMixer` / `PcmVoiceScheduler`：#240 已经把"传输速率为 0"实现为"播放头不推进 + 输出静音 / 调度器只记账"，冻结态直接复用。
- `BackgroundMusicRewindPlayer`（旧路径）保持不变。
- `PlayerDeathWorldFreezeController`、`TimeRewindManager` 的冻结时机保持不变。

## 决策点

### D1 死亡冻结期间 BGM 的行为

按下述语义实现（与旧路径 `Pause()` 的听感一致）：播放头不推进、输出静音、解冻后从原位置继续。这一条没有其它合理选项，仅作为确认项。

### D2 死亡冻结期间 SFX 的行为

- **A（建议）统一冻结**：SFX 与 BGM 共用同一传输速率，因此一起冻结；一次性音效的播放头被保持，解冻（通常是回溯）后按当前传输方向继续。实现上不需要额外改动，语义与 #240 的"时间冻结 ⇒ 音频冻结"一致。
- **B 只冻结 BGM，SFX 播完**：与旧路径更接近（旧路径 SFX 走 `PlayOneShot`，不受 `PauseForWorldFreeze` 影响）。需要给 voice 增加"不随冻结保持"的标记，混音器在冻结态对这类 voice 继续按 `Rate × 1` 推进，调度器也要相应放行；属于额外机制，收益是死亡音效可以在冻结瞬间继续播完。

判断依据：冻结由"尸体即将离开屏幕"触发，通常已在死亡音效播放之后；且死亡恢复本身就是回溯（音效会随回溯倒放，属于既有设计）。因此建议 A；若你希望死亡音效任何情况下都播完，则选 B，并把改动范围扩大到 `PcmVoiceMixer` + `PcmVoiceScheduler`。

**已采用 A**：SFX 与 BGM 一起冻结，未引入"不随冻结保持"的 voice 标记，`PcmVoiceMixer` / `PcmVoiceScheduler` 保持不改。

### D3 死亡动画阶段（冻结之前）

保持现状：`ApplyDeathState()` 之后到冻结触发之前仍按正常时间播放，不做淡出或静音。

## 验证方案

### 1. EditMode 单测

- `PcmTimelineTransportTests` 新增：
  - `DeathFreeze_PublishesZeroRate`：`timelineFrozen == true` 时速率恒为 0（与 `rewinding == false`、命令为 0 的组合都要覆盖）；
  - `FreezeThenResume_KeepsTheMeasuredRateUsable`：冻结若干秒后解冻，速率立即回到 `+1`，不出现被冻结时长摊薄后的 0.5 档；
  - 回溯冻结（命令 0）与死亡冻结两种 0 的来源互不干扰：冻结解除后回到 `+1`，回溯中仍是 `-|speed|`。
- `PcmVoiceMixerTests` / `PcmVoiceSchedulerTests`：#240 的 `ZeroTransportRate_*` / `FrozenTransport_*` 已覆盖冻结态的混音与调度行为，本 Issue 只需确认复用而非重复新增（若 D2 选 B，则补 `FrozenTransport_LetsOneShotFinish` 一类的用例）。

### 2. 播放态探针（REPL）

场景 `World3-TightChannel`（PCM BGM 已启用）：

1. 进入 Play Mode，确认 `BgmPcmVoicePlayer.IsPcmActive`、BGM voice 已绑定；
2. 记录正常播放速率 `+1` 与播放头；
3. `TimeRewindManager.Instance.SetDeathFreezeActive(true)`，逐 tick 采样 `TransportRate`、`Output.IsReverseTransport`、BGM 播放头；
4. 再按住 `LeftShift` 进入回溯，采样速率与播放头，确认冻结让位给回溯；
5. 收尾：`ClearAllInput()`、`SetDeathFreezeActive(false)`、`SetRewinding(false)`、退出 Play Mode，确认 `Time.timeScale == 1`、`AudioListener.pause == false`、场景未变。

预期读数：

| 状态 | 修复前 | 修复后 |
| --- | --- | --- |
| 正常播放 | `rate=+1` | `rate=+1` |
| 死亡冻结 | `rate=+1`，播放头持续推进 | `rate=0`，播放头逐 tick 不变 |
| 冻结中按回溯键 | `rate≈-1`（本来就正常） | `rate≈-1`（冻结让位给回溯，不被冻结压住） |

### 3. 回归清单

1. 正常播放不受影响；
2. 回溯 `x -1/-2/-4/-8` 不受影响；
3. 回溯冻结 `x 0`（#240）保持"速率为 0、播放头不动"；
4. 真实死亡流程：死亡 → 尸体落向屏幕下边缘 → 冻结（BGM 停住）→ 回溯撤销死亡 → BGM 随回溯倒放 → 松开后正常播放；
5. 关卡切换、系统菜单暂停（`GamePauseService` 的 `AudioListener.pause`）不受影响。

## 实施与验证结果

实现落在 3 个运行时文件（`PcmAudioOutput` / `PcmTimelineTransport` / `PcmAudioService`）与 1 个测试文件（`PcmTimelineTransportTests`）；决策点 D2 采用 A，混音器与调度器未改动，直接复用 #240 的冻结语义。

EditMode 单测：PCM 音频相关测试类 **59 / 59 通过**，其中 2 项新增：

1. `DeathFreeze_PublishesZeroRateUntilTheWorldResumes`：冻结期间速率恒为 0，解冻回到 `+1`；
2. `DeathFreezeThenResume_DoesNotFoldTheHoldIntoTheMeasuredRate`：冻结 5 秒后解冻，`MeasuredRate` 不被摊薄。

播放态探针（`World3-TightChannel`，置 `isDead` 后 `SetDeathFreezeActive(true)`）：

| 状态 | 修复前 | 修复后 |
| --- | --- | --- |
| 正常播放 | `rate=1.000` | `rate=1.000` |
| 死亡冻结 | `rate=1.000`，播放头 1409749.6 → 1462212.6 → 1514675.7 | `rate=0.000`，播放头 802713.7 → 802713.7 → 802713.7 |
| 冻结中按回溯键 | — | `frozen=False reverse=True rate≈-1`，播放头反向推进，回溯把玩家恢复存活后冻结自动清除 |

收尾已确认：`Time.timeScale == 1`、`AudioListener.pause == false`、当前场景仍为 `World3-TightChannel`、已退出 Play Mode。

未覆盖：真实"摔死一次"的完整手动流程（探针用等价的死亡态 + 手动冻结替代），建议实机按回归清单第 4 条听一遍。

验证数据已写入 [Issue #241 评论](https://github.com/yaowen2014/BraidReplica/issues/241#issuecomment-5825178148)。

## 风险与对策

1. **冻结期间测量窗口被拉长**：见改动清单第 2 条的重置策略；用单测 `FreezeThenResume_KeepsTheMeasuredRateUsable` 固化。
2. **冻结与回溯同时为真**：用发布条件 `IsDeathFreezeActive && !IsRewindingFor(this)` 保证回溯优先；探针第 4 步专门覆盖。
3. **一次性 SFX 被保持后解冻续播**（D2 选 A 时）：死亡恢复走回溯，续播表现为倒放尾音，与既有回溯音效行为一致；如需避免，改选 B。
4. **解冻瞬间爆音**：与 #240 相同，冻结态输出静音是硬切，实测若可闻再考虑 5–20 ms 去咔哒斜坡。

## 交付物

1. `PcmAudioOutput` / `PcmTimelineTransport` / `PcmAudioService` 的改动与单测（若 D2 选 B 另含混音器与调度器）。
2. Issue #241 评论：单测结果 + 播放态探针读数（修复前后对照）。
3. 修复与本文档同一次提交，提交信息草案：

```
fix(audio): 死亡冻结期间音频与时间轴一起冻结 (#241)

根因：传输层只看"是否处于回溯会话"，死亡冻结既非回溯又把时间轴停住，速率仍为 +1，BGM 继续正常播放。
取舍：新增"时间轴冻结"发布状态（死亡冻结且不在回溯会话中），冻结时速率为 0 并复用 #240 的静音+保持播放头；
冻结状态切换时重置测量窗口，避免冻结时长被摊进速率测量。
验证：PCM 音频相关 EditMode 单测 59/59 通过（含 2 项新增）；播放态探针死亡冻结时速率 0 且 BGM 播放头
三次采样不变（修复前为 +1 且播放头持续推进），冻结中按回溯键立刻切回 ≈-1 倒放。
详见 Docs/ImplementationPlans/Issue241_DeathFreezeAudio_ExecutionPlan.md
Fixes #241
```

## 不在本次范围

1. 死亡→重开的流程改动（当前恢复依赖回溯，不改）。
2. 旧音频路径（`BackgroundMusicRewindPlayer`）的清理或迁移。
3. 系统菜单暂停、失焦暂停的音频策略。
