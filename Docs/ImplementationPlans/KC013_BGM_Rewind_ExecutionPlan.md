# KC013 背景音乐循环播放与时间回溯同步执行计划

## 目标

基于 [KC013_BGM_Rewind.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/KC013_BGM_Rewind.md:1)，实现一个可复用的背景音乐播放能力，使游戏进入运行状态后自动循环播放单条背景音乐，并在触发时间回溯时，使音乐播放进度与现有时间线同步回退。

## 实施范围

本次执行计划覆盖以下内容：

1. 通用背景音乐回溯组件设计
2. 与现有 `TimeRewindManager` 的接入
3. 背景音乐循环与累计播放时间管理
4. 场景接入方式与基础资源落位
5. 验证场景与基础验收

## 实现策略

本次建议采用以下口径：

1. 不建设完整音频系统，先做单条 BGM 的最小闭环
2. 不做真正意义上的反向音频倒放，只做播放进度回退
3. 音乐回溯直接接入现有 `IRewindable` 体系，避免另起一套时间控制逻辑
4. 正常播放时允许 `AudioSource` 自然向前播放，回溯时暂停自然播放并按历史快照恢复时间位置
5. 使用“累计播放时间 + clip 内局部时间映射”解决循环后回溯定位问题

## 技术方案概要

推荐结构如下：

1. 一个 `AudioSource`
   用于实际播放背景音乐
2. 一个 `BackgroundMusicRewindPlayer` 主组件
   用于管理自动播放、循环累计时间和回溯恢复
3. 一个可选场景级承载对象，例如 `BackgroundMusic`
   用于集中配置 BGM clip、音量和是否开局自动播放

核心思路：

1. 正常时间流下，`AudioSource` 负责连续播放音乐
2. 组件持续记录“累计播放秒数”
3. 若音乐循环导致 `AudioSource.time` 从末尾回到前部，组件识别为跨循环，并累计完整时长
4. `TimeRewindManager` 在 `FixedUpdate` 中对该组件调用 `CaptureSnapshot()`
5. 回溯时，组件不让 `AudioSource` 继续自然播放，而是根据历史快照把时间位置设置回过去
6. 恢复正常时间流后，`AudioSource` 从当前历史恢复点继续向前播放

## 推荐脚本与资源结构

建议新增：

1. `Assets/Common/Scripts/Audio/BackgroundMusicRewindPlayer.cs`
2. 可选 `Assets/Common/Prefabs/Audio/BackgroundMusic.prefab`
3. 音乐资源建议放在 `Assets/Common/Audio/BGM/`

建议主组件依赖：

1. `AudioSource`
2. `TimeRewindManager.Instance`
3. `RewindBuffer<T>`，用于保存音乐时间线快照

## Snapshot 设计建议

建议为音乐组件定义一个最小快照结构，至少记录：

1. `CumulativePlaybackSeconds`
2. `ClipLocalSeconds`
3. `WasPlaying`

说明：

1. `CumulativePlaybackSeconds`
   用于表达从本次开始播放以来，音乐在正常时间流下已经推进了多少总时长
2. `ClipLocalSeconds`
   用于快速恢复当前 loop 内的局部播放位置
3. `WasPlaying`
   用于恢复边界状态，避免回溯结束后错误停播

如果实现时发现 `ClipLocalSeconds` 可由累计时长稳定推导，也可以只保留累计时长和播放状态，避免冗余字段。

## Prefab 与组件结构建议

建议新增一个场景级对象，例如：

- `Assets/Common/Prefabs/Audio/BackgroundMusic.prefab`

建议层级：

1. `BackgroundMusic`
2. `AudioSource`
3. `BackgroundMusicRewindPlayer`

组件要求：

1. `AudioSource.playOnAwake = false`
2. `AudioSource.loop = true`
3. `AudioSource.spatialBlend = 0`
4. `BackgroundMusicRewindPlayer` 负责决定何时开始播放

这样可以避免 `AudioSource` 自身在场景加载瞬间先播放一段、再被脚本重置，减少起播时序不确定性。

## 实施阶段

### 阶段 1：建立通用 BGM 回溯组件

目标：先让项目拥有一个独立、可复用的背景音乐控制组件。

执行内容：

1. 在 `Assets/Common/Scripts/Audio/` 新增 `BackgroundMusicRewindPlayer.cs`
2. 组件使用 `[RequireComponent(typeof(AudioSource))]`
3. 暴露最少 Inspector 参数：
   1. `audioSource`
   2. `bgmClip`
   3. `playOnStart`
   4. `volume`
4. 运行开始后，若 `playOnStart = true` 且配置了 clip，则自动开始播放
5. 若未配置 clip，则静默跳过，不报错中断

阶段产出：

- 一个可挂载在场景中的通用 BGM 组件

### 阶段 2：接入 `IRewindable` 与快照记录

目标：让背景音乐进入现有时间回溯系统的统一管线。

执行内容：

1. 让 `BackgroundMusicRewindPlayer` 实现 `IRewindable`
2. 在 `OnEnable()` / `OnDisable()` 中向 `TimeRewindManager` 注册和反注册
3. 使用 `RewindBuffer<Snapshot>` 保存音乐历史
4. 在 `CaptureSnapshot()` 中记录当前累计播放时长和播放状态
5. 在 `StepBackward()` / `StepForward()` 中根据历史快照恢复音乐位置
6. 在 `OnRewindStart()` 中暂停 `AudioSource`
7. 在 `OnRewindEnd()` 中从恢复后的时间点重新继续播放

阶段产出：

- 背景音乐与现有回溯系统完成统一接入

### 阶段 3：实现循环累计时间管理

目标：解决“音乐已循环后，回溯仍能回到正确历史位置”的关键问题。

执行内容：

1. 在正常播放期间持续监测 `AudioSource.time`
2. 记录上一帧或上一次采样的 `clipLocalTime`
3. 当检测到当前 `AudioSource.time` 明显小于前一次时间，且音乐仍在正常播放时，判定发生了一次循环
4. 每次循环时，把完整 `clip.length` 累加到 `CumulativePlaybackSeconds`
5. 当前总播放时长计算口径统一为：
   `累计完整循环时长 + 当前 loop 内时间`
6. 应用快照时，使用：
   `clipLocalTime = cumulativeSeconds % clip.length`
   把历史总时间映射回当前 clip 内位置
7. 若历史总时间小于等于 0，则钳制到 0，不允许出现负播放位置

阶段产出：

- 一个可正确跨循环回退的音乐时间定位方案

### 阶段 4：处理回溯时的播放控制边界

目标：让音乐在回溯、暂停、恢复正常时都保持稳定。

执行内容：

1. 回溯期间不让 `AudioSource` 自然推进
2. 每次 `StepBackward()` / `StepForward()` 后立即应用目标播放位置
3. 若时间速度为 `0`，保持当前恢复位置不动
4. 回溯结束后：
   1. 恢复 `AudioSource.time`
   2. 若该历史点原本应处于播放状态，则继续播放
   3. 若该历史点不应播放，则保持停止或暂停
5. 防止回溯开始和结束瞬间出现明显跳两次、重复 `Play()` 或错误重头播放

阶段产出：

- 稳定的回溯中暂停、回溯后续播行为

### 阶段 5：场景接入与验证

目标：把能力接入实际场景，并完成一轮最小验收。

执行内容：

1. 新建一个 KC013 验证场景，例如：
   `Assets/KnowledgeChecks/Checks/KC013_BGM_Rewind/Scenes/KC013_BGM_Rewind.unity`
2. 场景中至少放置：
   1. `TimeRewindManager`
   2. `Player`
   3. `BackgroundMusic` 对象
   4. 一条可用的测试 BGM clip
3. 验证以下内容：
   1. 进入场景后音乐自动开始播放
   2. 正常等待时音乐可持续循环
   3. 按住 `Shift` 后音乐播放位置向过去回退
   4. 松开 `Shift` 后音乐从恢复点继续播放
   5. 音乐循环至少一次后再回溯，仍能正确跨循环边界恢复
   6. 玩家移动、跳跃或攀爬时，不影响音乐回溯结果

阶段产出：

- 一个 KC013 验证场景
- 一套可直接观察的基础验收路径

## 建议脚本划分

建议最少包含以下脚本：

1. `BackgroundMusicRewindPlayer.cs`
   主组件，负责自动播放、循环累计、快照记录、回溯恢复

本次不建议一开始拆出额外音频管理器、全局音乐服务或复杂编辑器工具。先把单组件闭环做稳，再看是否值得上升为更通用的音频基础设施。

## 关键实现细节

### 1. 自动播放时序

1. 在 `Awake()` 中缓存 `AudioSource`
2. 在 `Start()` 或 `OnEnable()` 中根据配置决定是否启动播放
3. 保证开始播放前 clip 和音量都已配置完成

### 2. 回溯期间的 `AudioSource` 控制

1. 不建议在回溯期间让 `AudioSource` 保持 `Play()` 状态自然推进
2. 更稳的口径是：
   1. `OnRewindStart()` 时 `Pause()`
   2. 每次时间步恢复位置时仅修改 `time`
   3. `OnRewindEnd()` 时再 `UnPause()` 或 `Play()`

### 3. 循环检测

1. 循环检测应只在正常时间流中进行
2. 回溯应用历史位置时不要把“时间变小”误判成一次自然循环
3. 若 clip 很短，需要避免因浮点误差导致重复累计循环次数

### 4. 与 `TimeRewindManager` 的步长一致性

1. 当前 `TimeRewindManager` 在 `FixedUpdate()` 中记录历史
2. 音乐快照也应遵循同样节奏
3. 这样回溯时音乐和物体位置都基于同一时间步恢复

## 风险点与处理建议

### 1. `AudioSource.time` 精度与跳点感

风险：

1. 回溯时通过离散快照设置 `AudioSource.time`，听感上不可能像真实反向倒放那样连续

建议：

1. 直接接受这是本期非目标
2. 验收时重点看“时间点是否同步正确”，不以倒放听感为标准

### 2. 短音频多次循环后的累计误差

风险：

1. 若测试 clip 很短，循环次数多，累计逻辑更容易暴露误差

建议：

1. 验证时至少覆盖短 clip 和较长 clip 两种情况
2. 循环计数与局部时间更新顺序要固定

### 3. 场景切换后的重复实例

风险：

1. 若后续多个场景都各自挂一套 `BackgroundMusic`，可能出现重复播放

建议：

1. 本次先按场景内对象方案实现
2. 若未来出现跨场景常驻需求，再单独补一版全局音乐管理 PRD

## 建议验证用例

1. 进入场景后不操作，确认音乐自动开始播放并循环
2. 播放 3 到 5 秒后按住 `Shift`，确认音乐回到更早位置
3. 在回溯中切换 `-2 / -1 / 0 / 1 / 2`，确认音乐位置与时间线共同变化或暂停
4. 等音乐完整循环至少一次后再回溯，确认能跨循环边界正确恢复
5. 回溯到接近开头位置时，确认音乐不会出现负时间或错误跳转
6. 松开 `Shift` 后，确认音乐不是从头重播，而是从当前恢复点继续

## 边界说明

1. 本次不处理多首 BGM 切换
2. 本次不实现反向音频倒放
3. 本次不扩展到 UI 音效、环境音效或角色音效回溯
4. 本次不建设跨场景常驻音乐框架
5. 若后续需要区域切歌、战斗切歌或混音系统，应独立拆需求
