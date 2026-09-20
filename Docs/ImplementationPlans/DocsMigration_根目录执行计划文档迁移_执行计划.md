# 根目录执行计划文档迁移到 Docs/ImplementationPlans 执行计划

日期：2026-09-21
状态：**已执行完成**（2026-09-21）——见文末「九、执行结果」
依据：`ENGINEERING_RULES.md` 的 `Document Placement Rule`（2026-09-21 新增）、`Docs/README.md`

## 一、目标

把仓库根目录里"明显是执行计划"的文档按类型迁入 `Docs/ImplementationPlans/`，并让两个用户侧临时文件退出 git 跟踪视野。

本计划自身也存放在 `Docs/ImplementationPlans/`，作为新规则的第一个执行样例。

## 二、范围

### 迁移（14 个文件 → `Docs/ImplementationPlans/`）

保留原文件名，不做重命名，避免再产生一轮引用改动。

| # | 根目录文件 | git 状态 | 类型判断依据 |
| --- | --- | --- | --- |
| 1 | `DoorId命名规则调整-执行计划.md` | 未跟踪 | 文件名即执行计划 |
| 2 | `Fence编辑模式可见性修复执行计划.md` | 已跟踪 | 修复执行计划 |
| 3 | `KC063BGM跳帧杂音诊断与修复方案.md` | 已跟踪 | 诊断 + 修复方案 A/B/C |
| 4 | `KC063炮弹音效吞音修复计划.md` | 已跟踪 | 修复计划 |
| 5 | `PCMStreamMixer迁移执行计划.md` | 未跟踪 | 迁移执行计划 |
| 6 | `TimeScale残留导致场景冻结修复计划.md` | 已跟踪 | 修复计划 |
| 7 | `免疫回溯绿点默认值与场景覆盖清理执行计划.md` | 已跟踪 | 执行计划 |
| 8 | `回溯整关历史执行计划.md` | 已跟踪 | 执行计划（Issue #210） |
| 9 | `回溯朝向帧状态修复执行计划.md` | 已跟踪 | 修复执行计划（Issue #212） |
| 10 | `攀爬区域中线对齐修复执行计划.md` | 已跟踪 | 修复执行计划 |
| 11 | `水平移动平台MetalStrip填缝执行计划.md` | 已跟踪 | 执行计划（Issue #214） |
| 12 | `玩家圆角边缘下坡加速修复执行计划.md` | 未跟踪 | 修复执行计划 |
| 13 | `镜头垂直定位-执行计划.md` | 未跟踪 | 执行计划 |
| 14 | `音频Voice模型迁移执行计划.md` | 已跟踪 | 迁移执行计划 |

已跟踪的 10 个用 `git mv` 迁移以保留改名历史；未跟踪的 4 个用普通 `mv`。

### 按确认结论单独归档（1 个文件）

| 文件 | 情况 | 建议 |
| --- | --- | --- |
| `UV_Mapping_Learning_Plan.md` | Shader UV 变换的学习/实验计划，不是 bug 执行计划 | 已按用户确认作为技术沉淀迁入 `Docs/Knowledge/` |

### 明确不动

1. `临时需求.md` —— 用户描述长问题的临时文件，本次只加进 `.gitignore`，不迁移、不删除
2. `问题相关.log` —— 用户贴问题日志的临时文件，本次只加进 `.gitignore` 并停止跟踪，本地文件保留
3. `AGENTS.md`、`ENGINEERING_RULES.md` —— 规则入口，按 `Document Placement Rule` 留在根目录
4. 根目录的图片与视频素材（`*.png` / `*.mp4`，含 `2026-09-07 08 31 58.png`、`关卡选择.mp4` 等 7 个）——本次不动，需要清理时单独一轮
5. Unity 工程文件、`*.csproj`、`*.sln`、`Builds/`、`GameLoops.zip` —— 本次不动

## 三、引用同步

迁移后仓库内指向旧路径的引用要一起改，否则读者跳转不到文档。

| 引用位置 | 现状 | 处置 |
| --- | --- | --- |
| `Docs/Audio_VoiceModel_Architecture.md:3` | "见根目录 `KC063BGM跳帧杂音诊断与修复方案.md`" | 改为 `ImplementationPlans/KC063BGM跳帧杂音诊断与修复方案.md` |
| `Docs/Audio_VoiceModel_Architecture.md:5` | "实测数据见根目录 `音频Voice模型迁移执行计划.md`" | 改为 `ImplementationPlans/音频Voice模型迁移执行计划.md` |
| `Docs/Audio_Resampling_Basics.md:3` | "背景见根目录 `KC063BGM跳帧杂音诊断与修复方案.md`" | 同上改为 `ImplementationPlans/...` |
| `Docs/Audio_PCMStreamMixer_MigrationAnalysis.md:8,11,159` | 引用 `音频Voice模型迁移执行计划.md`、`KC063BGM跳帧杂音诊断与修复方案.md` | 补上 `ImplementationPlans/` 前缀 |
| `PCMStreamMixer迁移执行计划.md:9,44` | 引用 `音频Voice模型迁移执行计划.md`、`回溯整关历史执行计划.md` | 迁移后同目录，引用文本不变 |
| `音频Voice模型迁移执行计划.md:5` | 引用 `KC063BGM跳帧杂音诊断与修复方案.md` | 迁移后同目录，不变 |
| `KC063BGM跳帧杂音诊断与修复方案.md:8,130` | 引用 `音频Voice模型迁移执行计划.md`、`KC063炮弹音效吞音修复计划.md` | 迁移后同目录，不变 |
| `回溯整关历史执行计划.md:41,213` | 引用 `音频Voice模型迁移执行计划.md` | 迁移后同目录，不变 |

## 四、历史引用处理

已发布的提交信息里有旧路径，例如：

1. `详见 水平移动平台MetalStrip填缝执行计划.md`
2. `详见 回溯整关历史执行计划.md`
3. `详见 KC063炮弹音效吞音修复计划.md`
4. `详见 免疫回溯绿点默认值与场景覆盖清理执行计划.md`
5. `详见 回溯朝向帧状态修复执行计划.md`
6. `详见 Fence编辑模式可见性修复执行计划.md`
7. `详见 攀爬区域中线对齐修复执行计划.md`

提交信息发布后不可修改，这些路径迁移后会失效。处置：在 `Docs/README.md` 增加"旧路径对照表"一节，列出 `旧根目录路径 → Docs/ImplementationPlans/路径`，让旧提交信息与旧 Issue 里的引用仍能解析到新位置。

## 五、.gitignore 改动

在 `.gitignore` 的 `# Local agent/runtime state` 之后新增一段：

```
# 对话用临时文件：长问题描述与问题日志
/临时需求.md
/问题相关.log
```

1. 路径前导 `/` 表示只锚定仓库根目录，避免误伤子目录里的同名文件
2. `临时需求.md` 目前未被跟踪，加规则即可生效
3. `问题相关.log` 目前**已被跟踪**，仅加 `.gitignore` 不会生效，需要同时执行 `git rm --cached 问题相关.log`（只停止跟踪，本地文件保留）
4. `.codex_tmp/` 按用户确认一并加入 `.gitignore`
5. 如果你还会用 `问题相关2.log` 这类带编号的名字，规则改成 `/问题相关*.log`

## 六、执行步骤

1. 用 `git mv` 迁移 10 个已跟踪文档，用 `mv` 迁移 4 个未跟踪文档到 `Docs/ImplementationPlans/`
2. 按第三节更新 4 个文件里的跨目录引用（共 7 处）
3. 在 `Docs/README.md` 追加"旧路径对照表"
4. 修改 `.gitignore`，执行 `git rm --cached 问题相关.log`
5. 验证（见第七节）
6. 提交：按用户确认合并为一条提交，覆盖规则改动、文档迁移、引用同步与 `.gitignore`

## 七、验证

1. `ls *.md` 在根目录只剩 `AGENTS.md`、`ENGINEERING_RULES.md`、`临时需求.md`
2. `git status` 里已跟踪文档显示为 rename 而不是 delete + add
3. `rg "根目录 .*(执行计划|修复计划|修复方案)\.md"` 无命中，说明旧描述已同步
4. `Docs/README.md` 的旧路径对照表覆盖本次迁移的 14 个文件
5. `git check-ignore -v 临时需求.md 问题相关.log` 命中新规则
6. `问题相关.log` 文件仍在磁盘上，只是 `git ls-files` 不再列出
7. 抽查 3 篇迁移后的文档，确认内部相对引用（同目录引用）仍可点击

## 八、风险与取舍

1. 已发布提交信息里的旧路径无法修改，只能靠 `Docs/README.md` 对照表兜底；这是迁移的既定代价，不阻塞迁移
2. `问题相关.log` 停止跟踪后，其他人 clone 不再拿到这个文件；它本来就是本地临时文件，属于预期行为
3. 5 个未跟踪文档迁移后仍然未被跟踪，本次不做"顺手把未跟踪文档一并提交"之外的额外动作；如果要它们入库，在第二条提交里显式 `git add`
4. 本次不动根目录素材文件，根目录仍会有 png/mp4 残留，等后续单独一轮清理

## 九、执行结果

执行日期：2026-09-21

1. 14 篇执行计划文档迁入 `Docs/ImplementationPlans/`
2. `UV_Mapping_Learning_Plan.md` 按用户确认迁入 `Docs/Knowledge/`（不属执行计划）
3. 跨目录引用更新 7 处：`Docs/Audio_VoiceModel_Architecture.md`（2 处）、`Docs/Audio_Resampling_Basics.md`（1 处）、`Docs/Audio_PCMStreamMixer_MigrationAnalysis.md`（3 处）、以及本文档本身；迁移集合内部互相引用同目录，文本未改
4. `Docs/README.md` 增加「旧路径对照表」，覆盖本次迁移的 15 个文件
5. `.gitignore` 新增 `.codex_tmp/`、`/临时需求.md`、`/问题相关.log`；`问题相关.log` 用 `git rm --cached` 停止跟踪，本地文件保留
6. 已跟踪文档以 rename 形式入库，保留修改历史
7. 根目录 `*.md` 只剩 `AGENTS.md`、`ENGINEERING_RULES.md`、`临时需求.md`
