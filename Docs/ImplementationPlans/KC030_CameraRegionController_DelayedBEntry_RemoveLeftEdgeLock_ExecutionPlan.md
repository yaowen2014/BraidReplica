# KC030：延后 B 区切入并移除 LeftEdgeLocked 执行计划

## 目标

调整 `KC030_CameraRegionController` 的 A → B 区域切换时机：玩家从左向右移动时，保持在 A 区直到 `x = -5`，再切入 B 区并启动动态目标的 `PanToRegionLeft`。

移除 `LeftEdgeLocked`。区域切换后的镜头不再追逐“进入瞬间”记录的静态目标，而是每帧基于玩家当前位置重算目标并平滑追随；区域变化时立即废弃旧目标。

## 当前问题与设计依据

当前 B 区边界为 `[-10, 15]`，玩家到达 `x = -10` 时即因区域重叠选择而切入 B。B 的进入偏移为 `5`：

```text
当前切入点 T = -10
平移目标 = T - 5 + H = -15 + H
B 的最小合法镜头中心 = -10 + H
```

其中 `H` 为镜头半屏宽。因此平移目标比 B 的合法最小镜头中心左 5 个单位；若平移结束后立即普通跟随，镜头会被 clamp 并向右跳变。现有 `LeftEdgeLocked` 用来暂时保留这段入场构图。

将切入点独立延后至 `T = -5` 后：

```text
平移目标 = -5 - 5 + H = -10 + H
             = B 的最小合法镜头中心
```

平移目标与普通边界跟随位置完全一致，锁定状态不再需要。

## 范围

涉及：

- `Assets/Common/Scripts/Camera/CameraRegion2D.cs`
- `Assets/Common/Scripts/Camera/CameraRegionController.cs`
- `Assets/Common/Scripts/Camera/CameraRegionControllerState.cs`
- `Assets/Common/Scripts/Camera/CameraRegionLockMode.cs`（删除或停止使用）
- `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Scenes/KC030_CameraRegionController.unity`
- `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Editor/KC030CameraRegionControllerBuilder.cs`

不改变 A、C、D、E、F、G、H 区的既有边界跟随和切换规则。

## 数据模型变更

在 `CameraRegion2D` 增加序列化字段：

```csharp
[SerializeField, Min(0f)]
private float enterFromLeftActivationOffset;
```

并提供只读属性：

```csharp
public float EnterFromLeftActivationOffset => enterFromLeftActivationOffset;
```

字段语义：从左进入时，区域相对 `leftBound` 延后的切换激活距离。

- 默认值为 `0`，以保持未配置区域的现有切入时机。
- `OnValidate` 将值约束为 `0` 到 `rightBound - leftBound`。
- B 区配置为 `5`，即其从左进入激活点为 `-10 + 5 = -5`。

该字段仅用于区域选择时的“从左进入”门槛；不改变区域自身的视觉/镜头边界。

## 区域选择规则

在 `CameraRegionController` 的区域解析流程中，引入“从左进入激活门槛”：

1. 对候选区域执行现有 `Contains` 判断。
2. 当玩家当前从左向右移动、候选区域配置了正的 `EnterFromLeftActivationOffset`，且玩家 X 小于 `region.LeftBound + offset` 时，该候选区域暂不参与本帧选择。
3. 达到或超过激活点时，候选区域恢复参与现有的重叠选择逻辑。
4. 未配置偏移（值为 `0`）的区域完全维持现有行为。

KC030 的预期区域归属：

| 玩家 X | 区域归属 | 预期行为 |
| --- | --- | --- |
| `< -5` | A | 维持 A 的正常跟随；B 不触发转场。 |
| `= -5` | B | A → B，启动 `PanToRegionLeft`。 |
| `> -5` | B | 维持 B 的后续镜头行为。 |
| `< -10`（从 B 向左） | A | B → A，维持 `RecenterToPlayer`。 |

这将形成 `-5` 进入、`-10` 退出的滞回区间，避免玩家在边界附近往返时频繁切换。

## 动态目标的过渡模型

所有区域边界切换均进入过渡/平移模式；过渡目标必须根据**当前帧**的玩家位置计算，而不是在进入新区的瞬间固定一次。

每帧执行顺序：

1. 按现有滞回与重叠规则解析玩家当前所属区域。
2. 根据当前区域、进入方向、过渡规则和当前玩家 X 计算 `desiredCameraX`。
3. 以相机当前 X 为起点，向本帧的 `desiredCameraX` 执行平滑更新。
4. 若区域已变化，立即用新区域的规则和目标覆盖旧过渡；不得继续追逐已失效区域的旧目标。

`PanToRegionLeft` 从左进入且规则为 `AlignRegionLeft` 时，目标改为按当前玩家位置动态计算：

```text
desiredCameraX = ClampToRegion(
    playerX - enterFromLeftPlayerOffset + halfViewWidth)
```

因此 B 区中：

- 玩家在 `x = -5` 时，目标仍为 B 的最小合法镜头中心；
- 玩家在平移中继续向右时，目标同步向右移动；
- 玩家向左返回 A 或继续进入后续区域时，下一帧即按新区域重新计算目标。

`RecenterToPlayer` 已具有按当前玩家位置更新目标的语义；实现时应与动态 `PanToRegionLeft` 共用“每帧计算目标 + 平滑追随”的过渡框架，避免两套行为分叉。

### 平滑策略与状态完成条件

固定起点、固定终点、固定时长的 `Lerp/EaseInOut` 不适用于不断变化的目标：每帧重置计时会导致永不完成，不重置则会在结束帧跳向最新目标。

过渡应使用 `SmoothDamp`（或等价的限速追随）向最新目标靠近；`transitionDuration` 在该模式中表示平滑时间常数，而不是必须抵达固定终点的总时长。

- 玩家持续移动时，控制器可以持续处于过渡/平滑追随状态，这是预期行为；
- 当相机已接近最新目标，且目标稳定或已满足常规跟随条件时，才派生为 `CenterFollow` 或 `BoundedFollow`；
- 不得在状态切换时把相机直接跳到玩家位置，必须保持同一平滑连续性。

## 移除 LeftEdgeLocked

删除以下锁定状态相关实现：

- `CameraRegionControllerState.LeftEdgeLocked`
- `CameraRegionController.UpdateLeftEdgeLocked`
- `CameraRegionController` 中针对该状态的 `switch` 分支
- `lockReleasePadding` 序列化字段及验证逻辑
- `CompletePanToRegionLeft` 中依据 `LockModeAfterTransition` 进入锁定状态的分支
- `CameraRegionLockMode`、`CameraRegion2D.lockModeAfterTransition` 及其属性
- 构建器和场景中的 `lockModeAfterTransition` 配置

当动态 `PanToRegionLeft` 达到完成条件后直接：

1. 将目标 clamp 至当前区域合法镜头范围；
2. 根据当前玩家位置推导 `CenterFollow` 或 `BoundedFollow`；
3. 保持当前平滑后的相机位置，后续帧再按常规跟随更新；不得返回旧的静态入场目标。

对于 B 区的新切入点，平移目标恰为 B 的最小合法镜头中心，因此不会产生二次 clamp 跳变。

## KC030 场景与构建器配置

对 `Region_B_EntryRoom` 统一使用：

```text
leftBound                       = -10
rightBound                      = 15
enterFromLeftActivationOffset   = 5
enterFromLeftPlayerOffset       = 5
enterFromLeftRule               = AlignRegionLeft
transitionDuration              = 1  （动态平滑的 SmoothDamp 时间常数）
transitionEaseType              = SmoothDamp
exitToLeftRule                  = RecenterPlayer
```

构建器当前的 `enterFromLeftPlayerOffset` 为 `1`，而已保存场景为 `5`。实现时必须将构建器修正为 `5`，确保重新构建场景后不发生配置漂移。

## 验收标准

1. 项目无 C# 编译错误；KC030 场景可正常加载、运行。
2. A → B 时，玩家在 `x < -5` 仍被解析为 A；在 `x = -5` 切换为 B。
3. 玩家在 `x = -5` 切入 B 时，控制器状态进入 `PanToRegionLeft`。
4. 玩家在 `PanToRegionLeft` 期间继续向右时，镜头目标每帧随玩家 X 更新，而非保持 `x = -5` 时记录的旧目标。
5. 动态目标平滑追随期间不发生结束帧跳变；当目标稳定后，状态为 `BoundedFollow` 或 `CenterFollow`，不存在 `LeftEdgeLocked` 状态。
6. 玩家从 B 向左移动至 `x < -10` 时，立即废弃 B 的过渡目标，进入 A 并触发既有的动态 `RecenterToPlayer` 行为。
7. 玩家高速跨越后续区域时，不得继续追逐已失效区域的目标。
8. 其他区域的切换、重叠选择与普通边界跟随保持原样。
9. 通过构建器重建 KC030 场景后，B 的两个偏移字段均为 `5`，行为与保存场景一致。

## 验证方式

1. 在 Unity 中打开或重建 `KC030_CameraRegionController`。
2. 运行场景并从 A 区向右移动，观察 `CurrentRegion` 与 `CurrentState`。
3. 在 `-5.01`、`-5`、`-4.99` 附近确认切换阈值和过渡状态。
4. 在 B 区平移期间持续向右移动，确认 `desiredCameraX` 会随玩家位置变化，镜头不会追逐 `-5` 时的静态目标。
5. 停止移动并等待镜头收敛，观察镜头是否连续进入 B 的常规边界跟随。
6. 从 B 向左返回，确认在越过 `-10` 后立即取消 B 的目标并回正至 A。
