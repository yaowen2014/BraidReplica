# Unity2DDemo Rules Entry

本仓库是 Unity 2D 游戏 BraidReplica 的项目仓库，同时包含一套知识点验证资产（`Assets/KnowledgeChecks/`）。按 GitHub Issue 驱动的 gameplay bug 修复属于常规工作，见 [rules/project-positioning.md](rules/project-positioning.md)。

在执行任何任务前，先按以下顺序读取：

1. 始终遵守 [rules/project-positioning.md](rules/project-positioning.md)
2. 涉及目录创建、场景归档或公共能力沉淀时读取 [rules/directory-structure.md](rules/directory-structure.md)
3. 涉及知识点验证场景设计、变量控制、通过标准、观察方式时读取 [rules/validation-principles.md](rules/validation-principles.md)
4. 涉及 Unity Editor 查询或修改时读取 [rules/unity-repl-safety.md](rules/unity-repl-safety.md)
5. 涉及具体执行步骤时读取对应 `workflows/`
6. 涉及重复性任务时读取对应 `skills/`

默认行为：

1. 优先建立独立、最小、可观察的知识点验证场景
2. 优先把验证逻辑收敛为单知识点，而不是混杂多个教学目标
3. 优先复用 `Assets/KnowledgeChecks/Common/` 中已有能力
4. 先用短流程完成一次验证，再决定是否沉淀为 skill 或公共脚手架
5. 不把从 `UnityBugLab` 复制来的 repro 语义当成当前项目默认规范
6. `gh` 命令已免确认：直接以 `gh` 开头、走非沙箱执行、命令内不要带 `|` `&&` `>` `$'...'` 等 shell 语法，长文本用 `--body-file`；详见 [../ENGINEERING_RULES.md](../ENGINEERING_RULES.md) 的 “GitHub CLI Pre-Approval Rule”

以上 1 到 5 主要面向知识点验证工作。gameplay bug 修复走另一条路径：先在 Issue 中记录现象与复现步骤，再定位根因、给出修复与验证数据，最后用提交信息关联 Issue 编号。

补充说明：

1. 旧的 `repro` 类 workflow 和 skill 保留作参考，不作为当前项目默认路径
2. 当前项目新增知识点验证场景时，默认走 `KnowledgeChecks` 目录体系
