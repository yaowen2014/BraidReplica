# Project Positioning

## 项目定义

`Unity2DDemo` 是 Unity 2D 游戏 BraidReplica 的项目仓库，包含 World2 / World3 的关卡、玩家控制器、敌人、时间回溯等 gameplay 系统，以及一套知识点验证资产（`Assets/KnowledgeChecks/`）。

仓库当前有两类常规工作：

1. **gameplay 功能开发与 bug 修复**：按 GitHub Issue 驱动，一个问题对应一个 Issue，修复需给出复现步骤、根因与验证数据
2. **知识点验证场景**：把单个知识点拆成可以独立运行、独立观察、独立讲解的小实验，沉淀在 `Assets/KnowledgeChecks/Checks/KCXXX_Name/`

知识点验证场景仍然遵循"最小、独立、可观察、可讲解"，但它们不再是仓库的唯一产出。

## 必须遵守

1. gameplay 修复以实际游玩表现为准，必须可复现、可验证，不能只凭代码推断就断言修复完成
2. 新增知识点验证场景时，遵循 `validation-principles.md` 与 `directory-structure.md`
3. 允许使用临时实验对象与诊断探针，但收尾必须清理，并确认没有残留全局状态
4. 一个知识点验证场景优先只回答一个主问题

## 禁止行为

1. 不要引入与当前 gameplay 无关的架构层，例如网络架构、正式资源生产规范
2. 不要把多个无关知识点堆进同一个验证场景
3. 不要为了“以后可能会用”提前建设复杂系统
4. 知识点验证目录不要使用 `IssueXXX`、`repro case`、`BugReproCaseBase` 一类命名；Issue 编号只用于 GitHub 问题与提交信息的关联
5. 临时诊断脚本不得残留全局状态，见 [../../ENGINEERING_RULES.md](../../ENGINEERING_RULES.md) 的 `Global Editor State Rule`

## 判断标准

如果一个新增内容不能直接提升以下任一项，就应默认不做：

1. 问题的可复现性与修复的可验证性
2. 观察清晰度
3. 场景可重复性
4. 讲解与归档质量
