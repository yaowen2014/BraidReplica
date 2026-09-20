# ManualGameplaySimulation2D Design

## 目的

这份文档定义一套完全由业务逻辑接管的 2D gameplay simulation 方案，用于替代当前对 Unity2D 自动物理碰撞/触发回调的依赖。

这套方案的目标是支持：

1. 正常时间推进
2. `Shift` 时间回溯
3. PositionDriven 前进 / 暂停 / 回退
4. 自定义碰撞
5. 自定义触发器
6. 自定义 `Enter / Stay / Exit` 回调

该方案默认接受以下前提：

1. `Rigidbody2D.simulated` 不再作为 gameplay 正常碰撞的真源
2. gameplay 动态对象的运动、碰撞、触发和回调由业务层统一控制
3. 维护成本和实现复杂度显著高于依赖 Unity2D 默认物理流程

## 一、设计目标

### 1. 核心目标

建立一套统一的 gameplay simulation 层，使以下模式共用一套世界状态推进规则：

1. 普通模式
2. PositionDriven 正向推进
3. PositionDriven 暂停
4. `Shift` 回溯后的世界恢复

### 2. 为什么需要这套系统

当前项目中：

1. `simulated = false` 时，`Collider2D` / `Joint2D` 不再参与物理模拟
2. Unity 不再自动产生 `OnCollisionEnter2D` / `OnTriggerEnter2D`
3. PositionDriven 和回溯模式下，经常需要“特殊时间推进方式 + 仍然保留 gameplay 交互”

因此，如果要彻底摆脱 Unity 默认物理回调限制，就必须把以下能力业务化：

1. 运动推进
2. 接触检测
3. 阻挡求解
4. 触发器检测
5. `Enter / Stay / Exit` 状态管理
6. 平台支撑与附着

## 二、非目标

本方案不是通用 2D 物理引擎替代品，明确不做：

1. 通用刚体堆叠求解
2. 完整角动量系统
3. 完整摩擦 / 弹性恢复
4. 任意多边形碰撞通解
5. Box2D 级别的通用动力学模拟

本方案定位为：

**平台游戏专用的 Manual Gameplay Simulation 层**

## 三、总体架构

### 1. 总体原则

统一原则：

1. 对象负责表达“运动意图”
2. 世界负责解算“最终能怎么动”
3. 回调由世界统一派发

不要让每个对象各自做碰撞解算，否则系统会很快失控。

### 2. 核心层次

建议分为三层：

1. `ManualGameplaySimulation2DWorld`
2. `ManualBody2D`
3. Gameplay Object Adapter

## 四、核心类型设计

### 1. `ManualGameplaySimulation2DWorld`

职责：

1. 持有全局动态对象注册表
2. 负责 fixed substep 推进
3. 负责 broadphase / narrowphase
4. 负责阻挡求解与触发检测
5. 负责 `Enter / Stay / Exit` 派发
6. 负责与 PositionDriven / Rewind 集成

建议接口：

```csharp
public sealed class ManualGameplaySimulation2DWorld : MonoBehaviour
{
    public void Register(ManualBody2D body);
    public void Unregister(ManualBody2D body);
    public void StepForward(float deltaSeconds);
    public void RestoreSnapshotsStepBackward();
}
```

### 2. `ManualBody2D`

职责：

1. 表达一个可参与 gameplay simulation 的动态或静态对象
2. 存储位置、速度、碰撞形状、层和遮罩
3. 保存每个 substep 的当前状态与上一状态

建议字段：

```csharp
public sealed class ManualBody2D
{
    public int BodyId;
    public BodyType2D BodyType;
    public Vector2 Position;
    public Vector2 PreviousPosition;
    public Vector2 Velocity;
    public ManualShape2D Shape;
    public int CollisionLayer;
    public int CollisionMask;
    public bool IsTrigger;
    public bool IsOneWayPlatform;
    public bool IsActive;
    public bool IsAffectedByPositionDriven;
    public bool IsAffectedByRewind;
    public bool IsGrounded;
    public Vector2 GroundNormal;
    public ManualBody2D CurrentSupportBody;
}
```

### 3. `ManualShape2D`

第一版只支持项目实际需要的少量形状：

1. `Box`
2. `Circle`
3. `Capsule`
4. `OneWaySlab`

不建议第一版支持任意 Polygon。

### 4. `IManualSimulatable2D`

职责：

1. 每个 gameplay 对象提供自己的运动意图
2. 接收世界计算后的最终状态
3. 接收自定义碰撞/触发回调

建议接口：

```csharp
public interface IManualSimulatable2D
{
    void GatherMotionIntent(float deltaSeconds, ref ManualMotionIntent intent);
    void ApplySimulationResult(in ManualBodyState state);

    void OnManualCollisionEnter(ManualContact2D contact);
    void OnManualCollisionStay(ManualContact2D contact);
    void OnManualCollisionExit(ManualContact2D contact);

    void OnManualTriggerEnter(ManualContact2D contact);
    void OnManualTriggerStay(ManualContact2D contact);
    void OnManualTriggerExit(ManualContact2D contact);
}
```

### 5. `ManualMotionIntent`

职责：

1. 表达对象这一小步“想怎么动”
2. 不直接代表最终结果

建议字段：

```csharp
public struct ManualMotionIntent
{
    public Vector2 DesiredVelocity;
    public Vector2 DesiredDelta;
    public bool UseVelocity;
    public bool ApplyGravity;
    public bool EnableBlocking;
    public bool EnableTriggers;
}
```

### 6. `ManualContact2D`

职责：

1. 作为项目内最小化接触事件数据载体
2. 不试图完整复制 Unity 的 `Collision2D`

建议字段：

```csharp
public readonly struct ManualContact2D
{
    public readonly ManualBody2D Self;
    public readonly ManualBody2D Other;
    public readonly Vector2 Point;
    public readonly Vector2 Normal;
    public readonly Vector2 RelativeVelocity;
    public readonly bool IsTrigger;
}
```

### 7. `ContactStateCache`

职责：

1. 保存上一 substep 的 contact 集
2. 保存当前 substep 的 contact 集
3. 推导 `Enter / Stay / Exit`

建议维护：

1. `previousContacts`
2. `currentContacts`

按 pair key 区分接触对。

## 五、每个 substep 的执行顺序

### 1. 收集运动意图

对所有 active 的 `ManualBody2D`：

1. 调用对象自己的 `GatherMotionIntent(deltaSeconds, ref intent)`
2. 得到该对象本 substep 的目标运动输入

示例：

1. 玩家：由输入驱动
2. 敌人：由巡逻 AI 驱动
3. 炮弹：由当前速度驱动
4. 平台：由脚本路径驱动
5. 暂停对象：返回零意图

### 2. 计算候选位移

根据 `intent` 生成：

1. `desiredVelocity`
2. `desiredDelta`
3. `candidatePosition`

如果使用重力：

1. 先更新 `Velocity`
2. 再推导位移

### 3. Broadphase

对所有 body 执行粗检测，筛出潜在交互对。

第一版建议：

1. 栅格哈希
2. 或简单 spatial bucket

避免每帧全量 N²。

### 4. Narrowphase

对潜在对执行精检测：

1. swept collision
2. overlap test
3. one-way 平台规则过滤

要能得到：

1. 是否阻挡
2. 是否触发
3. 首次接触时间
4. 法线
5. 接触点

### 5. Solve

根据碰撞结果调整对象的最终结果：

1. 截断位移
2. 投影/滑动
3. 落地
4. 撞墙
5. one-way 平台允许穿过或落停
6. 更新 `IsGrounded`
7. 更新 `CurrentSupportBody`

### 6. 生成当前接触集

本 substep 结束后生成：

1. collision contacts
2. trigger overlaps

### 7. 派发 `Enter / Stay / Exit`

通过 `currentContacts` 和 `previousContacts` 对比：

1. `current - previous` => `Enter`
2. `current ∩ previous` => `Stay`
3. `previous - current` => `Exit`

### 8. 写回对象

对所有 body：

1. 写回位置
2. 写回速度
3. 写回 grounded/support 状态
4. 调用 `ApplySimulationResult(...)`
5. 更新 `transform.position`

## 六、时间系统接入

### 1. 普通模式

普通模式下：

1. 使用固定 `deltaSeconds = Time.fixedDeltaTime`
2. 每个固定步执行一次或多次 `StepForward`

### 2. PositionDriven 正向推进

PositionDriven manager 负责：

1. `playerDeltaX -> timelineDeltaSeconds`
2. `timelineDeltaSeconds -> accumulator`
3. accumulator 拆成多个固定 substep

每个 substep 调一次：

```csharp
manualWorld.StepForward(positionDrivenSubstepSeconds);
```

### 3. PositionDriven 暂停

PositionDriven 暂停时：

1. 受影响对象返回零运动意图
2. 不受影响对象可继续前进
3. 世界仍然可以做碰撞/触发解算

### 4. Shift 回溯

回溯不应重新做 forward 物理解算。  
建议规则：

1. backward 直接恢复快照
2. 不派发新的 gameplay `Enter / Stay / Exit`
3. 不做新的阻挡求解

换句话说：

1. forward 是模拟
2. backward 是回放

## 七、与现有对象的接入方式

### 1. 玩家

`PlayerController` 迁移后：

1. 不再依赖 `OnCollisionEnter2D` 作为主要 gameplay 交互入口
2. 撞敌人 / 踩敌人改为消费 `ManualContact2D`
3. 地面检测、爬梯、落地、跳跃都改为基于手动世界状态

### 2. EnemyPatrol

`EnemyPatrol` 迁移后：

1. 提供巡逻运动意图
2. 消费 grounded / wall contact / support body 状态
3. 不再依赖 Unity 自动 `simulated=true` 推进
4. PositionDriven 与普通模式共享同一运动世界

### 3. CannonProjectile

`CannonProjectile` 迁移后：

1. 提供线性飞行意图
2. 与敌人/玩家/hazard/terrain 的碰撞通过手动 contact 处理
3. 不再依赖 Unity trigger 回调

### 4. KeyPickup / KeyDoor / ClimbableZone / DeadlySurface

这类对象优先做成 `ManualSensor2D`：

1. 不做阻挡
2. 只做 overlap
3. 通过 trigger enter/stay/exit 驱动业务逻辑

## 八、第一版能力边界

第一版建议只覆盖下面这些行为：

1. 玩家与静态地面碰撞
2. 玩家与敌人接触
3. 玩家踩敌人
4. 玩家与 trigger 区交互
5. 敌人地面巡逻
6. 敌人边缘掉头 / 撞墙掉头
7. PositionDriven forward
8. Shift rewind backward 快照回放

第一版先不要覆盖：

1. 复杂堆叠
2. 多动态体互相推动
3. 完整弹性反弹
4. 通用斜坡系统
5. 复杂 joint

## 九、推荐实施顺序

### Phase 1. 建立最小世界骨架

实现：

1. `ManualGameplaySimulation2DWorld`
2. `ManualBody2D`
3. `ManualMotionIntent`
4. `ManualContact2D`
5. `ContactStateCache`

### Phase 2. 做 Player + Ground 最小闭环

实现：

1. 玩家水平移动
2. 重力
3. 落地
4. 撞墙

### Phase 3. 接入 EnemyPatrol

实现：

1. 敌人巡逻
2. 平台边缘掉头
3. 撞墙掉头
4. 玩家碰敌人死亡
5. 玩家踩敌人

### Phase 4. 接入 Trigger 类型对象

实现：

1. KeyPickup
2. KeyDoor
3. ClimbableZone
4. DeadlySurface

### Phase 5. 接入 PositionDriven

实现：

1. `playerDeltaX -> timelineDeltaSeconds`
2. 多 substep 手动世界推进
3. forward / pause

### Phase 6. 接入 Rewind

实现：

1. 动态对象快照
2. backward 直接回放
3. Shift 结束后的世界恢复

### Phase 7. 接入平台、炮弹、生成器

实现：

1. CloudPlatform
2. SolidMovingPlatform
3. CannonProjectile
4. Spawner 系统

## 十、风险与约束

### 1. 维护成本高

这套方案会把大量原本由 Unity2D 物理负责的内容转成自定义逻辑。

### 2. 回归面大

玩家、敌人、平台、触发器、炮弹、回溯、PositionDriven 都会受影响。

### 3. 必须加强调试工具

建议配套做：

1. body AABB 可视化
2. sweep path 可视化
3. contact normal 可视化
4. current / previous contacts dump
5. grounded/support source debug

### 4. 严控范围

必须坚持“平台游戏专用”边界，不要演进成通用物理框架。

## 十一、结论

如果项目明确决定完全接管碰撞/接触/回调系统，那么正确方向不是：

1. 每个对象各自做碰撞
2. 只在局部对象上关掉 `simulated`

而是：

1. 建立统一的 `ManualGameplaySimulation2DWorld`
2. 让对象只表达运动意图
3. 由世界统一完成碰撞、触发、求解与回调
4. 让普通模式、PositionDriven、Rewind 都围绕这套世界推进系统运转

这是实现复杂度最高，但从架构一致性上最彻底的方案。
