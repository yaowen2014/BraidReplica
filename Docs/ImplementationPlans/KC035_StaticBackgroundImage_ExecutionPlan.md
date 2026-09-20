# Static Background Image Execution Plan

## 目标

基于 [静态背景图支持-PRD.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/静态背景图支持-PRD.md) 和 issue [#52](https://github.com/yaowen2014/BraidReplica/issues/52)，为项目补一套最小可用的静态背景图接入方案，并满足以下落地目标：

1. 支持单张静态背景图接入
2. 默认背景资源使用 `Assets/Images/world2-bg.jpg`
3. 背景图始终位于玩法层之后，不遮挡玩家、敌人、平台、机关、钥匙和门
4. 不修改现有相机跟随职责，不影响碰撞、时间回溯和玩法逻辑
5. 必须提供一个独立的 `KnowledgeChecks` 场景验证该功能点，而不是借用现有场景顺带验证

## 当前代码现状

### 1. 已有基础

当前项目已经具备以下可直接复用的基础：

1. 主相机跟随逻辑：`Assets/Common/Scripts/Camera/CameraFollowPlayer2D.cs`
2. 项目中已大量使用 `SpriteRenderer` 组织关卡视觉
3. `KnowledgeChecks/Checks/KCxxx_*` 目录组织方式已经稳定
4. 项目已有背景相关需求文档与执行计划风格，可复用文档结构

### 2. 当前缺口

当前仓库内没有针对“单张静态背景图接入”的明确通用方案：

1. 没有专门的静态背景承载 prefab 或运行时组件
2. 没有明确的场景背景层级组织规范
3. 没有专门验证静态背景图显示的 `KnowledgeChecks` 场景

### 3. 当前约束

本次实现应遵守以下约束：

1. 不修改 `CameraFollowPlayer2D` 的职责边界
2. 不把静态背景做成视差滚动系统
3. 不让背景参与碰撞、交互、拾取、阻挡或回溯状态存储
4. 不要求本期支持多背景切换、循环平铺或动态天气

## 实现范围

### 本次包含

1. `Assets/Images/world2-bg.jpg` 的导入与接入
2. 一套最小可用的静态背景承载结构
3. 背景图的排序、位置和缩放配置
4. 一个独立的 `KnowledgeChecks` 验证场景
5. 一个用于生成或重建该验证场景的 builder
6. 基础使用说明或代码内可读配置

### 本次不包含

1. 多层视差背景
2. 横向循环平铺
3. 动态背景切换
4. 背景驱动玩法交互
5. 所有正式关卡场景的一次性全面接入

## 命名与目录规划

### 1. 运行时对象

建议至少提供以下结构之一：

1. 一个可直接放入场景的静态背景 prefab
2. 或一个背景根对象约定，使用 `SpriteRenderer` 直接承载背景

如果补 prefab，建议目录：

1. `Assets/Common/Prefabs/Background/StaticBackground.prefab`

如果补运行时脚本，建议目录：

1. `Assets/Common/Scripts/Background/`

说明：

1. 本期不强制要求背景驱动脚本
2. 如果纯 prefab + `SpriteRenderer` 就能满足目标，优先走更简单方案

### 2. 验证场景目录

本次必须新增独立 `KnowledgeChecks` 验证目录，不与其他功能验证混用。

建议使用下一个空闲编号：

1. `Assets/KnowledgeChecks/Checks/KC035_StaticBackgroundImage/`

至少包含：

1. `Scenes/KC035_StaticBackgroundImage.unity`
2. `Editor/KC035StaticBackgroundImageBuilder.cs`
3. `README.md`

## 设计选择

### 1. 背景承载方式

本期优先采用最小复杂度方案：

1. 使用 `SpriteRenderer` 直接承载 `world2-bg.jpg`
2. 通过场景位置、缩放和排序保证主相机可见
3. 不额外引入视差、循环或背景状态机

原因：

1. 需求目标只是“静态背景图支持”
2. 不需要为单图背景引入重型系统
3. 更容易在独立 `KnowledgeChecks` 场景中稳定验证

### 2. 导入设置策略

`Assets/Images/world2-bg.jpg` 需要满足作为背景 sprite 使用的基本条件。

建议检查并必要时调整：

1. `Texture Type`
2. `Sprite Mode`
3. `Pixels Per Unit`
4. 压缩与过滤模式

原则：

1. 优先保证显示稳定与清晰
2. 不在本期追求复杂美术优化

### 3. 与相机的关系

本期背景图不直接跟随玩家逻辑，也不独立记录回溯状态。

推荐口径：

1. 背景对象作为场景中的静态视觉元素存在
2. 通过合适的世界坐标和缩放覆盖当前目标可视区域
3. 若背景需要与相机初始 framing 对齐，应通过 builder 或场景摆放一次性设定

### 4. 渲染排序策略

背景图必须始终位于玩法层之后。

建议：

1. 使用独立 `Sorting Layer` 或
2. 使用比玩法对象更低的 `Order in Layer`

执行时以当前项目最少侵入的排序方案为准，但必须保证：

1. 不遮挡角色
2. 不遮挡地形
3. 不遮挡机关和交互物

## 详细执行步骤

### 1. 校验并调整背景资源导入设置

检查 `Assets/Images/world2-bg.jpg` 是否已满足 `SpriteRenderer` 使用条件。

必要时调整：

1. 导入类型为 sprite
2. 合理的 `Pixels Per Unit`
3. 稳定的过滤与压缩设置

目标：

1. 背景图可直接用于 `SpriteRenderer`
2. 显示清晰且不会因导入设置异常导致尺寸失控

### 2. 搭建静态背景承载结构

选择以下两种方案之一：

1. 新建 `StaticBackground.prefab`
2. 或在 builder 中直接创建标准背景层级对象

该结构至少应包括：

1. 背景根对象
2. 一个 `SpriteRenderer`
3. 背景 sprite 引用

要求：

1. 不挂碰撞体
2. 不挂玩法逻辑脚本
3. 排序默认位于玩法层之后

### 3. 确定背景位置、缩放与排序口径

需要在验证场景中明确：

1. 背景对象默认世界坐标
2. 背景对象默认缩放
3. 背景对象排序层级

目标：

1. 进入场景后主相机能稳定看到背景
2. 玩家左右移动时背景不会遮挡前景玩法对象
3. 相机到达边界时背景仍保持合理 framing

### 4. 新建独立 KnowledgeChecks 验证场景

本次必须提供独立验证场景：

1. `Assets/KnowledgeChecks/Checks/KC035_StaticBackgroundImage/Scenes/KC035_StaticBackgroundImage.unity`

该场景职责只用于验证：

1. 静态背景图能否正常显示
2. 背景与相机、玩家、玩法层的关系是否正确

不应把该验证混入其他功能场景，否则后续排查背景问题时噪音过大。

### 5. 编写场景 builder

新增：

1. `Assets/KnowledgeChecks/Checks/KC035_StaticBackgroundImage/Editor/KC035StaticBackgroundImageBuilder.cs`

builder 负责：

1. 创建或重建验证场景
2. 放置基础地面、玩家出生点和相机
3. 放置静态背景对象
4. 统一背景位置、缩放和排序

要求：

1. 场景可重复生成
2. 不依赖手工摆放作为唯一验证入口

### 6. 编写 README 或最小使用说明

在 `KC035_StaticBackgroundImage` 目录下补说明，至少包括：

1. 该场景验证什么
2. 背景资源使用哪张图
3. 运行后应观察哪些结果
4. 若背景层级错误，优先排查哪些配置

## 验证计划

### 1. 功能验证

在独立 `KC035_StaticBackgroundImage` 场景中验证：

1. `world2-bg.jpg` 在运行时可见
2. 背景位于玩法层之后
3. 玩家左右移动时背景稳定显示
4. 背景不遮挡角色、平台、机关和交互物

### 2. 稳定性验证

重点检查：

1. 进入场景第一帧是否出现背景跳位
2. 相机左右边界处是否出现明显露白或 framing 异常
3. 背景是否因排序设置错误而偶发遮挡前景

### 3. 回归验证

确认本次接入不会破坏：

1. 现有相机跟随逻辑
2. 玩家控制与碰撞
3. 时间回溯相关玩法链路

说明：

1. 背景本身不参与回溯存档
2. 但必须保证它的存在不会干扰回溯链路

## 风险与关注点

1. 若 `world2-bg.jpg` 的导入设置不适合直接作为 sprite，可能出现显示尺寸异常
2. 若背景排序配置不当，容易遮挡角色和地形
3. 若验证场景不独立，后续难以判断是背景问题还是其他玩法对象造成的遮挡或 framing 问题
4. 若背景缩放完全依赖手工摆放而没有统一 builder 口径，后续复现结果会不稳定

## 交付清单

1. 静态背景图接入方案
2. `world2-bg.jpg` 的可用导入配置
3. 静态背景承载对象或 prefab
4. 独立 `KnowledgeChecks` 验证场景
5. `KC035` 场景 builder
6. 基础 README / 使用说明
