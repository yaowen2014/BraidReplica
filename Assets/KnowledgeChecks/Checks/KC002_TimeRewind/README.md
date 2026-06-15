# KC002 Time Rewind

## 问题现象

在 `KC002` 中按住 `Shift` 触发时间回溯时，玩家或敌人的位置回放不是严格按实际位移历史倒序播放，而是会出现来回跳动的现象。

示例：

1. 时刻 1，玩家位置是 `(0, 0)`
2. 时刻 2，玩家位置是 `(1, 0)`
3. 进入回溯后，画面可能表现为 `(0, 0) -> (1, 0) -> (0, 0) -> (1, 0)`

这个现象会让回溯看起来像卡顿、抖动，或者像“历史顺序错了”。

## 原因分析

### 直接原因

当前实现里，回溯开始时虽然会先关闭 Rigidbody2D 模拟，但在每一帧应用历史快照时，又把 `body.simulated` 恢复成了快照里录下来的值。

而正常录制阶段的大多数快照，`simulated` 都是 `true`。

结果就是：

1. 回溯刚开始时，系统把物理关掉
2. 回溯执行一帧 `StepBackward()` 时，又把 Rigidbody2D 重新打开
3. 物理系统和回溯系统开始同时影响同一个对象的位置
4. 于是出现“回溯写入的位置”和“物理解算后的位置”互相打架的情况

这就是回放过程中出现 `A -> B -> A -> B` 反复跳动的核心原因。

### 为什么看起来像顺序错了

从表象上看，问题像是“快照栈没有按正确顺序回放”。

但结合当前代码，真正的问题更接近：

1. 回溯系统正在按历史快照写位置
2. 物理系统又在同一段时间继续参与对象状态更新
3. 两套状态源同时写同一个对象，导致位置来回覆盖

所以主问题不是“快照出栈顺序错误”，而是“回溯期间物理没有被严格冻结”。

### 受影响的代码点

1. `Scripts/RewindableRigidbody2D.cs`

   `OnRewindStart()` 中会执行：

   ```csharp
   body.simulated = false;
   ```

   但 `ApplySnapshot()` 中又会执行：

   ```csharp
   body.simulated = snapshot.Simulated;
   ```

   这样会在回溯进行中重新开启 Rigidbody2D 模拟。

2. `Scripts/KC002EnemyPatrol.cs`

   `OnRewindStart()` 中同样会先关闭模拟：

   ```csharp
   body.simulated = false;
   ```

   但 `StepBackward()` 中又恢复了：

   ```csharp
   body.simulated = snapshot.Simulated;
   ```

   所以敌人也存在同样的问题。

### 次级风险

即使主问题修掉，`Rigidbody2D.interpolation` 也可能让回溯的视觉表现不够“逐帧硬切”。

它不是这次 `A -> B -> A -> B` 跳动的主因，但可能放大“拖影感”或“回放不够干净”的观感问题。

## 修复计划

### 主修复

1. 调整回溯期间的 Rigidbody2D 策略

   在回溯进行中，Rigidbody2D 必须始终保持 `simulated = false`。

2. 修改 `RewindableRigidbody2D`

   在 `ApplySnapshot()` 中不再恢复：

   ```csharp
   body.simulated = snapshot.Simulated;
   ```

   回溯时只恢复：

   1. `Position`
   2. `Rotation`
   3. `LinearVelocity`
   4. `AngularVelocity`
   5. `Active`

3. 修改 `KC002EnemyPatrol`

   在 `StepBackward()` 中同样不再把 `body.simulated` 写回快照值。

   回溯期间敌人的 Rigidbody2D 也应保持关闭，只恢复：

   1. 位置
   2. 旋转
   3. 速度
   4. 死亡状态
   5. 碰撞体启用状态
   6. 渲染启用状态

4. 把物理恢复集中到 `OnRewindEnd()`

   回溯结束后，再根据对象当前所停留的最终状态，统一决定是否重新开启物理模拟。

   例如：

   1. 存活对象：重新开启 Rigidbody2D 模拟
   2. 死亡对象：保持关闭

5. 确保玩家和敌人状态恢复对称

   特别是“死亡后回溯恢复”的情况，要保证：

   1. 显示状态正确
   2. 碰撞体状态正确
   3. Rigidbody2D 模拟状态正确

### 可选优化

如果主修复完成后，回溯仍然看起来有轻微拖影或不够顺滑，可以追加下面的可选优化：

1. 回溯开始时临时关闭 `Rigidbody2D.interpolation`
2. 回溯结束后恢复原来的插值设置

这一步不是主修复的一部分，建议在确认主问题解决后再评估是否需要。

## 验证方式

### 现有调试能力

当前关卡已经加入位移轨迹调试能力：

1. 按 `F2` 开启或关闭轨迹调试
2. 正常移动轨迹显示为红色
3. 回溯轨迹显示为绿色

### 修复后预期

修复完成后，回溯轨迹应满足：

1. 绿色轨迹严格按历史位置倒序回放
2. 不再出现 `A -> B -> A -> B` 交替跳动
3. 玩家和敌人在回溯时都不再表现出明显卡顿

### 建议检查项

1. 玩家在水平移动一段距离后按住 `Shift`，观察绿色轨迹是否单调反向回放
2. 玩家跳跃后按住 `Shift`，观察空中轨迹是否稳定回退
3. 敌人移动一段距离后按住 `Shift`，观察敌人轨迹是否稳定回退
4. 玩家或敌人进入“消失/死亡”状态后再回溯，确认显示、碰撞和物理都能恢复一致

## 相关文件

1. 场景文件：`Scenes/KC002_TimeRewind.unity`
2. 回溯管理：`Scripts/TimeRewindManager.cs`
3. 玩家刚体回溯：`Scripts/RewindableRigidbody2D.cs`
4. 敌人回溯：`Scripts/KC002EnemyPatrol.cs`
5. 玩家控制：`Scripts/KC002PlayerController.cs`
6. 位移调试：`Scripts/KC002MovementTraceDebug.cs`
7. 位移调试发射器：`Scripts/KC002MovementTraceEmitter.cs`

## 补充文档

1. `IgnoreTimeRewind` 材质发光最小实现方案：`IgnoreTimeRewindGlowPlan.md`
