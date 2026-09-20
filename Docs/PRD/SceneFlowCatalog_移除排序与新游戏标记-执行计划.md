# SceneFlowCatalog：字段精简计划（已实施）

本计划已由层级化 Catalog 实现取代并完成实施。

当前设计与完整规则见：[SceneFlowCatalog_MapClassification.md](SceneFlowCatalog_MapClassification.md)。

实施结果：

- 移除了 `DisplayOrder` 与 `IsNewGameStart`。
- 移除了扁平关系字段 `ParentWorldId`。
- 唯一 `MainEntry` 成为新游戏入口。
- World 使用唯一正整数 `WorldId`；Level 通过嵌套在 World 下建立归属。
- Level 提供必填的 `Title` 和 `Icon`，并保留 `UnlockedByDefault`。
