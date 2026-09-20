# ScriptDrivenPhysicsSubstep2D Design

## 目的

这份文档定义一套“保留 Unity2D 物理碰撞系统，但改由业务层控制世界时间推进节奏”的方案。

这套方案的核心思想是：

1. `Rigidbody2D.simulated = true`
2. 仍然使用 Unity2D 做碰撞、触发与接触求解
3. 不再完全依赖默认按真实时间自动推进的物理节奏
4. 改成由业务层决定每帧要推进多少个 fixed substep

这套方案主要用于支持：

1. 普通时间推进
2. PositionDriven 按玩家位移量控制时间推进量
3. 保留玩家与敌人、平台、触发器之间的正常碰撞语义

## 一、核心结论

这套方案不是：

1. 直接手动修改 `transform.position`
2. 或完全自己做碰撞系统

而是：

1. 业务层决定“世界前进多少时间”
2. 对象在每个 substep 前表达自己的运动意图
3. Unity2D 在每个 substep 中继续负责真实碰撞与触发计算

这意味着：

1. 时间推进方式由业务层控制
2. 碰撞系统仍然由引擎负责

## 二、为什么需要这套方案

当前项目同时存在两类特殊时间模式：

1. `Shift` 时间回溯
2. PositionDriven 按玩家水平位移驱动世界时间

如果直接把需要特殊时间控制的对象设为 `simulated = false`，会带来问题：

1. Collider 不再参与物理模拟
2. `OnCollisionEnter2D` / `OnTriggerEnter2D` 不再可靠
3. 玩家与敌人、平台、拾取物、触发区的交互语义会被破坏

相比之下，`simulated = true + substep` 的方案保留了：

1. 物理碰撞
2. Trigger 事件
3. 平台支撑
4. 现有大量基于物理的 gameplay 交互

## 三、方案定位

这套方案的定位是：

**Script-Driven Time Stepping + Engine-Driven Collision Resolution**

即：

1. 时间步长由脚本控制
2. 碰撞求解由引擎控制

它不是全手动 gameplay simulation，也不是纯默认自动物理。

## 四、核心机制

### 1. 保持 `simulated = true`

所有需要保留正常碰撞/触发语义的对象，继续让它们参与 Unity2D 物理模拟：

1. 玩家
2. 敌人
3. 炮弹
4. 平台
5. trigger 区

这样可以继续依赖：

1. `OnCollisionEnter2D`
2. `OnCollisionStay2D`
3. `OnTriggerEnter2D`
4. `OnTriggerStay2D`

### 2. 业务层控制 substep

不再把“世界每帧只推进一次 `FixedUpdate`”当作硬规则。  
改成：

1. 根据当前模式决定这一帧应推进多少世界时间
2. 将这段世界时间拆成多个固定 substep
3. 每个 substep 先准备对象运动，再调用物理模拟一步

### 3. 每个 substep 的统一流程

每个 substep 的标准流程为：

1. 所有对象准备这一步的运动意图
2. 写入 `linearVelocity` / `MovePosition` / 必要状态
3. 调用一次 `Physics2D.Simulate(substepSeconds)`
4. 所有对象读取这一步的结果
5. 记录 rewind / PositionDriven 快照

## 五、与 Unity 官方能力的关系

### 1. `Physics2D.Simulate`

Unity 官方提供 `Physics2D.Simulate(step)` 来手动推进 2D 物理。  
文档说明：

1. 它会执行一次 physics step
2. 建议使用固定步长以获得更稳定和更可预测的结果
3. 调用 `Simulate` 本身不会替代 `FixedUpdate`

来源：

1. [`Physics2D.Simulate`](https://docs.unity3d.com/ScriptReference/Physics2D.Simulate.html)

### 2. `Rigidbody2D.MovePosition`

对于平台、脚本驱动体等更适合位置驱动的对象，可以使用 `MovePosition`。  
Unity 官方文档说明：

1. `MovePosition` 会在下一次 physics update 中把刚体移动到指定位置
2. colliders 会按正常方式产生碰撞和触发反应
3. 该接口更适合 kinematic rigidbody

来源：

1. [`Rigidbody2D.MovePosition`](https://docs.unity3d.com/ScriptReference/Rigidbody2D.MovePosition.html)

## 六、适用对象分类

### 1. Dynamic 角色/敌人/受重力物体

这类对象更适合：

1. 使用 `linearVelocity`
2. 保持受重力和物理接触影响

例如：

1. `PlayerController`
2. `EnemyPatrol`
3. `CannonProjectile`（如果仍想保留一定的物理接触语义）

### 2. Kinematic 平台/脚本驱动体

这类对象更适合：

1. 使用 `MovePosition`
2. 由业务层明确给出每个 substep 的目标位移

例如：

1. `CloudPlatform`
2. `SolidMovingPlatform`
3. 其他固定路径或脚本路径移动对象

### 3. Trigger / 传感器对象

这类对象通常继续保留在物理系统中，但本身不承担动力学职责：

1. `KeyPickup`
2. `ClimbableZone`
3. `DeadlySurface`
4. 门、机关感应区

## 七、普通模式如何推进

普通模式下，世界时间与真实时间一致。

推荐做法：

1. 每个固定步只推进一个 `Time.fixedDeltaTime`
2. 统一走脚本 world step

例如：

```csharp
StepForward(Time.fixedDeltaTime);
```

这样普通模式和 PositionDriven 模式就共享同一条正向推进链路。

## 八、PositionDriven 如何推进

### 1. 位移量映射时间推进量

由 PositionDriven manager 计算：

```csharp
timelineDeltaSeconds = playerDeltaX * timelineSecondsPerWorldUnit;
```

### 2. accumulator 拆分 substep

```csharp
accumulator += timelineDeltaSeconds;

while (accumulator >= substepSeconds)
{
    StepForward(substepSeconds);
    accumulator -= substepSeconds;
}
```

### 3. 效果

如果玩家在同样真实时间内右移更多：

1. `timelineDeltaSeconds` 更大
2. 该帧执行的 forward substep 更多
3. 敌人、平台、炮弹等对象都会被推进更多

这就满足：

1. 玩家水平位移量越大，世界正向推进越多

## 九、每个 substep 的建议流程

建议建立统一的 world step：

```text
Substep Begin
|
|-- 1. 所有对象 PrepareSubstep(dt)
|      - 角色写入 desired velocity
|      - 平台写入 MovePosition target
|      - 需要暂停的对象写入零速度
|
|-- 2. Physics2D.Simulate(dt)
|      - Unity2D 处理碰撞 / trigger / 接触
|
|-- 3. 所有对象 AfterSubstep(dt)
|      - 读取结果
|      - 更新业务状态
|      - 记录 snapshot
|
Substep End
```

## 十、建议接口

建议新增一层统一对象协议：

```csharp
public interface ISubstepDrivenBody2D
{
    void PrepareSubstep(float deltaSeconds);
    void AfterSubstep(float deltaSeconds);
}
```

建议新增 world stepper：

```csharp
public sealed class GameplayWorldStepper2D : MonoBehaviour
{
    public void Register(ISubstepDrivenBody2D body);
    public void Unregister(ISubstepDrivenBody2D body);
    public void StepForward(float totalDeltaSeconds);
}
```

## 十一、示例主循环

```csharp
public void StepForward(float totalDeltaSeconds)
{
    accumulator += totalDeltaSeconds;

    while (accumulator >= substepSeconds)
    {
        for (int i = 0; i < bodies.Count; i++)
        {
            bodies[i].PrepareSubstep(substepSeconds);
        }

        Physics2D.Simulate(substepSeconds);

        for (int i = 0; i < bodies.Count; i++)
        {
            bodies[i].AfterSubstep(substepSeconds);
        }

        accumulator -= substepSeconds;
    }
}
```

## 十二、与 Rewind 的关系

### 1. Forward

正向时间推进时：

1. 跑 script-driven substep
2. 每个 substep 中让 Unity2D 真实模拟碰撞

### 2. Backward

回溯不建议使用 `Physics2D.Simulate` 来反向推物理。  
应直接恢复快照：

1. `StepBackward()` / `ApplySnapshot()`
2. 不生成新的 forward gameplay 副作用
3. 不触发新的“踩敌人 / 捡钥匙 / 开门”逻辑

因此：

1. forward 是模拟
2. backward 是回放

## 十三、优势

### 1. 保留碰撞与触发语义

相比 `simulated = false`，这套方案最大的优势是：

1. 玩家和敌人还能正常碰撞
2. 平台支撑还能依赖现有物理语义
3. trigger 区仍可继续工作

### 2. 不需要重建完整手动碰撞系统

你不需要自己维护：

1. contact set
2. enter/stay/exit diff
3. swept collision / overlap 框架

### 3. 普通模式与 PositionDriven forward 更容易统一

你可以让：

1. 普通模式：每帧固定 1 个 substep
2. PositionDriven：每帧 0~N 个 substep

从而共享一条 forward world step 链路。

## 十四、代价与风险

### 1. 需要接管世界步进调度

你需要自己决定：

1. 每帧推进多少 substep
2. 每步谁先写运动意图
3. 谁在 substep 后读结果

### 2. 同一帧多次 `Simulate` 会增加开销

PositionDriven 下，如果玩家位移很大：

1. 一帧可能跑多个 substep
2. 对应地也会执行多次物理模拟

### 3. 需要严格统一调度入口

不能让：

1. 一部分对象继续走默认自动物理
2. 一部分对象走脚本 substep

否则时序会混乱。

### 4. 不适合 backward 物理反向求解

这套方案只推荐用于 forward。  
backward 继续使用 snapshot 回放。

## 十五、推荐实施顺序

### Phase 1. 建立 world stepper 骨架

实现：

1. `GameplayWorldStepper2D`
2. `ISubstepDrivenBody2D`
3. 最小 substep 调度闭环

### Phase 2. 接入 Player + Enemy + Ground

验证：

1. 玩家碰敌人
2. 玩家踩敌人
3. 地面阻挡
4. PositionDriven forward 时敌人仍可正常碰撞

### Phase 3. 接入 trigger 区

验证：

1. 钥匙拾取
2. 门交互
3. 死亡区
4. 攀爬区

### Phase 4. 接入平台与脚本驱动体

验证：

1. `MovePosition` 路径
2. 平台附着
3. 云平台 / 移动平台

### Phase 5. 接入 PositionDriven world scheduler

验证：

1. `playerDeltaX -> 多 substep`
2. 世界推进量与玩家位移量成比例

### Phase 6. 接入 Rewind backward

验证：

1. backward 只走快照
2. forward 恢复后重新回到 script-driven physics step

## 十六、结论

`simulated=true + substep` 的本质是：

1. 保留 Unity2D 作为碰撞真源
2. 将“世界推进多少时间”从默认真实时间切换为业务层控制

这套方案特别适合：

1. 需要 PositionDriven 这种非常规时间推进方式
2. 同时又不想失去玩家、敌人、平台、trigger 的正常碰撞语义

它不是最彻底的架构重做，但在复杂度、风险和可维护性之间，是一条比“全手动碰撞系统”更稳的中间路线。
