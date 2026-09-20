# Player Trigger Collider Climb Bounds Execution Plan

## 目标

将当前基于内存 `Bounds` 的独立攀爬轮廓方案，迁移为：

- 在 `Player` 上新增一个专用的 `Trigger Collider`
- 作为攀爬专用轮廓
- 所有攀爬逻辑统一读取该 collider 的 `bounds`

同时明确并固定以下规则：

1. 主 `bodyCollider` 继续只负责物理。
2. 新增一个明确命名的攀爬专用 collider，例如 `climbBoundsCollider`。
3. 攀爬逻辑只读取 `climbBoundsCollider.bounds`。
4. 不把这个 trigger collider 用于任何触发玩法事件。
5. 需要检查所有 `GetComponent<Collider2D>()` / `GetComponents<Collider2D>()` 的代码，避免把它误当主碰撞盒。

## 背景

当前项目里，玩家主碰撞盒承担了多种职责：

- 地面站立与平台接触
- 与敌人和机关的碰撞
- 与障碍物的物理交互

但攀爬系统需要的轮廓语义并不完全等同于主物理碰撞盒。

此前已经引入过一套独立 `climb bounds` 思路，但它是：

- 用内存中的 `offset + size`
- 动态构造 `Bounds`

这种方式逻辑上可行，但在编辑器里不够直观，不利于：

- 可视化调参
- 与美术/策划协作
- 场景中直接观察玩家攀爬轮廓

因此，改为在 `Player` 上挂载一个专用的 `Trigger Collider`，是更适合长期维护的实现方式。

## 方案总览

在玩家 prefab 上新增一个专用 `BoxCollider2D`：

- 命名建议：`climbBoundsCollider`
- `isTrigger = true`
- 不参与任何玩法 trigger 事件
- 仅用于提供攀爬轮廓的世界空间 `bounds`

此后：

- 主 `bodyCollider` 继续服务于物理
- `climbBoundsCollider` 只服务于攀爬

## 固定规则

### 规则 1：主 `bodyCollider` 继续只负责物理

主 `bodyCollider` 的职责保持不变：

- 地面检测
- 平台支撑
- 与敌人碰撞
- 与障碍物的真实物理交互

禁止再把主 `bodyCollider.bounds` 当作攀爬轮廓的唯一语义来源。

### 规则 2：新增明确命名的攀爬专用 collider

玩家 prefab 上新增一个专用 `BoxCollider2D`：

- 字段名建议：`climbBoundsCollider`
- GameObject 名称建议：`ClimbBounds`

要求：

- 名字明确表达“这是攀爬轮廓，不是主碰撞盒”
- 避免后续维护时与 `bodyCollider` 混淆

### 规则 3：攀爬逻辑只读取 `climbBoundsCollider.bounds`

所有与攀爬有关的 bounds 运算，都统一读取：

- `climbBoundsCollider.bounds`

不再混用：

- `bodyCollider.bounds`
- `transform.position`
- `body.position`
- 手工构造的 `Bounds`

### 规则 4：不把这个 trigger collider 用于任何触发玩法事件

`climbBoundsCollider` 虽然是 Unity 的真实 trigger 组件，但在设计上：

- 它不是 trigger 玩法对象
- 不是交互检测器
- 不是拾取范围
- 不是伤害范围
- 不是剧情事件触发器

它的唯一职责是：

- 提供攀爬轮廓 bounds

任何 `OnTriggerEnter2D` / `OnTriggerExit2D` / `Overlap` 之类的玩法语义，都不应建立在它上面。

### 规则 5：排查所有 `GetComponent<Collider2D>()` / `GetComponents<Collider2D>()`

由于玩家身上会有多个 collider，必须排查代码中所有对 `Collider2D` 的获取方式，防止出现误用：

- `GetComponent<Collider2D>()`
- `GetComponents<Collider2D>()`
- `GetComponentInChildren<Collider2D>()`
- `GetComponentsInChildren<Collider2D>()`

重点要确认：

- 哪些逻辑必须拿主 `bodyCollider`
- 哪些逻辑应切换到 `climbBoundsCollider`
- 哪些逻辑原本依赖“玩家只有一个 Collider”的隐式前提

## 建议组件结构

### Player 根对象

- `Rigidbody2D`
- 主 `Collider2D`，字段 `bodyCollider`
- `PlayerController`

### 新增子对象或同对象专用组件

新增一个专用于攀爬轮廓的 `BoxCollider2D`：

- `isTrigger = true`
- 不参与主物理
- 可根据需要选择挂在：
  - Player 根对象
  - 或名为 `ClimbBounds` 的子对象

推荐挂在子对象：

- 更直观
- 更容易在层级里区分职责
- 后续更方便做 gizmo / 调参 / 显隐

## 建议字段

在 `PlayerController` 中新增明确引用：

- `Collider2D climbBoundsCollider`

禁止通过“运行时随便取一个 `Collider2D`”来推断哪个是攀爬轮廓。

应要求 prefab 显式拖引用。

## 需要迁移到 `climbBoundsCollider.bounds` 的逻辑

### 1. 当前可附着 zone 选择

- `FindBestCurrentClimbZone()`

原因：

- 这里决定玩家当前是否满足进入攀爬的资格
- 应使用攀爬轮廓而不是主物理碰撞盒

### 2. partial overlap 自动对齐

- `FindBestPartialClimbZone()`
- `UpdateClimbAlignmentAssist()`
- `GetEffectiveGroundHorizontalVelocity()`

原因：

- 这些逻辑描述的是“攀爬进入前的辅助对齐”
- 应完全以攀爬轮廓为基准

### 3. 进入攀爬后的水平 snap

- `SnapHorizontallyIntoClimbZone()`

原因：

- 进入攀爬后的对齐目标应该让攀爬轮廓处于合法位置
- 而不是让主物理碰撞盒处于合法位置

### 4. 栅栏边界判断与脱离

- `GetBoundaryDetachDirection()`
- PlayerController 中 fence 的边界 snap / detach 流程

原因：

- 对 fence 来说，是否越过可攀爬边界应由攀爬轮廓决定

### 5. climbing 状态下上下边界约束

- `ConstrainClimbVelocityToZoneBounds()`
- `SnapPlayerTopToY()`
- `SnapPlayerBottomToY()`

原因：

- 玩家在攀爬状态下能否继续上/下移动，应由攀爬轮廓是否接近上下边界决定

## 不应迁移的逻辑

以下逻辑仍必须继续使用主 `bodyCollider`：

- `IsGrounded()`
- 地面连通性检测
- 平台支撑
- 敌人碰撞 / stomp / death
- 障碍物物理碰撞
- one-way platform 的真实忽略碰撞开关

原因：

- 这些属于真实物理语义，不属于攀爬轮廓语义

## 实施步骤

### 阶段 1：组件与 prefab 结构调整

- 在 `Player.prefab` 上新增 `climbBoundsCollider`
- 设置为 `BoxCollider2D`
- `isTrigger = true`
- 调整其位置和尺寸，使其更贴近玩家攀爬轮廓

### 阶段 2：PlayerController 增加显式引用

- 在 `PlayerController` 中新增 `Collider2D climbBoundsCollider`
- 在 prefab 中手动拖拽绑定

### 阶段 3：统一攀爬 bounds 来源

- 新增 helper，例如 `GetClimbBounds()`
- 该函数只返回 `climbBoundsCollider.bounds`
- 不再保留内存版 `offset + size` 实现

### 阶段 4：迁移全部攀爬逻辑

将以下逻辑统一切换到 `climbBoundsCollider.bounds`：

- `FindBestCurrentClimbZone()`
- `FindBestPartialClimbZone()`
- `UpdateClimbAlignmentAssist()`
- `GetEffectiveGroundHorizontalVelocity()`
- `SnapHorizontallyIntoClimbZone()`
- `ConstrainClimbVelocityToZoneBounds()`
- fence 边界判断与脱离逻辑

### 阶段 5：清理和防误用

- 搜索玩家相关的 `GetComponent<Collider2D>()`
- 搜索 `GetComponents<Collider2D>()`
- 搜索 `GetComponentInChildren<Collider2D>()`
- 明确每一处到底应该拿：
  - `bodyCollider`
  - 还是 `climbBoundsCollider`

### 阶段 6：验证

验证以下场景：

- 梯子正向进入
- 梯子左右侧进入
- 栅栏左侧 partial overlap 进入
- 栅栏右侧 partial overlap 进入
- 栅栏上边界停留与继续攀爬
- 栅栏主动向外侧 `A/D` 脱离
- 地面、敌人、平台物理行为不回退

## 风险点

### 1. 多 Collider 后默认 `GetComponent<Collider2D>()` 可能取错

这是最大工程风险。

如果继续保留模糊获取方式，后续很容易出现：

- 地面检测拿错 collider
- 敌人碰撞拿错 collider
- trigger 行为被 climb bounds collider 污染

因此必须强调显式引用。

### 2. climbBoundsCollider 可能误参与玩法 trigger

如果别的系统基于：

- `OnTriggerEnter2D`
- `OnTriggerExit2D`
- `Overlap` 查询

去判断玩家进入某区域，那么这个新 trigger collider 可能导致重复或错误触发。

因此必须明确：

- 它只是“几何轮廓来源”
- 不是玩法 trigger

### 3. 需要重新调参

从内存 `Bounds` 迁移到真实 trigger collider 后，可能需要重新微调：

- 位置
- 尺寸

这属于预期工作量。

## 验收标准

- 主 `bodyCollider` 继续只负责物理相关逻辑
- `climbBoundsCollider` 明确存在并只服务于攀爬逻辑
- 所有攀爬判定统一读取 `climbBoundsCollider.bounds`
- `climbBoundsCollider` 不参与任何玩法 trigger 语义
- 搜索并清理所有潜在的 `Collider2D` 误用点
- 栅栏和梯子的进入、攀爬、脱离行为稳定
- 不引入新的脚本编译错误

## 实施范围

预计主要涉及：

- `Assets/Common/Scripts/Characters/PlayerController.cs`
- `Assets/Common/Prefabs/Characters/Player.prefab`

可能需要检查的相关文件：

- 所有获取玩家 `Collider2D` 的脚本
- 与攀爬系统直接交互的 `ClimbableZone`

## 后续建议

建议在迁移完成后补一个可视化辅助：

- 选中玩家时，在 Scene 中高亮显示：
  - 主 `bodyCollider`
  - `climbBoundsCollider`

这样可以快速确认：

- 哪个 collider 负责物理
- 哪个 collider 负责攀爬
- 两者尺寸和位置是否符合预期
