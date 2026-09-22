# Unity2DDemo Rules Entry

本仓库是 Unity 2D 游戏 BraidReplica 的项目仓库，同时包含一套知识点验证资产（`Assets/KnowledgeChecks/`）。按 GitHub Issue 驱动的 gameplay bug 修复属于常规工作，见 [rules/project-positioning.md](rules/project-positioning.md)。

在执行任何任务前，先按以下顺序读取：

1. 始终遵守 [rules/project-positioning.md](rules/project-positioning.md)
2. 涉及目录创建、场景归档或公共能力沉淀时读取 [rules/directory-structure.md](rules/directory-structure.md)
3. 涉及知识点验证场景设计、变量控制、通过标准、观察方式时读取 [rules/validation-principles.md](rules/validation-principles.md)
4. 涉及 Unity Editor 查询或修改时读取 [rules/unity-repl-safety.md](rules/unity-repl-safety.md)
5. 涉及具体执行步骤时读取对应 `workflows/`
6. 涉及重复性任务时读取对应 `skills/`
7. 新建或归档任何工程文档（执行计划、分析、PRD、知识点笔记、指南）时，遵守 [../ENGINEERING_RULES.md](../ENGINEERING_RULES.md) 的 `Document Placement Rule`：文档统一放 `Docs/` 下的类型子目录，仓库根目录不放新文档；子目录划分见 [../Docs/README.md](../Docs/README.md)

默认行为：

1. 优先建立独立、最小、可观察的知识点验证场景
2. 优先把验证逻辑收敛为单知识点，而不是混杂多个教学目标
3. 优先复用 `Assets/KnowledgeChecks/Common/` 中已有能力
4. 先用短流程完成一次验证，再决定是否沉淀为 skill 或公共脚手架
5. 不把从 `UnityBugLab` 复制来的 repro 语义当成当前项目默认规范
6. `gh` 命令已免确认：直接以 `gh` 开头、走非沙箱执行、命令内不要带 `|` `&&` `>` `$'...'` 等 shell 语法，长文本用 `--body-file`；详见 [../ENGINEERING_RULES.md](../ENGINEERING_RULES.md) 的 “GitHub CLI Pre-Approval Rule”
7. 新建文档按类型进 `Docs/ImplementationPlans/`、`Docs/PRD/`、`Docs/Knowledge/`、`Docs/Guidelines/`、`Docs/Prompts/`；临时文件放 `.codex_tmp/` 并在收尾时删除

以上 1 到 5 主要面向知识点验证工作。gameplay bug 修复走另一条路径：先在 Issue 中记录现象与复现步骤，再定位根因、给出修复与验证数据，最后用提交信息关联 Issue 编号。

提交信息按 [../ENGINEERING_RULES.md](../ENGINEERING_RULES.md) 的 `Commit Message Rule` 执行。标题写作 `type(scope): 可观察结果 (#编号)`，不超过 72 字符；正文只保留根因、关键取舍、验证结论三段，预算 10 行 / 约 800 字节，验证写一行结论而不是完整测量序列。

超出预算的部分归到 Issue 或仓库内文档，不复制副本：复现步骤、探针日志、逐项实测数据表写在 Issue 里；没有 Issue 的知识点验证、规则与文档改动，长文放在 `Assets/KnowledgeChecks/Checks/KCXXX_Name/` 或 `Docs/ImplementationPlans/` 下对应的计划文档中，提交正文只引用编号或 `详见 Docs/ImplementationPlans/XXX.md` 路径。原始数据只有一份，提交里出现过的表格数字不再在文档里维护第二份。

补充说明：

1. 旧的 `repro` 类 workflow 和 skill 保留作参考，不作为当前项目默认路径
2. 当前项目新增知识点验证场景时，默认走 `KnowledgeChecks` 目录体系

## 问题排查与提交约定

1. **排查/定位阶段不产生提交。** 修复方案未经用户确认前，探针、诊断读数、测量记录与排查文档一律留在工作区（不提交），结论先在对话里给出；需要成文时先以**未提交草稿**形式提供，用户 review 通过后才进入提交。
2. **修复确认后才提交，且与文档同一次落地。** 用户确认修复方案后，把修复代码与其文档（执行计划文档、Issue 评论等）放在同一次提交里；不要为“排查过程”单独建提交。
3. **诊断探针的去留要显式确认。** 如果探针读数需要长期保留（例如作为后续验收的读数），必须在用户确认修复时一并确认；否则随任务收尾删除，不留在生产代码里。
