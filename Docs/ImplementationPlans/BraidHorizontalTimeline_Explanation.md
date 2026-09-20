# PositionDriven Horizontal Timeline Explanation

## 目的

这份文档单独记录两部分内容，避免后续只看执行计划时遗忘关键推导：

1. PositionDriven 方案下的类职责与每帧调用顺序
2. `EnemyPatrol + ProjectileCannonSpawner` 在同一帧中被 `PositionDrivenTimelineManager` 并行驱动的示意

这份文档的角色不是 PRD，也不是执行计划，而是对当前实现思路的结构化解释。

## 一、类职责与每帧调用顺序

### 1. 核心类职责

#### `PlayerController`

职责：

1. 正常处理玩家输入、移动、跳跃、重力和碰撞
2. 产出玩家真实位置变化结果
3. 不受 PositionDriven 冻结

说明：

1. PositionDriven 不直接操控玩家
2. PositionDriven 只读取玩家已经发生的实际水平位移

#### `PositionDrivenTimeDriver`

职责：

1. 记录玩家上一物理步位置
2. 计算 `LastFixedDeltaX`
3. 只负责“测量玩家位移”，不直接驱动物体

说明：

1. driver 不负责决定世界对象如何前进或回退
2. driver 只提供真实位移数据给管理器使用

#### `PositionDrivenTimelineManager`

职责：

1. 持有 PositionDriven 对象注册表 `List<IPositionDrivenRewindable>`
2. 读取 `driver.LastFixedDeltaX`
3. 计算 `timelineDeltaSeconds = deltaX * timelineSecondsPerWorldUnit`
4. 维护 accumulator
5. 把 accumulator 拆成多个固定 `substep`
6. `Forward` 时统一调用 `SimulatePositionDrivenForward(substepSeconds)`
7. `Backward` 时统一调用 `StepPositionDrivenBackward()`
8. 每个 forward substep 后统一调用 `CapturePositionDrivenSnapshot()`
9. `Shift` 接管时暂停自身
10. `Shift` 结束后重建 PositionDriven 本地历史

说明：

1. PositionDriven 的核心调度完全在 manager 中
2. 受影响对象在 PositionDriven 模式下不再靠自己的自然 `FixedUpdate()` 自驱动时间相关状态

#### `TimeRewindManager`

职责：

1. 只负责 `Shift` 显式回溯
2. 维护 `IRewindable` 注册表
3. 普通时间下记录 `Shift` 历史
4. `Shift` 时执行 `StepBackward()` / `StepForward()`

说明：

1. `TimeRewindManager` 不负责 PositionDriven 的位移量缩放逻辑
2. 它与 `PositionDrivenTimelineManager` 是两套独立系统

#### `IRewindable`

职责：

1. 给 `Shift` 用
2. 提供：
   - `CaptureSnapshot()`
   - `StepBackward()`
   - `StepForward()`

#### `IPositionDrivenRewindable`

职责：

1. 给 PositionDriven 用
2. 提供：
   - `SimulatePositionDrivenForward(float deltaSeconds)`
   - `CapturePositionDrivenSnapshot()`
   - `StepPositionDrivenBackward()`
   - `ResetPositionDrivenHistoryToCurrentState()`

说明：

1. 不是所有 `IRewindable` 都必须实现 `IPositionDrivenRewindable`
2. 只有显式接入 PositionDriven 的对象才需要实现这套接口

### 2. 对象关系图

```text
PlayerController
    -> 真实移动
    -> PositionDrivenTimeDriver 读到 deltaX
    -> PositionDrivenTimelineManager 把 deltaX 换成 timelineDeltaSeconds
    -> manager 遍历 IPositionDrivenRewindable
    -> 各对象执行 forward / backward
    -> 各对象更新自己的位置 / 状态 / 生成器进度 / 生命周期
```

### 3. PositionDriven 开启且没有按 Shift 时的每帧顺序

```text
FixedUpdate Frame Begin
|
|-- 1. PlayerController.FixedUpdate()
|      - 玩家正常移动
|      - 玩家位置发生变化
|
|-- 2. PositionDrivenTimeDriver.FixedUpdate()
|      - currentX = player.position.x
|      - LastFixedDeltaX = currentX - previousX
|      - previousX = currentX
|
|-- 3. PositionDrivenTimelineManager.FixedUpdate()
|      - 如果 Shift 激活: return
|      - timelineDeltaSeconds = LastFixedDeltaX * timelineSecondsPerWorldUnit
|      - accumulator += timelineDeltaSeconds
|
|      - while (accumulator >= substepSeconds)
|            for each rewindable:
|                rewindable.SimulatePositionDrivenForward(substepSeconds)
|            for each rewindable:
|                rewindable.CapturePositionDrivenSnapshot()
|            accumulator -= substepSeconds
|
|      - while (accumulator <= -substepSeconds)
|            for each rewindable:
|                rewindable.StepPositionDrivenBackward()
|            accumulator += substepSeconds
|
|-- 4. 各 PositionDriven 对象自己的 FixedUpdate()/Update()
|      - 发现自己正被 PositionDriven 接管
|      - 不再自驱动时间相关状态
|      - return
|
|-- 5. TimeRewindManager.FixedUpdate()
|      - 当前没按 Shift
|      - 继续记录 Shift 历史
|      - 记录的是 PositionDriven 已经改写后的当前世界状态
|
FixedUpdate Frame End
```

### 4. PositionDriven 未开启时的每帧顺序

```text
FixedUpdate Frame Begin
|
|-- 1. PlayerController.FixedUpdate()
|      - 正常移动
|
|-- 2. EnemyPatrol.FixedUpdate()
|      - 自己跑巡逻逻辑
|
|-- 3. CloudPlatform.FixedUpdate()
|      - 自己跑生命周期和位移
|
|-- 4. ProjectileCannonSpawner.Update()/FixedUpdate()
|      - 自己跑计时器和发射
|
|-- 5. TimeRewindManager.FixedUpdate()
|      - 记录 Shift 历史
|
FixedUpdate Frame End
```

### 5. Shift 激活时的每帧顺序

```text
FixedUpdate Frame Begin
|
|-- 1. PlayerController / 世界对象自身逻辑
|      - 因 TimeRewindManager.IsRewindingFor(...) 被停住或交出控制
|
|-- 2. PositionDrivenTimelineManager.FixedUpdate()
|      - 检测到 Shift 激活
|      - 不 forward
|      - 不 backward
|      - 不 capture PositionDriven history
|      - return
|
|-- 3. TimeRewindManager.FixedUpdate()
|      - 统一执行 StepBackward / StepForward
|
FixedUpdate Frame End
```

### 6. Shift 结束后的恢复顺序

```text
下一帧 PositionDrivenTimelineManager.FixedUpdate()
|
|-- 检测 wasShiftActiveLastStep == true
|-- foreach rewindable:
|      ResetPositionDrivenHistoryToCurrentState()
|-- accumulator = 0
|-- 重新开始读取玩家新的 deltaX
|-- 从当前状态建立新的 PositionDriven 本地历史
```

### 7. manager 主循环伪代码

```csharp
void FixedUpdate()
{
    if (TimeRewindManager.Instance != null &&
        TimeRewindManager.Instance.IsRewinding)
    {
        wasShiftActiveLastStep = true;
        return;
    }

    if (wasShiftActiveLastStep)
    {
        RebuildLocalHistoryFromCurrentState();
        accumulator = 0f;
        wasShiftActiveLastStep = false;
    }

    float playerDeltaX = driver.LastFixedDeltaX;
    float timelineDeltaSeconds = playerDeltaX * timelineSecondsPerWorldUnit;
    accumulator += timelineDeltaSeconds;

    int forwardSteps = 0;
    while (accumulator >= substepSeconds && forwardSteps < maxForwardSteps)
    {
        foreach (var rewindable in rewindables)
        {
            rewindable.SimulatePositionDrivenForward(substepSeconds);
        }

        foreach (var rewindable in rewindables)
        {
            rewindable.CapturePositionDrivenSnapshot();
        }

        accumulator -= substepSeconds;
        forwardSteps++;
    }

    int backwardSteps = 0;
    while (accumulator <= -substepSeconds && backwardSteps < maxBackwardSteps)
    {
        foreach (var rewindable in rewindables)
        {
            rewindable.StepPositionDrivenBackward();
        }

        accumulator += substepSeconds;
        backwardSteps++;
    }
}
```

## 二、EnemyPatrol + ProjectileCannonSpawner 双对象并行示意

### 1. 目标

这一部分用于解释：在同一帧中，连续运动对象和计时/生成器对象是如何被 `PositionDrivenTimelineManager` 用同一组 substep 并行驱动的。

示例对象：

1. `EnemyPatrol`
2. `ProjectileCannonSpawner`

### 2. 两类对象在 PositionDriven 下的职责差异

#### `EnemyPatrol`

forward tick 主要推进：

1. 敌人巡逻位移
2. 朝向变化
3. 速度状态

backward tick 主要恢复：

1. 旧位置
2. 旧朝向
3. 旧速度

#### `ProjectileCannonSpawner`

forward tick 主要推进：

1. 发射周期计时器
2. 前摇状态
3. 是否触发发射
4. 炮弹生成

backward tick 主要恢复：

1. 旧计时器
2. 旧已发射状态
3. 旧炮弹数量

### 3. 同一帧的并行调用顺序

假设这一帧：

1. 玩家右移 `2.0` 世界单位
2. `timelineSecondsPerWorldUnit = 0.1`
3. `timelineDeltaSeconds = 0.2`
4. `substepSeconds = 0.02`

那么这一帧 manager 需要执行 10 个 forward substep。

调用顺序如下：

```text
Frame N
|
|-- PlayerController.FixedUpdate()
|     玩家正常向右移动 2.0 单位
|
|-- PositionDrivenTimeDriver.FixedUpdate()
|     LastFixedDeltaX = +2.0
|
|-- PositionDrivenTimelineManager.FixedUpdate()
|     timelineDeltaSeconds = 2.0 * 0.1 = +0.2
|     accumulator += 0.2
|
|     Forward Substep #1
|       -> EnemyPatrol.SimulatePositionDrivenForward(0.02)
|       -> ProjectileCannonSpawner.SimulatePositionDrivenForward(0.02)
|       -> EnemyPatrol.CapturePositionDrivenSnapshot()
|       -> ProjectileCannonSpawner.CapturePositionDrivenSnapshot()
|
|     Forward Substep #2
|       -> EnemyPatrol.SimulatePositionDrivenForward(0.02)
|       -> ProjectileCannonSpawner.SimulatePositionDrivenForward(0.02)
|       -> EnemyPatrol.CapturePositionDrivenSnapshot()
|       -> ProjectileCannonSpawner.CapturePositionDrivenSnapshot()
|
|     ...
|
|     Forward Substep #10
|       -> EnemyPatrol.SimulatePositionDrivenForward(0.02)
|       -> ProjectileCannonSpawner.SimulatePositionDrivenForward(0.02)
|       -> EnemyPatrol.CapturePositionDrivenSnapshot()
|       -> ProjectileCannonSpawner.CapturePositionDrivenSnapshot()
|
|-- EnemyPatrol.FixedUpdate()
|     发现当前由 PositionDriven 接管
|     return
|
|-- ProjectileCannonSpawner.Update()/FixedUpdate()
|     发现当前由 PositionDriven 接管
|     return
|
|-- TimeRewindManager.FixedUpdate()
|     记录 Shift 历史
```

### 4. manager 的 forward 调度伪代码

```csharp
private void RunForwardSubsteps()
{
    var executed = 0;

    while (timelineDeltaAccumulatorSeconds >= positionDrivenSubstepSeconds &&
           executed < maxForwardSubstepsPerFixedStep)
    {
        for (var i = 0; i < rewindables.Count; i++)
        {
            rewindables[i].SimulatePositionDrivenForward(positionDrivenSubstepSeconds);
        }

        for (var i = 0; i < rewindables.Count; i++)
        {
            rewindables[i].CapturePositionDrivenSnapshot();
        }

        timelineDeltaAccumulatorSeconds -= positionDrivenSubstepSeconds;
        executed++;
    }
}
```

这里 `rewindables` 中会同时有：

1. `EnemyPatrol`
2. `ProjectileCannonSpawner`

所以这两个对象是在同一个 substep 节奏里一起推进的。

### 5. EnemyPatrol 在一个 substep 里做什么

它属于连续运动对象。

一个 `substep` 内主要执行：

1. 检查自身是否可参与 forward 模拟
2. 检查地面支撑
3. 检查前方阻挡和是否需要转向
4. 计算水平速度
5. 用 `velocity * deltaSeconds` 计算本小步位移
6. 立即把位置推进

伪代码：

```csharp
public void SimulatePositionDrivenForward(float deltaSeconds)
{
    if (!TryPrepareForForwardSimulation())
    {
        return;
    }

    var velocity = body.linearVelocity;
    var hasGroundMovementSupport = HasGroundMovementSupport();

    if (hasGroundMovementSupport)
    {
        ResolveFacingAndGroundedHorizontalVelocity(ref velocity);
    }

    IntegrateForwardStep(ref velocity, hasGroundMovementSupport, deltaSeconds);
    hadGroundMovementSupportLastFrame = hasGroundMovementSupport;
}
```

位移积分示意：

```csharp
private void IntegrateForwardStep(
    ref Vector2 velocity,
    bool hasGroundMovementSupport,
    float deltaSeconds)
{
    if (hasGroundMovementSupport && velocity.y < 0f)
    {
        velocity.y = 0f;
    }
    else if (!hasGroundMovementSupport)
    {
        velocity += Physics2D.gravity * body.gravityScale * deltaSeconds;
    }

    var displacement = velocity * deltaSeconds;
    body.position += displacement;
    body.linearVelocity = velocity;
}
```

如果敌人速度是 `2.5 units/s`，那么每个 `0.02s` substep 位移就是：

```text
2.5 * 0.02 = 0.05 单位
```

如果这一帧跑 10 个 substep，总共前进：

```text
0.05 * 10 = 0.5 单位
```

### 6. ProjectileCannonSpawner 在一个 substep 里做什么

它属于计时/生成器对象。

一个 `substep` 内主要执行：

1. 清理无效炮弹引用
2. 推进 `cycleElapsedTime`
3. 检查是否进入前摇
4. 检查是否到达发射阈值
5. 若达到阈值，则生成炮弹并重置周期

伪代码：

```csharp
public void SimulatePositionDrivenForward(float deltaSeconds)
{
    CleanupSpawnedProjectiles();

    if (projectilePrefab == null || muzzleTransform == null)
    {
        return;
    }

    AdvanceShotCycle(deltaSeconds);
}
```

说明：

1. `ProjectileCannonSpawner` 当前本身已有 `AdvanceShotCycle(float deltaTime)` 这类计时推进函数
2. PositionDriven 的 forward tick 可以直接复用这条“按时间推进内部状态”的能力

### 7. 双对象并行的具体数值示例

假设：

1. 玩家本帧右移 `2.0`
2. `timelineSecondsPerWorldUnit = 0.1`
3. 所以世界前进 `0.2s`
4. `substep = 0.02s`
5. 敌人速度 `2.5 units/s`
6. 大炮 `spawnInterval = 2.0s`
7. 当前大炮 `cycleElapsedTime = 1.85s`

那么这一帧会发生：

```text
Manager 算出要跑 10 个 forward substep

Substep #1
  EnemyPatrol 前进 0.05
  Cannon cycleElapsedTime: 1.85 -> 1.87

Substep #2
  EnemyPatrol 再前进 0.05
  Cannon cycleElapsedTime: 1.87 -> 1.89

Substep #3
  EnemyPatrol 再前进 0.05
  Cannon cycleElapsedTime: 1.89 -> 1.91

...

Substep #8
  EnemyPatrol 累计前进 0.40
  Cannon cycleElapsedTime: 1.99 -> 2.00
  触发 SpawnProjectile()
  hasFiredAtLeastOnce = true
  cycleElapsedTime 重置为 0

Substep #9
  EnemyPatrol 累计前进 0.45
  Cannon 新周期: 0.00 -> 0.02

Substep #10
  EnemyPatrol 累计前进 0.50
  Cannon 新周期: 0.02 -> 0.04
```

结论：

1. 敌人推进的是空间位置
2. 发射器推进的是内部时间与发射事件
3. 它们都由同一个 manager、按同一组 substep 一起推进

### 8. 为什么两者都必须停止自驱动

如果 PositionDriven 启用后，它们仍然继续跑自己的自然更新，再加上 manager 额外驱动，就会变成双重推进。

因此 PositionDriven 启用时，两者都应在原自然更新入口中短路：

```csharp
private void FixedUpdate()
{
    if (PositionDrivenTimelineManager.Instance != null &&
        PositionDrivenTimelineManager.Instance.IsDriving(this))
    {
        return;
    }

    SimulateNaturalFixedStep(Time.fixedDeltaTime);
}
```

对 `ProjectileCannonSpawner` 也是同理：

```csharp
private void Update()
{
    if (PositionDrivenTimelineManager.Instance != null &&
        PositionDrivenTimelineManager.Instance.IsDriving(this))
    {
        return;
    }

    AdvanceShotCycle(Time.deltaTime);
}
```

### 9. Backward 时的并行行为

当 manager 判定 accumulator 需要回退时：

```csharp
while (timelineDeltaAccumulatorSeconds <= -positionDrivenSubstepSeconds)
{
    for (var i = 0; i < rewindables.Count; i++)
    {
        rewindables[i].StepPositionDrivenBackward();
    }

    timelineDeltaAccumulatorSeconds += positionDrivenSubstepSeconds;
}
```

结果：

1. `EnemyPatrol` 回到旧的位置、旧速度、旧朝向
2. `ProjectileCannonSpawner` 回到旧的 `cycleElapsedTime`、旧的 `SpawnedProjectileCount`

这样可以保证它们沿着同一条 PositionDriven 本地历史倒退，不会彼此错位。

## 三、简化记忆版

如果未来只记一句话，应该记这句：

```text
玩家位移
  -> driver 产出 deltaX
  -> manager 把 deltaX 换成世界时间增量
  -> manager 拆成多个 fixed substep
  -> manager 统一驱动所有 IPositionDrivenRewindable 前进或回退
  -> PositionDriven 对象自身不再自驱动时间相关状态
```

如果未来只记 `EnemyPatrol + ProjectileCannonSpawner` 这一组示例，应该记这句：

```text
同一帧里，EnemyPatrol 推进空间位置，ProjectileCannonSpawner 推进内部计时器，
两者都由同一个 PositionDrivenTimelineManager 按同一组 substep 一起驱动。
```
