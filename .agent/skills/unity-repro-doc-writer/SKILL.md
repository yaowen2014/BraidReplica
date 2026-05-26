---
name: unity-repro-doc-writer
description: Use when documenting a Unity repro case in this repository, especially for writing or updating the case README with problem summary, experiment variables, observation method, results, and current conclusions.
---

# Unity Repro Doc Writer

用于为 repro case 输出和更新标准化 README。

## 何时使用

1. 一个 case 已经具备基本复现能力
2. 需要把现象、变量和结论沉淀下来
3. 需要统一 README 结构

## 不该何时使用

1. case 还没有最小复现壳
2. 只是需要创建场景对象
3. 只是需要 Editor 侧自动化

## 最小输入

1. case 名称
2. 问题摘要
3. 实验变量
4. 当前观察结果

## 预期输出

1. 标准化 README
2. 清晰的现象描述
3. 当前结论或待验证假设

## 工作方式

1. 读取 `../../rules/experiment-principles.md`
2. 参考 `../../workflows/validate-repro-case.md`
3. 文档重点放在复现、变量、观察、结论
