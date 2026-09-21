# KC028 Player Death World Freeze

## 场景路径

`Assets/KnowledgeChecks/Checks/KC028_PlayerDeathWorldFreeze/Scenes/KC028_PlayerDeathWorldFreeze.unity`

## 这个场景在验证什么

玩家死亡后**游戏世界冻结的触发时机**：世界不再按"固定时长"冻结，而是在**玩家（尸体）即将掉出屏幕底边**时冻结。

## 成功判定标准

1. 玩家死亡后**相机保持不动**（`CameraFollowPlayer2D` / `CameraRegionController` 在 `player.IsDead` 时停止跟随）；
2. 尸体继续下落，当**尸体下边缘**进入屏幕下边缘上方 `bottomEdgeMargin`（默认 0.02 = 屏高 2%）以内时，`TimeRewindManager.IsDeathFreezeActive` 变为 `true`，画面冻结且尸体仍停在屏幕底边附近可见；
3. 冻结**不是暂停**：`Time.timeScale` 仍为 1，停止推进的是时间线与各系统的模拟门控（`ShouldAdvanceWorldSimulation()`）；
4. 冻结时刻与死亡时刻的时间差**随坠落高度变化**（不是固定的 1 秒）；
5. 玩家复活后自动解冻（`!player.IsDead → SetDeathFreezeActive(false)`）。

## 如何操作和观察

1. Play 模式进入场景；
2. 走进致命区域让玩家死亡（或在 Console/REPL 里调用 `PlayerController.Die()`）；
3. 观察尸体继续下落、越过屏幕底边前画面冻结；用探针记录冻结瞬间尸体下边缘的视口 Y 坐标（应 ≤ `bottomEdgeMargin`）。

## 关键变量与对照项

| 变量 | 说明 |
| --- | --- |
| `bottomEdgeMargin` | 挂在 `TimeRewindManager.prefab` 的 `PlayerDeathWorldFreezeController` 上，默认 0.02（视口比例，按屏高算），越大越早冻结 |
| 坠落高度 | 从不同高度死亡，死亡→冻结的时间差应随之变化（验证"不是固定时长"） |
| 屏幕分辨率/比例 | 判定只用视口坐标的 Y，与屏幕比例无关；可在不同 Game View 尺寸下各测一次 |

## 相关代码

- `Assets/Common/Scripts/GameFlow/PlayerDeathWorldFreezeController.cs`（触发判定）
- `Assets/Common/Scripts/Camera/CameraFollowPlayer2D.cs`、`CameraRegionController.cs`（死亡后停止跟随）
- `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`（`SetDeathFreezeActive` / `IsDeathFreezeActive`）

## 重建

Unity 菜单：`Tools/KC028/Build Or Rebuild Player Death World Freeze Validation Scene`

## 当前结论

触发条件已从"固定时长（`max(1s, 死亡弹跳物理时长)`）"改为"尸体下边缘即将离开屏幕底边"，其余行为（时间线停止、各系统停摆、复活解冻）保持不变。
