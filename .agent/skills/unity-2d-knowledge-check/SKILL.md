---
name: unity-2d-knowledge-check
description: Use when creating or standardizing a Unity 2D knowledge validation scene in this repository, including KC folder scaffolding, a minimal scene/script shell, success criteria, observation method, and README under Assets/KnowledgeChecks/Checks.
---

# Unity 2D Knowledge Check

用于把一个 Unity 2D 基础知识点落成标准化验证场景。

## 何时使用

1. 需要新增一个 `KCXXX` 知识点验证场景
2. 需要把零散实验整理成标准目录和最小场景骨架
3. 需要补成功标准、观察方式和 README
4. 需要把一个现有场景改造成更适合教学或验证的单知识点结构

## 不该何时使用

1. 只是改已有场景的小参数
2. 只是补一条 REPL 查询命令
3. 只是写最终总结文档
4. 需要做完整玩法或产品级关卡，而不是知识点验证

## 最小输入

1. `KC` 编号
2. 名称
3. 知识点一句话描述
4. 成功判定标准
5. 观察方式

可选输入：

1. 关键变量
2. 对照组
3. 预期脚本入口名

## 预期输出

1. `Assets/KnowledgeChecks/Checks/KCXXX_Name/` 标准目录
2. 一个独立场景
3. 一个最小主控制脚本骨架
4. 一个清晰的 README

## 工作方式

1. 先读取 `../../rules/project-positioning.md`
2. 再读取 `../../rules/directory-structure.md`
3. 再读取 `../../rules/validation-principles.md`
4. 涉及 Editor 查询或验证时读取 `../../rules/unity-repl-safety.md`
5. 按 `../../workflows/add-knowledge-check.md` 执行
6. 需要复核完成度时参考 `../../workflows/validate-knowledge-check.md`

## 执行偏好

1. 优先单场景、单知识点
2. 优先最少对象和最短操作路径
3. 优先让成功/失败结果直接可见
4. 能复用 `Common` 的逻辑不要重复造轮子
5. 没有必要时不要把临时实验升级成复杂框架
