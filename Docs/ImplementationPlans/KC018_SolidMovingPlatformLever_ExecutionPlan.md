# KC018 Solid Moving Platform Lever Execution Plan

## 目标

基于 GitHub issue `#8` 和 [SolidMovingPlatformSystem.md](/mnt/f/UnityProjects/Unity2DDemo/Docs/PRD/SolidMovingPlatformSystem.md)，为项目新增一套可复用的“拉杆控制的实心移动平台系统”。

本次实现目标不是只做一个知识点场景里的机关，而是补齐以下三层能力：

1. 可配置左右端点并可往返移动的实心平台
2. 可交互切换方向的拉杆控制器
3. 玩家与敌人站在平台上时的承载补偿与实体碰撞推动

## 当前代码现状

### 1. 已有可复用能力

当前项目已经具备以下基础：

1. 实体障碍语义：`Assets/Common/Prefabs/Environment/SolidObstacle.prefab`
2. 平台承载补偿逻辑：`Assets/Common/Scripts/Environment/PlatformRider2D.cs`
3. 玩家控制器：`Assets/Common/Scripts/Characters/PlayerController.cs`
4. 敌人巡逻控制器：`Assets/Common/Scripts/Characters/EnemyPatrol.cs`
5. 显式 `W` 键交互模式示例：`Assets/Common/Scripts/LevelFlow/LevelDoor.cs`
6. 多个 Knowledge Check 的 builder 组织方式

### 2. 当前缺口

当前项目还缺少以下能力：

1. 通用实心移动平台实体
2. 通用拉杆控制器
3. “平台移动目标端点”这一层配置模型
4. `PlatformRider2D` 对非云平台的通用承载识别
5. 用于验证该机制的专用 Check

### 3. 当前实现约束

当前 `PlatformRider2D` 只识别 `CloudPlatform`，并不识别一般意义上的移动实体平台。

因此本次实现不能只新增一个平台 prefab，还必须把承载识别层从“具体云平台类型”抽成“可承载移动平台”能力。

## 实现范围

### 本次包含

1. 通用 `SolidMovingPlatform` 能力
2. 通用 `LeverSwitch2D` 能力
3. 左右端点、初始位置与移动速度配置
4. 平台到端点自动停止
5. 平台移动过程中允许反向切换
6. 玩家与敌人的平台承载补偿接入
7. 平台对玩家、敌人及其他实体的实心碰撞阻挡
8. 新建验证 Check

### 本次不包含

1. 垂直移动、斜向移动或曲线移动
2. 一个拉杆控制多个平台
3. 一个平台绑定多个拉杆
4. 平台移动音效、停靠音效和拉杆动画
5. 平台状态存档
6. 时间回溯兼容

## 命名与目录规划

### 1. Check 编号

建议新增：

1. `KC018_SolidMovingPlatformLever`

### 2. 新增脚本

建议新增：

1. `Assets/Common/Scripts/Environment/SolidMovingPlatform.cs`
2. `Assets/Common/Scripts/Devices/LeverSwitch2D.cs`
3. `Assets/Common/Scripts/Environment/IMovingSupportSurface2D.cs`

说明：

1. `SolidMovingPlatform` 负责平台自身移动、端点停靠、目标切换和实体碰撞承载速度暴露
2. `LeverSwitch2D` 负责玩家交互、方向切换和向绑定平台发出控制指令
3. `IMovingSupportSurface2D` 负责把“可承载移动平台”抽象出来，供 `PlatformRider2D` 统一识别

### 3. 修改脚本

需要改动：

1. `Assets/Common/Scripts/Environment/PlatformRider2D.cs`
2. `Assets/Common/Scripts/Environment/CloudPlatform.cs`

说明：

1. `PlatformRider2D` 需要从“只认 `CloudPlatform`”改为“认实现了承载接口的移动平台”
2. `CloudPlatform` 需要实现新的承载接口，保持既有云平台能力不回退

### 4. 新增 Prefab

建议新增：

1. `Assets/Common/Prefabs/Environment/SolidMovingPlatform.prefab`
2. `Assets/Common/Prefabs/Devices/LeverSwitch.prefab`

### 5. 新增验证目录

建议新增：

1. `Assets/KnowledgeChecks/Checks/KC018_SolidMovingPlatformLever/`

至少包含：

1. `Scenes/KC018_SolidMovingPlatformLever.unity`
2. `Editor/KC018SolidMovingPlatformLeverBuilder.cs`

## 设计选择

### 1. 平台碰撞模型

本次不复用 `CloudPlatform` 的单向平台实现。

采用方案：

1. 使用 `BoxCollider2D`
2. 使用非 trigger 的实体碰撞
3. 平台碰撞语义与 `SolidObstacle` 保持一致

这样可以满足：

1. 玩家不能从上下左右穿过
2. 敌人和其他物体也会被阻挡
3. 平台侧向推动对象时，直接依赖实体碰撞解算

### 2. 承载补偿模型

本次不复制一套新的“站在平台上跟随移动”逻辑，而是复用并扩展现有 `PlatformRider2D`。

采用方案：

1. 新增 `IMovingSupportSurface2D`
2. `CloudPlatform` 和 `SolidMovingPlatform` 都实现该接口
3. `PlatformRider2D` 统一从脚底接触中解析接口实例

这样可以保证：

1. 玩家站在实心移动平台上时被带动
2. 敌人站在实心移动平台上时也被带动
3. 不破坏现有云平台承载能力

### 3. 交互方式

本次默认沿用当前项目中已有的显式交互模式：

1. 玩家进入拉杆范围
2. 按 `W` 切换拉杆方向

额外约束：

1. 如果当前存在 `TimeRewindManager` 且正在时间控制中，拉杆交互不生效

### 4. 状态重置方式

本次不引入额外存档或局部重置系统。

采用方案：

1. 玩家死亡不主动重置平台和拉杆
2. 重开关卡后依赖场景重载恢复初始状态
3. 重新进入关卡后依赖场景加载恢复初始状态

## 详细执行步骤

### 1. 先抽平台承载公共接口

先新增 `IMovingSupportSurface2D`。

建议暴露：

1. `CurrentVelocity`
2. `IsActiveSupportSurface`

然后调整：

1. `CloudPlatform` 实现该接口
2. `PlatformRider2D` 从 `CloudPlatform` 具体类型依赖切换为接口依赖

约束：

1. 这一步完成后，现有云平台行为应保持不变

### 2. 实现实心移动平台实体

新增 `SolidMovingPlatform`。

职责：

1. 记录左端点、右端点和初始位置
2. 记录当前目标方向
3. 按固定速度向目标端点水平移动
4. 到达端点后精确停靠
5. 到达端点后自动停止
6. 向外暴露当前承载速度

约束：

1. 本期只允许水平移动
2. 平台移动过程中允许更改目标方向
3. 已经位于目标端点时，重复收到同方向指令不重复触发动作

### 3. 实现拉杆控制器

新增 `LeverSwitch2D`。

职责：

1. 配置默认方向
2. 绑定一个 `SolidMovingPlatform`
3. 检测玩家进入交互范围
4. 检测 `W` 键输入
5. 切换方向并立即驱动平台朝对应端点移动

异常处理：

1. 如果拉杆未绑定平台，输出明确错误日志
2. 如果玩家不在范围内按 `W`，不触发切换

### 4. 实现实心碰撞与承载并存

对平台 prefab 采用：

1. `Rigidbody2D`
2. `BoxCollider2D`
3. 非 trigger

目标：

1. 玩家、敌人和其他实体都会被平台阻挡
2. 玩家站在平台上方时，通过 `PlatformRider2D` 获得平台速度补偿
3. 玩家侧向接触平台时，直接按实体碰撞处理
4. 平台移动时可以推动敌人或其他物体

### 5. 状态初始化与重置

`SolidMovingPlatform` 和 `LeverSwitch2D` 都需要在 `Awake` / `Start` 时恢复到配置初始状态。

要求：

1. 平台在初始位置生成
2. 拉杆恢复默认方向
3. 平台目标方向与默认拉杆方向一致，但不要求一进场就自动开始移动，是否启动移动由默认状态决定

### 6. 新建 Prefab

新增：

1. `SolidMovingPlatform.prefab`
2. `LeverSwitch.prefab`

实现口径：

1. 平台视觉优先复用 `SolidObstacle` 的 sprite 风格
2. 拉杆视觉采用最小可辨识形式即可

### 7. 新建验证 Check

新增 `KC018_SolidMovingPlatformLever`。

建议场景覆盖：

1. 一个可左右移动的平台
2. 一个控制该平台的拉杆
3. 玩家可以通过拉杆把平台移动到左端点
4. 玩家可在中途再次切换，让平台反向
5. 玩家站在平台上时会被带动
6. 敌人或测试刚体对象会被平台推动

### 8. 编写 builder

新增 `KC018SolidMovingPlatformLeverBuilder`。

职责：

1. 自动创建或重建验证场景
2. 放置 `Main Camera`
3. 放置 `Player`
4. 放置 `TimeRewindManager`
5. 放置平台、拉杆、地形和测试对象

## 验证项

至少覆盖以下场景：

1. 玩家靠近拉杆并按 `W` 后，平台开始向对应端点移动
2. 平台能够在左端点和右端点之间水平匀速移动
3. 平台到达目标端点后精确停靠并自动停止
4. 平台移动过程中再次切换拉杆方向，平台立即反向移动
5. 已在目标端点时重复收到同方向指令，不产生额外效果
6. 玩家站在平台上时，会被平台带动
7. 敌人或测试刚体对象会被平台推动
8. 平台具备与 `SolidObstacle` 等价的全方向实体碰撞
9. 玩家死亡不会重置平台和拉杆
10. 重开关卡后，平台和拉杆恢复初始状态

## 验收标准

1. 平台能够在左端点和右端点之间水平匀速移动
2. 平台到达目标端点后能够精确停靠并自动停止
3. 平台在移动过程中允许被拉杆反向控制
4. 玩家靠近拉杆后可以完成交互切换
5. 拉杆切换到左向时，平台向左端点移动
6. 拉杆切换到右向时，平台向右端点移动
7. 平台具备与 `SolidObstacle` 等价的全方向实体碰撞
8. 玩家、敌人和其他实体会被平台阻挡
9. 玩家站在平台上时，会被平台带动
10. 平台会推动敌人或其他物体
11. 玩家死亡不会重置平台和拉杆
12. 重开关卡后，平台和拉杆能够恢复初始状态

## 边界说明

1. 本次不做时间回溯兼容
2. 本次不做平台状态存档
3. 本次不做拉杆动画、音效和特效
4. 本次优先保证公共运行时能力与验证场景稳定可复用
