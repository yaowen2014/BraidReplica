# Multi-Layer Parallax Background Execution Plan

## 目标

基于 [多层背景视差滚动-PRD.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/多层背景视差滚动-PRD.md)，为项目补一套可复用的多层背景视差滚动系统，并满足以下落地目标：

1. 支持任意数量背景层，至少稳定覆盖 `Far Background`、`Mid Background`、`Near Background`、`Foreground`
2. 每层支持独立视差速度配置
3. 支持可选的横向循环平铺，且同时覆盖向右与向左移动
4. 不替换现有相机逻辑，只消费当前主相机位置
5. 提供一个独立的 `KnowledgeChecks` 验证场景，专门验证该功能点

## 当前代码现状

### 1. 已有基础

当前项目已经具备以下可直接复用的基础：

1. 主相机跟随逻辑：`Assets/Common/Scripts/Camera/CameraFollowPlayer2D.cs`
2. 现有相机已在 `LateUpdate` 中完成最终 `X` 轴位置结算
3. 项目已经有稳定的 `KnowledgeChecks/Checks/KCxxx_*` 目录组织方式

### 2. 当前缺口

当前仓库内没有发现现成的视差背景系统：

1. 没有通用的背景视差驱动脚本
2. 没有每层独立配置结构
3. 没有横向循环平铺复用机制
4. 没有专门验证视差滚动的 `KnowledgeChecks` 场景

### 3. 现有约束

本次实现应遵守以下约束：

1. 不修改 `CameraFollowPlayer2D` 的职责边界
2. 视差只以相机 `X` 轴位移为驱动源
3. 不引入运行期 `Instantiate` / `Destroy` 做循环
4. 不擅自改变背景层原始 `Y`、`Z`、缩放和渲染排序

## 实现范围

### 本次包含

1. 通用多层背景视差运行时组件
2. 每层独立配置能力
3. 双向横向循环平铺机制
4. Inspector 参数与基础容错
5. 一个独立的 `KnowledgeChecks` 验证场景
6. 基础使用说明

### 本次不包含

1. 纵向视差滚动
2. 新背景美术资源生产
3. 动态天气、粒子云层等额外环境特效
4. 相机跟随算法重构
5. 前景碰撞、遮挡或玩法交互

## 命名与目录规划

### 1. 运行时代码

建议新增：

1. `Assets/Common/Scripts/Background/ParallaxBackgroundSystem.cs`
2. `Assets/Common/Scripts/Background/ParallaxLayer.cs`

如果最终更适合单脚本结构，也应至少保证：

1. 有一个背景根驱动组件
2. 有一个可序列化的 Layer 配置单元

### 2. 验证场景目录

本次需要单独新增一个 `KnowledgeChecks` 功能验证目录，不与其他功能场景混用。

建议使用下一个新编号：

1. `Assets/KnowledgeChecks/Checks/KC027_MultiLayerParallaxBackground/`

至少包含：

1. `Scenes/KC027_MultiLayerParallaxBackground.unity`
2. `Editor/KC027MultiLayerParallaxBackgroundBuilder.cs`

如果团队后续分配了不同编号，应整体替换为正式编号，但“单独 KnowledgeChecks 场景验证”这一要求不变。

## 设计选择

### 1. 驱动方式

视差系统应直接读取相机当前位置，而不是逐帧累加自己的位移。

原因：

1. 可以避免长时间运行后的累计误差
2. 可以天然支持向左回退
3. 可以在时间回溯或相机回退时自然同步
4. 可以避免场景非零出生点时第一帧跳位

### 2. 更新时机

相机当前在 `LateUpdate` 里结算，因此视差系统也应在相机完成移动后更新。

建议：

1. 视差逻辑放在 `LateUpdate`
2. 明确设置脚本执行顺序，确保其晚于 `CameraFollowPlayer2D`

这样可以减少读取到旧相机位置造成的一帧延迟和微抖。

### 3. Layer 组织方式

建议采用“一个背景根对象 + 多个 Layer 子对象”的组织形式。

每层至少支持：

1. `Parallax Factor`
2. `Loop Horizontally`
3. `Tile Width`
4. `Start Offset X`
5. `Layer Enabled`

### 4. 循环平铺策略

启用循环的层不在运行时生成新对象，而是复用预先摆放好的 tile。

建议规则：

1. 每个循环层至少准备 2 到 3 个横向 tile
2. 当最左或最右 tile 完全离开安全范围后，直接搬移到另一侧
3. 安全范围应覆盖当前相机视口，并额外加一段 buffer，避免边缘露白

### 5. Tile Width 策略

`Tile Width` 优先允许手工配置；若层结构简单，可补自动推导。

原因：

1. 多 Sprite 组合层的真实循环单元宽度不一定等于总 `bounds`
2. 手工配置更可控，便于美术调试
3. 自动推导可作为便捷能力，但不应成为唯一依赖

## 详细执行步骤

### 1. 搭建背景根驱动组件

实现 `ParallaxBackgroundSystem`。

职责：

1. 解析目标相机引用
2. 记录相机初始 `X`
3. 维护所有背景层配置
4. 在相机移动后统一刷新各层状态

### 2. 搭建单层配置与基础位移

实现 `ParallaxLayer` 或等价配置结构。

职责：

1. 记录层初始位置
2. 按 `Parallax Factor` 计算该层的横向目标位置
3. 保持 `Y`、`Z` 和缩放不变
4. 支持 `Start Offset X` 和 `Layer Enabled`

运行规则：

1. 位移由 `cameraCurrentX - cameraStartX` 直接推导
2. 不使用逐帧累加
3. 相机静止时层位置保持稳定

### 3. 实现双向横向循环

对启用 `Loop Horizontally` 的层补充循环复用逻辑。

要求：

1. 同时支持相机向右和向左移动
2. tile 搬移过程不出现闪烁和明显接缝跳变
3. 不使用运行期 `Instantiate` / `Destroy`

### 4. 补 Inspector 校验与容错

需要补以下校验：

1. `Tile Width` 小于等于 `0` 时给出明确提示
2. 启用循环但 tile 数量不足时给出明确提示
3. 相机引用缺失时尝试兜底查找主相机
4. 禁用层不参与更新

### 5. 新建独立 KnowledgeChecks 验证场景

本次必须新增一个单独的 `KnowledgeChecks` 场景验证该功能点，而不是借用现有场景顺带验证。

该场景至少需要覆盖：

1. 四层以上背景的明显远近速度差
2. 长距离左右往返移动
3. 启用循环与不启用循环的混合层
4. 非零出生点启动
5. 相机左右边界停住后的背景稳定性

建议通过 builder 统一生成或重建场景，保持可重复验证。

### 6. 编写基础使用说明

说明内容至少包括：

1. 背景根对象与 Layer 的层级组织方式
2. 循环层 tile 的摆放要求
3. `Parallax Factor` 推荐区间
4. `Tile Width` 的配置原则
5. 常见错误排查方式

## 验证计划

### 1. 功能验证

在独立 `KnowledgeChecks` 场景中验证：

1. `Far`、`Mid`、`Near`、`Foreground` 的速度差是否明显
2. 相机右移时各层滚动方向与速度是否正确
3. 相机左移时各层是否对称正确回退
4. 启用循环的层是否始终无空白覆盖可视区域
5. 不启用循环的层是否保持有限背景行为

### 2. 稳定性验证

重点检查：

1. 第一帧是否有跳位
2. 长距离往返后是否出现漂移
3. 相机停在左右边界时是否微抖
4. tile 重排时是否闪烁、错位或露缝

### 3. 回归验证

确认新系统不会破坏：

1. 现有玩家控制
2. 现有相机跟随
3. 已有关卡边界行为
4. 依赖相机位置回退的链路

## 风险与关注点

1. 若脚本执行顺序未固定，视差可能出现一帧延迟或微抖
2. 若 `Tile Width` 与美术资源真实拼接宽度不一致，循环时会出现接缝跳变
3. 多 Sprite 组合层若自动宽度推导口径不清，可能导致循环单元错误
4. 验证场景若不独立，后续排查视差问题时容易被其他玩法变量干扰

## 交付清单

1. 多层背景视差运行时代码
2. Layer 配置与 Inspector 参数
3. 双向横向循环平铺逻辑
4. 独立 `KnowledgeChecks` 验证场景
5. 对应 builder 或等价场景重建入口
6. 基础使用说明
