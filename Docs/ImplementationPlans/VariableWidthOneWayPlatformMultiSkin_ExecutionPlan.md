# VariableWidthOneWayPlatform 多皮肤随机拼接静态生成执行计划

## 对应需求

1. Github Issue: `#50`
2. PRD: [单向平台多皮肤随机拼接静态生成.md](/mnt/f/unityprojects/unity2ddemo/Docs/PRD/单向平台多皮肤随机拼接静态生成.md)

## 本次执行目标

在不改动旧 `OneWayPlatform.prefab` 的前提下，升级现有 `VariableWidthOneWayPlatform.prefab`，使其支持：

1. 基于 `OnewayPlatformSprite.png` 的多套平台皮肤
2. 按“三行一套皮肤”的规则组织 `Left / Middle / Right` 资源
3. 在编辑器中按宽度静态生成平台视觉
4. 对 `Middle` 段进行逐段随机选图
5. 运行时不再动态重建、不再重新随机
6. 保持现有单向碰撞行为不回归

## 当前实现现状

当前 [`Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs`](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs) 已经具备这些基础能力：

1. 使用 `VisualRoot` 承载拼接出的平台子图
2. 通过 `width` 生成 `Left + Middle x N + Right`
3. 能同步更新 `EdgeCollider2D`
4. 带有编辑器重建入口

但当前仍存在以下限制：

1. 资源模型仍是单套 `leftSprite / middleSprite / rightSprite`
2. 默认依赖 `Sliced/one_way_platform_left|middle|right.png`
3. `Awake` 和编辑器阶段仍带有自动重建语义
4. 不支持多皮肤
5. 不支持 `Middle` 段随机
6. 运行时不能保证完全静态

## 实现范围

### 本次包含

1. 升级 `VariableWidthOneWayPlatform` 的资源结构
2. 接入 `OnewayPlatformSprite.png.meta` 的多子图命名
3. 支持按皮肤选择整套 `Left / Middle / Right`
4. 支持 `Middle` 段逐段随机
5. 保留并同步 `EdgeCollider2D + PlatformEffector2D`
6. 更新 `VariableWidthOneWayPlatform.prefab` 默认配置

### 本次不包含

1. 不修改旧 `OneWayPlatform.prefab`
2. 不做运行时动态换皮
3. 不做运行时动态改宽
4. 不强制实现 `Left / Right` 随机
5. 不重做玩家和单向平台的基础交互逻辑

## 详细执行步骤

### 1. 整理平台切图命名

目标：把当前 `OnewayPlatformSprite.png.meta` 中不可读的切片名整理成可按皮肤索引的命名体系。

执行内容：

1. 读取现有 `OnewayPlatformSprite.png.meta` 的切片定义
2. 按素材图实际布局，将每三行归并为一套皮肤
3. 将子图重命名为：
   1. `one_way_platform_skin_01_left_01`
   2. `one_way_platform_skin_01_middle_01`
   3. `one_way_platform_skin_01_right_01`
4. 对所有皮肤统一按该规则命名
5. 保持切片 rect、pivot、PPU 等导入参数不被误改

产出：

1. 一套可读、可程序化收集的多子图资源命名

### 2. 重构平台资源模型

目标：将脚本从“单套三张图”升级为“多套皮肤资源集合”。

执行内容：

1. 在 `VariableWidthOneWayPlatform` 中新增皮肤数据结构
2. 每套皮肤至少包含：
   1. `Left` 候选集合
   2. `Middle` 候选集合
   3. `Right` 候选集合
3. 增加 `skinIndex`
4. 增加 `randomSeed`
5. 保留当前排序层、碰撞标定参数和 `visualRoot`

产出：

1. 脚本可以按皮肤索引选择整套资源

### 3. 改造生成逻辑为静态生成

目标：在编辑器中生成最终视觉结构，运行时不再重建。

执行内容：

1. 保留 `Rebuild Platform` 入口
2. 清理 `Awake` 中会导致运行时重建的逻辑
3. 仅在编辑器配置变更或手动触发时重建
4. 运行时直接使用已生成好的 `VisualRoot` 子节点
5. 避免进入 Play Mode 后再次洗牌或重排段图

产出：

1. 平台视觉结果在编辑器阶段确定
2. Play Mode 不再改变平台段数和贴图顺序

### 4. 实现 Middle 逐段随机

目标：让中段的重复感降低，同时保证结果可复现。

执行内容：

1. 根据 `width` 计算 `Middle` 段数量
2. 每个 `Middle` 段独立从当前皮肤的 `Middle` 候选池中选图
3. 若某套皮肤只有一张 `Middle`，则重复使用该图
4. 使用 `randomSeed` 保证同一配置下重建结果可复现
5. 如有需要，提供一个重新随机中段的入口，并刷新 seed 或重新生成组合

产出：

1. 同一皮肤下的 `Middle` 组合可变化
2. 同一 seed 下结果稳定

### 5. 保持左右端确定性

目标：按当前确认范围，优先实现 `Middle` 随机，不把范围扩散到端点随机。

执行内容：

1. `Left` 默认取当前皮肤的首张候选
2. `Right` 默认取当前皮肤的首张候选
3. 若某套皮肤未来需要扩展 `Left / Right` 随机，保留数据结构扩展空间，但本次不强制接入

产出：

1. 当前版本行为简单、稳定，且符合已确认范围

### 6. 同步碰撞与站立表面

目标：在平台视觉变化后，碰撞长度始终与最终可站立宽度一致。

执行内容：

1. 继续复用 `EdgeCollider2D + PlatformEffector2D`
2. 每次重建后重新计算总表面宽度
3. 使用现有 `surfaceY`、左右边界和倒角参数同步更新 `EdgeCollider2D`
4. 不改变单向平台从下穿过、从上承接的既有语义

产出：

1. 视觉宽度、站立面宽度、碰撞宽度保持一致

### 7. 更新 prefab 默认配置

目标：让现有 prefab 打开即可使用新方案。

执行内容：

1. 更新 [`Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab)
2. 写入默认皮肤资源集合
3. 写入默认 `skinIndex`
4. 保留现有排序层和碰撞标定参数
5. 确保 `VisualRoot` 结构与静态生成结果兼容

产出：

1. prefab 可直接在场景中选皮肤、设宽度、生成结果

### 8. 验证与回归检查

目标：确认新功能可用，同时旧交互不回归。

验证项：

1. 宽度 `2` 时，生成 `Left + Right`
2. 宽度 `5` 时，生成 `Left + 3个Middle + Right`
3. 切换不同皮肤，整套资源同步切换
4. 同一皮肤多次重建时，`Middle` 组合可变化
5. 进入 Play Mode 后，已生成的组合保持不变
6. `EdgeCollider2D` 宽度与最终视觉站立面一致
7. 玩家从下方跃起时仍可穿过平台
8. 玩家从上方落下时仍被正常承接

## 预计改动文件

1. [`Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs`](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs)
2. [`Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab)
3. [`Assets/Images/Environment/OneWayPlatforms/OnewayPlatformSprite.png.meta`](/mnt/f/unityprojects/unity2ddemo/Assets/Images/Environment/OneWayPlatforms/OnewayPlatformSprite.png.meta)
4. 如有必要，补充一个编辑器脚本到 `Assets/Common/Scripts/Environment/Editor/`

## 风险与注意事项

1. `OnewayPlatformSprite.png` 当前已切成大量匿名子图，重命名时必须避免改坏既有 rect
2. 多皮肤资源收集需要和实际图面顺序完全一致，否则会出现左右端错配
3. 运行时静态化后，脚本职责应从“运行时生成器”收敛为“编辑器生成器 + 运行时只读结果”
4. 如果 prefab 当前依赖 `OnValidate` 自动刷新，需要避免编辑器和运行时逻辑互相覆盖

## 完成标准

1. `VariableWidthOneWayPlatform.prefab` 支持选择平台皮肤
2. 每套皮肤能正确使用配套 `Left / Middle / Right`
3. `Middle` 支持逐段随机
4. 生成结果在编辑器中确定
5. Play Mode 不再重新洗牌或动态重建
6. 单向平台碰撞和承接行为保持正确
