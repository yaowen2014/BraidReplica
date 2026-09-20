# VariableWidthDeadlySurface 可变宽尖刺执行计划

## 对应需求

1. GitHub Issue: [#134 支持按世界单位宽度生成可变宽 DeadlySurface 尖刺](https://github.com/yaowen2014/BraidReplica/issues/134)
2. 基础预制体：`Assets/Common/Prefabs/Environment/DeadlySurface.prefab`
3. 尖刺图集：`Assets/Images/Environment/DeadlySurface/SpikesSprite.png`

## 本次执行目标

新增 `VariableWidthDeadlySurface.prefab`，在不改动既有 `DeadlySurface.prefab` 行为的前提下，支持以世界单位配置尖刺宽度，并静态生成：

1. 左侧端头 `SpikesSprite_Left`
2. 右侧端头 `SpikesSprite_Right`
3. 多个中间块 `SpikesSprite_Big`
4. 中间块间受控重叠与确定性的随机水平翻转
5. 与视觉宽度一致的实体碰撞与伤害触发区域

## 当前实现现状

现有 `DeadlySurface.prefab` 由以下结构组成：

1. 根节点：`Rigidbody2D`、实体 `BoxCollider2D`、`DeadlySurface`、`AudioSource`
2. 子节点 `KillZone`：触发型 `BoxCollider2D`，负责击杀玩家和敌人
3. 子节点 `Visual`：单个 `SpriteRenderer`

`DeadlySurface` 已处理玩家/敌人伤害、音效和时间回溯期间的伤害抑制；本次不修改这些逻辑。

图集已存在所需切片，PPU 为 `80`：

| 切片 | 近似世界宽度 |
| --- | ---: |
| `SpikesSprite_Big` | `2.625` |
| `SpikesSprite_Left` | `0.525` |
| `SpikesSprite_Right` | `0.525` |

## 实现范围

### 本次包含

1. 新增可变宽尖刺视觉与碰撞同步组件
2. 新增 `VariableWidthDeadlySurface.prefab` 预制体变体
3. 在 Inspector 中配置宽度、重叠、随机种子和翻转开关
4. 在编辑器中重建最终尖刺子节点
5. 保持运行时结果稳定，不在进入 Play Mode 后重新随机

### 本次不包含

1. 不修改原始 `DeadlySurface.prefab`
2. 不重写 `DeadlySurface` 的伤害、音效或时间回溯逻辑
3. 不在运行时动态动画化地改变宽度
4. 不随机翻转左右端头
5. 不新增尖刺美术资源或修改现有图集切片

## 详细执行步骤

### 1. 新增可变宽组件

新增 `VariableWidthDeadlySurface`，挂载在新预制体根节点。组件负责引用：

1. 根节点实体 `BoxCollider2D`
2. `KillZone` 的触发 `BoxCollider2D`
3. 视觉根节点 `VisualRoot`
4. `SpikesSprite_Left`、`SpikesSprite_Big`、`SpikesSprite_Right`

Inspector 配置项：

1. `width`：目标总宽度，单位为世界单位
2. `middleOverlap`：相邻 `Big` 块的重叠量，限制在 `0.2 ~ 1`
3. `randomSeed`：中间块翻转结果的固定种子
4. `randomFlipMiddle`：是否随机水平翻转中间块

宽度将按根节点的实际 X 缩放换算，保证字段语义始终是世界单位。

### 2. 生成左右端头与中间块

目标：以不拉伸原始尖刺图案的方式填满可用范围。

执行内容：

1. 左端放置 `SpikesSprite_Left`，右端放置 `SpikesSprite_Right`
2. 在两端之间生成若干个 `SpikesSprite_Big`
3. 由目标宽度、`Big` 块宽度与重叠量计算中间块数量与间距
4. 相邻中间块保持 `0.2 ~ 1` 世界单位重叠，防止出现缝隙
5. 端头与中间块的衔接允许在端头覆盖区内轻微搭接，避免露出边缘
6. 左右端头的朝向固定，中间块才允许翻转

为避免在尺寸过小时拉伸图案，最小支持宽度自动限制为“左端 + 一个中间块 + 右端”，约 `3.68` 世界单位；超出该值的宽度通过增加中间块扩展。

### 3. 实现确定性随机翻转

目标：降低重复图案感，同时避免每次编辑器刷新或进入 Play Mode 都改变结果。

执行内容：

1. 使用 `randomSeed + 中间块索引` 得到每块的固定随机结果
2. 仅对 `SpikesSprite_Big` 设置 `SpriteRenderer.flipX`
3. 参数和宽度不变时，多次重建得到相同的翻转序列
4. 修改种子时才生成新的翻转组合

### 4. 在编辑器中静态重建视觉

目标：在 Inspector 改参数后立即得到可见结果，运行时不重复生成。

执行内容：

1. 使用 `OnValidate` 与显式重建入口更新 `VisualRoot` 子节点
2. 重建前只清理该组件管理的生成节点
3. 新建的尖刺节点统一继承默认排序层、排序顺序、材质和颜色
4. 运行时只使用已生成的节点，不重新洗牌、不修改序列化资产

### 5. 同步碰撞与伤害区域

目标：视觉宽度、实体碰撞和伤害触发范围一致。

执行内容：

1. 保留根节点实体 `BoxCollider2D` 的高度和 Y 偏移，仅同步其 X 尺寸
2. 保留 `KillZone` 的触发属性、高度和 Y 偏移，仅同步其 X 尺寸
3. 两个碰撞体的世界宽度均与 `width` 一致
4. 不修改 `DeadlySurface.OnTriggerEnter2D` 及其时间回溯判断

### 6. 创建并配置预制体变体

目标：让关卡可直接使用新的可变宽版本，且旧预制体不受影响。

执行内容：

1. 从 `DeadlySurface.prefab` 创建 `VariableWidthDeadlySurface.prefab` 变体
2. 保留根节点的刚体、音效、`DeadlySurface` 和 `KillZone`
3. 将旧 `Visual` 改为或替换为视觉容器 `VisualRoot`
4. 挂载新组件并绑定三个尖刺切片与两个碰撞体
5. 写入默认宽度、默认重叠量和固定随机种子

## 验证与回归检查

1. 最小宽度约 `3.68`：生成 `Left + Big + Right`，无拉伸、无缝隙
2. 常用宽度：生成多个 `Big` 块，所有相邻块的重叠量处于 `0.2 ~ 1`
3. 较大宽度：视觉连续，左右端头仍位于总宽度边界
4. 同一宽度与 seed 多次重建：中间翻转结果保持一致
5. 改变 seed：仅中间块翻转组合发生变化
6. 左右端头不被翻转
7. 根碰撞体和 `KillZone` 的世界宽度均等于 Inspector 配置宽度
8. 玩家与敌人触碰 `KillZone` 仍触发原有死亡与音效逻辑
9. 时间回溯期间仍遵守 `TimeRewindManager.ShouldAdvanceWorldSimulation` 的既有伤害抑制
10. 进入 Play Mode 后，已生成的视觉结构和翻转结果不改变

## 预计改动文件

1. `Assets/Common/Scripts/Environment/VariableWidthDeadlySurface.cs`
2. `Assets/Common/Scripts/Environment/VariableWidthDeadlySurface.cs.meta`
3. `Assets/Common/Prefabs/Environment/VariableWidthDeadlySurface.prefab`
4. `Assets/Common/Prefabs/Environment/VariableWidthDeadlySurface.prefab.meta`
5. 如有需要，补充一个编辑器重建辅助脚本到 `Assets/Common/Scripts/Environment/Editor/`

## 风险与注意事项

1. 现有 `DeadlySurface` 的 `Visual` 字段是单个 `SpriteRenderer`，变体改为多节点视觉后必须避免显示旧图和新图叠加
2. 重建逻辑必须只影响 `VisualRoot` 管理的子节点，不能清理 `KillZone` 或音效节点
3. 不应在运行时调用会写入预制体或场景序列化数据的重建逻辑
4. 宽度计算必须考虑父级/根节点缩放，确保 Inspector 字段始终表达世界单位
5. 端头和中间块均不应出现拉伸；不足最小宽度时采用明确的最小值约束

## 完成标准

1. `VariableWidthDeadlySurface.prefab` 可在 Inspector 中按世界单位设置宽度
2. 视觉始终由固定左右端头和连续中间尖刺块构成
3. 中间尖刺块可稳定随机水平翻转，且不影响端头
4. 相邻中间块无空隙，并维持受控重叠
5. 碰撞与伤害范围匹配设定宽度
6. 原始 `DeadlySurface.prefab`、伤害逻辑和时间回溯行为不回归
