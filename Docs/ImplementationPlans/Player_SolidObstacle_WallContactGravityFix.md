# Player SolidObstacle Wall Contact Gravity Fix

## 目标

修复玩家在跳跃状态下横向碰触 `SolidObstacle` 时不再正常下坠的问题，确保玩家在贴到竖直障碍表面时依旧持续受到重力影响。

## 问题判断

当前问题的根因判断为：

1. `PlayerController` 在空中持续按左右移动时，每个 `FixedUpdate` 都会持续写入横向速度
2. `Player` 与 `SolidObstacle` 当前都使用默认 2D 物理材质
3. 默认接触摩擦会在玩家持续顶住竖直墙面时产生明显的竖直阻滞
4. 最终表现为玩家横向碰墙后不再正常下坠，看起来像重力失效

## 执行步骤

### 1. 新增通用低摩擦 2D 物理材质

在项目中新增一个通用 `PhysicsMaterial2D`，用于消除墙体接触时的多余摩擦。

建议特性：

1. 摩擦力为 `0`
2. 弹性为 `0`
3. 作为通用平台角色碰撞材质使用

### 2. 把材质接到 Player

修改：

1. `Assets/Common/Prefabs/Characters/Player.prefab`

将玩家主 `BoxCollider2D` 绑定到新的低摩擦材质，避免玩家在空中横向顶墙时因为默认摩擦而悬停。

### 3. 把材质接到 SolidObstacle

修改：

1. `Assets/Common/Prefabs/Environment/SolidObstacle.prefab`

将 `SolidObstacle` 的 `BoxCollider2D` 也绑定到同一低摩擦材质，确保固定障碍与玩家接触时不再产生导致“贴墙不掉落”的高摩擦效果。

### 4. 保持玩家移动脚本逻辑不做复杂化修改

本次优先不修改：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`

原因：

1. 当前横向速度写法本身是常见平台角色实现
2. 问题更接近碰撞摩擦配置，而不是输入状态机错误
3. 先用物理材质修正，风险更小，改动面更集中

### 5. 让修复覆盖同类固定实体的复用能力

本次修复以 `SolidObstacle` 为直接目标，但处理方式应具备通用性。

要求：

1. 修复不只对 `KC005` 场景有效
2. `Assets/Common/Prefabs/Environment/` 下的固定实体能力后续继续复用时，也默认继承正确的低摩擦接触行为

### 6. 做针对性回归验证

重点验证以下行为：

1. 玩家跳跃过程中横向撞到 `SolidObstacle` 后，仍会继续下坠
2. 玩家地面左右移动不出现异常打滑
3. 梯子、篱笆、单向平台行为不受影响
4. 敌人与固定障碍的现有接触行为不被误伤

## 边界说明

1. 本次不引入新的“贴墙状态”或“墙滑状态”逻辑
2. 本次不重写玩家空中移动控制
3. 本次优先通过物理材质解决问题，不额外扩大到其他尚未暴露问题的角色状态机改造
