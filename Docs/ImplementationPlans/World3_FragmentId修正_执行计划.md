# World3 正式场景碎片 ID 修正：执行计划与结果

## 1. 背景

`Assets/Common/Resources/Fragments/FragmentCollection.asset` 重新调整了 World3 碎片的
`mapId` 分配（Pit 从集合移除，IReservable 由 2 个变为 3 个碎片），但 World3 正式场景中
`Collectible` 携带的 `fragmentId` 仍是上一版全局编号的残留，二者不一致。

不一致的后果不是"图不对"这么简单：`Collectible` 拾取时提交的是 `FragmentId`，
`FragmentStateRepository` 再按该定义的 `worldId/mapId` 记进度。ID 错位会让
**拾取把进度记到别的关卡**，本关永远凑不满，关卡门上"剩余碎片"提示也随之错误。

## 2. 范围与判定规则

范围＝"正式场景"，本次定义为 **Build Settings 与 SceneFlowCatalog 同时引用的关卡场景**，
即 `Assets/Scenes/Main/World3/Levels/` 下的 6 张：

| 场景 | MapId | 集合期望 |
| --- | --- | --- |
| World3-ThereAndBackAgain.unity | world3_there_and_back_again | 001 |
| World3-Phase.unity | world3_phase | 002、003 |
| World3-TheGroundBeneathHerFeet.unity | world3_the_ground_beneath_her_feet | 004、005 |
| World3-TightChannel.unity | world3_tight_channel | 006、007 |
| World3-IReservable.unity | world3_ireservable | 008、009、010 |
| World3-Tingling.unity | world3_tingling | 011、012 |
| World3-ThePit.unity | （集合已无条目） | 0，无改动 |

关内顺序沿用已验证正确的 World2 先例（`World2-ThreeEasyPieces`：`Puzzle2`→002、
`Puzzle3`→003），即 `PuzzleN` 节点＝本关第 N 个碎片；IReservable 的两个 `Puzzle3`
投放点按用户确认的方案 (a) 保持现有分布，按进程顺序（世界 x 27.2 → 36.5）分 009、010。

## 3. 修正对照表

位置为相对父 `Puzzle` 节点的本地坐标。

| 场景 | 实例（父节点 / 本地坐标） | 修正前 | 修正后 |
| --- | --- | --- | --- |
| ThereAndBackAgain | Puzzle (7.14, -0.77) | 010 | 001 |
| Phase | Puzzle1 (3.01, 3.18) | 010 | 002 |
| Phase | Puzzle2 (5.75, 1.57) | 011 | 003 |
| GroundBeneathHerFeet | Puzzle1 (15.18, 1.1225) | 004 | 004（原本即正确） |
| GroundBeneathHerFeet | Puzzle2 (6.8, 1.41) | 007 | 005 |
| TightChannel | Puzzle1 (21.94, -0.23) | 008 | 006 |
| TightChannel | Puzzle2 (27.51, -4.65) | 008 | 007 |
| IReservable | Puzzle1 (-6.75, 6.4) | 003 | 008 |
| IReservable | Puzzle3 (-3.53, 5.59)〔新增投放点〕 | 继承 prefab 默认 010 | 009 |
| IReservable | Puzzle3 (5.79, 0.53) | 继承 prefab 默认 010 | 010（结果不变） |
| Tingling | Puzzle1 (4.24, -3.9) | 009 | 011 |
| Tingling | Puzzle2 (-10.73, 2.5) | 009 | 012 |

共 11 处 ID 变更。每处同时把该 `Collectible` 的 **Uncollected 根节点**与
**金色边框（Border）**两处 SpriteRenderer 覆写刷成目标碎片的
`uncollectedSprite` / `collectedSprite`；位置、层级、拾取音效与其它序列化字段均未改动。

关于 Collected 根节点：本工程既有约定是场景不覆写它（保持 prefab 内置占位图），
运行时由 `Collectible.ApplyFragmentVisualState` 赋图。本次沿用该约定，未新增该覆写。

## 4. 执行方式

1. 记录编辑器状态（未播放、未编译、当前场景为 World3-IReservable、无未保存改动）。
2. 逐张单开场景，用 `SerializedObject` 写入目标 `fragmentId` 与两处 sprite 覆写，
   `PrefabUtility.RecordPrefabInstancePropertyModifications` 记录覆写，`SaveScene` 保存。
3. 完成后恢复原场景（World3-IReservable），临时脚本删除。

未采用"每帧改 Transform / 直接改内存对象"的做法；全部改动都落在场景序列化数据上。

## 5. 验证证据

1. **工程自带校验器**：`Tools/Fragments/Validate Fragment Configuration`
   → `[Fragments] Validation passed for 22 fragment definitions.`（0 error / 0 warning）。
   该校验逐场景比对 `Collectible.FragmentId` 与 Catalog 的 `MapId`，并检查 ID 是否被重复使用。
2. **实机拾取（Play Mode，Phase）**：使用临时存档槽 `w3_fragment_play_verify`（不触碰玩家存档）。
   把 `fragment_world3_003` 的 Collectible 移到玩家身上触发拾取，结果为
   `mark=True`、`world3_phase` 进度 `0/2 → 1/2`、`world3_tingling` 保持 `0/2`，
   视觉切换为 `World3-Fragment-03-Collected`。修正前该拾取会记到 Tingling。
3. **运行时光照核验（Play Mode，IReservable）**：3 个 Collectible 的
   Uncollected 根与 Border 均解析为各自 `FragmentDefinition` 的贴图。
   （该关卡直接单场景播放时玩家出生即死亡、世界模拟处于 death freeze，
   拾取脉冲无法触发，因此该场景以编辑器校验 + 运行时贴图核验为准；
   正常入口是世界地图门。）
4. **独立复核**：不依赖编辑器的 YAML 扫描确认 12 个 `fragmentId` 与集合逐一吻合，
   且每个 World3 碎片恰好被使用 1 次。
5. **收尾状态**：退出 Play Mode；`Time.timeScale == 1`、`AudioListener.pause == false`；
   活动场景仍是 World3-IReservable 且无未保存改动；临时存档槽已删除。

## 6. 已知事项

1. `World3-ThePit.unity` 本就没有 Collectible，集合也不再包含 `world3_the_pit`，二者一致。
2. `Assets/Scenes/Main/World3/Levels/Raw/` 与 `Assets/Scenes/Puzzles/World3/` 内同样存在
   错 ID，且不在 Build Settings / SceneFlowCatalog 中，本次未改。
3. IReservable 的 010 投放点当前**没有显式 `fragmentId` 覆写**，值等于 prefab 基础默认值，
   因此 Unity 不写覆写（继承）。prefab 默认值仍是 `fragment_world3_010`。
4. 存档按 ID 延续：已有存档里已收集的 `fragment_world3_008/010` 在新语义下会显示为
   IReservable 的碎片（本次修正改变了"哪个投放点对应哪个 ID"，不是重命名 ID）。
5. 后续建议（prefab 默认值、Puzzle/Raw 场景、`正式场景`定义等）见
   [World3_Fragment_后续修复建议.md](World3_Fragment_后续修复建议.md)。
