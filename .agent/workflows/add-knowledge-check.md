# Workflow: Add Knowledge Check

## 何时使用

当需要把一个新的 2D 基础知识点固化成独立验证场景时使用。

## 输入

1. `KC` 编号
2. 场景名称
3. 要验证的知识点一句话描述
4. 成功判定标准
5. 观察方式
6. 可选的关键变量或对照项

## 步骤

1. 明确这个场景只回答哪个主问题
2. 在 `Assets/KnowledgeChecks/Checks/` 下创建 `KCXXX_Name/`
3. 创建 `Scenes/`、`Scripts/`、`README.md`
4. 创建最小场景骨架，并把场景文件命名为 `KCXXX_Name.unity`
5. 创建一个场景主控制脚本，负责初始化、重置和最小观察输出
6. 如需共用能力，先检查是否应沉淀到 `Assets/KnowledgeChecks/Common/`
7. 在 README 中写清知识点、操作步骤、成功标准、观察方式、变量
8. 用 Unity Editor 或 REPL 做一次最小验证，确认场景可进入、可观察、可重复

## 输出

1. 一个标准知识点目录
2. 一个独立场景
3. 一个最小脚本骨架
4. 一个可读的 README

## 检查点

1. 目录命名是否符合 `KCXXX_Name`
2. 场景是否独立，不依赖 `SampleScene` 的临时状态
3. 主知识点是否只有一个
4. 是否存在清晰的成功判定标准
5. 是否能快速重置并重新验证
