# KC062 集中式全局时间线固定帧回归矩阵

实现入口：`KC062GlobalFrameDiagnostics` 的 F10 自动探针。探针从一个已完成注册的
全局帧建立基线；所有断言均在 Play Mode 内按 `FixedUpdate` 推进，不依赖人工移动或
人工按键。目标帧通过 `TimeRewindManager.TryRestoreGlobalFrame` 直接物化，随后继续
正常时间以验证分支截断。

| 站点 | 基线前置条件 | 固定帧事件 | 目标帧与断言 | 分支/豁免断言 |
| --- | --- | --- | --- | --- |
| 玩家、钥匙、钥匙门 | 玩家存活，钥匙未收集，门关闭 | 将物理玩家依次置于钥匙和门的碰撞范围，各等待两个物理帧 | 钥匙已收集、玩家持钥；门打开且钥匙被消费；恢复基线后由全局帧摘要逐通道比对 | 退出回溯后，钥匙实体 Collider 仍忽略玩家实体 Collider，但拾取 Trigger 不可被忽略；玩家再次接近可再次拾取，且未来帧被删除 |
| 拉杆、实心移动平台 | 玩家可进入拉杆 Trigger，拉杆与平台已序列化绑定 | 玩家进入 Trigger 一帧后调用带重叠前置条件的 `TryInteract(player)` | 拉杆方向和平台方向均改变；恢复基线后摘要一致 | 同上 |
| PatrolEnemy、清敌门 | 仅跟踪的 PatrolEnemy 存活，门锁定 | 调用敌人的正常 `Die()` 生命周期入口，等待一个物理帧 | 敌人死亡，清敌门解锁；恢复基线后摘要一致 | 同上 |
| 投射物炮台与投射物 | 炮台为可回溯实体 | 等待下一枚投射物生成（最多 160 个物理帧） | 新投射物具有非场景绑定的 `RewindEntity`；恢复到其生成前基线后，该实体未物化/未激活 | 分支后原未来帧不可查询 |
| 云平台炮台与生成云平台 | 炮台带 `IgnoreTimeRewind` | 等待下一平台生成（与投射物同一 160 帧窗口） | 生成云平台有运行时实体并继承 `IgnoreTimeRewind` | 直接恢复到生成前基线时，豁免云平台仍激活且保持豁免 |
| 场景云平台、伏击兔、食人花、视差、音乐、豁免标记 | KC062 已加载所有 station | F10 前进行对象覆盖校验 | 每个对象类别必须存在，缺任一项立即失败 | 时间线通用帧摘要同时覆盖已注册权威通道；表现对象由其现有暂停/恢复实现处理 |

补充证据：`TimeRewindManagerGlobalTimelineTests.DirectRestoreBackwardNavigationAndForwardNavigationReachTheSameTargetState`
在彼此隔离的 fixture 世界中比较直接恢复、反向历史浏览、正向历史浏览；它避免将
某一路径的实体实例、Physics2D 忽略关系或派生状态带入另一路径。KC062 F10 则承担
真实 prefab、物理交互、工厂生成、豁免继承与分支的场景级回归。

当前 F10 通过条件的摘要为：关系状态、生命周期生成、豁免继承、直接恢复及分支截断
均成功。失败摘要会指出缺失 station、具体交互、生成窗口或回退后的生命周期/豁免差异。

## 按需帧导出

KC062 运行中按 `F12` 会将当前帧及之前最多 119 个**实际保留**的全局帧导出到
`Library/TimeRewindDiagnostics/`；按 `Shift+F12` 导出完整保留窗口。FrameId 从管理器的
只读实际帧列表取得，因此分支截断产生的未来帧或 FrameId 空洞不会被误认为有效历史。
导出仅查询 `TryInspectGlobalFrame` 的分离数据，JSON 同时保存 Base64 原始 payload 与
Transform/Rigidbody2D 摘要，且不会恢复、捕获或修改时间线状态。
