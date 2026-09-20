# PRD：IgnoreTimeRewind 生成物继承

## 1. 文档信息

- 功能名称：IgnoreTimeRewind 生成物继承
- 适用项目：Unity 2D 平台跳跃项目
- 文档类型：产品需求文档（PRD）
- 当前状态：基于当前会话需求整理版

## 2. 背景与目标

### 2.1 背景

当前项目已经支持在游戏物体上挂载 `IgnoreTimeRewind`，使该对象在按住 `Shift` 进入时间回溯时：

1. 不参与时间线快照倒放
2. 不受回溯期间世界冻结影响
3. 继续按正常时间流推进

目前该能力对大炮类生成器本体已经有意义，但生成器动态生成的对象不会自动继承这一语义，导致系统行为割裂：

1. 生成器本体继续工作
2. 生成器发射出来的敌人、云平台、炮弹仍然参与回溯或被冻结

这种表现不符合“整条生成链都忽略时间回溯”的设计预期。

### 2.2 目标

当大炮类生成器本体挂有 `IgnoreTimeRewind` 时，它运行时生成的对象也应自动继承 `IgnoreTimeRewind` 语义。

具体目标：

1. 让生成器本体与其生成物在回溯期间保持一致行为
2. 保证继承逻辑仅作用于运行时实例，不污染 prefab 默认配置
3. 保持当前回溯系统与视觉系统兼容
4. 为后续其他“动态生成链的 IgnoreTimeRewind 继承”建立统一模式

## 3. 需求范围

### 3.1 本期范围

本需求覆盖以下生成器：

1. `CannonSpawner`
2. `CloudPlatformCannonSpawner`
3. `ProjectileCannonSpawner`

本需求覆盖以下生成物：

1. `EnemyPatrol`
2. `CloudPlatform`
3. `CannonProjectile`

### 3.2 非本期范围

本需求不包含：

1. 其他非大炮类生成器的统一接入
2. 对现有 prefab 资源的默认组件改造
3. 对场景中静态已有对象进行批量自动补标
4. IgnoreTimeRewind 视觉表现规则的额外美术改造
5. 时间回溯系统整体架构重构

## 4. 现状说明

### 4.1 当前生成链

根据当前代码：

1. `CannonSpawner` 运行时生成 `EnemyPatrol`
2. `CloudPlatformCannonSpawner` 运行时生成 `CloudPlatform`
3. `ProjectileCannonSpawner` 运行时生成 `CannonProjectile`

### 4.2 当前问题

当生成器本体带有 `IgnoreTimeRewind` 时：

1. 生成器本体不参与回溯
2. 但新生成的对象默认没有 `IgnoreTimeRewind`
3. 因此生成物仍会走正常回溯/冻结链路

结果表现为：

1. 炮台继续发射
2. 发射出来的对象却被时间系统接管
3. 玩家观察到的系统语义前后不一致

## 5. 核心需求

### 5.1 继承规则

当生成器实例自身挂有 `IgnoreTimeRewind` 时，它新生成的运行时对象也必须自动挂上 `IgnoreTimeRewind`。

规则口径：

1. 继承判断以“生成器实例”当前状态为准
2. 不以生成物 prefab 是否默认带该组件为准
3. 只在实例化后对新对象生效

### 5.2 非继承场景保持原行为

当生成器实例未挂 `IgnoreTimeRewind` 时：

1. 生成物保持当前默认行为
2. 继续参与时间回溯记录
3. 回溯期间继续受现有冻结/恢复规则影响

### 5.3 视觉表现随逻辑继承

由于当前 `IgnoreTimeRewind` 会自动确保 `IgnoreTimeRewindVisual` 存在，因此生成物在继承后也应自动获得对应视觉标识。

预期：

1. 逻辑上忽略回溯
2. 视觉上显示 IgnoreTimeRewind 的高亮效果

### 5.4 重复添加保护

如果生成物实例本身已经带有 `IgnoreTimeRewind`，则继承逻辑不应重复添加相同组件。

## 6. 分对象需求

### 6.1 CannonSpawner

#### 6.1.1 适用对象

1. 生成器：`CannonSpawner`
2. 生成物：`EnemyPatrol`

#### 6.1.2 需求

当 `CannonSpawner` 所在对象带有 `IgnoreTimeRewind` 时：

1. 每次生成的敌人都自动带有 `IgnoreTimeRewind`
2. 该敌人在回溯期间继续正常运动
3. 该敌人不参与快照倒放
4. 该敌人显示 IgnoreTimeRewind 视觉效果

### 6.2 CloudPlatformCannonSpawner

#### 6.2.1 适用对象

1. 生成器：`CloudPlatformCannonSpawner`
2. 生成物：`CloudPlatform`

#### 6.2.2 需求

当 `CloudPlatformCannonSpawner` 所在对象带有 `IgnoreTimeRewind` 时：

1. 每次生成的云平台都自动带有 `IgnoreTimeRewind`
2. 云平台在回溯期间继续按正常方向和速度移动
3. 云平台不参与快照倒放
4. 云平台显示 IgnoreTimeRewind 视觉效果

### 6.3 ProjectileCannonSpawner

#### 6.3.1 适用对象

1. 生成器：`ProjectileCannonSpawner`
2. 生成物：`CannonProjectile`

#### 6.3.2 需求

当 `ProjectileCannonSpawner` 所在对象带有 `IgnoreTimeRewind` 时：

1. 每次生成的炮弹都自动带有 `IgnoreTimeRewind`
2. 炮弹在回溯期间继续正常飞行
3. 炮弹不参与快照倒放
4. 炮弹显示 IgnoreTimeRewind 视觉效果

## 7. 行为定义

### 7.1 回溯期间

对于由 IgnoreTimeRewind 生成器生成的对象，在按住 `Shift` 进入回溯时：

1. 对象继续按正常时间流推进
2. 对象不会回退到历史位置
3. 对象不会被世界冻结
4. 对象的生成后生命周期继续向前推进

### 7.2 重新正向推进

由于这些对象在回溯期间根本没有被接管，因此不存在“回溯后恢复其历史状态”的额外要求。

它们应表现为：

1. 始终沿正常时间线继续运行
2. 不因为玩家回溯而倒回过去

### 7.3 时间线一致性

同一条生成链上的语义应保持一致：

1. 生成器忽略回溯
2. 它生成出来的对象也忽略回溯

不允许出现：

1. 生成器正常推进
2. 生成物却被冻结或被倒放

## 8. 实现要求

### 8.1 实现时机

继承逻辑应在对象实例化后立即执行。

适用位置包括但不限于：

1. `CannonSpawner.SpawnEnemy()`
2. `CloudPlatformCannonSpawner.SpawnPlatform()`
3. `ProjectileCannonSpawner.SpawnProjectile()`

### 8.2 实现方式要求

建议不要在三个生成器中重复写三套分散逻辑。

推荐抽象为统一辅助逻辑，例如：

1. 检查生成器宿主对象是否带 `IgnoreTimeRewind`
2. 如果带，则给新实例补上 `IgnoreTimeRewind`
3. 如果新实例已有该组件，则跳过

### 8.3 prefab 约束

不要求修改以下 prefab 的默认资源配置：

1. `EnemyPatrol` prefab
2. `CloudPlatform` prefab
3. `CannonProjectile` prefab

继承行为应由生成链在运行时负责，而不是依赖预制体预先带组件。

## 9. 非功能要求

### 9.1 兼容性

新增继承逻辑后，不应破坏：

1. 普通生成器的现有回溯行为
2. 现有 IgnoreTimeRewind 视觉逻辑
3. 当前生成物各自的生命周期逻辑

### 9.2 可维护性

实现应尽量形成统一入口，便于后续扩展到其他动态生成系统，而不是继续复制判断代码。

## 10. 验收标准

### 10.1 CannonSpawner 验收

1. 普通 `CannonSpawner` 生成的敌人仍然参与回溯
2. 带 `IgnoreTimeRewind` 的 `CannonSpawner` 生成的敌人不参与回溯
3. 回溯期间该敌人继续正常运动
4. 该敌人显示 IgnoreTimeRewind 高亮

### 10.2 CloudPlatformCannonSpawner 验收

1. 普通 `CloudPlatformCannonSpawner` 生成的云平台仍然参与回溯
2. 带 `IgnoreTimeRewind` 的 `CloudPlatformCannonSpawner` 生成的云平台不参与回溯
3. 回溯期间该云平台继续正常移动
4. 该云平台显示 IgnoreTimeRewind 高亮

### 10.3 ProjectileCannonSpawner 验收

1. 普通 `ProjectileCannonSpawner` 生成的炮弹仍然参与回溯
2. 带 `IgnoreTimeRewind` 的 `ProjectileCannonSpawner` 生成的炮弹不参与回溯
3. 回溯期间该炮弹继续正常飞行
4. 该炮弹显示 IgnoreTimeRewind 高亮

### 10.4 一致性验收

1. 不出现“生成器继续运行但生成物被冻结”的情况
2. 不出现“生成器忽略回溯但生成物被倒放”的情况
3. 不出现重复挂载 `IgnoreTimeRewind` 组件的问题

## 11. 风险与关注点

### 11.1 视觉兼容性

云平台、炮弹等对象继承 `IgnoreTimeRewind` 后会自动获得视觉高亮，需要确认：

1. 视觉是否足够明显
2. 是否与原本材质或颜色逻辑冲突

### 11.2 生命周期兼容性

短生命周期对象如 `CannonProjectile`，需要确认：

1. 继承 IgnoreTimeRewind 后不会破坏其飞行逻辑
2. 继承 IgnoreTimeRewind 后不会破坏其回溯存在性判定

### 11.3 未来扩展

后续如果新增其他动态生成器，也可能需要遵守同样规则，因此本次实现方式应尽量可复用。

## 12. 涉及文件

预计涉及：

1. `Assets/Common/Scripts/Devices/CannonSpawner.cs`
2. `Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`
3. `Assets/Common/Scripts/Devices/ProjectileCannonSpawner.cs`
4. 可能新增一个公共辅助脚本，放在 `Assets/Common/Scripts/Rewind/` 或等效公共目录

## 13. 结论

本需求的核心不是单独让某个大炮忽略回溯，而是让“忽略回溯”成为一条完整生成链的语义。

也就是说：

1. 生成器忽略回溯
2. 它生成出来的对象也忽略回溯

只有这样，玩家在时间回溯期间看到的系统行为才是统一且可预期的。
