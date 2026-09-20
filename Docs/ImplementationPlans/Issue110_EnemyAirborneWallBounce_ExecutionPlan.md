# Issue #110：敌人空中撞墙后的反弹与速度衰减——执行计划

关联 Issue：[#110 调整敌人空中撞墙后的反弹与速度衰减](https://github.com/yaowen2014/BraidReplica/issues/110)

## 目标

当存活的巡逻敌人处于空中并撞击左右侧墙时，使其按墙面法线反弹，而不是让水平速度归零并保持原朝向。

反弹后的速度大小应为碰撞前速度大小乘以可配置的保留比例；默认比例为 `0.7`（70%）。该规则适用于所有空中敌人，包括炮台发射后飞行的敌人及从高处掉落的敌人，不限于特定生成来源。

## 现状与约束

- 核心实现位于 `Assets/Common/Scripts/Characters/EnemyPatrol.cs`。
- `EnemyPatrol.Launch()` 当前只负责设置初始速度与朝向；空中阶段没有专门的侧墙反弹处理。
- `FixedUpdate()` 仅在敌人获得地面支撑时处理巡逻速度、障碍转向和平台边缘行为；空中时保留 Rigidbody2D 的物理速度。
- 现有物理碰撞会消耗水平速度，但不会同步更新 `facingDirection`，导致敌人可能贴墙停住且视觉朝向不变。
- 既有的 `IsBlockedAhead()` 已定义了部分应排除的碰撞对象：玩家、其他敌人、移动支撑面与钥匙。
- 本次改动不得影响地面巡逻、死亡飞行、暂停或时间回溯流程。

## 核心规则

1. 反弹仅适用于未死亡、正常存在于时间线且未获得地面支撑的敌人。
2. 仅处理左右侧墙接触：接触法线的水平分量必须明显大于垂直分量。
3. 地面和天花板接触不触发反弹。
4. 玩家、其他敌人、钥匙、移动支撑面等既有非墙体对象不触发反弹。
5. 反射方向由碰撞前速度和接触法线计算；反弹速度大小为碰撞前速度大小 × 速度保留比例。
6. 反弹后必须同步刷新敌人朝向与精灵翻转。
7. 敌人落地后恢复当前巡逻逻辑；不继续维持空中反弹速度。

## 实施步骤

### 1. 增加可配置的速度保留比例

在 `EnemyPatrol` 新增序列化字段：

```csharp
[SerializeField, Range(0f, 1f)]
private float wallBounceSpeedRetention = 0.7f;
```

要求：

- 在 `OnValidate()` 中将数值钳制到 `0–1`。
- Inspector 显示清晰的字段名称，供关卡设计者按敌人实例调节。
- 更新 `Assets/Common/Prefabs/Characters/PatrolEnemy.prefab`，显式保存默认值 `0.7`。

### 2. 记录有效的碰撞前速度

在物理步进中保存空中敌人进入物理求解前的速度，供碰撞回调使用。不得依赖碰撞后 Rigidbody2D 已被物理引擎修改的速度，避免将已归零的水平速度作为反弹依据。

记录条件：

- 敌人存活、正常模拟且未获得地面支撑；
- 速度大小大于极小阈值；
- 回溯或暂停期间不更新该值。

### 3. 实现空中侧墙碰撞反弹

在 `EnemyPatrol` 新增二维碰撞回调，并按以下顺序处理：

1. 确认敌人存活、正常在时间线中、Rigidbody2D 正在模拟，且当前没有地面支撑。
2. 从 `Collision2D` 接触点中选取与本次移动最相对的有效侧墙法线。
3. 使用与 `IsBlockedAhead()` 一致的排除原则，过滤玩家、敌人、钥匙和移动支撑面。
4. 仅接受明显水平的法线，排除地面与天花板。
5. 使用 `Vector2.Reflect(碰撞前速度方向, 接触法线)` 得到反射方向。
6. 将刚体速度设置为：`反射方向 × 碰撞前速度大小 × wallBounceSpeedRetention`。
7. 以反射速度的水平分量调用 `SetFacingDirection()`，刷新移动朝向和精灵朝向。

实现时应加入最小速度阈值与“速度正朝向墙面”判定，避免静止贴墙、接触残留或反弹后同一墙面的重复回调导致速度持续衰减。

### 4. 保持既有状态与物理逻辑兼容

- 敌人已接地时，继续使用当前 `IsBlockedAhead()` 与平台边缘策略转向，不走空中反弹分支。
- `Die()` 后的死亡飞行不触发本功能。
- 回溯/暂停时，遵循现有 `TimeRewindManager` 的物理暂停机制，不产生新的反弹速度。
- 不改变 `Launch()`、生成器或其他敌人类型的职责；该功能由 `EnemyPatrol` 的空中物理碰撞统一承担。

### 5. 构建验证场景与检查

新增或扩展一个包含左右侧墙、可调高度平台和 `PatrolEnemy` 的验证场景。场景需覆盖：

1. 敌人从炮台发射后在空中撞击左、右侧墙。
2. 敌人从高平台掉落、在空中撞击左、右侧墙。
3. 敌人落地后撞墙，验证仍使用原有地面巡逻转向。
4. 修改 Inspector 中的速度保留比例，验证不同数值生效。
5. 发生反弹后执行时间回溯，验证位置、速度与朝向恢复不回归。

完成后运行 Unity 批处理编译，并在 Editor Play Mode 中人工验证运动表现。

## 受影响文件

| 文件 | 变更 |
| --- | --- |
| `Assets/Common/Scripts/Characters/EnemyPatrol.cs` | 新增反弹比例配置、空中碰撞筛选、碰撞前速度记录与反射速度处理。 |
| `Assets/Common/Prefabs/Characters/PatrolEnemy.prefab` | 保存 `wallBounceSpeedRetention = 0.7` 的默认配置。 |
| `Assets/KnowledgeChecks/Checks/KC046_EnemyAirborneWallBounce/Editor/KC046EnemyAirborneWallBounceBuilder.cs` | 新增验证场景构建器。 |
| `Assets/KnowledgeChecks/Checks/KC046_EnemyAirborneWallBounce/Scripts/KC046AirborneWallBounceLauncher.cs` | 为验证敌人设置炮台式发射或直接的空中初速度。 |
| `Assets/KnowledgeChecks/Checks/KC046_EnemyAirborneWallBounce/Scripts/KC046AirborneWallBounceObserver.cs` | 记录首次空中侧墙碰撞后的实际反弹速度与朝向。 |
| `Assets/KnowledgeChecks/Checks/KC046_EnemyAirborneWallBounce/Scenes/KC046_EnemyAirborneWallBounce.unity` | 包含炮台式发射、从高处下落与接地巡逻三组验证用例。 |

## 验收标准

- [ ] 敌人在空中撞击左、右侧墙时均会离开墙面反弹，不再水平停住。
- [ ] 敌人的视觉朝向会与反弹后的水平移动方向一致。
- [ ] 默认比例 `0.7` 时，反弹速度大小约为碰撞前速度大小的 70%。
- [ ] Inspector 将比例改为其他合法数值后，反弹速度按新比例生效。
- [ ] 从高处掉落的敌人与炮台发射的敌人均可触发空中侧墙反弹。
- [ ] 地面、天花板、玩家、其他敌人、钥匙及移动支撑面接触不会误触发该反弹。
- [ ] 敌人落地后的巡逻、障碍转向与平台边缘行为保持不变。
- [ ] 死亡、暂停和时间回溯行为无回归；Unity 编译通过。

## 非目标

- 不为敌人增加多次碰撞后的专用状态机或最大反弹次数限制。
- 不修改炮台生成器、炮台发射参数或其他非 `EnemyPatrol` 敌人类型。
- 不调整地面行走时的撞墙转向规则。
- 不将地面、天花板或动态角色接触视为侧墙反弹。

## 实施与验证结果

- 已实现 `wallBounceSpeedRetention`，并在 `PatrolEnemy` 预制体中保存默认值 `0.7`。
- 已生成 `KC046_EnemyAirborneWallBounce` 验证场景。
- 在 Unity Editor Play Mode 中验证：
  - 炮台式横向发射敌人首次侧墙碰撞：期望速度 `5.786`，实际速度 `5.786`，朝向为 `Left`；
  - 从高处下落且具有水平速度的敌人首次侧墙碰撞：期望速度 `5.845`，实际速度 `5.845`，朝向为 `Left`；
  - 接地巡逻敌人撞墙后继续以 `-1.50` 的水平速度向左移动，仍使用既有地面转向逻辑。
- 已通过已打开的 Unity Editor 完成脚本重新编译与运行时验证。另行启动 Unity Batch Mode 被当前项目已打开的 Unity 实例阻止，因此未并行运行第二个 Editor 进程。
