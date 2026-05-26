---
name: unity-repro-case
description: Use when creating or formalizing a Unity bug repro case in this repository, including case folder scaffolding, a minimal BugReproCaseBase shell, and a README aligned to the experiment-first structure under Assets/Repros/Cases.
---

# Unity Repro Case

用于把临时实验或新问题固化成标准 repro case。

## 何时使用

1. 需要新增 `IssueXXX` case
2. 需要把零散实验收敛为标准目录结构
3. 需要补最小场景脚本和 README 骨架

## 不该何时使用

1. 只是修改现有 case 的小参数
2. 只是补可视化
3. 只是写结论文档

## 最小输入

1. case 编号
2. case 名称
3. 问题一句话摘要
4. 预期观察变量

## 预期输出

1. 标准 case 目录
2. 最小场景和脚本骨架
3. 初版 README

## 工作方式

1. 先读取 `../../rules/directory-structure.md`
2. 再读取 `../../rules/experiment-principles.md`
3. 按 `../../workflows/add-repro-case.md` 执行
4. 优先复用 `BugReproCaseBase` 与 `DebugOverlay`
