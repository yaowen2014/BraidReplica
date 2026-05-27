# KC003 Key Door Rewind Implementation Plan

## 目标

基于现有 `Assets/Common` 能力实现 `KC003`，完成“钥匙开门 + 时间回溯”玩法，不重复造玩家和回溯基础逻辑。

## 执行步骤

### 1. 新建 `KC003` 目录和场景

创建 `Assets/KnowledgeChecks/Checks/KC003_KeyDoorRewind/Scenes/KC003_KeyDoorRewind.unity`，场景中放入：

1. `Main Camera`
2. `TimeRewindManager`
   直接复用 `Assets/Common/Prefabs/Systems/TimeRewindManager.prefab`
3. `Player`
   直接复用 `Assets/Common/Prefabs/Characters/Player.prefab`
4. 一段简单地板
5. 一个 `Key`
6. 一个 `Door`

### 2. 只新增 `KC003` 专属交互脚本

新增到 `Assets/KnowledgeChecks/Checks/KC003_KeyDoorRewind/Scripts/`：

1. `KC003PlayerKeyState.cs`
2. `KC003KeyPickup.cs`
3. `KC003Door.cs`

不再新建 `KC003PlayerController.cs`，因为移动和跳跃已由 Common 下的 `PlayerController.cs` 提供。

### 3. 让玩家具备“单把钥匙状态”和可见反馈

`KC003PlayerKeyState` 负责：

1. 记录玩家是否持有钥匙
2. 参与时间回溯，恢复 `HasKey`
3. 控制一个简单可见反馈

反馈方案采用最轻量实现：给玩家挂一个小的子物体作为“钥匙标记”，有钥匙时显示，没有钥匙时隐藏。

### 4. 实现钥匙拾取，并纳入回溯

`KC003KeyPickup` 负责：

1. 检测玩家靠近后自动拾取
2. 拾取后让钥匙实体消失
3. 通知 `KC003PlayerKeyState` 进入持钥状态
4. 参与时间回溯，恢复“已拾取 / 未拾取”和可见状态

实现上不让钥匙附着跟随玩家移动，先按 PRD 的最低要求实现“拾取后场景消失 + 玩家身上有持钥反馈”。

### 5. 实现门阻挡、开门和回溯

`KC003Door` 负责：

1. 未开门时保持可见和可阻挡
2. 玩家无钥匙接触门时，门不变化，玩家不能穿过
3. 玩家有钥匙接触门时，门立即消失并失去碰撞
4. 同时消费钥匙，清空玩家持钥状态
5. 参与时间回溯，恢复“门存在 / 已开启消失”

### 6. 处理回溯状态一致性

要保证回溯到不同时间点时，以下三组状态严格一致：

1. 玩家 `HasKey`
2. 钥匙是否已被拾取
3. 门是否已开启

实现方式：

1. `KC003PlayerKeyState` 实现 `IRewindable`
2. `KC003KeyPickup` 实现 `IRewindable`
3. `KC003Door` 实现 `IRewindable`

每个对象只保存自己的关键状态，不把全部状态挤在一个脚本里。

### 7. 场景布局和验证

场景采用线性路径：

1. 玩家出生点
2. 前方先放钥匙
3. 更靠前放门

完成后按 PRD 验证以下场景：

1. 不拿钥匙直接碰门，无法通过
2. 拿钥匙后碰门，门消失
3. 拿钥匙后立刻回溯，钥匙恢复
4. 开门后回溯到开门前，门恢复且玩家重新持钥
5. 长时间回溯时，玩家、钥匙、门三者状态保持一致

## 边界说明

1. 优先复用 Common 下的 `Player` 和 `TimeRewindManager`
2. 本次不在 `KC003` 中放入 `Enemy`
3. 不修改 Common 功能逻辑，除非实现过程中发现 PRD 无法满足
4. 由于玩家当前只会持有一把钥匙，本方案不引入通用 `Inventory` 概念，只保留一个轻量的玩家持钥状态组件
