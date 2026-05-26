---
name: unity-repro-visual-debug
description: Use when a Unity repro case in this repository needs lightweight visual debugging such as overlay lines, Debug.DrawLine output, state labels, trajectory cues, or small runtime observability helpers without turning into a heavy editor tool.
---

# Unity Repro Visual Debug

用于给 repro case 增加轻量可视化和运行时观察能力。

## 何时使用

1. 需要观察位置差、速度差、路径差
2. 需要给 case 补 overlay 行或调试线
3. 需要让实验结果更容易截图和归档

## 不该何时使用

1. 需要大型 EditorWindow
2. 需要复杂性能分析工具
3. 只是新增 case 目录骨架

## 最小输入

1. 目标 case
2. 需要观察的状态
3. 观察方式

## 预期输出

1. 基础 overlay 或调试线
2. 统一的观察说明
3. 不破坏最小复现结构的可视化补充

## 工作方式

1. 先读取 `../../rules/experiment-principles.md`
2. 参考 `../../workflows/build-experiment-scene.md`
3. 优先复用现有 `DebugOverlay`
4. 只添加最小够用的可视化
