# Issue #93：垂直移动平台执行计划

## 目标

实现具有垂直视觉结构的实心移动平台：

- 沿 Y 轴在 Up/Down 方向移动。
- 复用现有 `SolidMovingPlatform` 的移动、实体碰撞、玩家/敌人承载、障碍停靠和回溯能力。
- 支持 `Short` 与 `Normal` 两种高度档位。
- 支持按世界单位配置平台中段宽度。
- 使用 `SpriteRenderer + 材质` 实现中部灰色金属带的像素风做旧效果。

GitHub Issue：[Issue #93](https://github.com/yaowen2014/BraidReplica/issues/93)

## 现状

`Assets/Common/Scripts/Environment/SolidMovingPlatform.cs` 已具备以下能力：

- `MovementAxis.Vertical`
- `VerticalDirection.Up` / `VerticalDirection.Down`
- 垂直方向的移动、反向与障碍停靠
- `IMovingSupportSurface2D` 承载接口
- `SolidObstacleMarker` 实体障碍语义
- `IRewindable` 回溯快照

因此本事项不重写移动状态机。当前缺口是：垂直模式没有独立视觉生成逻辑，实例会退回显示旧 `Visual`；碰撞体也未依据垂直视觉尺寸重建。

## 资源映射

图集：

`Assets/Images/Environment/SolidMovingPlatform/SolidMovingPlatformSprite.png`

垂直边框精灵：

| 区域 | 左侧 | 右侧 |
| --- | --- | --- |
| 上段 | `SolidMovingPlatform_VerticalTop_Left` | `SolidMovingPlatform_VerticalTop_Right` |
| 中段 | `SolidMovingPlatform_VerticalMiddle_Left` | `SolidMovingPlatform_VerticalMiddle_Right` |
| 下段 | `SolidMovingPlatform_VerticalBottom_Left` | `SolidMovingPlatform_VerticalBottom_Right` |

中部灰色金属带的材质方案遵循：

`Docs/ImplementationPlans/SolidMovingPlatform_Vertical_AgedMetalMaterial_ImplementationPlan.md`

## 实施步骤

### 1. 扩展垂直视觉配置

修改：

`Assets/Common/Scripts/Environment/SolidMovingPlatform.cs`

新增：

1. `VerticalHeightPreset` 枚举：
   - `Short`
   - `Normal`
2. `verticalMiddleWidth`，单位为世界单位。
3. `verticalVisualRoot`。
4. 六张垂直边框精灵的序列化引用。
5. 中部金属带使用的 Mask Sprite、材质与可选的稳定噪声偏移配置。

在编辑器中补充基于图集命名的自动精灵引用分配。已有水平精灵配置与默认行为不改动。

### 2. 构建垂直视觉层级

为 `SolidMovingPlatform` 添加与水平逻辑对称的垂直视觉方法：

1. `EnsureVerticalVisualRoot`
2. `HasVerticalSpritesConfigured`
3. `RebuildVerticalVisuals`
4. `ClearVerticalVisuals`
5. `UpdateVerticalColliderFromVisualBounds`

生成规则：

| 档位 | 左右边框 |
| --- | --- |
| `Short` | `Top + Bottom`，不生成 Middle。 |
| `Normal` | `Top + Middle + Bottom`。 |

左右边框根据 `verticalMiddleWidth` 定位；中部灰色带填充两者之间的整体矩形区域，并从顶延伸到底。

`RebuildVisuals` 根据 `movementAxis` 只构建、启用当前轴对应的视觉根节点。切换为垂直模式时，关闭旧 `Visual` 与 `HorizontalVisualRoot`；切回水平模式时恢复既有水平视觉。

### 3. 制作中部做旧金属带

按做旧金属带方案创建以下资源：

1. 可拉伸的中部 Mask Sprite。
2. Point Filter、Repeat Wrap Mode 的小尺寸无缝旧化噪声贴图。
3. 适用于 SpriteRenderer 的 Sprite Unlit Shader Graph。
4. 对应材质资产。

Shader Graph 需要包含：

- 灰绿色基础金属色。
- 低频褪色与污渍层。
- 细颗粒层。
- 基于 `UV.x` 的左右暗边。
- 离散色阶或等效量化，保持像素风格。

金属带 SpriteRenderer 使用 `Draw Mode = Tiled`。其宽度由 `verticalMiddleWidth` 控制，高度由 Short/Normal 的最终视觉边界控制；噪声按尺寸重复，不得被整体拉伸。

多个平台共用材质，通过 `MaterialPropertyBlock` 注入稳定的 `NoiseOffset`，避免修改共享材质和平台间外观串扰。

### 4. 更新碰撞与 Inspector

垂直模式下，从 `VerticalVisualRoot` 的最终渲染边界计算根节点 `BoxCollider2D`：

- `size.x` 与 `size.y` 匹配整体视觉范围。
- `offset` 对齐整体视觉中心。
- 碰撞体保持非 Trigger，仍使用根节点 Kinematic Rigidbody2D 与 `SolidObstacleMarker`。

修改：

`Assets/Common/Scripts/Environment/Editor/SolidMovingPlatformEditor.cs`

垂直模式 Inspector 显示：

- `Default Direction`（Up/Down）
- `Height Preset`
- `Middle Width`
- 垂直精灵/材质引用（如需调试或覆盖）
- `Rebuild Visuals` 按钮

水平模式继续显示当前水平参数，不改变其 Inspector 体验。

### 5. 预制体与 KC018 验证场景

新增垂直预制体变体，例如：

`Assets/Common/Prefabs/Environment/SolidMovingPlatform_Vertical.prefab`

默认配置：

- `movementAxis = Vertical`
- `defaultVerticalDirection = Up`
- `heightPreset = Normal`
- 已关联垂直边框精灵和金属材质

保留 `SolidMovingPlatform.prefab` 的水平默认配置，避免已有场景回归。

修改：

`Assets/KnowledgeChecks/Checks/KC018_SolidMovingPlatformLever/Editor/KC018SolidMovingPlatformLeverBuilder.cs`

更新 KC018 场景以创建：

1. 一个 Short 垂直平台。
2. 一个 Normal 垂直平台。
3. 至少两档不同的 `verticalMiddleWidth`。
4. 对应的上、下端停靠障碍与拉杆控制。

### 6. 验证

结构验证：

- Short 不生成 `VerticalMiddle_Left/Right`。
- Normal 生成 Top、Middle、Bottom 三段边框。
- 中部金属带的宽度、高度与左右边框连续对齐。
- 视觉边界与根 BoxCollider2D 的 `size` / `offset` 一致。

运行验证：

- 默认 Up 与 Down 反向移动正确。
- 平台在上下端障碍前精确停靠。
- 玩家和敌人可被垂直平台承载。
- 平台对玩家、敌人和炮弹保持实体障碍语义。
- 时间回溯能正确恢复平台位置、速度、方向和停止状态。
- 既有水平平台视觉、移动、承载和回溯无回归。

视觉验证：

- 短、中、长三种中段宽度下，金属带不发生明显纹理拉伸或模糊。
- 做旧噪声无明显拼接缝，左右暗边与外框层级正确。
- 不同平台可有轻微纹理差异，且移动、暂停和回溯时纹理相对平台固定。

