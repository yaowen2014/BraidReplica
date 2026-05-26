# Workflow: Add Repro Case

## 何时使用

当需要把一个新问题固化成正式 `IssueXXX` case 时使用。

## 输入

1. case 编号
2. case 名称
3. 问题现象摘要
4. 预计观察变量

## 步骤

1. 在 `Assets/Repros/Cases/` 下创建 `IssueXXX_Name/`
2. 创建 `Scenes/`、`Scripts/`、`README.md`
3. 创建一个继承 `BugReproCaseBase` 的 case 主脚本
4. 搭一个最小运行时壳，保证能被 overlay 发现
5. 在 README 中写入问题、变量、对照组、观察方式

## 输出

1. 新 case 目录
2. 最小脚本骨架
3. 最小场景骨架
4. 基础 README

## 检查点

1. case 目录命名正确
2. 能被 `FindFirstObjectByType<BugReproCaseBase>()` 找到
3. `ResetCase` 至少存在空实现
4. README 不为空壳
