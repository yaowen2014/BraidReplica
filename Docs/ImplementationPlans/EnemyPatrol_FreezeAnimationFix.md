# EnemyPatrol Freeze Animation Fix

## 背景

当前游戏进入时间控制暂停状态时，例如：

1. 按住 `Shift` 进入回溯
2. 世界被 `TimeRewindManager` 置为 freeze
3. 或其他通过时间控制暂停世界推进的状态

`EnemyPatrol` 虽然已经停止物理推进和巡逻逻辑，但敌人的 `Move` 动画仍在继续循环播放，表现为：

1. 敌人位置不再变化
2. 敌人视觉上仍在“原地走路”

这和“世界暂停”预期不一致。

## 问题原因

### 1. 当前 freeze 只停了物理和脚本推进，没有停 Animator

`EnemyPatrol` 的暂停逻辑在 `ApplyTimeControlPauseState()` 中，目前主要做了三件事：

1. `body.linearVelocity = Vector2.zero`
2. `body.angularVelocity = 0f`
3. `body.simulated = false`

这会让敌人：

1. 不再继续物理移动
2. 不再继续受重力和碰撞推进
3. 不再在正常时间下推进巡逻逻辑

但这套逻辑没有覆盖 `Animator`。

### 2. Enemy 的移动动画由独立 Animator 持续播放

敌人 prefab 上单独挂了 `Animator`，它绑定的是 `Enemy.controller`。

当前动画结构非常简单：

1. 只有一个默认状态 `Move`
2. 没有 Animator 参数
3. 没有状态切换条件
4. 只要 `Animator` 还在运行，就会循环播放 `EnemyMove.anim`

这意味着：

1. 即使物理已经停住
2. 即使 `EnemyPatrol.FixedUpdate()` 已经不再推进位移
3. 只要 Animator 没被显式停住，视觉帧动画仍会继续前进

### 3. 当前 EnemyPatrol 没有任何 Animator 暂停控制

目前 `EnemyPatrol` 中：

1. 没有缓存 `Animator`
2. `ApplyTimeControlPauseState()` 没有修改 `animator.speed`
3. `OnRewindStart()` / `OnRewindEnd()` 没有控制 Animator
4. freeze 恢复后也没有显式恢复 Animator 播放

所以现在的实际行为是：

1. 时间控制暂停了敌人的物理与脚本推进
2. 但没有暂停敌人的视觉动画系统
3. 因此敌人在 freeze 时仍继续播放 `Move` 动画

## 修复目标

修复后，`EnemyPatrol` 应满足：

1. 当世界因时间控制进入暂停或回溯时，敌人动画停在当前帧
2. 当世界恢复正常推进时，敌人动画从当前帧继续播放
3. 不因为简单的暂停/恢复导致 Animator 状态重置
4. 不修改现有敌人动画资源结构，只补足时间控制与 Animator 的联动

## 修复方案

### 1. 在 EnemyPatrol 中接入 Animator 引用

新增：

1. `private Animator animator;`

并在 `EnsureReferences()` 中补齐：

1. `animator = GetComponent<Animator>()`

目标是让 `EnemyPatrol` 能直接控制自身动画播放状态。

### 2. 新增统一的动画暂停/恢复入口

新增私有 helper，例如：

```csharp
private void ApplyAnimationPauseState(bool paused)
{
    if (animator == null)
    {
        return;
    }

    animator.speed = paused ? 0f : 1f;
}
```

这层封装的目的：

1. 避免在多个入口重复写 Animator 控制逻辑
2. 后续如果需要扩展更复杂的恢复规则，只改一处

### 3. 在时间控制暂停入口停住动画

以下路径应统一调用 `ApplyAnimationPauseState(true)`：

1. `ApplyTimeControlPauseState()`
2. `OnRewindStart()`
3. 因 `TimeRewindManager.ShouldAdvanceWorldSimulation(this) == false` 而提前 return 的路径
4. 其他明确进入“对象本帧不应推进”的 freeze 路径

目标是确保：

1. 只要敌人因为时间控制被暂停
2. Animator 就和位移推进一起停止

### 4. 在恢复推进入口恢复动画

以下路径应统一调用 `ApplyAnimationPauseState(false)`：

1. `OnRewindEnd()`
2. `SimulateNaturalFixedStep()` 真正开始正常推进前
3. `SimulatePositionDrivenForward()` 真正开始手动推进前

目标是确保：

1. 普通模式恢复推进时，动画恢复
2. PositionDriven 模式恢复推进时，动画也恢复

### 5. 不使用 animator.enabled = false

本次修复不建议直接禁用 `Animator` 组件。

原因：

1. 当前 prefab 的 Animator 未开启 keep state on disable
2. 直接 disable/enable 有概率带来状态重置、副作用或切回默认态
3. `animator.speed = 0f` 更适合“暂停在当前帧”的需求

因此本次修复采用：

1. freeze 时：`animator.speed = 0f`
2. 恢复时：`animator.speed = 1f`

### 6. 清理调试期遗留逻辑

如果 `EnemyPatrol` 当前仍残留临时调试日志，本次修复一起清理，避免后续 runtime 噪音。

## 验证计划

### 1. 普通 Shift 回溯验证

验证步骤：

1. 打开有敌人的测试场景
2. 让敌人正常巡逻
3. 按住 `Shift` 进入时间控制

预期结果：

1. 敌人位移停止
2. 敌人 `Move` 动画停在当前帧，不再继续循环

### 2. Shift 释放恢复验证

验证步骤：

1. 保持敌人处于 freeze 状态
2. 松开 `Shift`

预期结果：

1. 敌人恢复正常巡逻
2. 动画从当前帧继续播放，而不是重置到首帧

### 3. KC030 PositionDriven 场景验证

验证步骤：

1. 打开 `KC030_PositionDrivenHorizontalTimeline`
2. 让玩家驱动世界时间前进
3. 进入 `Shift` 时间控制
4. 再退出 `Shift`

预期结果：

1. `Shift` 接管期间，敌人动画停止
2. 退出 `Shift` 后，敌人恢复 PositionDriven 推进
3. 动画与位移状态恢复一致

## 变更范围

本次修复预计只需要改动：

1. `Assets/Common/Scripts/Characters/EnemyPatrol.cs`

如果后续发现 `ProjectileCannonSpawner`、`CloudPlatform` 等对象也存在“世界暂停但 Animator/视觉效果仍继续播放”的同类问题，再单独抽通用冻结动画方案，不在这次修复里扩大范围。
