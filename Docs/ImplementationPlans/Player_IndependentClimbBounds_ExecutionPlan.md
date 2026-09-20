# Player Independent Climb Bounds Execution Plan

## 背景

当前玩家攀爬系统中的大部分判定，直接使用玩家主碰撞盒 `bodyCollider.bounds` 作为 `playerBounds`。

这会带来一个结构性问题：

- 主碰撞盒的职责是地面站立、与敌人碰撞、与机关/物理系统交互
- 它通常会为了玩法和碰撞稳定性进行裁切
- 它未必能准确描述“玩家在攀爬时的视觉轮廓”或“玩家应该如何贴合梯子/栅栏”

因此，继续使用主碰撞盒作为攀爬判定轮廓，容易导致：

- 玩家视觉上已经进入梯子/栅栏，但仍然无法攀爬
- 玩家已经进入攀爬模式，但视觉对齐位置不自然
- 左右侧进入攀爬时表现不一致
- 由于主碰撞盒偏移或裁切导致的边界误判

## 目标

引入一个“独立攀爬轮廓”作为攀爬专用 bounds：

- 主碰撞盒继续服务于物理、地面检测、敌人碰撞
- 攀爬轮廓只服务于梯子/栅栏相关的覆盖率、附着、对齐和边界判断

目标是把：

- 物理碰撞语义

和

- 攀爬对齐语义

彻底分离。

## 核心设计原则

### 1. 主碰撞盒不改职责

保留当前 `bodyCollider` 的用途：

- 地面检测
- 与敌人碰撞
- 与平台、障碍物、机关等物理对象交互

不把主碰撞盒继续拿来表达攀爬轮廓。

### 2. 攀爬轮廓独立存在

新增一套专门用于攀爬判定的 bounds 描述。

它的职责仅限于：

- 当前是否满足攀爬覆盖率
- 是否接近可附着位置
- 自动水平对齐目标如何计算
- 进入攀爬后如何校正到更合理的位置
- 栅栏左右边界是否越界

### 3. 攀爬轮廓优先服务视觉与交互手感

攀爬轮廓不需要和主碰撞盒一致。

它应当更贴近：

- 玩家的视觉主体轮廓
- 玩家贴梯子/栅栏时的预期站位
- 玩家从左右两侧进入攀爬时的操作手感

## 方案选型

### 推荐方案：使用“序列化 offset + size”构造 climb bounds

在 `PlayerController` 中新增攀爬专用配置，例如：

- `climbBoundsOffset`
- `climbBoundsSize`

运行时基于玩家当前位置构造一个世界空间 `Bounds`，作为攀爬逻辑专用轮廓。

优点：

- 不引入新的真实物理碰撞体
- 不会额外触发 `OnTriggerEnter/Exit`
- 不依赖碰撞层设置
- 可控性最高
- 最容易调参和版本管理

### 备选方案：增加一个专用 `BoxCollider2D`（Trigger）

也可以在玩家 prefab 上增加一个仅用于攀爬判定的 `BoxCollider2D`，设置为 `isTrigger`，只读取它的 `bounds`。

优点：

- 在场景里可视化直观

缺点：

- 增加额外组件管理成本
- 容易与现有 trigger 系统混淆
- 需要更加小心地处理层级、启用状态、触发事件副作用

### 结论

优先采用：

- 序列化 `offset + size`
- 运行时构造 `Bounds`

不建议优先引入第二个真实 collider。

## 建议的数据结构

在 `PlayerController` 中新增：

- `Vector2 climbBoundsOffset`
- `Vector2 climbBoundsSize`

再新增一个统一 helper，例如：

- `GetClimbBounds()`

该函数负责：

- 基于玩家 transform / rigidbody 当前世界位置
- 构造攀爬专用 `Bounds`
- 供所有攀爬逻辑统一调用

## 需要切换到 climb bounds 的逻辑

以下逻辑应逐步从 `bodyCollider.bounds` 切换到 `GetClimbBounds()`：

### 1. 当前可附着 zone 选择

- `PlayerController.FindBestCurrentClimbZone()`

原因：

- 这里决定“当前是否允许进入攀爬”
- 应该基于攀爬轮廓，而不是主物理碰撞盒

### 2. partial overlap 自动对齐选择

- `PlayerController.FindBestPartialClimbZone()`

原因：

- 这里决定玩家按 `W/S` 时是否需要先水平移动到可攀爬位置
- 应使用攀爬轮廓来计算 overlap / improvement

### 3. alignment assist 目标计算

- `PlayerController.UpdateClimbAlignmentAssist()`
- `PlayerController.GetEffectiveGroundHorizontalVelocity()`

原因：

- 这里决定“当前轮廓距离可攀爬目标还有多远”
- 应以攀爬轮廓中心而不是主碰撞盒中心为基准

### 4. 进入攀爬时的水平 snap

- `PlayerController.SnapHorizontallyIntoClimbZone()`

原因：

- 进入攀爬后需要校正玩家位置
- 应确保“攀爬轮廓”被摆到合法范围，而不是主碰撞盒

### 5. 栅栏边界越界与校正

- `ClimbableZone.GetBoundaryDetachDirection()`
- `PlayerController` 中基于边界的 snap / detach 逻辑

原因：

- 对 fence 来说，边界判断更应该围绕“攀爬轮廓是否超出”
- 这样更符合视觉和交互直觉

## 不应切换到 climb bounds 的逻辑

以下逻辑仍应继续使用主碰撞盒：

- `IsGrounded()`
- 地面检测 / 平台支撑判断
- 与敌人的接触/踩踏/受伤判定
- 与物理障碍物的碰撞
- 任何依赖真实物理外形的系统

原因：

- 攀爬轮廓是交互语义，不是物理语义

## 预期收益

引入独立攀爬轮廓后，应获得以下收益：

- 梯子 / 栅栏进入攀爬时更符合视觉轮廓
- 左右两侧进入攀爬行为更对称
- 减少因主碰撞盒偏移导致的错误 snap、边界误判、卡住、来回抖动
- 攀爬系统和地面物理系统解耦，后续更容易调参

## 风险与注意事项

### 1. “可攀爬”与“主碰撞盒已进入区域”将不再完全等价

这是预期结果，不是副作用。

实施后会变成：

- 物理碰撞以主碰撞盒为准
- 攀爬资格以攀爬轮廓为准

团队需要接受这套定义。

### 2. 需要统一全部攀爬相关函数的坐标基准

如果只改一部分逻辑，仍然混用：

- `bodyCollider.bounds`
- `body.position`
- `climbBounds`

就会继续出现不一致问题。

因此实施时要优先做“全链路统一”。

### 3. 调参需要一轮可视化验证

建议后续补一个 debug 绘制：

- 主碰撞盒
- 攀爬轮廓
- 当前 `ClimbableZone`

这样能快速验证轮廓是否符合预期。

## 实施步骤

### 阶段 1：引入 climb bounds 数据

- 在 `PlayerController` 中新增攀爬轮廓配置字段
- 实现 `GetClimbBounds()`

### 阶段 2：切换攀爬资格判定

- 将 `FindBestCurrentClimbZone()` 改为使用 climb bounds
- 将 `FindBestPartialClimbZone()` 改为使用 climb bounds

### 阶段 3：切换对齐与 snap

- 将 `UpdateClimbAlignmentAssist()` 改为使用 climb bounds
- 将 `GetEffectiveGroundHorizontalVelocity()` 改为使用 climb bounds
- 将 `SnapHorizontallyIntoClimbZone()` 改为基于 climb bounds 中心求 `deltaX`

### 阶段 4：切换 fence 边界判定

- 将 fence 相关越界 / snap / detach 逻辑改为使用 climb bounds
- 保留“只有主动向外按 `A/D` 才脱离”的当前保护逻辑

### 阶段 5：验证与微调

- 梯子：正面进入、左右进入、半重叠进入
- 栅栏：左侧进入、右侧进入、边界攀爬、主动脱离
- 确认不影响地面站立和敌人碰撞

## 验收标准

- 玩家进入梯子 / 栅栏时，攀爬判定更贴合视觉轮廓
- 栅栏右侧进入后不再出现 snap 错位、卡住、反复边界误判
- 左右两侧进入攀爬的行为基本对称
- 不影响主碰撞盒原有的地面、敌人、物理交互职责
- 不引入新的脚本编译错误

## 实施范围

预计主要涉及：

- `Assets/Common/Scripts/Characters/PlayerController.cs`

可能配合使用但未必一定需要修改：

- `Assets/Common/Scripts/Environment/ClimbableZone.cs`
- `Assets/Common/Prefabs/Characters/Player.prefab`

## 后续建议

建议在实现后补充一个可选的 debug 可视化能力：

- 显示主碰撞盒
- 显示独立攀爬轮廓
- 显示当前 `ClimbableZone`

这样后续所有攀爬问题都会更容易定位。
