# SolidMovingPlatform_Vertical 自定义高度执行计划

## 目标

将 `SolidMovingPlatform_Vertical.prefab` 从仅支持 `Short` / `Normal` 两档高度，调整为支持连续配置的自定义高度。

垂直平台的中段视觉铺排、左右边框分段数量和分段重叠算法，应与 `SolidMovingPlatform.prefab` 的水平中段宽度铺排保持一致。

本次改造不改变平台的移动、拉杆、实体碰撞、承载、障碍停靠和时间回溯行为。

## 现状与问题

`SolidMovingPlatform` 的水平视觉使用 `horizontalMiddleWidth` 作为目标中段宽度：

1. 根据目标宽度和中段精灵尺寸计算左右行共用的中段数量。
2. 对数量向上取整。
3. 通过均匀重叠计算每段间距，使中段精确覆盖目标宽度。
4. 根据最终视觉边界更新 `BoxCollider2D`。

垂直视觉当前使用 `VerticalHeightPreset`：

1. `Short`：只生成 Top + Bottom。
2. `Normal`：只生成 Top + Middle + Bottom。
3. Top、Middle、Bottom 使用固定坐标排布。

因此，垂直平台高度无法按任意世界单位配置，也无法随着目标高度自动增加 Middle 分段。

## 实施范围

### 1. 自定义垂直中段高度

修改 `Assets/Common/Scripts/Environment/SolidMovingPlatform.cs`：

1. 移除运行时布局对 `VerticalHeightPreset` 的依赖。
2. 新增序列化字段 `verticalMiddleHeight`，表示顶部与底部端帽之间的可重复中段目标高度。
3. 保留 `verticalMiddleWidth`，继续表示平台中部金属带的横向宽度；不将其复用为高度。
4. `verticalMiddleHeight = 0` 表示最小高度：仅显示 Top + Bottom，不创建 Middle 分段，兼容原 `Short` 形态。
5. 默认值设为单个 Middle 精灵的正常高度，兼容原 `Normal` 形态。

### 2. 使用与水平平台对称的垂直铺排

为垂直两侧边框实现与水平 Middle 铺排等价的算法：

1. 从左右 Middle 精灵中取较小的有效高度作为分段数量计算基准。
2. 使用 `CeilToInt(targetMiddleHeight / smallestMiddleHeight)` 得到左右共享的 Middle 数量。
3. 计算相邻 Middle 的均匀重叠量和步长，使第一段到最后一段精确覆盖目标高度。
4. 左右两侧始终使用相同数量的 Middle，保持边框对称。
5. 将 Top / Bottom 端帽锚定到最终中段的上、下边界；不再依赖 Short / Normal 的固定坐标。
6. 中部金属带使用最终中段高度进行 Tiled 填充，并继续使用既有材质和外观种子。

### 3. Collider 与视觉边界

保留并验证现有 `UpdateVerticalColliderFromVisualBounds`：

1. 每次重建垂直视觉后，从 `VerticalVisualRoot` 的 SpriteRenderer 边界计算 `BoxCollider2D.size`。
2. 同步更新 `BoxCollider2D.offset`，确保视觉和实体碰撞范围一致。
3. 不修改 Rigidbody2D、`SolidObstacleMarker`、`IMovingSupportSurface2D` 与回溯快照逻辑。

### 4. Inspector、预制体与 KC018

修改 `Assets/Common/Scripts/Environment/Editor/SolidMovingPlatformEditor.cs`：

1. 垂直模式 Inspector 移除 `Height Preset`。
2. 显示 `Middle Height`、`Middle Width` 和 `Appearance Seed`。
3. 保持 `Rebuild Visuals` 按钮及精灵、材质引用编辑能力。

更新 `Assets/Common/Prefabs/Environment/SolidMovingPlatform_Vertical.prefab`：

1. 写入默认的单段 `verticalMiddleHeight`。
2. 删除遗留的 `verticalHeightPreset` 序列化数据。
3. 重建并保存垂直视觉层级。

更新 `Assets/KnowledgeChecks/Checks/KC018_SolidMovingPlatformLever/Editor/KC018SolidMovingPlatformLeverBuilder.cs` 及其验证场景：

1. 将 `ConfigureVerticalVisual` 改为设置 `verticalMiddleHeight`。
2. 创建最小高度、单段高度和多段高度的垂直平台。
3. 保留不同 `verticalMiddleWidth` 的覆盖，验证高度与横向宽度彼此独立。

### 5. 既有场景迁移

迁移项目中对垂直平台的 `verticalHeightPreset` 覆盖：

1. 旧 `Short` 映射为 `verticalMiddleHeight = 0`。
2. 旧 `Normal` 映射为单段 Middle 高度；未覆盖高度预设的实例继承预制体默认值。
3. 保留所有 `verticalMiddleWidth` 覆盖值，避免改变已摆放平台的横向尺寸。
4. 覆盖范围包括 KC018 和 World3 使用垂直平台的正式／Raw／Puzzle 场景。
5. 不修改 `Assets/_Recovery` 下的恢复文件。

## 验证

### 结构与视觉

1. `verticalMiddleHeight = 0` 时只生成 Top + Bottom。
2. 单段高度时生成一段左右 Middle。
3. 多段与非整数高度时，左右使用相同的 Middle 数量，且以均匀重叠连续铺满目标高度。
4. 金属带覆盖完整中段，不出现拉伸模糊、明显空隙或端帽断裂。
5. 垂直平台的视觉边界与 `BoxCollider2D.size` / `offset` 一致。

### 行为回归

1. 垂直平台能按 Up / Down 默认方向移动并被拉杆反向。
2. 上下方向遇到 `SolidObstacleMarker` 时精确停靠。
3. 玩家和敌人可被平台承载，平台保持实体障碍语义。
4. 时间回溯能恢复位置、方向、速度和停止状态。
5. 水平 `SolidMovingPlatform` 的视觉、碰撞、移动和回溯行为无回归。

## 影响文件

1. `Assets/Common/Scripts/Environment/SolidMovingPlatform.cs`
2. `Assets/Common/Scripts/Environment/Editor/SolidMovingPlatformEditor.cs`
3. `Assets/Common/Prefabs/Environment/SolidMovingPlatform_Vertical.prefab`
4. `Assets/Common/Prefabs/Environment/SolidMovingPlatform.prefab`（移除遗留序列化字段）
5. `Assets/KnowledgeChecks/Checks/KC018_SolidMovingPlatformLever/Editor/KC018SolidMovingPlatformLeverBuilder.cs`
6. `Assets/KnowledgeChecks/Checks/KC018_SolidMovingPlatformLever/Scenes/KC018_SolidMovingPlatformLever.unity`
7. 使用 `SolidMovingPlatform_Vertical.prefab` 且有高度预设覆盖的 World3 场景。
