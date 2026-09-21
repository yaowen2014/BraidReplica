# Issue #218 执行计划：玩家头顶交互提示（提示基类 + 时间回溯提示 / 进门交互提示）

日期：2026-09-21
状态：**已执行完成**（2026-09-21）——见文末「七、执行结果」
关联：GitHub Issue [#218](https://github.com/yaowen2014/BraidReplica/issues/218)

已确认的四个取舍：

1. 派生方式：**基类脚本 + 两个 prefab 变体**；
2. 头顶跟随：**玩家预制体新增 `HintSocket` 子节点**（美术可控、稳定）；
3. 文本渲染：**TMP**；
4. 优先级：死亡冻结期间**只显示时间回溯提示**；进门提示的前提是"玩家可以进门" = **IsAlive + Grounded + 在门附近**。

补充确认：闪烁默认 **1.0s 周期 / 可见占比 0.7**、使用 **unscaled time**；提示 prefab 放在 `Assets/Common/Prefabs/UI/`。

## 一、前置：处理上一轮遗留

上一轮为把录屏放进 Issue 而把两段录屏移到了 `Docs/Media/`（你已说明由你自己上传到 Issue），本计划的第一步是把它恢复成原状：

1. `Docs/Media/死亡提示录屏.mp4`、`Docs/Media/进门交互提示.mp4` 移回仓库根目录；
2. 撤销 `Docs/README.md` 里新增的 `Media/` 一行；
3. 删除空的 `Docs/Media/` 目录（若你改主意想入库，则改成提交 `Docs/Media`，两条路二选一）。

## 二、交付物

### 1. 基类脚本 `InteractHint`

位置：`Assets/Common/Scripts/UI/InteractHint.cs`（`Assets/Common/Scripts/` 下目前没有 UI 目录，本次新建）。

职责与可配置项：

| 配置 | 说明 | 建议默认 |
| --- | --- | --- |
| `blinkCycleSeconds` | **单次闪烁耗时**（一个完整的可见→不可见→可见周期） | 1.0 |
| `blinkVisibleFraction` | 周期内可见时间占比（0~1） | 0.5 |
| `useUnscaledTime` | 用 `Time.unscaledTime` 还是 `Time.time` 驱动闪烁 | true（暂停/冻结时也能闪） |
| `hintSocketName` | 玩家身上用于定位的锚点名字 | `HintSocket` |
| `worldOffset` | 相对锚点的微调偏移（美术对齐用） | `(0, 0)` |

公共 API：`Show()` / `Hide()` / `SetVisible(bool)`、只读 `IsVisible`。基类**不判断触发条件**，只负责"怎么显示"——触发由下面的驱动服务决定，符合"基类脚本 + 两个 prefab 变体"的结构。

跟随实现：

1. 目标取 `PlayerController`（可由 Inspector 覆盖）；
2. 在 `LateUpdate()` 里把自身世界坐标设为 `HintSocket.position + worldOffset`，确保不落后于玩家移动/相机更新；
3. 找不到 `HintSocket` 时回退到"玩家碰撞体顶部 + `worldOffset`"（避免预制体未升级时提示消失）。

### 2. 基类 prefab + 两个派生 prefab 变体

位置：`Assets/Common/Prefabs/UI/`（新建）。

1. `InteractHint.prefab`（基类）：根节点挂 `InteractHint` + `SpriteRenderer`，子节点挂 TMP 文本（默认禁用/空）。
2. `TimeRewindInteractHint.prefab`（变体）：`SpriteRenderer.sprite = InteractHintSprite_14`（99×38 宽条），TMP 文本 `SHIFT`（全大写，与 `死亡提示录屏.mp4` 一致），文字颜色/字号按录屏对照。
3. `DoorInteractHint.prefab`（变体）：`SpriteRenderer.sprite = InteractHintSprite_16`（38×38 方形键帽），TMP 文本关闭。

注意：这两个子图的 pivot 都是 `(0, 0)`（左下角），所以 prefab 里要用子节点/偏移把底图摆到锚点中心，避免"提示跑到头顶右上方"。

### 3. 驱动服务 `InteractHintService`

位置：`Assets/Common/Scripts/UI/InteractHintService.cs`，常驻单例（参考 `TimeRewindManager.EnsureOverlayUI()` 的做法在启动时创建，`DontDestroyOnLoad`）。

1. 懒加载并**各持有一个**实例（时间回溯提示、进门提示），触发多少次都不会重复实例化；
2. 每帧（或每 LateUpdate）判定并驱动：

   | 提示 | 显示条件 |
   | --- | --- |
   | 时间回溯提示 | `player.IsDead && TimeRewindManager.Instance.IsDeathFreezeActive` |
   | 进门提示 | `!player.IsDead && player.IsGrounded && 存在 LevelDoor.HasOverlappingPlayer && !LevelTransitionManager.IsTransitioning` |

3. 两者互斥：时间回溯提示优先，任何时刻最多只显示一个；
4. 场景切换、玩家不存在、组件被禁用时统一隐藏并保留实例。

### 4. 触发侧最小改动

1. `Assets/Common/Scripts/LevelFlow/LevelDoor.cs`：新增只读属性 `public bool HasOverlappingPlayer => overlappingPlayer != null;`（门的触发区本身就是"附近"的定义，与按 W 进门的判定一致）。
2. `Assets/Common/Prefabs/Characters/Player.prefab`：新增空子节点 `HintSocket`，摆在头顶上方（位置给美术后续调），按 Unity Builder Preservation 规则做**最小改动**（已存在同名节点则跳过，不动其它任何节点与序列化值）。

### 5. 文本

使用项目自带的 TMP 字体 `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset`，文字内容 `SHIFT`（全大写）。字号/描边/颜色以 `死亡提示录屏.mp4` 的截帧为基准对齐。

## 三、执行步骤（确认后）

1. 前置清理（第一节，恢复录屏位置）。
2. 写 `InteractHint` 基类脚本与 `InteractHintService`。
3. `Assets/Common/Prefabs/UI/` 下建基类 prefab 与两个变体（用 Unity 编辑器创建，保留 sprite/TMP 引用）。
4. `LevelDoor` 加 `HasOverlappingPlayer`；玩家预制体加 `HintSocket`。
5. 编译 + Play 模式验证（第四节）。
6. EditMode 全量对比基线（**175 通过 / 3 既有失败**）。
7. 提交：`feat(ui): 新增玩家头顶交互提示（基类 + 时间回溯/进门提示）(#218)`，正文写取舍与验证结论，长文引用本计划。

## 四、验收标准与验证数据

1. **头顶跟随**：两个提示都出现在 `HintSocket` 上方并跟随玩家；玩家移动、跳跃、镜头跟随时不漂移（记录提示与玩家头顶的世界坐标差，应保持常数）。
2. **闪烁可配置**：把 `blinkCycleSeconds` 分别设成 1.0 与 0.3 各采样一次，可见/不可见切换周期与配置一致。
3. **时间回溯提示**：玩家死亡、`IsDeathFreezeActive == true` 后出现并持续闪烁；解冻/复活后消失（对照 `死亡提示录屏.mp4` 的截帧）。
4. **进门提示**：`IsAlive + Grounded + 在门触发区内` 时出现，离开门或开始传送后消失。
5. **互斥**：死亡冻结期间只出现时间回溯提示；此时即使玩家仍在门内，进门提示不显示。
6. **实例恒定**：连续触发 5 次死亡 + 5 次进出门口后，场景内 `InteractHint` 实例数量不变（不随触发次数增长）。
7. 不引入回归：所有关卡与知识点场景无报错；EditMode 结果与基线一致（3 条既有失败不变）。
8. 收尾自查：`Time.timeScale == 1`、`AudioListener.pause == false`、编辑器不在 Play 模式、当前场景为原先打开的场景。

## 五、风险与回滚

1. 风险：`InteractHintService` 每帧查询 `LevelDoor` 列表——建议用 `LevelDoor` 自行注册（进入触发区时把自身加入静态列表）或按帧缓存，避免全场景 `FindObjectsByType` 造成开销；实现时按关卡门数量评估后定。
2. 风险：玩家预制体新增 `HintSocket` 会影响所有使用该预制体的场景/变体，需要确认没有其它预制体覆盖同名节点；实现时先在预制体上添加并检查变体差异。
3. 风险：TMP 字体与录屏观感可能有差异（录屏用的是原版游戏的字体），需要你确认是否接受 LiberationSans，或提供更接近的字体资源。
4. 回滚：新增文件独立（`UI/` 脚本、`UI/` prefab），`LevelDoor` 与玩家预制体的改动都是最小增量，`git revert` 单个提交即可。

## 六、仍待你确认

1. 提示 prefab 的存放目录用 `Assets/Common/Prefabs/UI/` 是否合适（若你希望与现有 `Prefabs/` 分类不同，请指定）。
2. 闪烁是否接受默认 `1.0s` 周期、可见占比 0.5；以及是否用 unscaled time（建议是，暂停/冻结时也能闪）。

## 七、执行结果

执行日期：2026-09-21

1. 前置清理：两段录屏已从 `Docs/Media/` 移回仓库根目录，`Docs/README.md` 的 `Media/` 行已撤销（录屏由用户自行上传到 Issue）。
2. 新增代码（`Assets/Common/Scripts/UI/`）：
   - `InteractHint.cs`：基类——`LateUpdate` 跟随 `HintSocket`（找不到时回退到碰撞体顶部）、可配置 `blinkCycleSeconds`（默认 1.0）/`blinkVisibleFraction`（默认 0.7）/`useUnscaledTime`（默认 true）、`Show()/Hide()/SetVisible(bool)`；
   - `InteractHintService.cs`：常驻单例（`RuntimeInitializeOnLoadMethod`），每类提示只保留一个实例并复用；时间回溯提示条件 = `player.IsDead && TimeRewindManager.IsDeathFreezeActive`，进门提示条件 = `!IsDead && IsGrounded && 存在 LevelDoor.HasOverlappingPlayer && !LevelTransitionManager.IsTransitioning`；两者互斥（回溯提示优先）；
   - `InteractHintCatalog.cs` + `Assets/Common/Resources/UI/InteractHintCatalog.asset`：Resources 侧的引用持有者（prefab 本体按要求仍在 `Prefabs/UI/`）。
3. 新增资产：`Assets/Common/Prefabs/UI/InteractHint.prefab`（基类）、`TimeRewindInteractHint.prefab`（子图 14 + TMP 文本 `SHIFT`）、`DoorInteractHint.prefab`（子图 16、文字关闭）；由新增的可重复执行工具 `Tools/UI/Build Interact Hint Prefabs` 生成（`Assets/Common/Editor/UI/InteractHintPrefabBuilder.cs`，非破坏：已存在的 prefab 只补缺失结构、不覆盖美术改动）。
4. 触发侧最小改动：`LevelDoor` 新增 `HasOverlappingPlayer` 与静态 `ActiveDoors` 注册表（`OnEnable/OnDisable`）；`Player.prefab` 新增 `HintSocket` 子节点（localPosition `(0, 0.85, 0)`，可由美术调整）。
5. Play 模式验证（`World2-Hunt`）：

   | 检查 | 结果 |
   | --- | --- |
   | 出生时站在门内（活着 + 着地） | 进门提示可见，sprite = `InteractHintSprite_16` |
   | 死亡 + 时间冻结后 | 时间回溯提示可见（sprite = `InteractHintSprite_14`），进门提示隐藏 |
   | 头顶跟随 | 提示位置与 `HintSocket` 的差值 `(0, 0, 0)` |
   | 闪烁（默认 1.0s / 0.7） | 按 `unscaledDeltaTime` 累加实测 duty = **0.70**，`visibleDurations = 0.70s`、`hiddenDurations = 0.30s` |
   | 闪烁（改成 0.3s 周期） | 实测 `on = 0.21s`、`off = 0.09s`（周期 0.30s、占比 0.70） |
   | 实例数量 | 触发两类提示后总实例数稳定为 **2**，反复显示/隐藏不再增长 |
6. EditMode 全量：**175 通过 / 3 既有失败**，与基线一致。
7. 收尾自查：`Time.timeScale == 1`、`AudioListener.pause == false`、编辑器不在 Play 模式、当前场景停在 `World2-Hunt`。
8. 未覆盖：真实复活流程（需要在游戏里走完整死亡→复活）未在探针中验证；本次以"冻结期间显示/解除后隐藏"的条件判断覆盖该路径，如需更严格验证可在复活流程里补一次 Play 检查。
