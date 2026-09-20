# Directory Structure

## 核心目录

1. `Assets/KnowledgeChecks/Common/`
   - 放跨多个知识点场景复用的脚本、UI、材质、调试组件和辅助 Prefab
2. `Assets/KnowledgeChecks/Checks/KCXXX_Name/`
   - 每个知识点验证场景一个独立目录
3. `Assets/Scenes/`
   - 保留项目原有通用场景，不作为知识点验证目录的默认归档位置
4. `Assets/Editor/AI/`
   - 放 Unity Editor 侧 AI 或 REPL 桥接代码
5. `Tools/`
   - 放仓库脚本入口
6. `.agent/`
   - 放 AI 规则、workflow 和 skill
7. `Docs/`
   - 放所有工程文档，按类型分子目录：`ImplementationPlans/`（执行计划、实现方案、根因分析）、`PRD/`、`Knowledge/`（技术知识点沉淀）、`Guidelines/`（协作约定）、`Prompts/`、`Images/`
   - 目录划分与新增规则见 `Docs/README.md`

## 文档归档约定

1. 新建文档一律放在 `Docs/` 下按类型划分的子目录里，类型由文档本身决定，不由触发任务的 Issue、PR 或会话决定
2. 仓库根目录不是文档目录：根目录只保留 Unity 工程文件、生成的 `.csproj`、`AGENTS.md`、`ENGINEERING_RULES.md` 与构建产物
3. 没有合适的既有子目录时，在 `Docs/` 下新建一个以方面命名的英文子目录，并登记到 `Docs/README.md`，不要退回根目录
4. 临时脚本与一次性笔记放 `.codex_tmp/`，任务结束前删除，不作为文档归档
5. 已发布过的文档（提交信息或 GitHub Issue 引用过路径的）保持原路径，不因命名风格而改名或搬家
6. 详细约束见 [../../ENGINEERING_RULES.md](../../ENGINEERING_RULES.md) 的 `Document Placement Rule`

## 知识点目录约定

每个 `KCXXX_Name/` 目录应尽量包含：

1. `Scenes/`
2. `Scripts/`
3. `README.md`

推荐场景文件命名为：

1. `KCXXX_Name.unity`

## 命名约定

1. 编号前缀统一使用 `KC`
2. 目录名使用 `KCXXX_Name`
3. `Name` 使用简洁英文或拼音式标识，不要把完整问题句子塞进目录名
4. README 标题可以写中文，但目录和脚本名保持稳定、简洁

## 新增文件约定

1. 复用型运行时代码优先放 `Assets/KnowledgeChecks/Common/`
2. 仅服务单个知识点场景的代码放对应场景的 `Scripts/`
3. Editor 侧桥接和自动化辅助代码不要混入运行时代码目录
4. 知识点验证场景不要默认直接堆在 `Assets/Scenes/SampleScene.unity`
5. 与 AI 能力层相关的规则、流程、skill 统一放 `.agent/`

## 禁止行为

1. 不要把临时实验脚本随意丢到仓库根目录
2. 不要把多个无关知识点硬塞进同一个 `KC` 目录
3. 不要为了少建目录而打破 `Common` 与 `Checks` 的边界
4. 不要把知识点验证目录继续命名成 `IssueXXX`
5. 不要在仓库根目录新建 `.md` 文档；执行计划、分析、PRD、知识点笔记一律进 `Docs/` 对应子目录
