# TimeRewind IgnoreTimeRewind Generated Object Inheritance Execution Plan

## 目标

基于 GitHub issue `#32` 和 `Docs/PRD/TimeRewind_IgnoreTimeRewindGeneratedObjectInheritance.md`，为项目补齐一条完整的 IgnoreTimeRewind 生成链语义：

1. 大炮类生成器带有 `IgnoreTimeRewind`
2. 该生成器运行时生成的对象也自动带有 `IgnoreTimeRewind`

本次实现目标不是修改 prefab 默认资源，而是在运行时实例化链路中补上自动继承逻辑，并确保它与现有时间回溯系统和视觉系统兼容。

## 当前代码现状

### 1. IgnoreTimeRewind 已支持对象级语义

当前项目已经具备：

1. `IgnoreTimeRewind` 标记组件
2. `TimeRewindManager` 中对该组件的忽略判定
3. `IgnoreTimeRewindVisual` 提供视觉高亮

这意味着：

1. 只要给一个对象加上 `IgnoreTimeRewind`
2. 它逻辑上和视觉上都会进入“忽略回溯”语义

### 2. 三个生成器的实例化链路是明确的

当前实例化点如下：

1. `Assets/Common/Scripts/Devices/CannonSpawner.cs`
   - `SpawnEnemy()`
   - 生成 `EnemyPatrol`

2. `Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`
   - `SpawnPlatform()`
   - 生成 `CloudPlatform`

3. `Assets/Common/Scripts/Devices/ProjectileCannonSpawner.cs`
   - `SpawnProjectile()`
   - 生成 `CannonProjectile`

### 3. 当前缺口

当前三个生成器在实例化后都没有做 IgnoreTimeRewind 继承处理。

因此当生成器本体带有 `IgnoreTimeRewind` 时：

1. 生成器本体忽略回溯
2. 生成出来的对象仍然是普通回溯对象

结果会出现“生成器继续推进，但生成物被冻结或被倒放”的语义割裂。

## 实现范围

### 本次包含

1. 新增公共 IgnoreTimeRewind 继承辅助逻辑
2. 将该逻辑接入三个大炮类生成器
3. 保证重复添加保护
4. 保持现有视觉逻辑自动生效
5. 做最小化运行时验证

### 本次不包含

1. 修改生成物 prefab 默认资源
2. 扩展到其他非大炮类生成器
3. 批量修补场景中已存在对象
4. 改写 TimeRewindManager 核心规则

## 文件规划

### 1. 新增脚本

建议新增：

1. `Assets/Common/Scripts/Rewind/IgnoreTimeRewindInheritanceUtility.cs`

职责：

1. 检查生成器实例是否带有 `IgnoreTimeRewind`
2. 如果带，则给新生成对象补上 `IgnoreTimeRewind`
3. 如果已存在该组件，则跳过

### 2. 修改脚本

需要改动：

1. `Assets/Common/Scripts/Devices/CannonSpawner.cs`
2. `Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`
3. `Assets/Common/Scripts/Devices/ProjectileCannonSpawner.cs`

## 详细执行步骤

### 1. 先实现公共继承工具

新增一个轻量公共工具，不把逻辑散落在三个生成器里。

建议接口形态：

1. 输入生成器实例 `Component`
2. 输入新生成对象 `GameObject`
3. 内部判断是否需要继承 `IgnoreTimeRewind`

建议行为：

1. 如果生成器为空，直接返回
2. 如果生成物为空，直接返回
3. 如果生成器宿主对象不带 `IgnoreTimeRewind`，直接返回
4. 如果生成物已带 `IgnoreTimeRewind`，直接返回
5. 否则给生成物添加 `IgnoreTimeRewind`

### 2. 接入 CannonSpawner

在 `SpawnEnemy()` 中：

1. 实例化敌人
2. 命名
3. 立即调用公共继承工具
4. 再执行朝向与发射初始化
5. 再加入 `spawnedEnemies`

这样可以保证：

1. 新敌人在第一次进入运行时逻辑前就已具备 IgnoreTimeRewind 语义
2. 视觉组件也能由 `IgnoreTimeRewind` 自动补齐

### 3. 接入 CloudPlatformCannonSpawner

在 `SpawnPlatform()` 中：

1. 实例化云平台
2. 命名
3. 立即调用公共继承工具
4. 再执行 `Initialize(...)`
5. 再加入 `spawnedPlatforms`

### 4. 接入 ProjectileCannonSpawner

在 `SpawnProjectile()` 中：

1. 实例化炮弹
2. 命名
3. 立即调用公共继承工具
4. 再执行 `Initialize(...)`
5. 再加入 `spawnedProjectiles`

### 5. 不改 prefab 默认配置

本次不应：

1. 给 `EnemyPatrol` prefab 默认加 `IgnoreTimeRewind`
2. 给 `CloudPlatform` prefab 默认加 `IgnoreTimeRewind`
3. 给 `CannonProjectile` prefab 默认加 `IgnoreTimeRewind`

原因：

1. 继承规则本身依赖“生成器实例是否被标记”
2. 不是所有生成链都应该永久忽略回溯

## 验证计划

### 1. 编辑器级最小验证

使用 Unity REPL：

1. 实例化 `Cannon.prefab`
2. 给其根对象补 `IgnoreTimeRewind`
3. 通过反射调用 `SpawnEnemy()`
4. 断言生成敌人带有 `IgnoreTimeRewind`

同样方式验证：

1. `CloudPlatformCannon.prefab`
2. `ProjectileCannon.prefab`

### 2. 行为级验证

如需补充运行时验证，应确认：

1. 普通生成器的生成物仍然参与回溯
2. IgnoreTimeRewind 生成器的生成物继续正常推进
3. 生成物具有 IgnoreTimeRewind 视觉高亮

### 3. 重复保护验证

需要确认：

1. 如果生成物 prefab 未来已经自带 `IgnoreTimeRewind`
2. 本次逻辑不会重复添加第二个同类组件

## 风险点

### 1. 生命周期时序

`IgnoreTimeRewind` 在添加时会自动确保 `IgnoreTimeRewindVisual` 存在，因此要避免在对象初始化前后顺序引发异常。

当前做法是在实例化后、业务初始化前应用继承，风险最低。

### 2. 短生命周期对象

`CannonProjectile` 生命周期较短，需要确认：

1. 补组件不会打断其初始化
2. 补组件不会破坏其回溯存在性逻辑

### 3. 未来扩展

后续如果其他生成器也要支持相同语义，应复用本次公共工具，而不是再复制一套实例化后补组件逻辑。

## 结论

本次实现应聚焦在“实例化时继承 IgnoreTimeRewind”，不去改写 prefab 资源，也不扩大到所有生成器系统。

最小正确路径是：

1. 新增公共继承工具
2. 接入三个大炮类生成器的生成点
3. 做最小验证确认生成物已自动带上 `IgnoreTimeRewind`

这样可以以最低风险补齐整条生成链的回溯语义一致性。
