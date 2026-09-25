# World3 碎片投放：后续修复建议（未执行）

本文只记录建议，本次任务**未执行**其中任何一项。相关背景与本次已执行的修正见
[World3_FragmentId修正_执行计划.md](World3_FragmentId修正_执行计划.md)。

## 1. `Collectible.prefab` 基础默认值仍是 `fragment_world3_010`

现状：`Assets/Common/Prefabs/Collectibles/Collectible.prefab` 的 `fragmentId` 默认值是
`fragment_world3_010`，同名同批 art 也挂在默认值上。任何新拖入场景的 Collectible 都会
先带上这个 ID，直到被手工改掉。默认值能"恰好正确"地服务于 IReservable 的 010 投放点
（该投放点当前靠继承取到 010），纯属巧合。

建议：

1. 先把"靠继承"的实例显式化，再动 prefab。目前在正式场景中，只有
   `World3-IReservable.unity` 的 Puzzle3 (5.79, 0.53) 投放点没有显式 `fragmentId` 覆写；
   需要先在场景里显式写入 `fragment_world3_010`，否则清空默认值后该投放点会变成空 ID
   （运行时被判定为未配置并禁用触发器）。
2. 显式化完成、并确认校验器仍为 0 error 后，再把 prefab 的 `fragmentId` 置空
   （或改为明显的中性占位），让"未配置"在编辑器里就能被看出来。
3. 同时清理 prefab 上两处过期美术引用：Collected 根节点的 SpriteRenderer 指向
   `guid 311925a002f4447b3a28927169b83ea6`（该资源在工程里已不存在，编辑器显示为内置
   Square 占位），Border 指向 010 的 Collected 图。清理后建议确认
   `CollectibleUncollectedBorderVisual` 在编辑器预览与运行时都能正确赋图。

风险提示：第 1 步是前置条件，顺序颠倒会导致 IReservable 少一个碎片。

## 2. 非正式场景里仍有过期/错误 ID

本次范围只覆盖 Build Settings + SceneFlowCatalog 引用的 6 张正式场景。以下位置仍有错 ID，
建议单独一个任务统一清理，先确认它们是否仍是需要维护的场景：

| 场景 | 现状 |
| --- | --- |
| `Assets/Scenes/Main/World3/Levels/Raw/World3-Phase.unity` | 011、010 |
| `Assets/Scenes/Main/World3/Levels/Raw/World3-IReservable.unity` | 003 |
| `Assets/Scenes/Main/World3/Levels/Raw/World3-TheGroundBeneathHerFeet.unity` | 004、007 |
| `Assets/Scenes/Main/World3/Levels/Raw/World3-TightChannel.unity` | 008、008 |
| `Assets/Scenes/Main/World3/Levels/Raw/World3-ThereAndBackAgain.unity` | 010 |
| `Assets/Scenes/Main/World3/Levels/Raw/World3-Tingling.unity` | 009、009 |
| `Assets/Scenes/Puzzles/World3/*.unity` | 003、010、011、009×2、008×2 |
| `Assets/Scenes/Puzzles/World2/*.unity` | 004、010、`fragment_011`、`fragment_012` |

注意 World2 的 Puzzle 场景里出现了 `fragment_011` / `fragment_012` 这类**旧命名前缀**的 ID
（当前集合使用 `fragment_world2_*`），说明这批 Puzzle 场景的碎片数据比正式场景更早未被维护。
清理前需要先明确这些场景的归属关系（哪个 Puzzle 片段对应哪个碎片），否则只能照搬正式场景的结论。

## 3. 建议在工程规范中定义"正式场景"

本次沟通确认：正式场景＝**Build Settings 中的场景**。目前 `ENGINEERING_RULES.md` 与
`.agent/rules/` 下的规则都没有这个词的定义，导致范围类问题每次都要重新对齐。

建议在 `ENGINEERING_RULES.md` 新增一条（或并入现有 SceneFlow 相关条目），措辞可直接采用：

> **正式场景定义**：正式场景指同时出现在 `ProjectSettings/EditorBuildSettings.asset`
> （Build Settings）与 `Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset` 中的场景。
> 只存在于 `Raw/`、`Puzzles/`、`KnowledgeChecks/` 等目录、未被上述两处引用的场景属于
> 草稿、子场景或验证场景，对其的修改需单独确认范围。

`Puzzles/` 目录里的场景是否应该继续排除在"正式场景"之外，建议在同一处一并写明
（它们目前只被 Collectible 上一个已废弃的 `levelId` 字段引用）。

## 4. 残留的废弃序列化覆写

场景里的 Collectible 仍在写 `levelId`、`collectibleId`、`editorObjectKey` 三个覆写，
但当前 `Collectible` 类已不存在这三个字段（`levelId` 只在 `FragmentDefinition` 的历史
`FormerlySerializedAs` 中出现，`collectibleId` 只用于 `FragmentMigrationMap` 的旧存档迁移键，
且该迁移表当前为空）。这些覆写不会生效，但会让场景 diff 变长、也让"哪个片段对应哪一关"
看起来仍由 `levelId` 决定（实际上不行）。

建议：确认旧存档迁移确实不依赖场景侧字段后，在后续批量场景整理中清掉这三类覆写；
若仍需保留线索，改为显式注释或独立配置资源。

## 5. 低优先级清理项

1. `World3-Tingling.unity` 中 Puzzle1 下的 Collectible 被改名成了 `Puzzle1`（与父节点同名），
   建议改回 `Collectible` 之类的可读名称。
2. `World3-IReservable.unity` 新增投放点名为 `Collectible (1)`，建议改名为体现归属的名字
   （例如 `Collectible-Piece3`）。
