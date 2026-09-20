# KC030 Camera Region Controller Execution Plan

## 目标

基于 `Docs/PRD/KC030_CameraRegionController.md` 与 Issue #38，实现一套独立于现有 `CameraFollowPlayer2D` 的区域化横版镜头控制系统。首版重点解决横版关卡中的 `X` 轴区域约束、跨区域过渡、入口构图锁定与返回回中能力，同时避免影响当前已接入旧相机脚本的场景。

## 当前实现现状

当前项目已经有基础相机能力：

1. `Assets/Common/Scripts/Camera/CameraFollowPlayer2D.cs`

该脚本当前只负责：

1. 按玩家 `x` 位置跟随
2. 使用 `leftBoundaryX` / `rightBoundaryX` 做左右边界钳制
3. 固定相机 `Y` 与 `Z`
4. 在目标死亡时停止跟随

它当前不包含以下能力：

1. 区域数据定义
2. 区域优先级判定
3. 区域切换规则
4. 显式镜头状态机
5. 主动平移过渡
6. 过渡中断与重算
7. 多区域重叠与高速跨区处理

因此 KC030 不适合在 `CameraFollowPlayer2D` 上继续堆叠条件分支，更稳妥的方案是新增一套可选的区域化控制器，并通过专项验证场景接入。

## 实现原则

1. 保留 `CameraFollowPlayer2D` 现有职责与行为，避免回归已有场景。
2. 新系统作为独立脚本接入，只在 KC030 验证场景中启用。
3. 首版只把 Issue 要求的核心规则做扎实，不追求一次覆盖全部枚举语义。
4. 区域归属采用“按玩家当前位置实时求解”的方式，而不是完全依赖触发器事件。
5. 任何状态下都要优先保证相机不会露出当前有效区域之外的内容。

## 计划改动范围

### 1. 新增通用相机区域数据与枚举

建议放在：

1. `Assets/Common/Scripts/Camera/`

建议新增：

1. `CameraRegion2D.cs`
2. `CameraRegionTransitionRule.cs`
3. `CameraRegionLockMode.cs`
4. `CameraRegionControllerState.cs`

这些类型负责承载：

1. `RegionId`
2. `LeftBound`
3. `RightBound`
4. `TopBound`
5. `BottomBound`
6. `Priority`
7. `EnterFromLeftRule`
8. `EnterFromRightRule`
9. `ExitToLeftRule`
10. `ExitToRightRule`
11. `TransitionDuration`
12. `TransitionEaseType`
13. `LockModeAfterTransition`

其中 `TopBound` / `BottomBound` 本期只保留配置入口，不在首版实现复杂的垂直运镜。

### 2. 新增 `CameraRegionController`

建议新增：

1. `Assets/Common/Scripts/Camera/CameraRegionController.cs`

该脚本负责：

1. 解析玩家目标
2. 解析场景中的全部 `CameraRegion2D`
3. 每帧计算玩家当前所属的最高优先级有效区域
4. 根据区域与切换方向驱动镜头状态机
5. 执行区域内常规跟随与边界约束
6. 执行区域切换过渡
7. 在过渡期间支持中断并重算

为了降低对现有系统的影响，新脚本会直接控制相机位置，不依赖 `CameraFollowPlayer2D` 共同挂载。

### 3. 建立显式镜头状态机

首版至少覆盖以下状态：

1. `CenterFollow`
2. `BoundedFollow`
3. `PanToRegionLeft`
4. `LeftEdgeLocked`
5. `RecenterToPlayer`

状态职责建议如下：

1. `CenterFollow`
   玩家处于区域中段时，尽量保持玩家在画面水平中心。
2. `BoundedFollow`
   玩家靠近左右边界时，镜头贴边并继续受限跟随。
3. `PanToRegionLeft`
   玩家从左进入右侧新区，且目标区域要求左边界对齐入场时，镜头主动平移到 `CameraLeftEdge = region.LeftBound`。
4. `LeftEdgeLocked`
   新区入口构图完成后，镜头保持入口左边界构图，直到新的规则要求离开该状态。
5. `RecenterToPlayer`
   玩家从右侧特殊区域返回左侧区域时，镜头主动回中到玩家水平中心位置。

### 4. 区域归属与切换方向判定

首版不建议把区域切换完全绑定到 `OnTriggerEnter/Exit`。

建议逻辑：

1. 每帧读取玩家当前 `x` 位置
2. 找出所有覆盖该位置的 `CameraRegion2D`
3. 使用 `Priority` 选出最高优先级有效区域
4. 和上一帧有效区域做比较，推导是否发生区域切换
5. 结合玩家位移方向，判定本次切换是“从左进入”还是“从右进入”

这样可以更稳地覆盖：

1. 多区域重叠
2. 高速跨越多个区域
3. 过渡中立即反向返回
4. 避免触发器丢帧导致的错误状态残留

### 5. 区域内常规跟随逻辑

区域内常规逻辑沿用 KC006 的核心思路，但边界来源改为当前有效区域：

1. 理想中心点为玩家当前 `x`
2. 根据当前相机正交尺寸计算半视口宽度
3. 把相机中心点限制在当前区域允许的最小和最大中心点之间
4. 若区域宽度小于相机可视宽度，则固定到区域中心，避免来回抖动

稳定目标：

1. 区域中段时玩家保持居中
2. 左边界附近时相机左边缘与区域左边界对齐
3. 右边界附近时相机右边缘与区域右边界对齐
4. 出生在世界最左侧附近时允许自然贴左边界，不强制玩家回中

### 6. 首版明确支持的切换规则

本次优先把 Issue 中最关键的两类规则做扎实：

1. `EnterFromLeftRule = AlignRegionLeft`
2. `ExitToLeftRule = RecenterPlayer`

对应行为：

1. `A -> B`
   玩家从左进入右侧 B 区域时，激活 B，并进入 `PanToRegionLeft`，镜头目标是 `B.LeftBound` 对齐。
2. `B -> A`
   玩家从 B 向左返回 A，且当前生效规则为 `RecenterPlayer` 时，进入 `RecenterToPlayer`，目标不是贴 A 右边界，而是让玩家重新回到屏幕水平中心。

其他枚举值在首版中：

1. 保留枚举定义
2. 保留 Inspector 配置入口
3. 在控制器中提供清晰分支结构
4. 不承诺本次都实现为完整复杂行为

### 7. 过渡执行与中断机制

过渡执行需要满足：

1. 由区域切换事件触发，而不是依赖玩家持续输入
2. 玩家在过渡期间仍可正常移动
3. 玩家短暂停止后，镜头仍继续完成当前过渡
4. 若玩家在过渡中反向穿回原区域，则立即取消旧过渡并按新区域规则重算
5. 若玩家高速连续跨越多个区域，则任何过期过渡都应失效

实现上建议控制器维护：

1. 当前有效区域
2. 上一有效区域
3. 当前状态
4. 当前过渡起点
5. 当前过渡目标
6. 当前过渡耗时
7. 当前过渡配置来源区域

### 8. 与现有场景的兼容策略

首版兼容策略如下：

1. 不替换现有场景上的 `CameraFollowPlayer2D`
2. 不批量修改 `Assets/Scenes/World/` 下的正式关卡
3. 不改已有知识检查场景的主相机配置
4. 只在新的 KC030 专项验证场景挂载 `CameraRegionController`

这样可以把风险控制在局部，等 KC030 验证稳定后，再决定是否抽象为后续场景可复用的主相机方案。

### 9. 新增 KC030 验证场景与 Builder

建议新增目录：

1. `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Editor/`
2. `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Scenes/`

建议新增：

1. `KC030CameraRegionControllerBuilder.cs`
2. `KC030_CameraRegionController.unity`

Builder 结构建议参考现有 KC027、KC033 等自动搭场景方式，负责：

1. 创建主相机
2. 挂载 `CameraRegionController`
3. 实例化玩家与基础地形
4. 创建多个 `CameraRegion2D`
5. 配置区域规则与优先级
6. 保存场景并写入 Build Settings

### 10. 验证场景建议覆盖的段落

一个场景内至少覆盖以下验证区段：

1. 世界左侧出生区
   用于验证初始贴左边界。
2. 单个宽区域
   用于验证常规居中跟随与边界限制。
3. `A -> B` 过渡区
   用于验证进入右侧新区后自动平移到 `B.LeftBound`。
4. `B -> A` 返回区
   用于验证返回时回中玩家，而不是对齐 A 右边界。
5. 窄区域
   用于验证区域宽度小于相机宽度时稳定固定。
6. 重叠区域
   用于验证高优先级区域覆盖低优先级区域。
7. 高速跨区段
   用于验证连续跨区时相机始终以当前有效区域为准。

## 具体执行步骤

### 第一步：补通用脚本骨架

1. 新增区域组件、枚举和状态定义
2. 新增 `CameraRegionController`
3. 完成 Inspector 字段与基础校验

目标是先把配置语义与运行时结构搭起来。

### 第二步：实现区域内跟随与边界钳制

1. 完成玩家目标解析
2. 完成当前有效区域计算
3. 完成区域宽度正常与过窄两种分支
4. 完成 `CenterFollow` 与 `BoundedFollow`

目标是先跑通“单区域稳定工作”。

### 第三步：实现区域切换状态机

1. 接入上一有效区域与当前有效区域比较
2. 实现进入方向判定
3. 实现 `PanToRegionLeft`
4. 实现 `LeftEdgeLocked`
5. 实现 `RecenterToPlayer`

目标是跑通 Issue 的两条核心切换路径。

### 第四步：实现过渡中断与优先级覆盖

1. 实现反向返回时取消旧过渡
2. 实现高速跨区时覆盖旧目标
3. 实现重叠区域优先级稳定判定

目标是补齐边界行为，避免状态残留。

### 第五步：搭建 KC030 专项验证场景

1. 新建 KC030 目录
2. 新增 Builder
3. 用 Builder 自动生成专项验证场景
4. 在场景中配置多段区域与不同规则

目标是给实现提供稳定复现和回归入口。

### 第六步：验证与收尾

1. 对照 Issue #38 验收标准逐条验证
2. 确认旧场景未因新系统被动受影响
3. 视需要补充 `README` 或使用说明

## 验收对照

实现完成后，至少需要在 KC030 场景中验证以下结果：

1. 出生在世界左侧附近时，相机左边缘贴住世界左边界。
2. 玩家在普通宽区域中移动时，相机保持常规居中跟随。
3. 玩家靠近区域边界时，相机不露出区域外内容。
4. `A -> B` 时镜头自动平移到 `B.LeftBound`。
5. 玩家进入 B 后停止移动，镜头仍继续完成过渡。
6. `A -> B` 完成后，玩家处于偏左构图。
7. `B -> A` 返回时，镜头自动回中玩家。
8. 回中目标不是 A 右边界对齐，而是玩家中心构图。
9. 过渡期间玩家保持可移动，不出现明显瞬移或抖动。
10. 过渡中反向返回时，旧过渡被正确中断。
11. 小区域、重叠区域和高速跨区场景下，不出现错误露边、跳闪或状态残留。

## 非目标

1. 不在本期实现复杂的 `Y` 轴区域运镜。
2. 不在本期引入 `Cinemachine` 或其他第三方相机框架。
3. 不在本期实现 Boss 战镜头、过场镜头、多目标入镜、动态缩放或震屏。
4. 不在本期把所有现有场景统一迁移到区域化系统。
5. 不在本期补齐全部过渡规则枚举的完整复杂行为。

## 风险与注意事项

1. 当前工作区存在较多未提交改动，KC030 应尽量限制在新增文件与新增专项场景内，避免和无关变更交叉。
2. 如果把 `CameraRegionController` 和 `CameraFollowPlayer2D` 同时挂在同一个主相机上，可能互相抢写位置，因此首版应明确二选一。
3. 多区域重叠与高速跨区若只依赖触发器，容易出现状态错乱，因此首版优先使用基于玩家位置的实时归属求解。
4. 相机宽于区域时若仍使用常规 clamp，容易出现抖动或来回跳变，必须单独分支处理。

## 相关文件

1. PRD：`Docs/PRD/KC030_CameraRegionController.md`
2. Issue：`https://github.com/yaowen2014/BraidReplica/issues/38`
3. 现有基础相机：`Assets/Common/Scripts/Camera/CameraFollowPlayer2D.cs`
4. 参考实现计划：`Docs/ImplementationPlans/KC006_CameraFollowPlayer.md`
5. 参考 Builder：`Assets/KnowledgeChecks/Checks/KC027_MultiLayerParallaxBackground/Editor/KC027MultiLayerParallaxBackgroundBuilder.cs`
