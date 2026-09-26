# Issue #252 执行计划：伏击兔 `mimic_leap*` 改到攻击大跳触发，地面普通跳静音

- GitHub Issue：[#252【音效】伏击兔 mimic_leap\* 触发点改到攻击大跳，地面普通跳静音](https://github.com/yaowen2014/BraidReplica/issues/252)
- 状态：**已确认并执行**（2026-09-26，当前 `main`，与本文档同一次提交）
- 用户已确认的口径（2026-09-26）：
  1. 小跳（`State.SmallHorizontalJump` / `mimic_small_hop`）**保持现状**，不静音；
  2. `jumpClips` 字段**顺带改名**为 `attackJumpClips`（语义已从"地面跳"变成"攻击大跳"）；
  3. 接受改后一次攻击"前摇 `mimic_attack*` + 起跳 `mimic_leap*`"两声。

## 一、现状（核对结果）

| 动作 | 触发点 | 现在播什么 | 改后播什么 |
|---|---|---|---|
| 地面普通跳 `HorizontalJump` | `LaunchGroundJump()`，`AmbushRabbitEnemy.cs:477` | `jumpClips` = `mimic_leap1/2` | **什么都不播** |
| 小跳 `SmallHorizontalJump` | 同上 | `smallHopClips` = `mimic_small_hop` | 不变 |
| 攻击前摇 `AttackWindup` | `ResolveGroundedBehaviour()`，`:439` | `attackClips` = `mimic_attack1..4` | 不变 |
| 攻击大跳 `AttackJump` | `LaunchAttackJump()`，`:487`（前摇 `attackPreDelay = 0.35s` 后进入，`:228-233`） | **什么都不播** | `attackJumpClips` = `mimic_leap1/2` |
| 死亡 | `Die()`，`:265` | `deathClips` = `mimic_dying1..6` | 不变 |

即：`mimic_leap*` 只是从"地面普通跳"搬到"攻击大跳"，片段本身、随机规则、回溯守卫都不动。

## 二、方案（方案 A，唯一候选）

### 2.1 脚本：`Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs`

1. 字段改名：`private AudioClip[] jumpClips;` → `private AudioClip[] attackJumpClips;`（`:72`）；
2. `LaunchGroundJump()`（`:477-484`）删掉播放语句，只留 `EnterState` / 动画重播版本 / 速度；
   - 删掉后该函数对 `jumpState` 的使用只剩 `EnterState(jumpState, ...)`，参数保留；
3. `LaunchAttackJump()`（`:487-492`）在 `EnterState` 之前补 `PlayRandomClip(attackJumpClips);`，与 `LaunchGroundJump` 原顺序（先播、再进状态、再给速度）保持一致；
4. `smallHopClips` 的字段、赋值与播放路径完全不动。

### 2.2 为什么用"前缀重挂片段"而不是手改 prefab YAML

字段改名会让 prefab 里 `jumpClips:` 这个键变成未知字段。考虑过的两条迁移路径：

- **手改 YAML 键名**：`jumpClips:` → `attackJumpClips:`。风险是双向竞态——改脚本前 Unity 可能先把未知键丢掉，改脚本后 Unity 又可能在读到我们的编辑前重序列化，两种情况都会让 2 个片段引用消失；
- **改完脚本后按前缀重挂（采用）**：编译完成后用编辑器脚本读 prefab，按 KC038 builder 的既有规则（`Assets/Audios/Characters/AmbushRabbit/` 下 `mimic_leap*`，按路径排序）重新写入 `attackJumpClips`。这与 builder 的重建结果同源，prefab 与 builder 不会漂移，且结果可核对（改动前后的 guid 应完全一致：`mimic_leap1 = 6a22a7ffb6f96bf43a1601311b595182`、`mimic_leap2 = 8ea910467733ddd4ea2716e1c7d8bd96`）。

### 2.3 其它文件

| 文件 | 改动 |
| --- | --- |
| `Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab` | 片段数组键 `jumpClips` → `attackJumpClips`（值不变）；`audioSource` 与其余 3 组数组不动 |
| `Assets/KnowledgeChecks/Checks/KC038_AmbushRabbitEnemy/Editor/KC038AmbushRabbitEnemyBuilder.cs` | `:220` 的 `FindProperty("jumpClips")` → `FindProperty("attackJumpClips")`；变量/局部命名同步（仅这一处引用） |
| `Docs/ImplementationPlans/Issue245_AmbushRabbit_ActionSfx_ExecutionPlan.md` | 动作→片段映射表里"正常跳 → `mimic_leap1..2`"改成"攻击大跳 → `mimic_leap1..2`"，并加一行指向 #252 的"后续变更"注释；**历史执行记录（当时实测的正常跳 5 条）保留不改**，只加指向 |
| `Docs/ImplementationPlans/Issue252_AmbushRabbitAttackJumpSfx_执行计划.md` | 本执行计划（与实现同一次提交） |

**改名边界**：仓库里 `jumpClips` 还出现在 `PlayerController.cs:56`（玩家的跳跃音效）与 KC039 的测试 prefab override（`KC039_TestPlayer.prefab`）、`KC039...Builder.cs:189`，它们属于玩家侧、与本次无关，**一律不动**；改名只针对 `AmbushRabbitEnemy` 的同名字段。

## 三、实施步骤

1. 改 `AmbushRabbitEnemy.cs`（改名字段 + 搬播放点）；
2. 改 `KC038AmbushRabbitEnemyBuilder.cs` 的属性路径；
3. `AssetDatabase.Refresh()` → 等编译 → 确认 `EditorUtility.scriptCompilationFailed == False`；
4. 用编辑器脚本把 prefab 的 `attackJumpClips` 按前缀重挂，并读回校验（见 4.1）；
5. Play Mode 探针验证（见 4.2）；
6. 更新 #245 文档的映射表 + 写入本计划的执行记录；
7. Issue #252 回写验证数据；提交（见 5）。

## 四、验证

### 4.1 静态

1. prefab 读回：`attackJumpClips` 长度 2、两个 guid 与改动前一致；`attackClips=4` / `deathClips=6` / `smallHopClips=1` 未被误改；`audioSource` 仍已连；prefab 文本里不再出现 `jumpClips` 键；
2. 全仓 `rg` 确认 `AmbushRabbitEnemy` 侧没有残留 `jumpClips` 引用，且 `PlayerController` 侧的 `jumpClips` 原样保留；
3. builder 与 prefab 的字段名/片段规则一致性人工比对（本次**不运行** KC038 全量重建——按 #245 的约定，重建会连带重生成动画资产与验证场景，产生无关改动；如需要重建验证，单独确认）。

### 4.2 Play Mode 探针（KC038 场景）

沿用 #245 的做法：在 `PlayRandomClip` 里临时插一行"片段名"日志作为探针（验证后删除，提交前用 `git diff` + 关键字确认生产代码里没有残留）。待核对项：

| 场景 | 期望记录 |
|---|---|
| 地面普通跳（玩家与兔子同层，`\|Δy\| < 4`） | **0 条** |
| 小跳（`\|Δy\| ≥ 4` 且有水平偏移） | 1 条 `mimic_small_hop` |
| 攻击（贴近兔子） | 前摇 1 条 `mimic_attack*` + 前摇结束起跳 1 条 `mimic_leap*`，两条间隔约 `attackPreDelay = 0.35s` |
| 回溯期间 | 0 条；回溯结束恢复后不补播 |

另外用与代码无关的旁证：逐帧采样 `audioSource.isPlaying`，确认"地面普通跳期间没有任何播放起止"，与探针记录一致。

### 4.3 回归

1. EditMode 全量（当前基线：260 例 / 252 通过 / 8 例既有失败），期望数字与失败清单不变；
2. `Assets/Common/Tests/Editor/` 下与敌人/音频相关的既有用例；
3. 真实关卡抽查（`World3-IReservable` 或 `World3-TightChannel`）听感确认：地面跳无声、攻击大跳有声。

### 4.4 收尾

删除探针与临时日志；确认退出 Play Mode、`Time.timeScale == 1`、`AudioListener.pause == false`、恢复执行前打开的场景。

## 五、提交

1. 提交到当前 `main`，与本文档同一次提交；
2. 信息：`fix(audio): 伏击兔 mimic_leap* 改到攻击大跳触发 (#252)`，正文三段（根因 / 取舍 / 验证结论），带 `Fixes #252`，长表放 Issue。

## 六、风险与回退

| 风险 | 说明 | 处置 |
| --- | --- | --- |
| 改名丢片段引用 | prefab 里旧键变未知字段 | 用前缀重挂避免竞态，并核对 guid 与改动前一致 |
| 误改玩家侧同名字段 | `PlayerController.jumpClips` 同名 | 改名范围限定在 `AmbushRabbitEnemy`；KC039 的 override 不动 |
| builder 与 prefab 漂移 | KC038 builder 会从零重建 prefab | builder 的属性路径同步改名，片段枚举规则不变 |
| 攻击两声 | 前摇 + 起跳各一声 | 用户已确认按新语义接受 |
| 回退 | 改动集中在 1 个脚本 + 1 个 prefab + 1 个 builder + 1 个文档 | 单次 revert；prefab 可用 git 恢复 |

## 七、非目标

1. 不动小跳 `mimic_small_hop`、攻击 `mimic_attack*`、死亡 `mimic_dying*` 的触发时机；
2. 不动 wav 资源与导入设置；
3. 不运行 KC038 全量重建（除非单独确认）；
4. 不抽取公共"数组随机播放"helper（仍是 #245 认定的独立重构）；
5. 不改玩家侧 `jumpClips`（含 KC039 测试 prefab 的 override）。

## 八、执行记录（2026-09-26）

### 8.1 落地改动

| 文件 | 改动 |
| --- | --- |
| `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs` | 字段 `jumpClips` → `attackJumpClips`；`LaunchGroundJump()` 只在 `SmallHorizontalJump` 时播 `smallHopClips`（普通跳静音）；`LaunchAttackJump()` 在 `EnterState` 前播 `attackJumpClips` |
| `Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab` | 片段数组键 `jumpClips:` → `attackJumpClips:`，`git diff` 仅 1 行，片段 guid 与改动前完全一致（`mimic_leap1[6a22a7ff]`、`mimic_leap2[8ea91046]`） |
| `Assets/KnowledgeChecks/Checks/KC038_AmbushRabbitEnemy/Editor/KC038AmbushRabbitEnemyBuilder.cs` | `FindProperty("jumpClips")` → `FindProperty("attackJumpClips")`，片段前缀枚举规则不变 |
| `Docs/ImplementationPlans/Issue245_AmbushRabbit_ActionSfx_ExecutionPlan.md` | 动作映射表改为"攻击大跳 → `mimic_leap*`"，并标注 #252 后续变更；历史实测记录保留原样 |

### 8.2 静态核对

prefab 读回：`attackClips=4` / `deathClips=6` / `attackJumpClips=2` / `smallHopClips=1`，`audioSource` 已连；prefab 文本内不再出现 `jumpClips` 键。全仓 `rg` 后剩下的 `jumpClips` 全部属于玩家侧（`PlayerController.cs:56`、`Player.prefab:268`、KC039 的 builder 与测试 prefab override），确认未被波及。编译 `scriptCompilationFailed=False`。

### 8.3 实机探针（KC038 场景 Play Mode，逐帧）

探针做法：在 `PlayRandomClip` 内临时插一行日志记录「state + clip 名 + 帧号 + 时间」，验证后删除（提交前用 `rg` 确认生产代码无残留）。触发点既用真实 AI，也用反射直接调用 `LaunchGroundJump` / `LaunchAttackJump` 以隔离变量。

| 场景 | 记录 | 结论 |
| --- | --- | --- |
| A1 直接触发地面普通跳 `HorizontalJump` | 0 条 | 地面普通跳静音 |
| A2 直接触发小跳 `SmallHorizontalJump` | 1 条 `mimic_small_hop` | 小跳行为未变 |
| A3 正常时间直接触发攻击大跳 `LaunchAttackJump` | 1 条 `mimic_leap1` / `mimic_leap2` | `mimic_leap*` 已挂到攻击大跳 |
| A4 回溯中（`IsRewinding=True`）触发 `LaunchAttackJump` | 0 条；同一调用在正常时间为 1 条（同一次会话内对照） | 时间控制守卫仍生效 |
| B1 真实 AI 贴近玩家 | `mimic_attack3/4`（前摇）+ `mimic_leap2`（起跳）；帧 1569→1591、1725→1745，t 31.301→31.667、33.920→34.289（≈0.37 s ≈ `attackPreDelay` 0.35 s） | 前摇一声 + 起跳一声，间隔符合设计 |
| B2 真实 AI 同层水平 3（状态轨迹里出现 `HorizontalJump`） | 窗口内只有上面那对攻击音，无任何来自 `HorizontalJump` / `SmallHorizontalJump` 的记录 | 真实 AI 的地面普通跳同样无声 |

补充说明：B1 的大跳落地后玩家被接触伤害击杀（死亡冻结生效），因此该阶段的记录窗口以起跳那一声为准；探针首轮曾误把"死亡冻结导致 0 条"当成"回溯静音"，已用 A4 的同会话对照重测纠正。

### 8.4 回归与收尾

EditMode 全量：**260 例 / 252 通过 / 8 例失败**，失败清单与执行前基线完全一致（`GroundConnectivity2DContactTests`、`RewindEntityLifecycleIntegrationTests`、`SceneFlowCatalogValidatorWorldExitTests`×5、`TyndallLightShaftBatchTests`）。探针日志已删除，退出 Play Mode，`Time.timeScale=1`、`AudioListener.pause=false`，编辑器场景恢复为执行前打开的 `KC003_KeyDoorRewind`。本次未运行 KC038 全量重建。
