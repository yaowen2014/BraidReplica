# KC030 CameraRegionController Simplification PRD

## 需求名称

CameraRegionController 区域归属与转场规则简化

## 背景

现有 `CameraRegion2D` 通过多组“从某方向进入 / 向某方向退出”的规则字段控制转场。配置数量较多，且部分字段未使用或只作为是否触发平移的标记，难以直观地表达区域优先级和进入时机。

本需求将区域化镜头简化为“按位置解析有效区域 + 区域变化后统一平移”的模型：区域归属不再依赖移动方向或单独的进入/退出规则。

## 目标

1. Target 未被任一 `CameraRegion2D` 覆盖时，使用标准摄像机逻辑：Target 水平位于画面中心，摄像机 Y 保持不变。
2. Target 满足某个区域的进入条件时，解析出唯一的有效区域；若与当前区域不同，则切换区域。
3. 区域切换后，摄像机从当前位置平滑移动到新区域的目标位置，沿用现有的移动机制。
4. 区域重叠时，以区域边界和激活偏移决定归属，不再依赖进入方向。
5. 删除不再需要的方向规则与无效配置，降低 Inspector 复杂度。

## 非目标

1. 不引入 Cinemachine、Dead Zone、Look Ahead 或多目标镜头。
2. 不改造 CameraRegion 的 Scene View 纯展示覆盖层。
3. 不在本需求中重新设计相机平移速度、缓动算法或相机视口尺寸计算。
4. 不保留“按移动方向选择不同转场策略”的能力。

## 核心模型

### 1. 无有效区域时的标准摄像机

当 Target 不属于任何满足进入条件的 `CameraRegion2D`：

1. 当前有效区域置空。
2. 摄像机 X 跟随 Target，使 Target 位于摄像机水平中心。
3. 摄像机 Y 保持当前值，不因标准跟随而发生变化。
4. 不使用任意 CameraRegion 的边界 Clamp。

### 2. 有效区域解析

每帧从所有启用且覆盖 Target 的 CameraRegion 中筛选满足激活偏移条件的候选区域。

候选区域按以下顺序决定优先级：

1. `LeftBound` 更大的区域优先。
2. `LeftBound` 相同（按浮点容差）时，`TopBound` 更小的区域优先，即空间位置更靠下的区域优先。
3. `LeftBound` 与 `TopBound` 均相同（按浮点容差）时，按 `RegionId` 的序数字符串升序比较；该规则仅用于稳定兜底，避免区域归属在连续帧抖动。

候选区域与当前区域不同，即视为区域切换。

### 3. 方向无关的进入判定

区域进入判定不读取 Target 的移动方向：

1. 每个 CameraRegion 均为完整的二维矩形。Target 必须位于区域基础边界内：`LeftBound <= Target.x <= RightBound` 且 `BottomBound <= Target.y <= TopBound`。
2. 水平激活条件固定为 `Target.x >= LeftBound + EnterFromLeftActivationOffset`。
3. 垂直激活条件固定为 `Target.y <= TopBound - EnterFromTopActivationOffset`。
4. 无论 Target 从左向右、右向左、下向上或上向下移动，只根据上述当前位置条件决定该区域是否可成为候选。

### 4. 区域切换与镜头移动

当有效区域变化时：

1. 取消旧区域的未完成过渡。
2. 根据新区域和当前 Target 位置计算新区域的镜头目标位置。
3. 从当前摄像机位置开始，沿用现有平移方式移动至该目标位置。
4. 平移期间 Target 可以继续移动；目标位置继续按当前有效区域和 Target 位置更新。
5. Target 快速跨越多个区域时，始终以最新解析出的有效区域为准。
6. 从有效区域切换到无区域、或从无区域重新进入有效区域，也属于区域变化，均沿用现有的平滑移动；不允许瞬时切换。
7. 无区域时的平滑移动目标为标准摄像机目标：X 对齐 Target 水平中心，Y 维持切换开始时的摄像机 Y。
8. 处于有效区域时，继续沿用当前的 Y 轴跟随与 Clamp 行为。

## CameraRegion2D 配置变更

### 保留配置

1. `RegionId`
2. `LeftBound`
3. `RightBound`
4. `TopBound`
5. `BottomBound`
6. `EnterFromLeftActivationOffset`
7. `EnterFromTopActivationOffset`
8. 现有镜头移动参数（如仍由当前控制器使用）
9. 调试展示颜色

### 删除配置

以下字段不再参与区域归属或转场，需从组件、控制器、Inspector、构建器和已有序列化数据中移除：

1. `EnterFromLeftRule`
2. `EnterFromRightRule`
3. `ExitToLeftRule`
4. `EnterFromBottomRule`
5. `EnterFromTopRule`
6. `ExitToBottomRule`
7. `ExitToTopRule`
8. `EnterFromLeftPlayerOffset`
9. `EnterFromBottomActivationOffset`
10. `UseVerticalBounds`
11. `Priority`

`ExitToRightRule` 当前未被控制器读取，也应一并移除。

## 数据迁移要求

1. 移除字段后，现有场景和 Prefab 应能正常反序列化，已废弃的序列化字段允许被 Unity 忽略。
2. `UseVerticalBounds` 移除后，所有现有 CameraRegion 均按二维矩形区域解析；迁移时必须保留并检查 `TopBound`、`BottomBound` 的已有数值。
3. 现有 `EnterFromLeftActivationOffset` 与 `EnterFromTopActivationOffset` 保留其配置值。
4. 需要为现有使用 CameraRegion 的关卡重新检查完整二维边界与保留偏移，确保简化后的方向无关规则下归属正确。
5. 不新增或保留 `Priority` 配置；完全平局时使用 `RegionId` 的序数字符串升序作为确定性兜底。

## 验收标准

1. Target 处于无区域覆盖位置时，摄像机 X 始终水平居中 Target，Y 保持不变。
2. Target 进入满足激活偏移条件的新区域后，当前区域切换为该区域。
3. 区域切换不依赖 Target 的移动方向；从任意方向到达同一位置，解析结果一致。
4. 重叠区域中，`LeftBound` 优先级规则稳定生效。
5. 左边界相同的重叠区域中，`TopBound` 更小（空间更靠下）的区域稳定胜出；完全平局时由 `RegionId` 稳定决定结果。
6. 左侧与顶部激活条件分别严格按 `Target.x >= LeftBound + Offset` 和 `Target.y <= TopBound - Offset` 生效，且不受移动方向影响。
7. 区域与无区域之间的任意切换，镜头都从当前坐标平滑移动到新目标，过程中不会瞬移或保留旧区域目标。
8. 任意有效区域内继续使用现有 Y 轴跟随与 Clamp；无区域时标准跟随不改变 Y。
9. 快速跨越多个区域后，摄像机最终跟随最新有效区域。
10. 已列出的方向规则与无效偏移字段不再出现在 `CameraRegion2D` Inspector 中。
11. `CameraRegionController` 不再读取移动方向来决定区域归属或是否触发转场。

## 建议验证场景

1. Target 位于所有区域外：验证 X 居中、Y 不变。
2. 两个不重叠的二维区域：从任意方向进入新区域，验证均可切换。
3. 左边界不同的重叠区域：验证 `LeftBound` 更大的区域胜出。
4. 左边界相同、TopBound 不同的重叠区域：验证 `TopBound` 更小、空间更靠下的区域胜出。
5. 配置左侧与顶部激活偏移：验证 Target 到达阈值前后区域归属切换正确，且与移动方向无关。
6. 有效区域与无区域之间往返：验证两端均执行平滑移动，无区域目标的 Y 为离开时摄像机 Y。
7. 三个 `LeftBound`、`TopBound` 相同的重叠区域：验证始终由 `RegionId` 的固定顺序选中同一区域。
