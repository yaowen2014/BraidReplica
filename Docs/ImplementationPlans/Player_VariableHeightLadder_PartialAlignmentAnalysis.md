# Player VariableHeightLadder Partial Alignment Analysis

## 背景

当前 `VariableHeightLadder` 的预期行为是：

- 玩家未进入攀爬模式前
- 当 `climbBounds` 与梯子的攀爬区域已经产生部分重叠
- 按 `W`
- 玩家应持续进行自动水平对齐
- 直到玩家对齐到 `VariableHeightLadder.transform.x`
- 然后再进入攀爬模式

但当前实际表现是：

- 玩家会开始被自动对齐
- 但会在中途停止
- 停止位置仍未达到梯子中心

以 `World2-Piece-6` 中的案例为例：

- 梯子 `transform.x = 4.53`
- 玩家会停在 `x = 4.284874`

这说明：

- 自动水平对齐逻辑已经被触发
- 目标 X 也不是完全错误
- 真正的问题出在“为什么辅助对齐会提前停止”

## 结论

问题核心位于：

- `Assets/Common/Scripts/Characters/PlayerController.cs`
- `FindBestPartialClimbZone(float horizontalInput, float verticalInput)`

当前函数内部仍然把“partial alignment 是否值得继续”建立在：

- `coverage` 是否继续提升

这套判定对 `Fence` 是合理的，但对 `VariableHeightLadder` 不合理。

因为：

- `Fence` 的目标是让玩家轮廓进入一个合法可攀爬包含区域
- `Ladder` 的目标是让玩家继续移动，直到水平中心与梯子中心对齐

一旦玩家已经进入梯子攀爬区域内部：

- `horizontal coverage` 往往不会再继续增加
- `area coverage` 也往往不会再继续增加

但此时玩家依然可能还没有到达梯子中心。

于是当前逻辑会误判为：

- “继续移动没有收益”

从而提前终止 partial alignment。

## 当前函数逐段语义分析

### 1. 基础空引用保护

```csharp
if (bodyCollider == null)
{
    return null;
}
```

作用：

- 如果主碰撞盒不存在，则直接放弃 partial alignment 选择

这部分没有问题。

### 2. 计算玩家攀爬轮廓与重叠结果

```csharp
var playerBounds = GetClimbBounds();
var hitCount = OverlapClimbZones(playerBounds);
ClimbableZone bestZone = null;
var bestAttachScore = float.NegativeInfinity;
var bestImprovementScore = float.NegativeInfinity;
var bestCenterDistanceSqr = float.PositiveInfinity;
```

作用：

- 用 `climbBounds` 作为攀爬轮廓
- 查找当前所有与之重叠的 climb zones
- 初始化最佳候选比较器

这里的比较器设计是：

- 先比 `attachScore`
- 再比 `improvementScore`
- 最后比 zone 与玩家的距离

这套比较器本身更偏向 `Fence` 风格的 coverage-first 逻辑。

### 3. 遍历所有重叠的 climb zones

```csharp
for (var i = 0; i < hitCount; i++)
{
    var overlapCollider = climbZoneOverlapResults[i];
    if (IsSelfCollider(overlapCollider))
    {
        continue;
    }
```

作用：

- 遍历 overlap 结果
- 排除玩家自己的 collider

这部分没有问题。

### 4. 过滤非 climb zone 或当前输入下不允许自动附着的对象

```csharp
var zone = overlapCollider.GetComponent<ClimbableZone>();
if (zone == null || !zone.ShouldAutoAttach(horizontalInput, verticalInput))
{
    continue;
}
```

作用：

- 只处理真正的 `ClimbableZone`
- 只在当前输入满足自动附着意图时才考虑 partial alignment

这部分也没有问题。

### 5. 过滤无效重叠或已经完成辅助对齐的情况

```csharp
var currentAreaCoverage = zone.GetAutoAttachCoverage(playerBounds);
var currentHorizontalCoverage = zone.GetHorizontalOverlapCoverage(playerBounds);
if (currentAreaCoverage <= 0f ||
    currentHorizontalCoverage <= 0f ||
    zone.HasReachedPartialAlignmentCompletion(playerBounds))
{
    continue;
}
```

作用：

- 没有有效面积重叠则跳过
- 没有有效水平重叠则跳过
- 如果该 zone 已经达到 partial alignment 完成条件，则跳过

当前这里已经做过 Ladder/Fence 分流：

- `Fence`：覆盖率达标即完成
- `Ladder`：中心对齐完成才算完成

这部分方向是正确的。

### 6. 过滤当前不允许进行 partial alignment 的 zone

```csharp
if (!zone.CanUsePartialAlignmentAssist(playerBounds))
{
    continue;
}
```

作用：

- 判断当前是否允许进入 partial alignment 辅助

当前这部分也已经做过调整：

- 对 `Ladder`
- 只要存在有效水平重叠
- 就允许启动 partial alignment

它解决的是“按 `W` 完全不动”的问题。

这部分本身没有问题。

### 7. 计算当前 zone 的目标对齐 X

```csharp
var snapX = zone.GetClimbAlignmentTargetX(playerBounds);
if (Mathf.Abs(snapX - playerBounds.center.x) <= 0.0001f)
{
    continue;
}
```

作用：

- 计算该 zone 希望玩家被水平对齐到的目标 X

语义：

- `Fence`：目标 X 是 `GetHorizontalSnapX(playerBounds)` 的结果
- `Ladder`：目标 X 是 `triggerCollider.bounds.center.x`

如果当前已经在目标 X 上，则不需要继续辅助。

这部分本身也没有问题。

### 8. 模拟“如果玩家被移动到目标 X 后”的覆盖结果

```csharp
var snappedBounds = playerBounds;
snappedBounds.center = new Vector3(snapX, playerBounds.center.y, playerBounds.center.z);
var snappedAreaCoverage = zone.GetAutoAttachCoverage(snappedBounds);
var snappedHorizontalCoverage = zone.GetHorizontalOverlapCoverage(snappedBounds);
var horizontalImprovement = snappedHorizontalCoverage - currentHorizontalCoverage;
var areaImprovement = snappedAreaCoverage - currentAreaCoverage;
```

作用：

- 不实际移动玩家
- 先在内存里模拟“如果把玩家移到目标 X”
- 再计算移动后的 coverage 变化

这套思路对 `Fence` 非常合理。

因为 `Fence` 的目标就是：

- 把玩家轮廓推到一个更合法的攀爬区域位置
- 所以 coverage 变化就是最直接的收益指标

但对 `Ladder`，这里开始出现设计偏差。

因为对 `Ladder`：

- 目标不是 coverage 最大化
- 目标是中心对齐到梯子中心

### 9. 当前最关键的问题点

```csharp
if (horizontalImprovement <= 0.0001f && areaImprovement <= 0.0001f)
{
    continue;
}
```

这是当前问题的核心。

这句的实际语义是：

- 如果把玩家移动到目标 X 后
- 无法让水平覆盖率继续提升
- 且无法让面积覆盖率继续提升
- 那就认为“继续 partial alignment 没有价值”

这对 `Fence` 是对的。

这对 `Ladder` 是错的。

原因：

- 玩家进入梯子区域内部后
- `coverage` 可能已经不再继续增加
- 但玩家的 X 仍未对齐到梯子中心

此时系统就会误判为：

- “已经没有 improvement 了”

然后停止辅助对齐。

这正是玩家会停在：

- `x = 4.117115`
- `x = 4.284874`

这类中间位置的根本原因。

不是目标 X 算错。

而是：

- 当前 improvement 判定仍然只看 coverage
- 没有看“与目标中心的距离是否还在缩小”

### 10. 候选 zone 排序逻辑

```csharp
var attachScore = snappedHorizontalCoverage * 10f + snappedAreaCoverage;
var improvementScore = horizontalImprovement * 10f + areaImprovement;
var centerDistanceSqr = (zone.transform.position - transform.position).sqrMagnitude;
if (attachScore > bestAttachScore ||
    (Mathf.Approximately(attachScore, bestAttachScore) && improvementScore > bestImprovementScore) ||
    (Mathf.Approximately(attachScore, bestAttachScore) &&
     Mathf.Approximately(improvementScore, bestImprovementScore) &&
     centerDistanceSqr < bestCenterDistanceSqr))
{
    bestZone = zone;
    bestAttachScore = attachScore;
    bestImprovementScore = improvementScore;
    bestCenterDistanceSqr = centerDistanceSqr;
}
```

作用：

- 在多个 partial alignment 候选之间选出最优 zone

比较顺序：

- 先看 snap 后的 coverage 有多好
- 再看相比当前提升了多少
- 最后看哪个 zone 离玩家更近

这同样体现出当前函数的整体设计仍是：

- coverage-first

它天然更适合 `Fence`，不适合 `Ladder` 的中心对齐优先语义。

## 核心问题总结

`FindBestPartialClimbZone()` 当前已经做对了两件事：

1. 把 direct attach 门槛和 partial assist 门槛拆开
2. 把 partial alignment completion 条件按 Ladder/Fence 拆开

但它仍然保留了一个关键错误：

- partial alignment 的“是否还值得继续”
- 仍然只依据 coverage improvement 判定

这会导致 `VariableHeightLadder` 在以下状态下提前停止：

- 玩家已经进入 ladder 区域内部
- 但还没有对齐到梯子中心
- 而 coverage 已经不再继续增加

## 修复方向

下一步应将“partial alignment 是否还能继续改善”的规则继续拆成两套：

### Fence

继续保留现有逻辑：

- 以 `horizontal coverage` / `area coverage` 的提升作为主要依据

### Ladder

改为使用“中心距离是否进一步缩小”作为主要 improvement 指标：

- 只要 `snap` 后更接近梯子中心
- 即使 coverage 不再增加
- 也应继续 partial alignment

换句话说：

- `Fence` 的 partial assist 目标是“进入合法覆盖区”
- `Ladder` 的 partial assist 目标是“继续走到中心”

两者必须使用两套不同的 improvement 判定。

## 涉及文件

- `Assets/Common/Scripts/Characters/PlayerController.cs`
- `Assets/Common/Scripts/Environment/ClimbableZone.cs`

