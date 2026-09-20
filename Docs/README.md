# Docs 目录规则

`Docs/` 是本仓库所有工程文档的唯一归档位置。执行计划、PRD、分析笔记、知识点沉淀、协作指南、提示词模板都按类型进对应子目录，不再写到仓库根目录。

完整约束见 [../ENGINEERING_RULES.md](../ENGINEERING_RULES.md) 的 `Document Placement Rule`。本文件只描述目录划分与命名。

## 子目录

| 目录 | 放什么 | 例子 |
| --- | --- | --- |
| `ImplementationPlans/` | 执行计划、实现方案、迁移方案、修复计划、根因分析与方案对比 | `Issue205_UsedKey_ImmuneRewindHistoricalRestore_FixPlan.md` |
| `PRD/` | 产品需求文档，命名与迁移规则见 `PRD/README.md` | `KC003_KeyDoorRewind.md` |
| `Knowledge/` | 可复用技术知识点沉淀，不绑定单次任务 | `2DWallFrictionAndGravity.md` |
| `Guidelines/` | 多人协作约定 | `美术同事入项说明模板.md` |
| `Prompts/` | 图像、代码生成用的提示词模板 | `generate-sprite.md` |
| `Images/` | 被上述文档引用的图片资源 | `Environment.pur` |

`Docs/` 顶层还有若干散装文档，例如 `Audio_VoiceModel_Architecture.md`、`GitHubIssueGuideLine.md`。新文档不再放在 `Docs/` 顶层，一律进上面的类型子目录；这些既有文件暂不强制搬迁。

## 存放规则

1. 新建文档按类型进对应子目录，类型由文档本身决定，不由触发任务的 Issue、PR 或会话决定
2. 没有合适的既有子目录时，在 `Docs/` 下新建一个以方面命名的英文子目录，并登记到本文件，不要退回仓库根目录
3. 仓库根目录不放新文档：根目录只保留 Unity 工程文件、生成的 `.csproj`、`AGENTS.md`、`ENGINEERING_RULES.md` 与构建产物
4. 临时脚本、一次性笔记放 `.codex_tmp/`，任务结束前删除，不进入 `Docs/`
5. 一个文档只有一个家：规则、workflow、skill 留在 `.agent/`；知识点验证的 `README.md` 留在 `Assets/KnowledgeChecks/Checks/KCXXX_Name/`；PRD 正文留在 `PRD/`，不再复制到检查点目录

## 命名规则

1. 新文档统一使用 `<主题>_<文档类型>.md`，有 Issue 或 KC 编号时加编号前缀
2. 示例：
   1. `ImplementationPlans/Issue205_UsedKey_ImmuneRewindHistoricalRestore_FixPlan.md`
   2. `ImplementationPlans/KC030_CameraRegionController_PanTargetFollowCorrection_ExecutionPlan.md`
3. 不因为命名风格去重命名已发布的文档，避免打断提交信息与 Issue 里的历史引用

## 迁移规则

1. 新增文档直接创建到对应类型子目录，不要先写给根目录再搬
2. 已被提交信息或 GitHub Issue 引用过的文档保持原路径；这些引用发布后无法修改，搬家会让引用失效
3. 根目录遗留的历史文档在用户明确要求时按类型迁入本目录，并在同一次改动里更新仓库内的引用

## 旧路径对照表

2026-09-21 按 `Document Placement Rule` 把根目录遗留的执行计划文档迁入 `ImplementationPlans/`，`UV_Mapping_Learning_Plan.md` 作为技术沉淀归入 `Knowledge/`。已发布的提交信息与旧 Issue 里仍写着旧路径，而提交信息发布后无法修改，因此保留下表用于对照。

| 旧路径（仓库根目录） | 现路径 |
| --- | --- |
| `DoorId命名规则调整-执行计划.md` | `ImplementationPlans/DoorId命名规则调整-执行计划.md` |
| `Fence编辑模式可见性修复执行计划.md` | `ImplementationPlans/Fence编辑模式可见性修复执行计划.md` |
| `KC063BGM跳帧杂音诊断与修复方案.md` | `ImplementationPlans/KC063BGM跳帧杂音诊断与修复方案.md` |
| `KC063炮弹音效吞音修复计划.md` | `ImplementationPlans/KC063炮弹音效吞音修复计划.md` |
| `PCMStreamMixer迁移执行计划.md` | `ImplementationPlans/PCMStreamMixer迁移执行计划.md` |
| `TimeScale残留导致场景冻结修复计划.md` | `ImplementationPlans/TimeScale残留导致场景冻结修复计划.md` |
| `UV_Mapping_Learning_Plan.md` | `Knowledge/UV_Mapping_Learning_Plan.md` |
| `免疫回溯绿点默认值与场景覆盖清理执行计划.md` | `ImplementationPlans/免疫回溯绿点默认值与场景覆盖清理执行计划.md` |
| `回溯整关历史执行计划.md` | `ImplementationPlans/回溯整关历史执行计划.md` |
| `回溯朝向帧状态修复执行计划.md` | `ImplementationPlans/回溯朝向帧状态修复执行计划.md` |
| `攀爬区域中线对齐修复执行计划.md` | `ImplementationPlans/攀爬区域中线对齐修复执行计划.md` |
| `水平移动平台MetalStrip填缝执行计划.md` | `ImplementationPlans/水平移动平台MetalStrip填缝执行计划.md` |
| `玩家圆角边缘下坡加速修复执行计划.md` | `ImplementationPlans/玩家圆角边缘下坡加速修复执行计划.md` |
| `镜头垂直定位-执行计划.md` | `ImplementationPlans/镜头垂直定位-执行计划.md` |
| `音频Voice模型迁移执行计划.md` | `ImplementationPlans/音频Voice模型迁移执行计划.md` |

仓库根目录不再新增文档；`临时需求.md`、`问题相关.log` 是对话用的临时文件，已加入 `.gitignore`，不属于归档范围。
