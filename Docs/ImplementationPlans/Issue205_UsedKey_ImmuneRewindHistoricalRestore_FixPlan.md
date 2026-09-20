# Issue #205：UsedKey 按钥匙消耗事件延迟创建执行计划

- GitHub Issue：[#205 fix(rewind): 免疫回溯 KeyPickup 生成的 UsedKey 未继承免疫属性](https://github.com/yaowen2014/BraidReplica/issues/205)
- 状态：待实施
- 目标场景：`Assets/Scenes/Main/World3/Levels/World3-ThePit.unity` 与 `Assets/Scenes/Puzzles/World3/World3-ThePit-Piece-1.unity`

## 1. 目标

将 UsedKey 从“`KeyDoor` 启动时预创建并隐藏”改为“玩家消耗钥匙开门时才创建”。

| 情况 | UsedKey 是否存在 | 回溯归属 |
| --- | --- | --- |
| 门尚未打开 | 不存在 | 无历史记录 |
| 普通钥匙开门 | 此时创建 | 正常参与回溯 |
| 免疫钥匙开门 | 此时创建，且先确定免疫 | 永不进入回溯历史 |

验收语义：

1. 免疫 KeyPickup 消耗后创建的 UsedKey 根对象带有 `IgnoreTimeRewind`；
2. 回溯到开门前，免疫 UsedKey 仍保持落地、可见且可碰撞；
3. 普通 KeyPickup 生成的 UsedKey 仍按既有历史恢复为未投放/隐藏；
4. UsedKey 的回溯语义只由被消耗钥匙决定。

## 2. 根因与架构调整

当前 `KeyDoor.Awake()` 会预创建 UsedKey。`HideImmediate()` 只隐藏渲染器、碰撞体和物理模拟，GameObject 仍 active；其 `RewindEntity` 在钥匙消耗前已注册并写入历史。

后续使用免疫钥匙开门时再添加 `IgnoreTimeRewind`，只能阻止未来捕获，不能删除旧帧中的 `isDropped = false` 和生命周期记录。回溯时旧记录仍可能把已落地的 UsedKey 隐藏。

本计划不以“恢复阶段跳过旧历史”为长期方案。免疫 UsedKey 从出生起就不进入历史，因此不存在需要修补的旧记录。

## 3. 改动范围

| 文件/模块 | 改动 |
| --- | --- |
| `KeyDoor` | 移除预创建；在钥匙消费事件中延迟创建 UsedKey；区分普通与免疫实例。 |
| `UsedKeyDrop` / 回溯注册桥接 | 支持在注册与捕获前确定是否免疫。 |
| `KeyDoor` factory | 仅服务普通 UsedKey 的回溯物化与释放；禁止以普通语义重建免疫 UsedKey。 |
| Editor/PlayMode 测试 | 覆盖延迟创建、普通回溯、免疫回溯与 World3-ThePit 流程。 |

不修改 `UsedKey.prefab` 的默认免疫状态、`IgnoreTimeRewindVisual` 的视觉实现、普通钥匙/门/UsedKey 的美术资源和既有全局历史格式。

## 4. 实施步骤

### 阶段 A：移除 KeyDoor 的预创建行为

1. 删除 `Awake()` 与 `OnEnable()` 中对 `EnsureUsedKeyDropInstance()` 的调用；
2. 删除或重构该方法，禁止门初始化时实例化 UsedKey；
3. 门未打开前，场景内没有 UsedKey、其 `RewindEntity` 注册或历史快照；
4. 保留门自身的回溯实体、开门动画和音效逻辑。

### 阶段 B：在开门事件中延迟创建 UsedKey

调整 `SpawnUsedKeyDrop(worldPosition, shouldIgnoreTimeRewind)`：

1. 确认门尚未投放 UsedKey；
2. 根据被消耗钥匙创建 UsedKey；
3. 先确定并施加回溯语义；
4. 再完成初始化、注册策略与落地显示；
5. 禁止先生成普通 UsedKey、再补加免疫组件。

UsedKey 以玩家当前世界坐标为基准在玩家前方生成；偏移量沿用既有掉落表现，或在实现时做成可配置字段。

### 阶段 C：区分普通与免疫创建路径

#### 普通钥匙

1. 创建普通 UsedKey；
2. 配置 `RebuildRecipe`；
3. 注册 `RewindEntity`，允许记录出生、落地和回溯前的隐藏状态；
4. 保留 `KeyDoor.Create(in RebuildRecipe)` 用于历史重建。

#### 免疫钥匙

1. 在 UsedKey 注册 `RewindEntity` 和写入历史前，根对象必须已有 `IgnoreTimeRewind`；
2. 不把它配置为可由普通回溯历史恢复的运行时实体；
3. 不进入普通 UsedKey 的 factory 重建或 `Release()` 生命周期；
4. 落地后保持当前分支事实，不随回溯隐藏、释放或重建。

若 Unity 的预制体实例化顺序会让 `UsedKeyDrop.Awake()` 先注册实体，需增加显式初始化/延后注册接口，保证“免疫判定先于注册”。

### 阶段 D：调整 factory、引用与清理

1. `KeyDoor.Create(in RebuildRecipe)` 只服务历史中的普通 UsedKey；
2. factory 重建前确认不能以普通语义重建免疫 UsedKey；
3. `KeyDoor` 保存已生成实例引用或实体 ID，避免同一门重复投放；
4. 普通 UsedKey 可由 `Release()` 停用或归还对象池；免疫 UsedKey 不可被该路径停用；
5. 门销毁、场景卸载时统一释放已生成实例；
6. 对象池闲置对象必须 inactive，且不能注册进 `RewindEntityRegistry`。

### 阶段 E：回归测试

1. 门初始化后不存在运行时 UsedKey，也不存在其 `RewindEntity` 注册；
2. 普通钥匙开门后才创建 UsedKey、写入历史；回溯到开门前时正确隐藏或释放；
3. 免疫钥匙开门后才创建 UsedKey，根对象带 `IgnoreTimeRewind`，且不进入可恢复历史；
4. 回溯到开门前时，免疫 UsedKey 仍 `IsDropped == true`、SpriteRenderer 与 Collider2D 保持启用；
5. 免疫 UsedKey 不会被 `KeyDoor.Create` 重建或 `Release` 停用；
6. 无钥匙不开门、每扇门只投放一次、重新前进分支不产生重复 UsedKey；
7. 两条路径均保持正确的 `IgnoreTimeRewindVisual` 行为。

### 阶段 F：场景验证

在 `World3-ThePit`：

1. 开始时确认没有 `Door_UsedKey` 运行时对象；
2. 拾取免疫 KeyPickup 并打开 Door；
3. 确认 UsedKey 在玩家前方生成，根对象带 `IgnoreTimeRewind` 与对应视觉；
4. 回溯到开门前，确认 UsedKey 不消失、仍可见且可碰撞；
5. 使用普通钥匙重复流程，确认普通 UsedKey 正常参与回溯；
6. 恢复正向后确认不会重复创建同一门的 UsedKey。

## 5. 验收清单

- [ ] 门未开启时没有运行时 UsedKey 或其历史记录。
- [ ] 普通钥匙开门后才创建 UsedKey，且可正常回溯。
- [ ] 免疫钥匙开门后才创建 UsedKey，且从出生起不参与回溯。
- [ ] 免疫 UsedKey 回溯到开门前仍保持落地、可见与可碰撞。
- [ ] 免疫 UsedKey 不会被 factory 重建或 `Release` 停用。
- [ ] 普通 UsedKey 的 factory、释放与历史恢复不回归。
- [ ] World3-ThePit 的真实交互路径和自动化测试通过，项目无新增编译错误。
