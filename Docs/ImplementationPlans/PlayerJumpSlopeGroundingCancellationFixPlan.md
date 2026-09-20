# 玩家起跳被斜坡贴地修正取消修复计划

## 问题表现

玩家原地跳跃时偶发只向上移动极小距离，表现为“蹦一下”而不是正常跳跃。同一位置重复跳跃时，部分尝试完整起跳，部分尝试出现小跳。

该现象易被误判为玩家头顶存在隐藏 Collider；排查当前玩家出生位置的上方 Collider 后，未发现头顶阻挡。

## 根因

问题由 `PlayerController.FixedUpdate` 中的斜坡贴地垂直速度修正造成。

当前逻辑顺序为：

1. 当 `jumpQueued && grounded` 时，将 `velocity.y` 设置为 `jumpVelocity`；
2. 下一次物理帧中，若 `grounded` 仍为 `true`，且没有新的跳跃输入，则执行斜坡修正：

```csharp
velocity.y = velocity.x * -groundNormal.x / groundNormal.y;
```

原地跳时 `velocity.x` 为 `0`，该式会将 `velocity.y` 重置为 `0`，取消刚刚施加的跳跃初速度。

### 数值依据

当前玩家参数：

- `jumpVelocity = 5.9`；
- `Time.fixedDeltaTime = 0.02s`；
- `groundCheckDistance = 0.12`。

起跳后的一个物理步理论上升高度约为 `5.9 × 0.02 = 0.118`，与 `groundCheckDistance` 的 `0.12` 几乎相同。因此，起跳后的第一帧仍可能被地面检测判定为 `grounded`，斜坡逻辑随即清除向上的速度，只留下约一个物理步的极小跳跃。

碰撞解算、初始接触间距和时间步的细微差异会使该帧偶尔不再被判定为 `grounded`，故同一位置存在“有时小跳、有时正常”的概率表现。

该代码路径由提交 `0669e41` 的斜面移动抖动修复引入。

## 修复目标

保留斜坡行走时的垂直速度补偿，同时确保已起跳、正在向上运动的玩家不会被斜坡修正覆盖跳跃初速度。

## 实施步骤

### 1. 限制斜坡修正的速度方向

在 `Assets/Common/Scripts/Characters/PlayerController.cs` 的斜坡修正分支增加向上速度保护。

当前条件：

```csharp
else if (grounded && TryGetGroundSurfaceNormal(out var groundNormal))
```

调整为仅在当前垂直速度不为明显正值时执行，例如：

```csharp
else if (grounded && velocity.y <= 0.01f && TryGetGroundSurfaceNormal(out var groundNormal))
```

建议将 `0.01f` 提取为语义明确的私有常量，例如 `SlopeGroundingVerticalVelocityTolerance`，避免使用无说明的魔法数值。

### 2. 保持跳跃与地面连接逻辑不变

不修改：

- `jumpQueued && grounded` 时设置 `jumpVelocity` 的行为；
- `groundCheckDistance`、`verticalConnectivityTolerance` 与 `GroundConnectivity2D`；
- One-way Platform、移动平台、攀爬和回溯免疫支撑面的接地处理。

这些逻辑服务于台阶连通、斜坡移动与特殊支撑面；本问题仅需阻止向上跳跃速度被局部斜坡修正覆盖。

### 3. 更新注释

在斜坡修正分支附近补充注释，说明：接地检测在起跳后的短暂阶段可能仍然为真，因此该补偿不得修改玩家已有的向上跳跃速度。

## 验证计划

### 跳跃回归

1. 在平地原地连续跳跃至少 20 次，确认每次均达到正常跳跃高度；
2. 在同一位置快速重复起跳，确认不再出现一个物理步高度的小跳；
3. 在上坡、下坡与坡面静止状态下各连续跳跃至少 10 次；
4. 确认跳跃音效、空中状态和落地音效的触发时机保持正常。

### 斜坡与支撑面回归

1. 在斜坡上持续向上、向下移动，确认不重新出现垂直抖动；
2. 验证台阶连接/跨越逻辑保持可用；
3. 验证 Solid Moving Platform、One-way Platform 与 RewindImmunitySupportSurface 上的跳跃；
4. 验证攀爬脱离后的跳跃、敌人踩踏反弹以及进入/退出回溯。

## 完成标准

- 玩家原地与斜坡上起跳均稳定获得完整跳跃初速度；
- 起跳后短暂保持 `grounded` 不会将正向垂直速度清零；
- 斜坡移动抖动修复继续生效；
- 不引入场景、Prefab 或运行时系统之外的改动。
