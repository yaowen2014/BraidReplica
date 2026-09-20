# Player Fence Right Side Climb Stuck Fix Execution Plan

## 背景

当前玩家从栅栏右侧进入可攀爬区域时，仍存在一个右侧特有的问题：

- 玩家部分碰撞盒与栅栏 `ClimbableZone` 重叠
- 按住 `W` / `S` 后，玩家会先被自动向左带入攀爬
- 进入攀爬模式后，已经出现攀爬动作
- 但按 `W` 和按 `A` 并不会实际移动
- 按 `S` 和按 `D` 会退出攀爬模式

最终视觉效果是：

- 玩家从栅栏右侧被自动带入攀爬
- 进入攀爬后卡住
- 无法正常继续攀爬或稳定停留

补充现象：

- 栅栏左侧目前看起来没有同样明显的问题

## 当前现象

复现场景：

- 玩家站在栅栏右侧
- 玩家 Collider 与 `Fence` 的 `ClimbableZone` 发生 partial overlap
- 按住 `W` 或 `S`

当前错误表现：

- 玩家会先通过自动水平对齐进入攀爬模式
- 进入攀爬后出现攀爬动画
- 但 `W` / `A` 不推动玩家继续移动
- `S` / `D` 会更容易把玩家带出攀爬状态
- 表现像是“进入攀爬后被卡在右侧边界附近”

## 根因分析

问题根因不在 `W/S` 输入本身，而在“攀爬横向对齐目标”和“玩家实际碰撞盒中心”的坐标基准不一致。

### 关键事实

玩家 prefab 的碰撞盒存在水平偏移：

- `Assets/Common/Prefabs/Characters/Player.prefab`
- `BoxCollider2D.m_Offset.x = 0.081207514`

这意味着：

- `body.position.x`
- `transform.position.x`

并不等于玩家碰撞盒 `bounds.center.x`。

### 当前实现中的问题

栅栏攀爬相关逻辑里，目标 `x` 是按 `bodyCollider.bounds` 计算出来的，但多个位置却直接把它和 `body.position.x` 混用。

主要问题点：

- `Assets/Common/Scripts/Characters/PlayerController.cs`
  - `SnapHorizontallyIntoClimbZone()`
  - `FindBestPartialClimbZone()`
  - `UpdateClimbAlignmentAssist()`
  - `GetEffectiveGroundHorizontalVelocity()`

### 错误机制

例如：

- `GetClimbAlignmentTargetX(bodyCollider.bounds)` 的语义其实是“碰撞盒中心应该去哪里”
- 但 `SnapHorizontallyIntoClimbZone()` 当前直接把这个目标值赋给 `body.position.x`

由于玩家碰撞盒有正向水平 offset：

- 当玩家从栅栏右侧进入时
- 即使视觉上看起来已经被 snap 到栅栏内部
- 实际 `bodyCollider.bounds.center.x` 仍然偏右
- 也就是碰撞盒仍然可能处于右边界越界或贴边越界状态

这会导致：

- 玩家已经进入攀爬动画
- 但边界逻辑仍认为玩家在栅栏右边界外
- `W` / `A` 看起来像被卡住
- `S` / `D` 更容易触发退出或右向脱离

### 为什么左侧问题不明显

因为玩家碰撞盒的水平 offset 是正值：

- 碰撞盒整体更偏向角色右侧
- 所以从右侧进入时，右边界误差会被放大
- 左侧则相对宽容

## 已有修复基础

当前代码中已经有两项与该问题相关的保护：

1. 栅栏边界脱离前先判断是否为玩家主动向外按 `A/D`
2. `ClimbableZone.GetBoundaryDetachDirection()` 已增加小范围 tolerance

这些修改方向是正确的，但还不够。

因为如果 snap / assist 本身就把玩家放到了错误的 `x` 基准上，那么边界逻辑仍会持续被错误触发。

## 修复目标

恢复以下正确行为：

- 玩家从栅栏右侧 partial overlap 进入攀爬后，不会卡住
- 玩家进入攀爬后，`W` / `A` / `S` / `D` 都按预期工作
- 玩家只在主动向外离开栅栏时，才触发侧向脱离
- 左侧原本正常的行为不回退
- 梯子的攀爬逻辑不受影响

## 修复方案

### 1. 修正 `SnapHorizontallyIntoClimbZone()` 的对齐方式

处理方式：

- 不再把目标 `x` 直接赋值给 `body.position.x`
- 改为：
  - 先读取当前 `bodyCollider.bounds.center.x`
  - 计算 `targetCenterX - currentBoundsCenterX`
  - 再用这个 `deltaX` 平移 `transform.position.x` / `body.position.x`

目标：

- 保证真正被对齐的是“玩家碰撞盒中心”
- 而不是刚体原点

### 2. 统一 partial climb assist 使用的横向坐标基准

处理方式：

- 将以下逻辑统一改为基于 `bodyCollider.bounds.center.x` 判断，而不是 `body.position.x`
  - `FindBestPartialClimbZone()`
  - `UpdateClimbAlignmentAssist()`
  - `GetEffectiveGroundHorizontalVelocity()`

目标：

- 保证“目标点”“当前点”“剩余距离”都使用同一种坐标定义
- 避免右侧进入时出现表面进入、实际越界

### 3. 保留当前 fence 侧向脱离保护逻辑

处理方式：

- 保留 `PlayerController.FixedUpdate()` 中：
  - 非主动向外推时，不立即 `QueueClimbDetach()`
  - 而是先尝试 `SnapHorizontallyIntoClimbZone(activeClimbZone)`

目标：

- 防止 `W/S` 进入攀爬后被无意中立刻弹出

### 4. 保留边界容差

处理方式：

- 保留 `ClimbableZone.GetBoundaryDetachDirection()` 当前的小容差设置

目标：

- 避免边界比较受浮点误差影响而频繁抖动

## 预期结果

修复后应满足：

- 玩家从栅栏右侧 partial overlap 进入攀爬后，不再卡住
- 进入攀爬后，`W` / `A` 可以正常控制继续攀爬或横向调整
- `S` / `D` 不会在非预期情况下直接将玩家带出攀爬
- 玩家主动向外离开栅栏时，仍可正常脱离
- 栅栏左侧原有正常行为不回退
- 梯子攀爬逻辑保持不变

## 验收标准

- 玩家从栅栏右侧 partial overlap 按住 `W/S` 后，能稳定进入攀爬
- 进入攀爬后，不再出现“有攀爬动画但角色卡住”的状态
- 进入攀爬后，`W` / `A` / `S` / `D` 均按设计生效
- 只有主动向外侧按 `A/D` 时，才触发侧向脱离
- 栅栏左侧行为不回退
- 梯子行为不回退
- 不引入新的脚本编译错误

## 实施范围

本次修复预计涉及：

- `Assets/Common/Scripts/Characters/PlayerController.cs`

可能继续复用但通常不需要再改动：

- `Assets/Common/Scripts/Environment/ClimbableZone.cs`
