# KC037 食人花敌人验证

## 目标

验证食人花管道敌人的基础循环、接触即死语义和时间回溯兼容性。

## 场景路径

`Assets/KnowledgeChecks/Checks/KC037_PipePlantEnemy/Scenes/KC037_PipePlantEnemy.unity`

## 场景内容

场景包含四株食人花：

1. `PipePlant_Default`
2. `PipePlant_Offset`
3. `PipePlant_EnemyLane`
4. `PipePlant_Variant`

其中多株实例使用不同 `startPhaseOffset`，并且管道视觉只使用 `DeviceSprite_46 ~ DeviceSprite_52`。

## 预期验证点

1. 食人花默认从管道内部隐藏开始
2. 行为按“隐藏 -> 露出 -> 停留 -> 缩回”循环
3. 露出时播放一次食人花帧动画
4. 缩回时不播放缩回动画，只做位移回缩
5. 外露中的食人花接触玩家会立即死亡
6. 外露中的食人花接触巡逻敌人会立即死亡
7. 玩家从上方接触食人花时，不会触发踩踏反弹或踩死食人花
8. 多株食人花可按不同相位错峰运行
9. 回溯后食人花的位置、阶段和危险状态能恢复到历史时刻

## 重建方式

菜单：

`Tools/KC037/Build Or Rebuild Pipe Plant Enemy Assets`
