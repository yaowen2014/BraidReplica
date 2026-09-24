# KC065 FrameRateKinematics 执行计划：帧率是否改变玩家的每秒实际位移与跳跃高度

日期：2026-09-23
状态：**已完成（2026-09-24）** —— KC065 已复现问题并定位到根因（`PlayerController` 每个固定步
重复写 `body.simulated`），修复后 60 FPS 跑动位移 1.800→3.289、跳跃最高点 0.567→0.959，
与 360 FPS 收敛。完整数据与结论见 `Assets/KnowledgeChecks/Checks/KC065_FrameRateKinematics/README.md`
关联：

- Issue [#228](https://github.com/yaowen2014/BraidReplica/issues/228)（构建版玩家速度与跳跃高度低于编辑器）
- Issue [#231](https://github.com/yaowen2014/BraidReplica/issues/231)（60 FPS 下输入延迟）
- Issue [#232](https://github.com/yaowen2014/BraidReplica/issues/232)（60 FPS 下相机跟随，逐帧诊断已判定未发现相机侧缺陷）
- Issue [#229](https://github.com/yaowen2014/BraidReplica/issues/229)（构建版不流畅与帧率读数）
- 工具：`Tools/Braid Replica/Debug/编辑器锁 60 FPS`（提交 `f39449e`）、`Ctrl+Alt+D` FPS 浮层（提交 `59ac4bc`）
- 规则：`.agent/rules/validation-principles.md`、`.agent/rules/directory-structure.md`

## 一、为什么要做这个知识点验证

用户观察（原话转述）：

> 在 FPS = 60 与 FPS = 250 两种情况下，玩家**水平移动时每秒的实际移动距离**看起来不一样（但**速度数值看起来是一样的**），**跳跃高度也不一样**。

前一轮"逐帧时序诊断"只覆盖了帧级延迟链路（按键 → 物理写速度 → 画面抬升），并用某一时刻测得的"实测 50.2 步/秒"推断物理推进正常。**它没有测量"同一 `Velocity X` 下的每秒实际位移"，也没有把物理位移与渲染位移分开**。因此该结论不足以回答上面的观察，需要在一个受控场景里重新测量。

本 KC 的目标是把"肉眼感觉"换成一组可判定的读数，并给出竞争假设中哪一个成立。

### 验证口径（2026-09-23 调整）

**所有测量都在编辑器内完成，只对比"编辑器 60 FPS"与"编辑器 250 FPS"，不做打包复验。**

理由：

1. 需要隔离的变量只有一个 —— 渲染帧率。固定在编辑器里，可以做到同一份二进制、同一画质档、同一物理步长、同一输入，唯一变化是 `Application.targetFrameRate`；原口径（编辑器 vs 打包）会同时改变运行环境（vSync 1、Ultra 画质、Development 开销），多引入一个变量；
2. 用户手动对比过"编辑器 60 FPS"与"打包版 60 FPS"，主观效果一致 —— 这两者视为等价，因此编辑器内 60 与 250 的差异就是用户观察到的那一类差异（该结论来自用户手动观察，非逐帧采样，记录在此作为本次口径的前提）；
3. 编辑器里 `Application.targetFrameRate` 已验证精确生效（实测 60.0 / 242.9 FPS），帧率这一变量可以被稳定控制。

结论边界见第八节。

## 二、待验证的问题（可判定的量）

| 编号 | 要测的量 | 用户的观察 |
|---|---|---|
| Q1 | **每秒实际水平位移**（世界单位 / 真实秒），分别记录"物理位移"（`Rigidbody2D.position`）与"渲染位移"（`Transform.position`） | 60 FPS 下肉眼看到的更短 |
| Q2 | **跳跃最高点**（相对起跳点，世界单位）与到达最高点的真实耗时 | 60 FPS 下更低 |
| Q3 | 同一时间段内 `Rigidbody2D.linearVelocity.x` 的采样序列 | 两组数值相同 |

## 三、竞争假设与各自的"可区分预测"

每个假设都必须能被一组特定读数否掉，避免退化成猜测。

1. **H1 时间推进被裁剪**：每秒实际 FixedUpdate 次数 ≠ 50，且「`Time.time` 增量 ÷ 真实秒」≠ 1。
   预测：位移/秒在 60 FPS 下偏低；**跳跃最高点不变**（高度 = v²/2g），只是到达最高点的真实耗时变长。
2. **H2 渲染位姿滞后（插值）**：物理位移/秒两组一致，而**渲染**位移/秒在 60 FPS 下偏低（插值把渲染位姿推迟约一个物理步，60 FPS 的采样更粗）。
   预测：肉眼看到更短，但 `Velocity X` 数值相同 —— 与用户描述最吻合，因此是本次的主要怀疑对象。
3. **H3 速度本身不同**：`linearVelocity.x` 采样在 60 FPS 下显著偏低。
   预测：与"数值相同"矛盾；若成立则说明速度被改写，需要查 `moveSpeed` / 摩擦 / 碰撞。
4. **H4 跳跃高度真的不同**：最高点在 60 FPS 下更低。
   预测：只能来自 `jumpVelocity` / `gravityScale` / `Time.fixedDeltaTime` 的实际差异（跳跃为固定初速度、无松手截断），因此场景必须同时记录这三个值。
5. **H5 起跳时序差异**：60 FPS 下起跳发生在不同的水平位置。
   预测：用固定起点 + 脚本化起跳时刻即可排除。

## 四、KC065 场景设计

目录结构（遵循 `directory-structure.md`）：

```
Assets/KnowledgeChecks/Checks/KC065_FrameRateKinematics/
  Scenes/KC065_FrameRateKinematics.unity
  Scripts/KC065FrameRateKinematicsProbe.cs     # 条件切换、脚本化输入、逐帧采样、出报告
  （屏幕结果面板直接实现在探针的 OnGUI 内，避免为小实验多分一层）
  Editor/KC065FrameRateKinematicsBuilder.cs    # Tools/KC065/Build Or Rebuild（非破坏）
  README.md                                    # 验证什么 / 判定标准 / 如何观察 / 变量 / 当前结论
```

场景内容（**做减法以降低噪音**）：

1. 一条 **300 单位长**的水平地面（单一 `BoxCollider2D`，无斜坡、无台阶、无单向平台）；
2. 一个**直接复用生产预制体**的玩家：`Assets/Common/Prefabs/Characters/Player.prefab`；
3. 一台**固定相机**（正交、视野覆盖足够宽），彻底移除相机跟随这一变量；
4. 一个挂探针的空对象 + 一块屏幕结果面板；
5. **不放置**敌人、炮弹、移动平台、危险面、可回溯物、BGM 对象。

玩家不改造的理由：给玩家组件做开关会把"测的不是真身"引入为新噪音；只在场景侧（地面、相机、周边对象）做减法，并在 README 记录该取舍。

## 五、变量控制

1. **主变量**：渲染帧率，用 `Application.targetFrameRate` 设为 60 与 -1（不限帧）。编辑器 Game 视图忽略工程 vSync（实测 `vSyncCount = 1` 仍 ~254 FPS），所以 vSync 不是本计划的变量，只作为记录项写进报告；
2. **固定项**：同一场景、同一玩家预制体、同一物理步长 0.02、同一起点、同一段脚本化输入、同一相机；
3. **输入脚本化**：探针直接写入 `PlayerController` 的 `horizontalInput` / `jumpQueued`（等价于"该帧输入读取的结果"），使两组条件的输入逐字相同，排除手速与按键抖动。该取舍（非真机按键）必须写进 README；
4. **可选人工模式**：保留一个快捷键切换为人工按键，仅用于主观对照，不作为判定依据；
5. 记录但不作为主变量的对照值：`jumpVelocity`、`gravityScale`、`Physics2D.gravity`、`Time.fixedDeltaTime`、`Time.maximumDeltaTime`、质量档。

## 六、测量方案

1. 每个条件 **5 轮**；每轮之间把玩家复位到起点并清零速度；
2. 跑动轮：静止 → 按住右 **2.0 真实秒** → 松开 → 记录终点；
3. 起跳轮：静止 → 起跳 → 达到最高点 → 落地；
4. 逐帧采样（帧号 + `Time.unscaledTime` + `Time.time` + `Time.fixedTime`）：`Rigidbody2D.position`、`Transform.position`、`linearVelocity`、`IsGrounded`；
5. 汇总指标：
   - 每秒物理位移、每秒渲染位移（世界单位 / 真实秒）；
   - 每秒实际 FixedUpdate 次数、「游戏时间增量 ÷ 真实秒」；
   - 水平速度均值、最小值、最大值；
   - 跳跃最高点（物理位姿与渲染位姿各一份）、到达最高点的真实耗时；
   - `jumpVelocity` / `gravityScale` / `fixedDeltaTime` 实际值；
6. 输出三处：屏幕大字面板、`Debug.Log` 每条件一行摘要、逐帧原始数据 CSV 写入 `Application.persistentDataPath/KC065_*.csv`（留档，便于事后复核与引用）；
7. **每轮的准入条件**：先用 `Ctrl+Alt+D` 浮层确认该轮实测帧率符合预期（60 FPS 组应稳定在 60，250 组应显著高于 60）；若实测帧率不符合，该轮作废重跑（例如编辑器未聚焦导致节流）。

## 七、判定标准（写进 README）

1. 每秒**物理**位移两组差异 **< 2%** → H1 被否（物理推进一致）；
2. 若每秒**渲染**位移在 60 FPS 明显低于物理位移、且与 H2 预测一致 → 观感差异来自渲染位姿滞后，修复方向在表达层（插值/渲染时机）而非物理；
3. 若每秒**物理**位移在 60 FPS 明显更低（**> 5%**）→ 定位到时间推进，必须附「每秒 FixedUpdate 次数」与「游戏时间 ÷ 真实秒」作为证据；
4. 跳跃最高点两组差异 **< 2%** 视为一致；否则必须用 `jumpVelocity` / `gravityScale` / `fixedDeltaTime` 实际值解释差异来源；
5. 每组 5 轮的极差一并报告；任何结论都必须写明"哪几个读数支持它"，不允许只凭肉眼。
6. **两组在编辑器内测不出差异时**（所有指标差异都小于阈值）：结论是"渲染帧率不是该现象的原因"。此时不做打包复验，改为在 Issue 里记录该否证结论，并把排查转向其他变量（例如输入注入方式、关卡几何、玩家实例覆盖、音频/表现层）。

## 八、验证范围与结论边界

1. **范围**：所有测量都在编辑器内完成，对比"编辑器 60 FPS"与"编辑器 250 FPS"，不构建独立包；
2. **前提**：用户手动对比过编辑器 60 FPS 与打包版 60 FPS，主观效果一致，因此把两者视为等价（该前提来自人工观察，不是逐帧采样）；
3. **边界**：本 KC 的结论适用于"渲染帧率"这一变量。打包版特有的 `vSyncCount = 1`、Ultra 画质档与 Development 构建开销**不在本次验证范围内**；如果将来出现"编辑器内无差异、但特定构建下仍有差异"的新证据，再单独开单处理，不在本计划内扩范围；
4. **可复用性**：探针的屏幕面板与 CSV 输出不依赖编辑器 API，若日后确实需要在独立包里复核，可直接复用同一场景与脚本，无需改代码。

## 九、执行步骤与产物

1. 本计划文档定稿（当前文件）；
2. 建 KC065 目录：Editor builder（`Tools/KC065/Build Or Rebuild`，非破坏）、场景、探针脚本、HUD、README；
3. 编辑器内跑两组条件（60 FPS / 250 FPS），每组 5 轮，逐轮校验实测帧率；
4. 结论写入 `KC065/README.md`（含数据表、每项指标的支持证据、以及"帧率是否是原因"的明确判定）；
5. 把与 #228（速度/跳跃）、#231（输入延迟）相关的结论回帖到对应 Issue；
6. 清理临时探针文件；提交（KC 资产 + README + 本计划文档同一次落地）。

## 十、风险与对策

1. **编辑器实测帧率不稳 —— 已定位根因**：编辑器在无人交互时会把循环节流到 ~65 FPS（Interaction Mode 默认档；Unity Test Runner 正是通过临时切到 No Throttling 规避这一点）。实测证据：同一场景同一时刻，自动化跑测的"不限帧"档只有 65-67 FPS，而独立探针在旁边测得 134 FPS。对策：把 Preferences > General > Interaction Mode 设为 No Throttling 后再复测；每轮结果里已带 `measuredFps` 与 `editorFocused` 两列作为准入门限；
2. **编辑器自身开销** → 在两组条件里恒定，只影响绝对值、不影响相对差异；因此结论只做"两组之间"的比较，不与任何运行环境的绝对值比较；
3. **脚本注入代替真机按键** → 两组输入逐字一致是首要目标；人工模式只作主观对照；
4. **探针会进入 Play Mode 并切换帧率、物理步长** → 收尾按 `ENGINEERING_RULES.md` 的 `Global Editor State Rule` 还原：`timeScale`、`fixedDeltaTime`、`targetFrameRate`、退出 Play Mode、保持用户原场景不变；
5. **地面长度与跑动时长**：2.0 秒 × 6.5 单位/秒 ≈ 13 单位，300 单位地面足够；若改为更长时长需同步加长地面。
6. **"没有差异"也是结论** → 若两组测不出差异，必须把它当作否证写进 README 与 Issue（渲染帧率不是原因），并把排查转向其他变量，而不是在同一方向上继续找证据。

## 十一、已确认项与待办

已确认（2026-09-23，用户）：

1. **跑动时长 2.0 真实秒**；
2. **跑动与跳跃在同一个 KC 内测量**（共用同一套读数）；
3. **保留人工按键模式**（`M` 切换，只作主观对照，不参与判定）。

待办：

1. 把 Preferences > General > Interaction Mode 设为 No Throttling，复测两组条件，使"不限帧"档真正跑到 130+ FPS；随后把结论与数据表写入 `KC065/README.md` 并定稿本文件；
2. 依据 `KC065/README.md` 的"Open questions"第 1 条，决定是否需要单独追查"实测跳跃最高点低于理论值"这一现象。

## 附录 A：前一轮帧级测量数据（供对照，非本 KC 结论）

测量方式：编辑器 Play Mode + `World2-ThreeEasyPieces`，输入用等价注入（该帧输入读取结果），每个条件 12 次起跳，全部有效；渲染位姿在 URP `beginCameraRendering` 回调读取。

| 条件 | 请求 → 物理写速度 | 请求 → 画面抬升 |
|---|---|---|
| 60 FPS（锁帧）+ 物理 1/50 | 均值 22.62 ms（16.94–34.67），1.33 帧 | 均值 40.25 ms（32.78–51.09） |
| 不限帧 ~250 FPS + 物理 1/50 | 均值 7.04 ms（4.09–8.76），1.75 帧 | 均值 13.51 ms（9.16–17.36） |

同一轮相机测量（`World2-ThreeEasyPieces`，跟随区间内 60 帧）：

| 条件 | 相机 − 角色渲染位姿 | 渲染位姿 − 物理位姿 |
|---|---|---|
| 60 FPS + 物理 1/50 | 均值 0，极差 0 | 均值 −0.0562，极差 0.0641 |
| 60 FPS + 物理 1/60 | 均值 0，极差 0 | 均值 −0.0472，极差 0.0540 |
| 不限帧 + 物理 1/50 | 均值 0，极差 0 | 均值 −0.0374，极差 0.0680 |

**这两组数据的局限（本 KC 要补的正是这里）**：

1. 只测了帧级延迟与相机相对位姿，**没有测每秒实际位移**，也没有区分物理位移与渲染位移；
2. "物理推进正常"是从"某时刻 50.2 步/秒"推断的，缺少持续时间内的累计证据；
3. 全部在编辑器内完成 —— 按本次调整后的口径，编辑器内 60 vs 250 正是要复用的环境；但该轮测量项不同：它只测了帧级延迟与相机相对位姿，**没有测每秒实际位移**，也没有区分物理位移与渲染位移。

## 附录 B：相关代码事实（执行时可直接引用）

1. 输入采样与物理消费：`Assets/Common/Scripts/Characters/PlayerController.cs` —— `Update` `:180`、`jumpQueued = true` `:230`、`FixedUpdate` `:237`、`velocity.y = jumpVelocity` `:392`、`horizontalInput * moveSpeed` `:900`；
2. 玩家刚体插值：`Assets/Common/Prefabs/Characters/Player.prefab:193`（`m_Interpolate: 1`）；
3. 相机：World2 关卡用 `Assets/Common/Scripts/Camera/CameraFollowPlayer2D.cs`（硬跟随 `LateUpdate` `:76`）；World3 等用 `CameraRegionController.cs`（`MoveTowards` `:225`、`SmoothDamp` `:256`，均已正确乘 `deltaTime`）；
4. 物理设置：`ProjectSettings/TimeManager.asset`（固定步 0.02 s、Maximum Allowed Timestep 0.333）、`ProjectSettings/Physics2DSettings.asset`（重力 -9.81、`m_SimulationMode: 0` 即 FixedUpdate、`m_UseSubStepping: 0`）；
5. 质量档与 vSync：`ProjectSettings/QualitySettings.asset` —— `m_CurrentQuality: 0`（Very Low，vSync 0）、`m_PerPlatformDefaultQuality: Standalone: 5`（Ultra，vSync 1）；
6. 音频缓冲：`ProjectSettings/AudioManager.asset` 的 `m_DSPBufferSize: 1024` × 4 buffer ≈ 85.3 ms。
