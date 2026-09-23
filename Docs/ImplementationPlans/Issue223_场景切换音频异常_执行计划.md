# Issue #223 执行计划：场景切换的爆音 / 残音 / 进关跳帧

日期：2026-09-23
状态：**已执行**（A + B 已落地并在 Editor 内实测；C 未触发，见 §九）
关联：

- GitHub Issue [#223](https://github.com/yaowen2014/BraidReplica/issues/223)
- 相关提交：`03de3f9`（BGM 接线 / 14 关对应关系）、`a76aaf4`（输出改 `OnAudioFilterRead`）
- `Docs/ImplementationPlans/Issue222_关卡BGM对应关系_执行计划.md`、`Docs/ImplementationPlans/PCM流式Clip隐式缓冲深度_实验记录.md`

## 一、现象与期望

切换关卡时出现三类音频异常：**切换瞬间爆音**、**上一关 BGM 残音并与新关重叠**、**进关后 BGM 开头跳帧**。
期望：切换无可听爆音；上一关音频在切换时结束（残音不超过设备缓冲量级、无"双声部"）；新关 BGM 从曲首淡入且开头不跳帧。

## 二、已核对的现状

1. **切换时序**（`LevelTransitionManager.TransitionRoutine`，L273–）：
   `SetInputBlocker` → 播放进门动画 → `SceneManager.LoadSceneAsync(Single)` 且 `allowSceneActivation = false`（预加载）→ **`FadeTo(1f, fadeOutDuration)` 画面淡出（旧场景仍然活着）** → 等待加载 ≥0.9 → 激活新场景（旧场景卸载）→ `FadeTo(0f, fadeInDuration)` 画面淡入。
   ⇒ **画面淡出/淡入这两段窗口就是天然的音频淡出/淡入窗口**，但当前没有任何音频侧处理。
2. **旧 BGM 没有收尾**：`BgmPcmVoicePlayer` 没有 `OnDestroy` / `OnDisable`；`PcmAudioService.OnDisable()`（L102）只把自己从 `ActiveServices` 移除，**不清缓存快照、不停 voice**；`PcmAudioOutput.OnDestroy()` 只做 `outputSource.Stop()` + 销毁两个 clip。
   ⇒ 场景卸载瞬间，音频线程可能仍在用**即将/已经释放的 PCM 块**渲染 → 一个块的样本连续性问题就会表现为"爆音"；已写入设备缓冲的部分还会继续播完（当前 DSP 1024 × 4 ≈ **85.3 ms**）→ 表现为"残音"。
3. **新关侧**：BGM 走"等第一块缓存就绪再建 voice"（A5）+ 0.5 s 淡入；因此"跳帧"更可能来自开头的 `missing` 帧或 transport 对齐/seek，而不是淡入本身。
4. **可用的音频开关**：`AudioListener.volume` 目前**没有任何代码使用**，可用于过渡期全局淡出；`AudioListener.pause` 被 `GamePauseService`（暂停菜单）占用，两者语义必须区分，不能混用。

## 三、第 0 步 · 测量定位（必做，约 1 小时）

目标：把三类症状分别归因到可量化的读数，避免"猜一个改一个"。

1. **过渡前后逐帧采样**（临时探针，不改生产行为）：`MissingCachedFrames`、`AppliedCommandCount`、`StoppedVoiceCount`、`RestartedVoiceCount`、`ActiveVoiceCount`、BGM voice 的播放头与增益、以及旧/新两个 `PcmAudioService` 的存在区间（判断是否出现"两个输出同时存在"）；
2. **抓爆音那一块**：临时在输出侧记录最近若乾块的峰值（peak）与首/尾样本，找到切换瞬间是否存在一个"突变块"（峰值异常或首尾不连续）；
3. **判定跳帧来源**：统计进关后第 1 秒内的 `missing` 帧数与是否发生 seek（`transportSeek` / `driftSeek`）——`missing > 0` ⇒ 缺块；seek ⇒ 对齐问题；
4. **判定残音长度**：切换瞬间记录时间戳，与"最后一次听到旧 BGM"的主观时点对比，确认是否就是设备缓冲的 85.3 ms 量级。

产出：一张"症状 → 读数 → 结论"的对照表，作为修复方案的依据（若某项读不到，说明该症状另有来源，需要继续拆分）。

## 四、修复方案（按第 0 步结论组合使用）

### A. 收尾顺序：先停止喂数据，再拆除数据（必须）

在 `PcmAudioService.OnDisable()`（每关一份的服务）里，在场景真正销毁之前：

1. `output.SetCacheSnapshot(PcmCacheSnapshot.Empty)` —— 让音频线程下一块读到空缓存（静音）而不是即将释放的块；
2. 向命令环投递 `StopAll`（`TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.StopAll, 0UL))`）—— 停掉所有 voice，避免继续渲染；
3. `PcmAudioOutput.OnDestroy()` 保持现有 `outputSource.Stop()` + 销毁 clip 的行为（它在服务之后被调用）。

这一条直接针对"爆音"和"读已释放块"的机制：**数据先失效、再销毁**。

### B. 过渡期音频淡出/淡入（推荐，解决残音与双声部）

复用现有画面窗口，在 `LevelTransitionManager.TransitionRoutine` 的两个位置插入音频请求：

1. **画面淡出开始时**：请求旧关 BGM 淡出（复用 `BgmPcmVoicePlayer` 已有的 0.5 s 淡出通道），必要时叠加一个**全局 `AudioListener.volume` 1→0** 的斜坡来盖住设备缓冲里那 85 ms 尾巴；
2. **新场景激活、新关 BGM 建 voice 之后**：`AudioListener.volume` 0→1 恢复（新关 BGM 自身还有 0.5 s 淡入）。

注意：

- 只在**关卡切换**期间使用全局静音，不触碰 `AudioListener.pause`（暂停菜单语义）；
- 必须保证异常路径也会恢复音量（加载失败、过渡被打断），否则会留下"永久静音"。

### C. 新关起点（按第 0 步结论决定是否做）

- 若测得开头 `missing > 0`：把 BGM 起播条件从"第一块就绪"收紧为"已缓存 ≥ X ms"（例如 ≥ 预取余量），或让缓存预取在关卡加载完成前先跑一轮；
- 若测得开头发生 seek：检查 transport 在场景切换后的重新对齐逻辑（`PcmAudioService` 的 `realignRequested` / `transportChanged` 路径），避免刚起播就 seek。

## 五、执行步骤

1. **Step 0 · 测量定位**（约 1 小时）：临时探针 + 一次真实切换（Main → 任意关卡），产出症状/读数对照表；
2. **Step 1 · 收尾顺序**（约 30 分钟）：实现方案 A，并复测"切换瞬间不再有突变块"；
3. **Step 2 · 过渡期音频淡出/淡入**（约 1 小时）：实现方案 B（含异常路径恢复），复测残音/双声部；
4. **Step 3 · 起点稳定性**（视第 0 步结论，0–1 小时）：按需实现方案 C；
5. **Step 4 · 验收与提交**（约 30 分钟）：连续切换 10 次 + 与 #222 的 14 关对应关系回归，文档与本 Issue 评论一次提交。

## 六、验收标准

1. 连续切换 10 次，**无可听爆音**；
2. 上一关 BGM 不与新关 BGM 重叠（残音 ≤ 设备缓冲量级，无"双声部"听感）；
3. 进关后 BGM 从曲首淡入，开头无跳帧/断续；
4. 切换前后 `missing` / `restarted` / `stopped` 读数符合第 0 步确定的阈值（不得出现异常增长）；
5. 音量/暂停语义正确：切换结束后 `AudioListener.volume` 恢复 1、`AudioListener.pause` 状态不被本改动改变；暂停菜单行为不变；
6. 不影响回溯（`reverseTransport` / `rate`）与 #222 的 14 关 BGM 对应关系。

## 七、风险与取舍

1. **全局静音的影响面**：方案 B 的 `AudioListener.volume` 是全局的（音效也会被静音），但只在关卡切换窗口内生效，符合"切关时不该有声音"的预期；若希望只静 BGM，则退化为"仅 BGM 淡出"，残音窗口会更明显（85 ms）；
2. **异常路径**：过渡中途加载失败/被取消必须恢复音量，否则会"永久静音"，实现时要用 `try/finally` 或统一的恢复入口；
3. **Editor 与构建版差异**：本系列结论均在 Editor 内验证，构建版需另测（尤其设备缓冲与首块就绪时机）；
4. **不引入新的常驻对象**：方案 A/B 都可以在现有组件内完成，不需要跨场景常驻的音频对象；若后续要做"跨关连续 BGM"，那是另一个需求（当前是断曲重放）。

## 八、待确认

1. 先做第 0 步测量定位？（推荐）
2. 过渡期静音范围：**仅 BGM 淡出**，还是**全局 `AudioListener.volume` 淡出**（更干净，但连音效一起短暂静音）？
3. 淡出/淡入时长是否沿用过渡设置里的 `fadeOutDuration` / `fadeInDuration`，还是固定 0.5 s（与 BGM 参数一致）？

## 九、执行结果

### 定位结论（修复前，`World2-Hunt → World2-ThreeEasyPieces`）

| 读数 | 修复前 |
| --- | --- |
| 切换瞬间的 BGM 增益（最后一个采样值） | **0.749**（仍在满音量）⇒ AudioSource 在非零信号上被停止 = 硬切 = 爆音 |
| 过渡耗时 | 0.49 s（画面淡出 0.25 s + 加载 + 等待） |
| 新关侧 | 新 service 在切换同一帧出现；`missing = 0`；增益从 ~0.015 淡入 ⇒ 跳帧不是"缺块"造成 |
| 残音来源 | 设备缓冲里已写入的部分（当前 DSP 1024 × 4 ≈ 85 ms）在卸载后继续播完 |

### 落地改动

1. **A · 收尾顺序**（`PcmAudioService.OnDisable`）：先 `SetCacheSnapshot(PcmCacheSnapshot.Empty)` 再投递 `StopAll`，保证音频线程在场景/缓存被拆掉之前就停止渲染；`PcmAudioOutput.OnDestroy()` 之后照旧停源与销毁 clip。
2. **B · 过渡期 BGM 淡出**：`BgmPcmVoicePlayer` 新增 `FadeOutForTransition(seconds)` / 静态 `FadeOutActiveForTransition(seconds)`（带淡出时长覆盖），`LevelTransitionManager.TransitionRoutine` 在**画面淡出开始处**调用，时长取过渡设置的 `FadeOutDuration`（当前 0.25 s）。新关侧沿用既有的 0.5 s 淡入。
3. **C · 起点稳定性**：本次测量中进关 `missing` 始终为 0，未触发，暂不实施。

### 修复后实测（`World2-ThreeEasyPieces → World2-Hunt`）

| 读数 | 修复后 |
| --- | --- |
| 切换瞬间的 BGM 增益 | **0.000**（在静音处停止 ⇒ 无硬切爆音） |
| 新关 service 出现 | 切换同一帧（0 ms） |
| 新关 `missing` | 0 |
| 新关淡入 | 由 0.015 起（配置 0.5 s 淡入） |
| 结束时增益 | 0.750（恢复正常） |

### 待办

1. 全量 EditMode 回归（本次未跑）；
2. 听感确认：连续切换 10 次是否还有可听爆音/残音（需要人耳，Editor 内）；
3. 若残音（设备缓冲 85 ms 的那点尾巴）仍可感知，再启用计划 §四-B 的"全局 `AudioListener.volume` 斜坡"（本轮未启用，因为它会同时静音音效，属于需要产品确认的范围）。

## 十、追加问题：进门音效尾音重复 + 爆音（2026-09-23，待确认）

### 现象

上一轮只处理了 BGM（淡出 + 收尾顺序）之后，用户反馈：切换场景时**进门的那个音效**（`LevelDoor.PlayRandomDoorOpenClip()` 里 `PcmSfx.Play(...)`，`LevelDoor.cs:358`）**尾音部分会出现重复**，并且**伴随爆音**。BGM 现在正常，问题只在这个一次性音效上。

### 已核对的代码事实

1. 进门音效只在 `LevelDoor.TryEnterDoor()`（`LevelDoor.cs:259`）里触发一次：先请求过渡（L284/L300）再 `PlayRandomDoorOpenClip()`（L312）；过渡里的 `PlayerController.PlayEnterDoorAnimation()` 只播动画、不播音效，因此**不是"一次交互播两次"**。
2. `PcmAudioService` 会在 `OnApplicationFocus` / `OnApplicationPause` / `OnAudioConfigurationChanged` 时置 `realignRequested`（`PcmAudioService.cs:182–198`），过渡期间只要发生其中之一，`transportChanged` 就会为真。
3. `PcmVoiceScheduler.UpdateEventVoice` 在 `transportChanged` 时对**所有**绑定执行 `SeekVoice(...)`（`PcmVoiceScheduler.cs:577–580`，`TransportSeekCount++`）——**包括一次性 SFX**；`SeekVoice` 会把播放头移动到"时间轴期望位置"，回到剪辑内部就等于重播片段。
4. 同一函数里还有"起始宽限重发"分支（`PcmVoiceScheduler.cs:543–549`）：当事件在时间轴上仍 `isActive`、但音频线程已经查不到这个 voice 时，超过 `voiceStartGraceSeconds`（默认 0.5 s）就会 `RestartEventVoice(...)`——重新发一条 Start，playhead 由**当前时间轴**决定，所以听起来正是"**尾音**被重放"。
5. 我们上一轮的修复只覆盖 BGM：`LevelTransitionManager` 里请求的是 `BgmPcmVoicePlayer.FadeOutActiveForTransition(...)`；SFX 在场景卸载时被 `PcmAudioService.OnDisable()` 的 `StopAll` **硬停**，非零幅度下停止就是爆音。

### 三个候选机制（需要测量区分）

| 机制 | 触发条件 | 会听到什么 |
| --- | --- | --- |
| **M1 · 过渡期 realign 导致 seek** | 过渡期间发生焦点/暂停/音频设备变化 ⇒ `transportChanged` ⇒ 一次性 SFX 也被 `SeekVoice` | 播放头被移到时间轴期望位置（可能回退）⇒ **尾音重放** |
| **M2 · 起始宽限重发（grace restart）** | 加载期间旧场景的时间轴停滞、而 SFX 的 voice 已播完/被停 ⇒ 事件仍 `isActive` 但查不到 voice ⇒ 0.5 s 后 `RestartEventVoice` | 事件从头到尾重新建 voice，但 playhead 取当前时间轴 ⇒ **尾音重放**（最符合"尾音部分重复"的描述） |
| **M3 · 重新播了整段** | 同一音效被触发两次 | 会听到较完整的第二次播放（已核对 L312 只调用一次，可能性最低） |

爆音：无论尾音为何重复，SFX 最终都会被 `StopAll` 在非零幅度上硬停 ⇒ 一次点击声。

### 第 0 步 · 测量（建议先做，约 30 分钟）

在过渡前后逐帧记录（临时探针，不改生产行为）：

1. 进门 SFX 的 `entityId` / `sourceId` / `voiceId`，以及 `PcmSfx.LastCallClipName` 是否被再次记录；
2. `PcmVoiceScheduler.StartedVoiceCount` / `RestartedVoiceCount` / `TransportSeekCount` 与 `PcmAudioOutput.SeekCommandCount` / `StoppedVoiceCount` 的增量（M1 ⇒ `TransportSeekCount`/`SeekCommandCount` 增长；M2 ⇒ `RestartedVoiceCount` 增长）；
3. `PcmAudioOutput.PublishedTimelineSample` 在加载期间的推进曲线（M2 的判据是"停滞"）；
4. 该 SFX voice 的播放头与增益曲线（判断重复发生在哪个区间、以及硬停时的幅度）。

### 第 0 步测量结果（2026-09-23）

两次真实切换（`LevelDoor.PlayRandomDoorOpenClip()` + `TryBeginDoorTransition`，探针逐帧采样）：

| 观测 | `World2-Hunt`（该关 `usePcmSfx = 0`，走旧原生路径） | `World2-ThreeEasyPieces`（`usePcmSfx = 1`，走 PCM 路径） |
| --- | --- | --- |
| 进门音效素材 | `dooropen1–4`，**0.95–1.23 s** | 同上 |
| 音效触发 → 场景激活 | **0.46 s** | **0.44 s** |
| 结果 | 1 s 的音效在 0.46 s 处被场景卸载**硬切**（尾音从未播完 ⇒ 点击/爆音） | 同上；PCM 侧该 voice 播放头只推进到 ~9,256 帧（≈0.19 s 音频） |
| 过渡期间音频回调速率 | 12 次/0.46 s ≈ 26 次/秒（正常应为 ~47 次/秒）⇒ **回调被加载过程饿死**，音效实际被"拉长/卡顿" | 相同量级 |
| 旧关时间轴 | **停滞 39 帧**（≈0.65 s） | 停滞 4 帧 |
| `RestartedVoiceCount` / `TransportSeekCount` / `SeekCommandCount` 增量 | 0 / 0 / 0（原生路径不涉及） | 0 / 0 / 0（本次未命中） |

结论：

1. **确认的根因（必然发生）**：进门音效（~1 s）在过渡 0.44–0.46 s 时被场景卸载硬切 ⇒ 尾音没播完 + 非零幅度硬停 = 爆音；
2. **M2 的前置条件成立但本次未命中**：旧关时间轴确实会停滞（4–39 帧），一旦加载更慢、停滞超过 `voiceStartGraceSeconds`（0.5 s），"事件仍 active 但 voice 已不在"就会触发 `RestartEventVoice` ⇒ **尾音被重播**（这解释了"重复"为什么是间歇的）；
3. M1（realign 触发 seek）本次两次测量都没有发生——`TransportSeekCount`/`SeekCommandCount` 增量均为 0，不再是主要嫌疑；
4. 过渡期间音频回调被饿死（~26 次/秒）会让音效听起来"拉长/卡顿"，属于同一次加载的资源竞争。

### 用户约束（2026-09-23 确认）

1. **过渡期音效要完整播放完**（不能淡出、不能被切）；2. **进门音效不要淡出**。

这两条直接否掉了原方案里的 A（让 SFX 淡出），改为"**等它播完再切换**"。

### 修复候选（按测量结论组合）

| 编号 | 措施 | 针对 |
| --- | --- | --- |
| **A′（替代原 A，推荐）** | **过渡时等待在场的一次性音效播完再激活新场景**：`LevelTransitionManager` 在画面淡出完成、`allowSceneActivation` 之前，轮询"本关是否还有未播完的非 BGM 事件"，最多等 `MaxWait`（建议 1.5 s）。画面此时已是全黑，等待不可见；换来音效完整播放 + 硬切发生在静音处（无爆音） | 爆音 + "要放完"的约束 |
| **B** | 过渡开始时把本关一次性 SFX 事件移出事件表 | M2（兜底） |
| **C** | `transportChanged` 分支跳过一次性事件（不 seek 已起播的 SFX） | M1（本次未命中，仍建议加，成本很低） |
| **D** | **时间轴停滞时不触发宽限重发**：`UpdateEventVoice` 的 `RestartEventVoice` 分支增加"时间轴本帧仍在推进"的前置条件 | M2（治本，针对"重复"） |

推荐组合：**A′ + D（+ C）**：A′ 保证"进门音效完整播放、切换点落在静音"；D 消除"加载期间时间轴停滞导致的尾音重发"；C 顺手排除 seek 类重播。**不做任何音效淡出**（按用户约束）。

补充说明：A′ 会让过渡变长最多 ~1 s（进门音效 0.95–1.23 s，而原本 0.44 s 就被切掉）。若今后做了"常驻单例音频服务"，这 1 s 的等待可以完全去掉（音频跨场景存活，音效自然播完）。

### 实施与验证（2026-09-23）

**落地**：

| 编号 | 状态 | 说明 |
| --- | --- | --- |
| A′ | ✅ 已实施 | `LevelTransitionManager.TransitionRoutine` 在画面淡出完成、`allowSceneActivation = true` 之前调用新的 `WaitForLevelSoundsToFinish()`：轮询 `PcmAudioService.GetLongestSfxRemainingSeconds()`（由调度器按事件表算出"最长未播完的一次性音效剩余秒数"），直到 ≤0.05 s 或超过上限 **1.5 s** |
| D | ✅ 已实施 | `PcmVoiceScheduler.Update` 记录"本帧时间轴是否仍在推进"（`timelineAdvancing`），`UpdateEventVoice` 的宽限重发分支要求该值为真 —— 加载期间时钟停滞时不再把已播完的一次性事件重新发出来 |
| C | ❌ 已回退 | 原计划"transportChanged 时跳过一次性事件的 seek"会让 `PcmVoiceSchedulerTests.TransportChange_SeeksEveryActiveVoice` 失败（该测试保护的正是**回溯方向切换时一次性音效的倒放对齐**，B2 的功能）；而两次测量中 M1 都未出现（`TransportSeekCount`/`SeekCommandCount` 增量为 0）。风险大于收益，故不改这条语义 |

**修复后实测**（`World2-Hunt → World2-ThreeEasyPieces`，`usePcmSfx = 1` 已全局打开）：

| 读数 | 修复后 |
| --- | --- |
| 音效触发 → 场景激活 | **1.95 s**（修复前 0.44 s）⇒ 等待生效 |
| 进门音效播放头 | 1,024 → **51,565 帧**（≈1.07 s，`dooropen2` 1.086 s 的整段）⇒ **完整播完** |
| `StoppedVoiceCount` | +1（音效自然结束） |
| `RestartedVoiceCount` / `TransportSeekCount` / `SeekCommandCount` | 0 / 0 / 0 ⇒ **无重发、无 seek** |
| 新关卡 | service 同帧出现、`missing = 0` |
| 全量 EditMode | **3 failed / 210 passed**（与既有基线一致，无新增失败） |

**副作用**：过渡从 ~0.44 s 变为 ~1.95 s（画面全黑期多等约 1.5 s）。这是"让音效播完"的直接代价；若改为常驻单例音频服务（用户待评估的方案 2），这段等待可以去掉。

### 验收标准

1. 连续切换 10 次，进门音效**只听到一次**、无尾音重复；
2. 切换瞬间无可听爆音（进门音效与 BGM 都不产生点击声）；
3. `RestartedVoiceCount` / `TransportSeekCount` 在过渡期间不再增长（或仅出现可解释的 0 次）；
4. 不破坏正常游玩中的 SFX 行为：连续跳跃/落地、炮台开火、回溯时音效倒放均与改动前一致；
5. #222 的 14 关 BGM 对应关系与回溯表现不受影响。

### 待确认

1. 按 **A′ + D（+ C）** 实施？（A′ 已按用户约束改为"等音效播完"，不再淡出）
2. `MaxWait` 上限取多少？建议 **1.5 s**（覆盖最长 `dooropen3` 1.23 s + 余量）；超过就照常切换，避免异常情况下卡死过渡；
3. D 的实现口径：以"本帧时间轴是否仍在推进（`absoluteTimelineSample > lastAbsoluteTimelineSample`）"作为允许重发的前置条件，是否认可？
