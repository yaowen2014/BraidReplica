# Issue #219 执行计划：死亡冻结改为「即将掉出屏幕」触发

日期：2026-09-21
状态：**待确认**——用户确认后执行
关联：GitHub Issue [#219](https://github.com/yaowen2014/BraidReplica/issues/219)

## 一、目标

把玩家死亡后的游戏冻结从「固定时长」改成「**玩家即将掉出屏幕**时触发」，并保持「死亡后相机不再跟随」这一前提（现状已满足，本次写成明确约束）。

## 二、当前实现（基线）

| 项 | 现状 | 出处 |
| --- | --- | --- |
| 冻结触发 | `max(freezeDelaySeconds = 1s, player.MinimumDeathPresentationSeconds ≈ 0.82s)`，`Time.unscaledDeltaTime` 累计 | `PlayerDeathWorldFreezeController`（挂 `Assets/Common/Prefabs/Systems/TimeRewindManager.prefab`） |
| 相机死后行为 | 死亡后停止跟随（直接 return） | `CameraFollowPlayer2D.cs:97`、`CameraRegionController.cs:59` |
| 死亡后碰撞体 | 关闭（尸体必然继续下落） | `PlayerController.cs:1733`、`:1741` |
| 冻结实现 | `TimeRewindManager.SetDeathFreezeActive(true)`，时间线停止推进 + 各系统自我门控（33 处引用），**不改 `Time.timeScale`** | `TimeRewindManager.cs:325`、`:202-210` |

## 三、方案（推荐）

把 `PlayerDeathWorldFreezeController` 里的「计时触发」换成「**视口触发**」：

1. 新增字段：
   - `screenEdgeMargin = 0.05f`：视口比例形式的余量，用于判定"即将出屏"（例如距下边缘 5% 屏高以内就触发）；
   - `gameplayCamera`：可选注入；为空时回退 `Camera.main`；
   - 方向开关（默认只查下边缘，是否扩展见第七节）。
2. 判定核心（每帧、玩家已死亡时）：

   ```csharp
   var viewport = camera.WorldToViewportPoint(player.transform.position);
   var aboutToLeaveScreen = viewport.z >= 0f &&
       (viewport.y <= screenEdgeMargin || viewport.x <= screenEdgeMargin ||
        viewport.x >= 1f - screenEdgeMargin || viewport.y >= 1f - screenEdgeMargin);
   if (aboutToLeaveScreen) manager.SetDeathFreezeActive(true);
   ```

   用**视口比例**而不是世界单位，天然适配不同分辨率与屏幕比例；`viewport.z` 用来排除"在相机背后"的异常情况。
3. 保留现有门控：`!player.IsDead → ResetFreezeState()`、`IsRewinding || IsDeathFreezeActive → return`；冻结后不再重复触发。
4. `freezeDelaySeconds` / `MinimumDeathPresentationSeconds` 的去留（保留为上限保护 or 彻底不用）见第七节第 3 点。

## 四、执行步骤（确认后）

1. 改 `Assets/Common/Scripts/GameFlow/PlayerDeathWorldFreezeController.cs`：视口判定 + 可配余量 + 相机引用（回退 `Camera.main`）。
2. Play 模式复测（见第五节），逐次记录数据。
3. 同步知识点场景：`Assets/KnowledgeChecks/Checks/KC028_PlayerDeathWorldFreeze/` 目前只有 Builder 与场景、没有 README；本次补一份 README，写明新触发条件与观察方式（成功判定、观察点、关键变量）。
4. EditMode 全量对基线（**175 通过 / 3 既有失败**）。
5. 提交：`feat(gameflow): 死亡冻结改为玩家即将掉出屏幕时触发 (#219)`，正文写取舍与验证结论，长文引用本计划；并在 Issue #219 补一条含验证数据的评论。

## 五、验收标准与验证数据

1. **触发正确**：玩家死亡后相机保持不动，尸体继续下落，在**即将离开可视范围**时冻结；冻结瞬间画面的边缘仍能看到尸体（记录视口坐标应落在 `screenEdgeMargin` 之内）。
2. **分辨率/比例无关**：至少 16:9 与一个更宽或更窄的比例各测一次，都不得出现"已经掉出屏幕才冻结"。
3. **不是固定时长**：记录"死亡瞬间 → 冻结瞬间"的时间差，应随坠落高度变化；至少比较"平地死亡"与"高台死亡"两组（数据不同即证明与固定 1 秒无关）。
4. **冻结内容不回归**：`IsDeathFreezeActive == true`、时间线停止推进、敌人/炮台/粒子/音乐停止、交互提示按现有条件显示时间回溯提示；玩家复活后解冻。
5. **不依赖 timeScale**：暂停状态（系统菜单）下判定仍然有效；收尾自查 `Time.timeScale == 1`、`AudioListener.pause == false`、编辑器不在 Play 模式。
6. EditMode 结果与基线一致（3 条既有失败不变）。

## 六、风险与回滚

1. 视口判定依赖"当前游戏相机"：关卡里若存在多个相机（例如 UI 相机），需要有明确取用规则——默认 `Camera.main`（关卡的 `Main Camera` 带 `MainCamera` tag），并允许 Inspector 注入。
2. 若相机在死亡瞬间仍处于区域切换缓动中，判定基准会随之变化；用"当前相机视口"判定天然兼容，但验证时要在有相机区域（`CameraRegionController`）的关卡各测一次。
3. 极小关卡里死亡时玩家可能已在边缘附近，冻结会在死亡后几乎立刻触发——这符合"即将出屏"的语义，验证时按视口坐标核对即可。
4. 回滚：改动集中在一个组件的触发逻辑，`git revert` 单次提交即可。

## 七、待你确认

1. 判定方向：只查**下边缘**（死亡弹跳后下落），还是左/右/上边缘也一起查（被击飞的情形）？
2. 余量取 `0.05`（视口比例，约 5% 屏高）是否合适？
3. `freezeDelaySeconds` / `MinimumDeathPresentationSeconds` 是否保留为"上限保护"（例如 3s，仅在视口判定异常时兜底），还是完全按视口判定、彻底不用固定时间？按你上一条澄清（尸体必然出屏），我**建议彻底不用固定时间**，只保留视口判定。
