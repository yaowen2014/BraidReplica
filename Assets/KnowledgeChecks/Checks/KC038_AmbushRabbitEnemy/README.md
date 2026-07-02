# KC038 伏击兔敌人验证

## 目标

验证伏击兔敌人的完整链路：

1. 隐藏与激活
2. 发呆、水平小跳、水平跳
3. 攻击前摇、大跳与后摇
4. 玩家踩踏、危险接触与攻击命中
5. 时间回溯恢复

## 场景路径

`Assets/KnowledgeChecks/Checks/KC038_AmbushRabbitEnemy/Scenes/KC038_AmbushRabbitEnemy.unity`

## 重建方式

菜单：

`Tools/KC038/Build Or Rebuild Ambush Rabbit Enemy Validation Scene`

## 动画资源说明

所有伏击兔动画都来自：

`Assets/Images/Character/AmbushRabbit/AmbushRabbitSprite.png`

当前 builder 使用显式帧列表组装 clips，对应关系为：

1. 第一行：`Activate`
2. 第二行：`Idle`
3. 第四行：`HorizontalJump`
4. 第五行前两帧：`AttackWindup`
5. 第五行中间三帧：`AttackJump`
6. 第五行最后三帧：`AttackRecovery`

说明：

1. 图集中被自动切成独立小块的装饰叶片，本版未做多层合成
2. 当前动画只使用主身体帧序列

## 预期验证点

1. `Rabbit_Activate` 在玩家接近前保持伪装，进入半径后才激活
2. `Rabbit_HorizontalJump` 会在同高度上用水平跳逼近玩家
3. `Rabbit_IdleAndSmallJump` 在玩家位于上方平台时会发呆，位置变化后会切换为小跳追击，但小跳与水平跳共用 `HorizontalJump` 动画
4. `Rabbit_Attack` 在近距离会执行“前摇 -> 大跳 -> 后摇”
5. `Rabbit_Hazard` 可以被危险地形杀死
6. 玩家从顶部踩中伏击兔主体时可以踩死它并触发反弹
7. 玩家从侧面接触主体时会死亡
8. 回溯后伏击兔的隐藏、激活、攻击和死亡状态都能恢复一致
