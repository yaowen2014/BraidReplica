# EnemyPatrol Shared Forward Simulation Design

## 目的

这份文档用于说明 `EnemyPatrol` 的一次局部结构重构方向：

1. 消除 `SimulateNaturalFixedStep()` 与 `SimulatePositionDrivenForward(float deltaSeconds)` 的重复
2. 让敌人的“前进一步行为决策”只维护一份
3. 保留普通模式与 PositionDriven 模式在“结果落地方式”上的差异

这份文档不是要把 `EnemyPatrol` 彻底改成纯业务层 `transform.position` 驱动，而是要在不推翻当前物理依赖的前提下，抽出共享模拟核心。

## 背景问题

当前 `EnemyPatrol` 有两条前进路径：

1. 普通模式：`FixedUpdate()` -> `SimulateNaturalFixedStep()`
2. PositionDriven 模式：`PositionDrivenTimelineManager` -> `SimulatePositionDrivenForward(deltaSeconds)`

这两条路径都在做相似的事情：

1. 检查对象是否可模拟
2. 判断地面支撑状态
3. 判断前方阻挡 / 平台边缘
4. 必要时掉头
5. 计算水平速度
6. 推进敌人的移动状态

因此存在明显重复：

1. 如果未来调整敌人的巡逻逻辑，容易漏改其中一条路径
2. 普通模式和 PositionDriven 模式的行为更容易出现偏差

## 设计目标

本次重构目标是：

1. 把“敌人这一小步该如何运动”的决策逻辑收敛到一个共享核心
2. 普通模式继续使用 Unity2D 的 `Rigidbody2D.linearVelocity` 推进
3. PositionDriven 模式继续使用手动 substep 推进，同时保留正常 collision 回调
4. 避免把本次重构扩大成“EnemyPatrol 全面脱离物理系统”的架构翻修

## 非目标

本次方案明确不做以下事情：

1. 不把普通模式改成纯 `transform.position` 驱动
2. 不重写敌人与玩家、地形、平台之间的碰撞模型
3. 不重做 `Launch` / 空中重力 / 击飞 的整体物理语义
4. 不抽成全项目统一的移动框架

## 设计原则

核心原则只有一句：

**共享“前进一步的行为决策”，但不强行共享“如何把这一步写入物理对象”。**

也就是说：

1. 巡逻规则、掉头规则、平台边缘规则、水平速度计算规则，只保留一份
2. 普通模式和 PositionDriven 模式，分别保留自己的落地方式

## 推荐结构

建议把当前实现拆成三层。

### 1. 行为决策层

这一层只负责回答：

1. 这一小步是否允许推进
2. 当前应朝哪个方向
3. 是否需要掉头
4. 是否有地面支撑
5. 当前目标速度是多少
6. 是否需要应用重力
7. 这一小步的位移增量应该是多少

可以抽成一个共享方法，例如：

```csharp
private ForwardStepResult EvaluateForwardStep(
    Vector2 currentVelocity,
    float deltaSeconds)
```

`ForwardStepResult` 可以包含：

```csharp
private struct ForwardStepResult
{
    public bool ShouldAdvance;
    public bool HasGroundSupport;
    public bool ShouldUseGroundPatrol;
    public Vector2 Velocity;
    public Vector2 Displacement;
}
```

这里的关键点是：

1. 这层可以修改 `facingDirection`
2. 这层可以复用 `ResolveFacingAndGroundedHorizontalVelocity`
3. 这层统一处理重力累加、水平速度计算与 `Displacement = Velocity * deltaSeconds`
4. 但这层不直接写 `body.linearVelocity`
5. 也不直接写 `body.position` / `transform.position`
6. 也不直接修改 `body.simulated` / `body.bodyType`

为了避免普通模式和 PositionDriven 模式读取到不同的 `Rigidbody2D` 实时状态，建议额外维护一份共享的“逻辑速度状态”，例如：

```csharp
private Vector2 simulatedVelocity;
```

约束：

1. `EvaluateForwardStep(...)` 的 `currentVelocity` 输入优先来自 `simulatedVelocity`
2. `Launch` / 回溯快照恢复 / 暂停恢复 时都要同步这份状态
3. 不要让 PositionDriven 路径重新依赖 `body.linearVelocity` 作为唯一真值

### 2. 普通模式应用层

这一层负责把同样的决策结果应用到 Unity 正常物理流程中。

例如：

```csharp
private void ApplyNaturalForwardStep(in ForwardStepResult step)
```

职责：

1. 恢复/保持 `body.simulated = true`
2. 保持 `Rigidbody2D` 的普通运行配置，例如 `bodyType = Dynamic`
3. 恢复正常 `gravityScale`
4. 把速度写入 `body.linearVelocity`
5. 把其他运行态字段同步回当前对象

这一层不手动积分位置，仍交给 Unity2D 物理系统推进。

### 3. PositionDriven 应用层

这一层负责把同样的决策结果应用到手动 substep 里。

例如：

```csharp
private void ApplyPositionDrivenForwardStep(in ForwardStepResult step)
```

职责：

1. 切换到脚本主导的刚体配置：
   `body.bodyType = RigidbodyType2D.Kinematic`
2. 开启 `body.useFullKinematicContacts = true`，以保留和玩家之间的 `OnCollisionEnter2D` / `OnCollisionStay2D`
3. 保持 `body.simulated = true`
4. 关闭自动重力影响，例如 `body.gravityScale = 0f`
5. 手动写入位置
6. 手动同步 `body.position` 与 `transform.position`
7. 同步 `body.linearVelocity` 作为调试/状态暴露值

这一层不依赖“只写一次速度，等 Unity 下一物理步自动推进”，而是显式使用共享层给出的 `Displacement`。

这样做的目的不是把 `EnemyPatrol` 改成纯 transform 驱动，而是让 PositionDriven 路径的 `Rigidbody2D` 语义和“脚本主导运动”保持一致：

1. 普通模式：`Dynamic`，由 Unity2D 物理主导位置推进
2. PositionDriven 模式：`Kinematic`，由脚本主导位置推进，但仍保留碰撞接触回调

## 外层入口如何组织

重构后，推荐结构如下：

```csharp
private void SimulateNaturalFixedStep()
{
    var step = EvaluateForwardStep(simulatedVelocity, Time.fixedDeltaTime);
    if (!step.ShouldAdvance)
    {
        ApplyTimeControlPauseState();
        return;
    }

    ApplyNaturalForwardStep(step);
}

public void SimulatePositionDrivenForward(float deltaSeconds)
{
    var step = EvaluateForwardStep(simulatedVelocity, deltaSeconds);
    if (!step.ShouldAdvance)
    {
        ApplyTimeControlPauseState();
        return;
    }

    ApplyPositionDrivenForwardStep(step);
}
```

这样会得到两个好处：

1. 敌人行为规则只维护一份
2. 普通模式和 PositionDriven 模式的差异仅保留在应用层

## 为什么不直接让 SimulateNaturalFixedStep 调 SimulatePositionDrivenForward(Time.fixedDeltaTime)

表面上看，`SimulateNaturalFixedStep()` 似乎只是 `deltaSeconds = Time.fixedDeltaTime` 的特殊情况。  
但对当前项目来说，二者不能简单等价，原因在于“落地方式不同”。

### 普通模式

普通模式当前依赖：

1. `body.simulated = true`
2. `body.bodyType = Dynamic`
3. `body.linearVelocity = velocity`
4. Unity2D 在后续物理步中推进位置和处理碰撞

### PositionDriven 模式

PositionDriven 模式当前依赖：

1. 同一 `FixedUpdate` 内可能执行多个 substep
2. 需要保留 `OnCollisionEnter2D` 这类 collision 回调，否则踩头等逻辑会失效
3. 不能继续使用“Dynamic 刚体自动积分 + 手动改 `body.position`”的混合语义
4. 更适合切到 `Kinematic + useFullKinematicContacts = true`
5. 必须显式手动推进位置
6. 必须自己维护 `transform.position` 与 `body.position` 一致性

因此：

1. `EvaluateForwardStep(deltaSeconds)` 可以共享
2. 但 `ApplyNaturalForwardStep(...)` 和 `ApplyPositionDrivenForwardStep(...)` 不能简单合并成一个实现

## 为什么 PositionDriven 不继续使用 Dynamic 刚体

如果 PositionDriven 模式下保持：

1. `body.simulated = true`
2. `body.bodyType = Dynamic`
3. 同时又在 substep 中手动写 `body.position`

那会把两种语义混在一起：

1. 脚本已经手动决定了这一步的位置结果
2. Unity2D 仍会把这个对象当作 Dynamic 刚体处理

这会带来两个问题：

1. 普通巡逻、平台支撑、接地判断更容易和真实逻辑速度漂移
2. 修复了 collision 回调后，运动语义仍可能异常

因此更合理的边界是：

1. 普通模式保留 `Dynamic`
2. PositionDriven 模式改为 `Kinematic + useFullKinematicContacts = true`
3. 两边共用同一个 `EvaluateForwardStep(...)`
4. 差异只保留在 Rigidbody 应用层

## 风险控制

本方案的主要优点是降低重复，但仍要注意两个风险：

### 1. 不要让 EvaluateForwardStep 混入具体物理落地细节

如果在 `EvaluateForwardStep` 里直接修改：

1. `body.position`
2. `transform.position`
3. `body.simulated`
4. `body.bodyType`

那共享层会再次和应用层耦合，失去抽象意义。

### 2. 不要顺手把 EnemyPatrol 变成纯 transform 驱动

当前 `EnemyPatrol` 仍然依赖：

1. `Rigidbody2D`
2. `Collider2D`
3. `GroundConnectivity2D`
4. `PlatformRider2D`
5. 玩家与敌人的碰撞事件

所以本次重构应止步于：

1. 共享行为决策
2. 分离落地方式

不应扩大成完整运动架构重做。

### 3. 不要让普通模式和 PositionDriven 模式读取不同的“真实速度”

如果普通模式从 `body.linearVelocity` 读速度，而 PositionDriven 模式从另一套临时值读速度，就会逐渐产生行为漂移。

因此需要：

1. 明确一份共享的逻辑速度状态，例如 `simulatedVelocity`
2. 两条路径都以它作为 `EvaluateForwardStep(...)` 的输入
3. 每次应用完 step 结果后，同步写回这份状态
4. 只有在普通模式应用层里，才把它映射到 `body.linearVelocity`

## 建议实施顺序

1. 先定义 `ForwardStepResult`
2. 引入共享逻辑速度状态，例如 `simulatedVelocity`
3. 把当前的“是否可推进 + 地面支撑 + 掉头 + 速度计算 + 重力累加”提炼到 `EvaluateForwardStep(currentVelocity, deltaSeconds)`
4. 保留自然模式原有 `body.linearVelocity` 路径，但只通过 `ApplyNaturalForwardStep(...)` 落地
5. PositionDriven 路径改为 `Kinematic + useFullKinematicContacts = true`
6. PositionDriven 继续使用手动积分路径，但只通过 `ApplyPositionDrivenForwardStep(...)` 落地
7. 修正 PositionDriven 路径中的位置同步问题，确保 `transform.position` 与 `body.position` 一致
8. 统一 `Launch` / 回溯快照恢复 / Pause / Resume 对 `simulatedVelocity` 的同步
9. 回归验证普通巡逻、PositionDriven 前进、PositionDriven 回退、踩头、Shift freeze

## 结论

`EnemyPatrol` 当前最合理的重构方向，不是把普通模式也改成纯手动位移，也不是在 PositionDriven 下继续使用“Dynamic 自动积分 + 手动改位置”的混合语义，而是：

1. 抽出共享的“前进一步行为决策层”
2. 保留普通模式 `Dynamic + linearVelocity` 的应用层
3. 把 PositionDriven 模式明确成 `Kinematic + useFullKinematicContacts + 手动位移` 的应用层

这样既能解决重复问题，也不会把当前系统推入一次大范围物理语义重构。
