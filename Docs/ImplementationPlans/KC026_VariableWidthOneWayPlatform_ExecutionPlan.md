# KC026 Variable Width One Way Platform Execution Plan

## 目标

基于 GitHub issue `#22` 和 [KC026_VariableWidthOneWayPlatform.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/KC026_VariableWidthOneWayPlatform.md)，为项目新增一个可复用的 `VariableWidthOneWayPlatform.prefab`，使单向平台宽度按整数段数生成，并通过 `Left / Middle / Right` 分段拼接实现视觉与碰撞同步。

本次实现目标不是“把旧 `OneWayPlatform.prefab` 拉宽得更方便”，而是补齐以下四层能力：

1. 一套稳定的单向平台分段资源
2. 一个可在编辑器内重建的可变宽度平台生成组件
3. 一个平行于旧平台的新 prefab 入口
4. 一套同时覆盖视觉、碰撞和兼容性的验证方案

## 当前代码现状

### 1. 旧 `OneWayPlatform.prefab` 结构非常简单

当前 `Assets/Common/Prefabs/Environment/OneWayPlatform.prefab` 由以下结构组成：

1. 根节点 `Transform`
2. 根节点上的单个 `SpriteRenderer`
3. 根节点上的 `Rigidbody2D`
4. 根节点上的 `PlatformEffector2D`
5. 根节点上的 `EdgeCollider2D`

现有宽度主要依赖根节点 `transform.localScale.x` 控制，`EdgeCollider2D` 只是一条固定的 `(-0.5, 0.5) -> (0.5, 0.5)` 顶边，最终尺寸通过整体缩放放大。

### 2. 当前平台图片还没有分段资源

当前仓库中只有：

1. `Assets/Images/OneWayPlatform.png`
2. `Assets/Images/OneWayPlatform.png.meta`

并且该图片当前仍按单个 sprite `OneWayPlatform_0` 导入，还没有现成的 `Left / Middle / Right` 切片资源。这意味着本次不能直接开写生成脚本，第一步必须先解决稳定的切图资源来源。

### 3. 项目里已有可参考的编辑器生成模式

当前项目已经具备一个结构非常接近的参考实现：

1. `Assets/Common/Scripts/Environment/VariableHeightLadder.cs`
2. `Assets/Common/Prefabs/Environment/VariableHeightLadder.prefab`

这个实现已经提供了以下可复用模式：

1. `[ExecuteAlways]`
2. `OnValidate()` 触发编辑器重建
3. `VisualRoot` 子节点承载动态视觉
4. `ContextMenu` 手动重建入口
5. Inspector 参数驱动结构生成

本次平台方案应尽量复用这套思路，而不是另起一套完全不同的编辑器工作流。

### 4. 多个 builder 仍直接依赖旧平台路径

当前以下编辑器脚本都直接引用：

`Assets/Common/Prefabs/Environment/OneWayPlatform.prefab`

至少包括：

1. `KC014HazardousSurfaceBuilder`
2. `KC016CloudPlatformCannonBuilder`
3. `KC017LevelDoorSpawnPointsBuilder`
4. `KC018SolidMovingPlatformLeverBuilder`
5. `KC019CollectibleSystemBuilder`
6. `KC021EnemyClearUnlockDoorBuilder`

这也是为什么本次明确采用“新建平行 prefab”方案，而不是升级旧 prefab。

## 实现范围

### 本次包含

1. 为单向平台准备稳定的 `Left / Middle / Right` 分段资源
2. 新增 `VariableWidthOneWayPlatform` 组件
3. 新增 `Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`
4. 实现编辑器下按宽度自动重建视觉和 `EdgeCollider2D`
5. 验证 `PlatformEffector2D` 的单向通行语义未被破坏
6. 新增一套面向 KC026 的验证场景或验证 builder
7. 验证旧 `OneWayPlatform.prefab` 和现有 builder 未受影响

### 本次不包含

1. 不修改 `Assets/Common/Prefabs/Environment/OneWayPlatform.prefab`
2. 不自动迁移旧场景或旧 builder 到新 prefab
3. 不把平台宽度配置接入运行时动态玩法生成
4. 不重做玩家与单向平台的交互规则
5. 不顺带处理 `CloudPlatform`、`SolidMovingPlatform` 等其他平台类型

## 命名与目录规划

### 1. 新增脚本

建议新增：

1. `Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs`

### 2. 新增 prefab

建议新增：

1. `Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`

### 3. 新增图片资源

优先建议新增稳定切片资源，而不是直接在代码里运行时裁图：

1. `Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_left.png`
2. `Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_middle.png`
3. `Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_right.png`

说明：

1. 这更接近当前 `VariableHeightLadder` 的资源组织方式
2. 可以避免脚本依赖脆弱的 `.meta` 切片名字或手工 rect
3. 后续如果平台主题替换，也更容易复用

### 4. 新增验证目录

建议新增：

1. `Assets/KnowledgeChecks/Checks/KC026_VariableWidthOneWayPlatform/Scenes/KC026_VariableWidthOneWayPlatform.unity`
2. `Assets/KnowledgeChecks/Checks/KC026_VariableWidthOneWayPlatform/Editor/KC026VariableWidthOneWayPlatformBuilder.cs`

## 设计选择

### 1. 明确采用“平行 prefab”策略

本次不修改旧 `OneWayPlatform.prefab`，直接新建 `VariableWidthOneWayPlatform.prefab`。

原因：

1. issue `#22` 和 PRD 已明确确认这个决策
2. 仓库中已有多个 builder 和场景依赖旧路径
3. 若直接改旧 prefab，很容易把“功能新增”变成“兼容性排雷”

### 2. 先准备稳定切图资源，不做运行时纹理裁切

本次建议先从 `Assets/Images/OneWayPlatform.png` 导出三张独立切片资源，再由脚本直接引用 sprite。

原因：

1. 当前仓库中并不存在现成三段 sprite
2. 直接编辑 `.meta` 做多 sprite 切片虽可行，但维护成本高且容易因为切片名称变化导致引用断裂
3. 运行时裁图会引入额外复杂度，不符合本次“编辑器生成 prefab”的主路径

### 3. 宽度语义以整数段数为唯一真源

本次宽度定义为 `width` 整数字段，且：

1. 最小值固定为 `2`
2. `width == 2` 生成 `Left + Right`
3. `width > 2` 生成 `Left + N个Middle + Right`

`transform.localScale.x` 不再承担“平台宽度配置入口”的职责。

### 4. 视觉与碰撞都由生成结果驱动

本次不允许“视觉拼接一套，碰撞手工再调一套”的方案。

建议生成脚本在一次 `Rebuild()` 中同时完成：

1. 清空旧 `VisualRoot`
2. 生成 `Left / Middle / Right`
3. 计算最终视觉总宽度
4. 更新 `EdgeCollider2D` 顶边端点

### 5. `EdgeCollider2D` 对齐不要只信 sprite bounds

平台顶边可站立面未必与整张 sprite 的 bounds 顶部完全一致，尤其当前平台图很可能包含透明边距或底部装饰。

因此建议脚本额外暴露少量校准参数，例如：

1. `surfaceY`
2. `leftSurfaceInset`
3. `rightSurfaceInset`

这样碰撞顶边可以根据“可站立面”计算，而不是机械使用整张图的外包围盒。

### 6. 继续复用单条 `EdgeCollider2D + PlatformEffector2D`

本次不建议为每个视觉段分别挂 collider。

原因：

1. 旧平台就是单条 `EdgeCollider2D`，语义简单
2. 单向平台真正需要的是一条连续的顶部承接边
3. 多 collider 容易引入段与段之间的接缝判定问题

## 预计改动文件

### 预计新增

1. `Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs`
2. `Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`
3. `Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_left.png`
4. `Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_middle.png`
5. `Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_right.png`
6. `Assets/KnowledgeChecks/Checks/KC026_VariableWidthOneWayPlatform/Scenes/KC026_VariableWidthOneWayPlatform.unity`
7. `Assets/KnowledgeChecks/Checks/KC026_VariableWidthOneWayPlatform/Editor/KC026VariableWidthOneWayPlatformBuilder.cs`

### 预计不改动

1. `Assets/Common/Prefabs/Environment/OneWayPlatform.prefab`
2. `KC014/KC016/KC017/KC018/KC019/KC021` 现有 builder 中对旧平台路径的引用
3. `PlayerController` 与当前单向平台穿越逻辑

## 详细执行步骤

### 1. 先收敛平台资源切分方案

目标：解决“当前只有单张平台图，没有三段 sprite”这个前置阻塞。

执行内容：

1. 打开 `Assets/Images/OneWayPlatform.png`，确认 `Left / Middle / Right` 的实际切分边界
2. 确认 `Middle` 段是否能稳定重复，尤其检查底部吊坠或装饰是否会在拼接后重叠
3. 将单图导出为三张独立 PNG，放入 `Assets/Images/Environment/OneWayPlatforms/Sliced/`
4. 统一导入配置：
   1. 像素风则使用 `Filter Mode = Point`
   2. 关闭 Mipmap
   3. 保持透明背景
   4. 使用稳定的 `Pixels Per Unit`
5. 记录三段各自的世界尺寸与顶部可站立面的相对位置

产出：

1. 一套稳定可引用的三段 sprite
2. 一组可供碰撞对齐使用的尺寸基线

### 2. 实现可变宽度平台生成组件

目标：让平台宽度通过 Inspector 参数驱动，并在编辑器内自动生成。

建议实现方式：

1. 新建 `VariableWidthOneWayPlatform.cs`
2. 采用与 `VariableHeightLadder.cs` 类似的模式：
   1. `[ExecuteAlways]`
   2. `[DisallowMultipleComponent]`
   3. `[RequireComponent(typeof(Rigidbody2D), typeof(PlatformEffector2D), typeof(EdgeCollider2D))]`
3. 核心序列化字段建议包括：
   1. `width`
   2. `visualRoot`
   3. `leftSprite`
   4. `middleSprite`
   5. `rightSprite`
   6. `sortingLayerName`
   7. `sortingOrder`
   8. `surfaceY`
   9. `leftSurfaceInset`
   10. `rightSurfaceInset`
4. `width < 2` 时自动钳制到 `2`
5. 提供 `ContextMenu`，例如 `Rebuild Platform`
6. 在 `Reset()` / `OnValidate()` / `OnEnable()` 下触发编辑器重建

重点：

1. 这一步只负责新 prefab 的生成能力，不改旧平台
2. 生成逻辑必须能在 scene instance 上稳定工作

### 3. 搭建 `VisualRoot` 结构并统一重建流程

目标：让视觉结构始终由脚本重建，避免手工维护 child hierarchy。

执行内容：

1. 在 prefab 根节点下使用 `VisualRoot` 承载动态视觉
2. 每次 `Rebuild()` 时先清空旧子节点
3. 依次生成：
   1. `Left`
   2. `Middle_1 ... Middle_N`
   3. `Right`
4. 每段使用单独 `SpriteRenderer`
5. 根据各段 sprite 宽度累计 `localPosition.x`
6. 保证 `Left` 与 `Right` 不被拉伸
7. `Middle` 默认也使用整段重复，而不是继续横向 scale 拉宽

注意：

1. 若 `Middle` 的装饰节奏与期望宽度不匹配，需要在资源阶段先修，而不是在代码里做复杂变形补偿

### 4. 用生成结果驱动 `EdgeCollider2D`

目标：确保平台可站立顶边与最终视觉宽度一致。

执行内容：

1. 根据最终生成的视觉宽度计算顶边左右端点
2. 使用 `surfaceY` 作为 collider 顶边高度基线
3. 使用 `leftSurfaceInset` / `rightSurfaceInset` 微调视觉边缘与承接边缘的关系
4. 更新 `EdgeCollider2D.points`
5. 确认 `EdgeCollider2D.usedByEffector = true`
6. 保持 `PlatformEffector2D` 的 one-way 相关配置与旧平台一致

说明：

1. 这里的重点不是“碰撞正好包住整张图”，而是“玩家站立面与视觉上表面一致”
2. 若平台图本身存在较大透明留白，这一步比直接使用 sprite bounds 更可靠

### 5. 新建平行 prefab，并把默认值落稳

目标：交付一个可以直接拖到场景里使用的新平台 prefab。

执行内容：

1. 新建 `Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`
2. 根节点保留：
   1. `Rigidbody2D`
   2. `PlatformEffector2D`
   3. `EdgeCollider2D`
   4. `VariableWidthOneWayPlatform`
3. 挂上 `VisualRoot`
4. 默认宽度设为 `2`
5. 默认引用三段 sprite 资源
6. 默认排序层、材质、基础视觉风格与旧平台保持一致或兼容
7. 根节点 `transform.localScale` 默认回到 `1,1,1`，避免继续把缩放当宽度入口

### 6. 补一套 KC026 专用验证场景

目标：把视觉、碰撞、旧 prefab 兼容性验证放到同一处，降低回归成本。

建议场景内容：

1. 一段地面与玩家出生点
2. 三个平台实例，宽度分别为：
   1. `2`
   2. `3`
   3. `5`
3. 一个平台使用旧 `OneWayPlatform.prefab` 作为对照组
4. 预留一段从下方跳起穿过平台的空间
5. 预留一段从高处落到平台上的测试路径

建议实现方式：

1. 按项目现有习惯，新增 `KC026VariableWidthOneWayPlatformBuilder.cs`
2. builder 负责创建验证场景、摆放玩家和平台、保存 scene

### 7. 做兼容性回归检查

目标：确认“新增新 prefab”没有意外污染旧平台主线。

执行内容：

1. 确认 `Assets/Common/Prefabs/Environment/OneWayPlatform.prefab` 没有被修改
2. 抽查至少一个依赖旧路径的 builder，例如：
   1. `KC021EnemyClearUnlockDoorBuilder`
   2. `KC017LevelDoorSpawnPointsBuilder`
3. 确认这些 builder 仍继续实例化旧 prefab
4. 若需要运行验证场景，确认旧平台行为没有因为本次新增脚本或资源而回归

## 验证方案

至少覆盖以下测试：

1. 宽度 `2`：确认只生成 `Left + Right`
2. 宽度 `3`：确认生成 `Left + Middle + Right`
3. 宽度 `5`：确认 `Middle` 重复后仍无明显接缝、错位或装饰冲突
4. 玩家从下方向上穿过不同宽度的新平台，确认 `PlatformEffector2D` 行为正常
5. 玩家从上方落到不同宽度的新平台，确认会被稳定承接
6. 玩家在平台上左右移动并走到边缘，确认碰撞顶边长度与视觉一致
7. 对照检查旧 `OneWayPlatform.prefab`，确认其路径、摆放方式和行为未受影响

## 风险与注意事项

1. 当前 `OneWayPlatform.png` 只有单 sprite 导入，若切图边界判断错误，后续所有宽度都会出现系统性接缝问题
2. `Middle` 段若包含不适合重复的底部吊坠或装饰，可能需要先做资源修正，代码无法彻底补救
3. 若碰撞位置完全依赖 sprite 外包围盒，容易与真实可站立顶边错位，因此需要保留手动校准参数
4. 若场景搭建者继续通过 `transform.localScale.x` 改宽度，会重新引入视觉与碰撞漂移，需要在 prefab 默认值和使用说明上明确收口
5. 若完全照搬 `VariableHeightLadder` 的 persistent asset 限制，prefab asset 本体在某些编辑路径下可能不会即时重建；实现时需要明确“至少 scene instance 可即时刷新”，再视成本决定是否补 prefab stage 体验

## 边界说明

1. 本次不要求替换所有旧平台引用
2. 本次不要求为旧平台提供自动迁移工具
3. 本次不要求支持运行时动态改宽度的玩法逻辑
4. 本次不要求改写玩家穿过单向平台的底层机制
5. 本次不要求把 `VariableWidthOneWayPlatform` 扩展成通用多主题平台系统
