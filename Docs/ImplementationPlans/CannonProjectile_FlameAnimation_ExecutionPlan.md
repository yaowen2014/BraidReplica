# CannonProjectile Flame Animation Execution Plan

## 背景

当前 `CannonProjectile.prefab` 已经存在一个名为 `Flame` 的子节点，并且默认 sprite 已经指向 `CannonProjectileFlame_01`。

同时，`Assets/Images/CannonSprite.png` 中已经具备以下 3 张 flame 子图：

1. `CannonProjectileFlame_01`
2. `CannonProjectileFlame_02`
3. `CannonProjectileFlame_03`

这次需求的方向已经明确调整为：

1. `Flame` 使用 `Animator Controller` 驱动动画
2. 不再用脚本直接切换 `SpriteRenderer.sprite`
3. 时间回溯侧需要支持 `AnimatorController` 的回放

## 目标

本次实现目标如下：

1. `CannonProjectile` 生成后，尾部 flame 持续循环播放 `CannonProjectileFlame_01 ~ 03`
2. flame 动画由 `AnimationClip + AnimatorController` 驱动，便于后续直接调资源效果
3. flame 动画接入当前时间回溯体系，而不是做一套场景专用临时暂停逻辑
4. 不破坏现有炮弹的移动、碰撞、销毁和时间回溯主链路

## 当前现状

### 1. 现有 prefab 结构已具备接入点

`Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab` 当前已经包含以下子节点：

1. `Flame`
2. `Core`
3. `Shader`

其中：

1. `Flame` 子节点已经挂有 `SpriteRenderer`
2. 当前默认 sprite 已指向 `CannonProjectileFlame_01`
3. 所以这次不需要重建 projectile prefab 结构

### 2. 现有 projectile 已经接入时间回溯

`Assets/Common/Scripts/Projectiles/CannonProjectile.cs` 当前已经接入：

1. `IRewindable`
2. `TimeRewindManager.ShouldAdvanceWorldSimulation(this)`
3. 生命周期存在性控制
4. 回溯快照恢复

这意味着：

1. flame 不能继续当作“只要 Animator 在播就行”的独立视觉件
2. 如果 flame 自己继续正向播放，而 projectile 已被冻结或回退，会出现明显穿帮

### 3. 当前 `TimeRewindManager` 本体不直接理解 Animator

`TimeRewindManager` 当前只负责驱动 `IRewindable`：

1. 正向时 `CaptureSnapshot()`
2. 回溯时 `StepBackward()`
3. 正放快进时 `StepForward()`

它并不特判：

1. `Animator`
2. `AnimationClip`
3. `AnimatorController`

所以这次不建议把 Animator 回放逻辑硬塞进 `TimeRewindManager` 分支判断里，而是建议做一个通用 `IRewindable` 适配层。

## 实现方案

## 一、Flame 动画资产改为 Animator Controller

### 1. 新增 flame 动画 clip

新增：

1. `Assets/Generated/CannonProjectileFlame/Clips/CannonProjectileFlame_Loop.anim`

内容：

1. 使用 `SpriteRenderer.m_Sprite` 的对象引用曲线
2. 按顺序循环：
   - `CannonProjectileFlame_01`
   - `CannonProjectileFlame_02`
   - `CannonProjectileFlame_03`
3. 开启 `LoopTime`

### 2. 新增 flame AnimatorController

新增：

1. `Assets/Generated/CannonProjectileFlame/CannonProjectileFlame.controller`

结构保持极简：

1. 仅 1 个 `Base Layer`
2. 仅 1 个默认状态 `Loop`
3. `Loop` 直接播放 `CannonProjectileFlame_Loop.anim`
4. 不加参数
5. 不加 transition
6. 不做 Blend Tree

目标是先把资源链路稳定下来，让后续调动画节奏、帧序、补间都可以直接在资源层做。

## 二、通过通用 RewindableAnimator 接入时间回溯

### 1. 新增通用适配组件

建议新增：

1. `Assets/Common/Scripts/Rewind/RewindableAnimator.cs`

职责：

1. 持有 `Animator` 引用
2. 以 `IRewindable` 身份注册到 `TimeRewindManager`
3. 在正向时间中记录当前动画状态快照
4. 在回溯/正放重演时恢复 Animator 的状态与时间点

这层组件的意义是：

1. 不改动 `TimeRewindManager` 的核心抽象
2. 让 Animator 通过已有 `IRewindable` 协议进入回溯系统
3. 后续其他需要 Animator 回放的对象也可以复用

### 2. RewindableAnimator 建议记录的快照

第一版先收敛到最小通用能力，建议至少记录：

1. `fullPathHash`
2. `normalizedTime`
3. `speed`

原因：

1. 本次 flame controller 只有 1 个循环状态
2. 先支持“单 layer、单状态循环”的 Animator 回放即可满足本需求
3. 不一开始就把通用 Animator 回放做成全量状态机重建系统

### 3. 回放恢复方式

`StepBackward()` / `StepForward()` 时建议使用：

1. `Animator.Play(stateHash, layerIndex, normalizedTime)`
2. `Animator.Update(0f)`
3. 恢复 `animator.speed`

目标：

1. 让 sprite 帧立即采样到指定动画时间点
2. 不依赖 Animator 自己再跑一帧才更新视觉

### 4. 运行时速度控制

正常时间推进时：

1. `animator.speed = playbackSpeed`

时间暂停或回溯时：

1. `animator.speed = 0f`

这里的“暂停”不是最终目标，只是运行时基础口径。

真正的历史帧回放依赖：

1. `CaptureSnapshot()`
2. `StepBackward()`
3. `StepForward()`

也就是说：

1. 回溯期间不是让 Animator 自己倒播
2. 而是由 `TimeRewindManager` 按时间线离散帧驱动 `RewindableAnimator` 恢复历史状态

### 5. 第一版支持边界

本次 `RewindableAnimator` 明确只保证以下口径：

1. 单 layer Animator
2. 无复杂 transition
3. 无 Blend Tree
4. 无大量参数联动
5. 可正确支持当前 flame 这种循环 sprite 动画

如果后续要支持复杂角色 Animator，再单独扩展，不在这次需求里扩大范围。

## 三、Prefab 接入方式

对 `Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab` 的修改建议如下：

1. 在 `Flame` 子节点新增 `Animator`
2. `Animator` 绑定 `CannonProjectileFlame.controller`
3. 在 `Flame` 子节点新增 `RewindableAnimator`
4. `RewindableAnimator` 引用当前 `Animator`
5. `RewindableAnimator` 同时引用 `Flame` 自己的 `SpriteRenderer`

保留现有默认 sprite：

1. `Flame` 的 `SpriteRenderer.sprite` 继续保持首帧
2. 这样 prefab 静态预览仍可见，运行时 Animator 接管

## 四、对 CannonProjectile 可见性做最小补充

这次需求下，`Flame` 不应在 projectile 失活后单独残留。

因此建议对 `Assets/Common/Scripts/Projectiles/CannonProjectile.cs` 做一个最小补充：

1. 不再只控制单个 `SpriteRenderer`
2. 改为统一控制 projectile 下全部 `SpriteRenderer` 的显示开关

这样可以确保：

1. projectile 生命周期失效时
2. `Core / Flame / Shader` 等全部视觉一起隐藏

这是对当前 projectile 可见性同步的一次补正，不是额外扩展功能。

## 验证计划

### 1. 正常飞行验证

验证步骤：

1. 打开已有 `ProjectileCannon` 验证场景
2. 触发炮弹发射
3. 观察飞行中的 projectile

预期结果：

1. flame 通过 Animator 正常循环播放
2. 播放节奏稳定
3. 不出现空帧、闪帧或首帧卡死

### 2. 生命周期验证

验证步骤：

1. 让炮弹命中 `SolidObstacle`
2. 或让炮弹与另一枚炮弹相撞

预期结果：

1. projectile 消失时 flame 一起消失
2. 不残留单独的 flame 视觉对象

### 3. 回溯验证

验证步骤：

1. 让炮弹在飞行中播放 flame
2. 按住 `Shift` 进入回溯
3. 再退出回溯

预期结果：

1. flame 不再继续正向播放
2. flame 会跟随 `RewindableAnimator` 回到历史帧
3. 恢复正向后，从正确时间点继续播放

### 4. 多实例验证

验证步骤：

1. 让场景中同时存在多枚飞行中的炮弹

预期结果：

1. 每枚炮弹的 flame 独立播放
2. 回溯时各自状态独立恢复
3. 多实例之间不串状态

## 变更范围

本次预计新增或修改：

1. `Assets/Common/Scripts/Rewind/RewindableAnimator.cs`
2. `Assets/Common/Scripts/Projectiles/CannonProjectile.cs`
3. `Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab`
4. `Assets/Generated/CannonProjectileFlame/Clips/CannonProjectileFlame_Loop.anim`
5. `Assets/Generated/CannonProjectileFlame/CannonProjectileFlame.controller`

原则上不改：

1. `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`

因为本次通过 `IRewindable` 适配层完成 Animator 接入，不需要扩大 Manager 本体职责。

## 风险与取舍

### 1. 这次不是“让 Manager 直接管理 Animator”

虽然需求口头上是“后面要让 `TimeRewindManager` 支持 AnimatorController 回放”，但这次更合理的技术实现不是在 Manager 中写 Animator 特判，而是：

1. 保持 Manager 继续只调度 `IRewindable`
2. 新增 `RewindableAnimator` 作为 Animator 与 Manager 的桥接层

这是一个架构取舍：

1. 改动更小
2. 复用性更高
3. 更符合当前项目已有时间回溯抽象

### 2. 第一版只覆盖简单 Animator

本次 `RewindableAnimator` 只保证 flame 这种简单循环动画可靠工作。

不承诺本次就覆盖：

1. 多层 Animator
2. 复杂 transition
3. Blend Tree
4. 大量参数驱动状态机

如果未来角色动画也要接入完整 Animator 回放，再单独扩展。
