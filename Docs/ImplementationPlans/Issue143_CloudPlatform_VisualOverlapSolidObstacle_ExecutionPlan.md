# Issue #143：云平台与 SolidObstacle 部分视觉重叠即淡出

## 目标

当 `CloudPlatform` 的当前可见 Sprite 与带有 `SolidObstacleMarker` 的非 Trigger Collider 发生任意部分重叠时，立即进入现有的障碍物淡出流程。

同时保留现有的前向短距离检测：云平台尚未重叠、但下一固定帧会撞到 SolidObstacle 时，仍需提前淡出。

## 问题结论

当前 `CloudPlatform.WillHitSolidObstacle()` 仅对根节点的 `EdgeCollider2D` 向移动方向执行 `Collider2D.Cast`。

`EdgeCollider2D` 只表示云平台顶部的支撑线，不覆盖整个可见 Sprite。因此当 Sprite 已与 SolidObstacle 产生局部视觉重叠、但支撑线或前沿 Cast 尚未命中时，不会触发淡出。

不能只追加 `EdgeCollider2D.OverlapCollider`：该检测仍只覆盖这条边线，无法满足“视觉上部分重叠即消失”的需求。

## 实施步骤

### 1. 扩展 CloudPlatform 障碍检测

修改 `Assets/Common/Scripts/Environment/CloudPlatform.cs`：

- 保留现有 `bodyCollider.Cast(...)` 前向检测，继续处理即将撞上的 SolidObstacle。
- 新增当前视觉范围检测，使用 `spriteRenderer.bounds` 表示已经裁剪并显示出来的 Sprite 实际范围。
- 使用 Physics2D 的盒形重叠查询和预分配 Collider 缓冲区，避免 FixedUpdate 中产生 GC。
- 通过 `ContactFilter2D` 排除 Trigger；命中的 Collider 必须经 `SolidObstacleMarker` 识别为 SolidObstacle。
- 当前视觉重叠或前向 Cast 任一命中时，`WillHitSolidObstacle()` 返回 `true`。

### 2. 保持现有生命周期与回溯行为

不改动下列既有逻辑：

- 命中后继续调用 `BeginSolidObstacleFadeOut()`。
- 淡出期间 `IsActiveSupportSurface` 为 false，平台不再作为支撑面。
- 淡出完成后通过 `DeactivateLifecycle()` 结束生命周期。
- `Snapshot` 中已有的淡出时间、生命周期存在状态、淡出状态与物理模拟状态继续用于时间回溯恢复。

### 3. 扩展 KC016 验证场景

修改 `KC016_CloudPlatformCannon` 的构建器或验证场景：

- 新增一个仅与云平台 Sprite 局部重叠的 SolidObstacle 用例。
- 该用例不能依赖 EdgeCollider2D 正面 Cast 才触发，以验证视觉范围检测确实生效。
- 保留现有前方障碍物用例，作为前向 Cast 回归验证。
- 如场景有说明文字，标明两个用例各自验证的行为。

## 验证步骤

1. 部分视觉重叠
   - 生成的云平台 Sprite 与 SolidObstacle 发生局部重叠。
   - 确认下一物理更新即开始淡出，且平台立即不再是有效支撑面。

2. 前向预判
   - 平台尚未重叠，但前方短距离内存在 SolidObstacle。
   - 确认仍会触发淡出。

3. 非目标碰撞
   - 普通地面、OneWayPlatform、Trigger 或不含 `SolidObstacleMarker` 的 Collider 不得触发淡出。

4. 时间回溯
   - 分别从碰撞前、淡出中、淡出完成后开始回溯。
   - 确认云平台的可见性、支撑能力、物理模拟状态与淡出进度恢复正确。

5. 实际关卡
   - 在至少一个包含云平台大炮与 SolidObstacle 的 World2 实际关卡中复核。

## 完成标准

- Sprite 的任意局部重叠均会触发云平台淡出。
- 原有前向预判淡出行为保持有效。
- 不误伤非 SolidObstacle 对象。
- 不破坏云平台生成、移动、承载玩家或时间回溯。
- KC016 和实际 World2 关卡验证通过，且无新增 Console 错误。
