# KC036 巡逻敌人拾取并掉落钥匙验证

## 目标

验证 `EnemyPatrol`、`KeyPickup`、`KeyDoor` 和时间回溯链路在“敌人拾钥并掉钥”需求下的完整表现。

## 场景路径

`Assets/KnowledgeChecks/Checks/KC036_EnemyKeyPickupDrop/Scenes/KC036_EnemyKeyPickupDrop.unity`

## 场景内容

场景分成两段：

1. 门前区域：
   - `Enemy_GroundCarrier` 会先拾取 `Key_GroundPrimary`
   - 同一路线上还有 `Key_GroundIgnored`，用于验证敌人已持钥后不会重复拾取
   - `Door_PlayerOnly` 挡在右侧，用于验证敌人持钥碰门不会自动开门
2. 门后区域：
   - `Enemy_AirCarrier` 会从高台走出并在空中接触 `Key_Airborne`
   - `Enemy_Repickup` 用于验证掉落后的钥匙可被其他敌人再次拾取

## 预期验证点

1. 地面巡逻敌人接触钥匙后会自动拾取
2. 已持钥敌人不会拾取第二把钥匙
3. 敌人持钥接触 `KeyDoor` 时不会自动开门
4. 玩家击杀持钥敌人后，掉落钥匙可被玩家拾取并用于开门
5. 敌人走出平台下落过程中也能拾取空中的钥匙
6. 持钥敌人死亡后，钥匙会回到场景可拾取位置
7. 掉落后的钥匙可以被另一只敌人再次拾取
8. 回溯到“拾钥前 / 持钥中 / 掉钥后”三个阶段时，钥匙状态不会重复或丢失

## 建议验证顺序

1. 先观察 `Enemy_GroundCarrier` 拾取 `Key_GroundPrimary`，确认 `Key_GroundIgnored` 仍留在地面
2. 等敌人撞到 `Door_PlayerOnly`，确认门不会被敌人打开
3. 从上方踩死敌人，拾回钥匙并打开门
4. 进入右侧区域，观察 `Enemy_AirCarrier` 在掉落过程中拾取 `Key_Airborne`
5. 击杀 `Enemy_AirCarrier`，确认钥匙掉回地面后可被 `Enemy_Repickup` 再次拾取
6. 在上述任一阶段触发时间回溯，确认钥匙会正确回到对应历史状态

## 重建方式

菜单：

`Tools/KC036/Build Or Rebuild Enemy Key Pickup Drop Scene`
