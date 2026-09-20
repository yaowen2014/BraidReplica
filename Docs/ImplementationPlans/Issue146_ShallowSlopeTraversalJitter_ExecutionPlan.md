# Issue #146：浅斜坡垂直抖动修复执行计划

## 背景

提交 `56b9084` 已为 `PlayerController` 增加沿坡面的垂直速度补偿：

```csharp
velocity.y = velocity.x * -groundNormal.x / groundNormal.y;
```

该改动解决了 `KC050_PlayerSlopeTraversal` 的 `Slope25`（25°）上的明显抖动，但实际关卡 `World3-TheGroundBeneathHerFeet` 的 `Puzzle1/Ground_Start (8)`（约 10.893°）仍会出现垂直抖动。

本计划只处理玩家在连续浅斜坡上的移动稳定性；不改变关卡美术、坡体 Transform、角色基础移动参数或重力参数。

相关的上一轮“起跳不被斜坡修正取消”方案见 [PlayerJumpSlopeGroundingCancellationFixPlan.md](PlayerJumpSlopeGroundingCancellationFixPlan.md)。本次修复必须保留其跳跃保护目标。

## 已确认的根因

### 1. 连续浅斜坡被误判为小台阶

`PlayerController.FixedUpdate` 在确认接地且存在水平移动方向时，无条件调用：

```csharp
GroundConnectivity2D.TryTraverseConnectedStepAhead(...);
```

`TryTraverseConnectedStepAhead` 只依据前后探针的地面高度差判断是否需要跨越，并在差值处于范围内时直接修改刚体位置：

```csharp
body.position += Vector2.up * climbHeight;
```

当前 Player 的关键参数为：

| 参数 | 值 |
| --- | ---: |
| `verticalConnectivityTolerance` | `0.1` |
| `verticalConnectivityProbeInset` | `0.05` |
| 玩家碰撞体半宽 | 约 `0.21` |
| 前向采样相对中心的距离 | 约 `0.26` |
| `Ground_Start (8)` 倾角 | `10.893°` |

因此该斜坡前后采样高度差约为：

```text
0.26 × tan(10.893°) ≈ 0.050
```

`0.050` 大于内部的表面高度容差 `0.01`，且小于 `verticalConnectivityTolerance + 0.01 = 0.11`，每个物理帧都会满足“跨越小台阶”的条件。逻辑会额外离散上移约 `0.05 units`，相当于约 `2.5 units/s`（`fixedDeltaTime = 0.02`）。

相同条件在 25° 坡上的高度差约为 `0.121`，超过 `0.11`，反而不会走这条直接改位置的路径。这解释了“陡坡正常、浅坡抖动”的反直觉差异。

### 2. 沿坡 Y 速度补偿不是持续所有权

现有补偿为保护起跳，仅在 `velocity.y <= 0.01f` 时执行。该保护是必要的，但对正常行走而言，补偿本身产生的正 Y 速度会使后续帧跳过补偿，重新交给重力和碰撞解算；浅坡更容易表现为周期性的接管与释放。

本次不能简单删除该阈值，否则会回归“起跳第一帧仍被判定接地、跳跃速度被覆盖”的问题。

## 修复目标

1. 连续斜坡不再触发台阶跨越造成的 `body.position` 垂直跳变；
2. 玩家在上坡和下坡时每个物理帧都获得连续、一致的沿坡速度；
3. 玩家起跳、踩踏反弹、攀爬脱离和其他外部向上速度不被贴坡逻辑覆盖；
4. 真正的小型水平台阶仍可按现有连通策略跨越；
5. 25° 测试坡和实际 10.893° 浅坡均无可见垂直抖动。

## 实施步骤

### 1. 为支撑面查询保留法线信息

修改 `Assets/Common/Scripts/Characters/GroundConnectivity2D.cs` 的内部支撑面查询，使 `TryGetCurrentSupportSurface...` 与 `TryGetForwardSupportSurface...` 除高度外还能返回所选命中的法线（必要时同时返回 Collider）。

要求：

- 保持现有“选择最接近、最高有效支撑面”的顺序；
- 不改变 `HasContinuousGroundSupport` 的接地语义；
- 仅为台阶跨越决策提供额外的表面类型信息。

### 2. 将“跨台阶”限定为水平顶面之间的离散高度差

调整 `TryTraverseConnectedStepAhead`：只有当前支撑面和前向目标面都可视为近似水平顶面时，才允许执行 `body.position += Vector2.up * climbHeight`。

连续斜面（包括同一 Collider 上的斜面，以及相邻但法线连续的斜面）必须直接返回 `false`，由物理接触与沿坡速度补偿处理，绝不能进行位置抬升。

实现时：

- 使用明确命名的“水平支撑法线阈值”常量；
- 阈值仅用于区分水平台阶顶面与斜面，不能将普通浅坡纳入台阶逻辑；
- 保留现有高度上限，避免该方法跨越高墙；
- 在方法注释中说明：它服务于离散台阶，而非连续斜坡。

### 3. 将沿坡补偿改为显式的连续贴坡状态

修改 `Assets/Common/Scripts/Characters/PlayerController.cs`：

1. 为“上一物理帧由贴坡逻辑写入 Y 速度”的情况记录轻量状态；
2. 在仍然接地、仍在正常行走且该状态有效时，持续以当前地面法线重算 Y 分量；
3. 首次进入贴坡时仍仅接受非明显向上的速度，防止接管跳跃初速度；
4. 跳跃、离地、攀爬、死亡、回溯恢复、踩踏反弹和任何非贴坡的外部向上速度都清除该状态；
5. 保持当前 X 速度、移动平台 X 补偿和最大下落速度逻辑不变。

这样可以同时避免两种错误：浅坡时跳帧补偿，以及起跳后错误覆盖向上速度。

### 4. 扩展 KC050 回归场景与诊断

在 `KC050_PlayerSlopeTraversal` 中新增或通过 Builder 生成一段约 `10.893°` 的连续浅坡，使用与 Player 生产 Prefab 一致的碰撞体尺寸、无摩擦材质和物理设置。

诊断信息至少包括：

- 当前地面法线和坡角；
- 是否执行了台阶跨越位置修正及其高度；
- 最大帧间 Y 位移；
- 最大垂直速度变化；
- 接地采样比例。

验收时浅坡的台阶跨越计数必须为 `0`；真正的小台阶测试则必须仍出现预期的跨越。

### 5. 注释与变更边界

在两个核心分支附近补充注释，分别解释：

- 为什么斜面不能使用台阶抬升；
- 为什么贴坡速度有持续状态但不会接管跳跃。

不修改任何 World3 场景中 `Ground_Start (8)` 的旋转、缩放、Collider 尺寸或材质，确保修复适用于所有关卡中的同类斜坡。

## 验证计划

### 自动/半自动验证

1. 运行 KC050，分别持续上、下行 10.893° 与 25° 斜坡；
2. 断言两段斜坡均保持高接地比例，浅坡的台阶跨越次数为 `0`；
3. 验证独立的小水平台阶仍能跨越，且高于 `verticalConnectivityTolerance` 的障碍不能跨越；
4. 在平地、浅坡和陡坡各连续起跳至少 20 次，确认跳跃初速度和高度稳定；
5. 回归 One-way Platform、Solid Moving Platform、攀爬脱离、踩踏反弹与时间回溯恢复。

### 实机关卡验证

在 `Assets/Scenes/Main/World3/Levels/World3-TheGroundBeneathHerFeet.unity` 中：

1. 进入 `Puzzle1` 的 `Ground_Start (8)`；
2. 以正常行走速度向上、向下各通过该坡至少 10 次；
3. 观察角色脚部、Sprite、相机跟随和接地/空中动画均无周期性垂直跳动；
4. 在坡面中段和两端各起跳、落地一次，确认不会出现小跳、吸附或穿透；
5. 通过坡顶与相邻地形连接处，确认没有卡住、瞬移或悬空。

## 完成标准

- `Ground_Start (8)`（10.893°）上不存在可见的垂直抖动；
- KC050 的 10.893° 与 25° 连续坡都稳定；
- 连续斜坡不会触发 `TryTraverseConnectedStepAhead` 的直接垂直位移；
- 小水平台阶仍可正常连接和跨越；
- 起跳保护不回归，且没有修改生产关卡坡体参数。
