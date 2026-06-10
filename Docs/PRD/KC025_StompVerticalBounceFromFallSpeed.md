# 踩踏敌人后反弹速度按下落速度取大值 PRD

## 需求名称

踩踏敌人后反弹速度按下落速度取大值

## 背景

当前项目中，玩家从上方成功踩踏敌人后，会获得一个固定的向上反弹速度。当前行为本质上等价于直接把玩家的垂直速度设置为一个固定值。

这个规则虽然简单稳定，但在手感上存在一个问题：当玩家以较快的下落速度踩中敌人时，踩踏后的反弹力度仍然固定不变，导致高速下落踩踏的动量反馈偏弱，动作衔接也不够顺。

本次需求希望调整踩踏后的垂直速度计算方式，使玩家在高速下落踩中敌人时，可以获得不低于当前下落速度反向后的上抛速度；同时仍保留一个可配置的最小踩踏反弹速度，避免低速下落或边缘场景下的反弹过弱。

## 目标

1. 踩踏敌人后，玩家的垂直反弹速度不再固定为单一值。
2. 反弹后的垂直速度取以下两个值中的较大值：
   - 配置的最小踩踏反弹速度
   - 踩踏前玩家当前垂直速度取反后的结果
3. 保证玩家低速踩踏时，仍至少获得一次稳定的最小向上反弹。
4. 保证玩家高速下落踩踏时，反弹力度不会低于其下落速度反向后的结果。
5. 不破坏现有踩踏判定、敌人死亡、玩家移动、时间回溯及其他已有系统。

## 核心规则

玩家成功踩踏敌人后的垂直速度计算公式为：

`NewVerticalVelocity = Max(MinimumStompVerticalSpeed, -CurrentVelocity.y)`

其中：

- `MinimumStompVerticalSpeed`：配置项，表示踩踏后至少获得的最小向上速度
- `CurrentVelocity.y`：玩家踩踏敌人瞬间、应用踩踏反弹前的当前垂直速度
- `-CurrentVelocity.y`：将当前垂直速度反向后的值
- `NewVerticalVelocity`：本次踩踏后应设置给玩家的垂直速度

## 功能说明

### 1. 低速下落或接近静止踩踏

如果玩家踩踏敌人时，当前垂直速度较小，或者 `-CurrentVelocity.y` 小于 `MinimumStompVerticalSpeed`，则踩踏后垂直速度应使用：

`MinimumStompVerticalSpeed`

这保证玩家即使不是高速下落，也能获得稳定、明确的踩踏反弹。

### 2. 高速下落踩踏

如果玩家踩踏敌人时处于较快下落状态，并且 `-CurrentVelocity.y` 大于 `MinimumStompVerticalSpeed`，则踩踏后垂直速度应使用：

`-CurrentVelocity.y`

这意味着玩家下落越快，踩踏后的反弹也会相应更强，从而形成更连贯的动量反馈。

### 3. 上升过程中发生踩踏

如果玩家在垂直速度为正的情况下仍被判定为成功踩踏，则：

1. `CurrentVelocity.y` 为正数
2. `-CurrentVelocity.y` 为负数
3. 最终结果仍应取 `MinimumStompVerticalSpeed`

也就是说，只要踩踏判定成立，最终至少仍会给一次最小向上反弹，不会因为当前正在上升而得到负值或异常值。

## 示例

### 示例 1

- `MinimumStompVerticalSpeed = 6.5`
- `CurrentVelocity.y = -2`

则：

`NewVerticalVelocity = Max(6.5, 2) = 6.5`

结果：使用最小反弹速度 `6.5`

### 示例 2

- `MinimumStompVerticalSpeed = 6.5`
- `CurrentVelocity.y = -8`

则：

`NewVerticalVelocity = Max(6.5, 8) = 8`

结果：使用由当前下落速度反向得到的 `8`

### 示例 3

- `MinimumStompVerticalSpeed = 6.5`
- `CurrentVelocity.y = 3`

则：

`NewVerticalVelocity = Max(6.5, -3) = 6.5`

结果：仍使用最小反弹速度 `6.5`

## 配置要求

1. 将当前固定踩踏反弹速度字段的语义调整为“最小踩踏反弹速度”。
2. 推荐命名为：
   - `minimumStompVerticalSpeed`
   - 或 `MinimumStompVerticalSpeed`
3. 若当前已存在 `stompBounceVelocity` 配置项，可评估以下两种方式：
   - 直接复用该字段，但语义更新为“最小踩踏反弹速度”
   - 重命名为更准确的配置名，并同步相关 Prefab 和验证场景

## 成功判定标准

1. 玩家低速踩踏敌人时，仍然至少获得配置值对应的向上反弹。
2. 玩家高速下落踩踏敌人时，反弹后的向上速度等于下落速度取反后的值，前提是该值大于最小配置值。
3. 不会出现踩踏后垂直速度小于 `MinimumStompVerticalSpeed` 的情况。
4. 不会出现踩踏后仍保持向下速度或得到异常负值的情况。
5. 新规则不会破坏敌人死亡逻辑、踩踏判定逻辑、玩家基础运动逻辑和时间回溯逻辑。

## 实现范围

1. 玩家踩踏敌人后的垂直速度计算逻辑调整。
2. 相关配置字段语义更新。
3. `Player` Prefab 及相关验证场景参数同步。
4. 至少补充一条验证路径，覆盖低速下落和高速下落两种踩踏情况。

## 非目标

1. 不修改踩踏判定条件本身。
2. 不修改敌人死亡方式。
3. 不加入新的连击、得分、特效或音效逻辑。
4. 不重做整个跳跃、重力或空中控制系统。
5. 不处理除“踩踏敌人后反弹速度”之外的其他速度交互。

## 建议验证用例

1. 玩家以较低下落速度踩中敌人，确认反弹速度为 `MinimumStompVerticalSpeed`。
2. 玩家以明显高于最小值的下落速度踩中敌人，确认反弹速度等于 `-CurrentVelocity.y`。
3. 玩家在接近静止或特殊边缘条件下踩中敌人，确认仍获得最小反弹速度。
4. 若存在可复现的上升中踩踏场景，确认结果仍为最小反弹速度，不会出现异常。
5. 在支持时间回溯的场景中验证该逻辑，确认回溯前后行为一致且状态恢复正常。

## 目录建议

1. 需求文档：
   `Docs/PRD/`
2. 主要实现脚本：
   `Assets/Common/Scripts/Characters/PlayerController.cs`
3. 相关验证脚本或场景：
   - `Assets/KnowledgeChecks/Checks/KC001_MarioPrototype/`
   - `Assets/KnowledgeChecks/Checks/KC002_TimeRewind/`
4. 相关配置资源：
   `Assets/Common/Prefabs/Characters/Player.prefab`

## 当前默认假设

1. 该公式只作用于“成功踩踏敌人后的垂直速度设置”这一时刻。
2. `CurrentVelocity.y` 的取值时机为“应用踩踏反弹之前”的玩家当前垂直速度。
3. 本次需求只关心垂直速度，不额外改变水平速度。
4. 若当前项目中存在多个踩踏实现，最终应统一为同一规则，避免行为分叉。
5. 现有实现中若保留 `stompBounceVelocity` 命名，则团队需要明确该字段语义已变为“最小踩踏反弹速度”，避免误解为固定反弹值。
