# KC030 Camera Region Controller Adjustment Plan 2026-06-22

## 背景

基于当前已落地的 KC030 实现，新增两项调整需求，来源于：

1. `./临时需求.md`

当前需求原文要点如下：

1. 当玩家进入新的 `CameraRegion2D` 时，过渡需要更自然，屏幕在 `1s` 内逐渐过渡到新的目标镜头位置。
2. 当玩家进入新的 `CameraRegion2D` 时，玩家不一定直接在最左侧，可以有一个可配置的向右偏移。
3. 该偏移只影响新区域的目标镜头位置，不影响玩家区域归属判定。
4. 即使玩家进入新区后由于镜头偏移而仍然离左边界有一段距离，只要玩家向左回退并跨出区域边界，依旧视为离开该 `CameraRegion2D`。

## 当前实现现状

当前 KC030 的核心实现位于：

1. `Assets/Common/Scripts/Camera/CameraRegion2D.cs`
2. `Assets/Common/Scripts/Camera/CameraRegionController.cs`
3. `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Editor/KC030CameraRegionControllerBuilder.cs`

当前行为特点：

1. `AlignRegionLeft` 的目标镜头位置是固定的“相机左边缘对齐 `region.LeftBound`”。
2. 过渡时长虽然已经可配置，但 KC030 当前验证场景里不是统一按 `1s` 调整。
3. 当前没有“进入新区时玩家距左边界偏移量”的配置项。
4. 区域归属判定只基于玩家实际位置是否落在 `leftBound/rightBound` 内，这一点与新需求并不冲突，应该保留。

## 调整目标

本次调整的核心目标如下：

1. 保持现有区域归属规则不变。
2. 让“从左进入新区并执行 `AlignRegionLeft`”时，镜头目标位置支持一个可配置的玩家左边距偏移。
3. 让进入新区时的过渡在视觉上更自然，并在 `1s` 内完成。
4. 保持玩家向左回退时仍按实际区域边界判断是否离开新区，不因镜头偏移放宽区域判定。

## 实现原则

1. 只调整 KC030 相关区域化相机系统，不修改 `CameraFollowPlayer2D`。
2. 偏移量只影响镜头目标位置，不影响 `CameraRegion2D.Contains(...)` 的区域归属逻辑。
3. 首次实现只覆盖“从左进入且规则为 `AlignRegionLeft`”这一条路径，不额外扩展到所有方向。
4. 保留区域级可配置能力，不把全部过渡时长硬编码死在控制器里。

## 计划改动范围

### 1. 扩展 `CameraRegion2D` 配置字段

文件：

1. `Assets/Common/Scripts/Camera/CameraRegion2D.cs`

建议新增字段：

1. `enterFromLeftPlayerOffset`

建议语义：

1. 当玩家从左进入该区域，且 `EnterFromLeftRule = AlignRegionLeft` 时，该值表示“玩家进入新区瞬间，希望玩家距离该区域左边界保留的世界坐标偏移量”。

默认行为建议：

1. 默认值为 `0`
2. 当值为 `0` 时，行为等同于当前实现，即依旧接近“左边界对齐入场”
3. 当值大于 `0` 时，镜头目标不再固定贴左，而是为玩家保留一定的左侧空间

### 2. 调整 `CameraRegionController` 的入场目标求法

文件：

1. `Assets/Common/Scripts/Camera/CameraRegionController.cs`

当前 `PanToRegionLeft` 的目标镜头本质上等价于：

1. `cameraLeft = region.LeftBound`

本次建议改为：

1. 在区域切换瞬间记录玩家进入新区时的 `playerEnterX`
2. 当规则为 `AlignRegionLeft` 时，目标镜头中心点改为：
   `targetCameraX = playerEnterX - halfViewWidth - enterFromLeftPlayerOffset`
3. 再使用当前区域允许的最小/最大相机中心点做 clamp

这样可得到以下结果：

1. 偏移为 `0` 时，效果接近当前实现
2. 偏移为 `1` 时，表示玩家进入新区后，镜头完成过渡时，玩家距左边界保留约 `1` 个世界单位
3. 若区域过窄或目标值超出可达范围，镜头仍会被区域边界安全钳制

### 3. 明确保留区域归属判定逻辑

文件：

1. `Assets/Common/Scripts/Camera/CameraRegion2D.cs`
2. `Assets/Common/Scripts/Camera/CameraRegionController.cs`

本次不改：

1. `Contains(...)` 的边界判断方式
2. 玩家是否属于某个区域，仍只由玩家实际坐标决定

这对应需求中的关键约束：

1. 玩家虽然在新区镜头构图里可能离左边界还有一个偏移距离
2. 但只要玩家向左回退并实际跨出新区 `leftBound`
3. 就仍然应被判定为离开新区，并按现有区域切换逻辑处理

### 4. 调整过渡时长和默认 easing

文件：

1. `Assets/Common/Scripts/Camera/CameraRegionController.cs`
2. `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Editor/KC030CameraRegionControllerBuilder.cs`

当前系统已经有：

1. `TransitionDuration`
2. `TransitionEaseType`

因此本次不建议新增全局“固定 1 秒”硬编码字段，而是：

1. 保持控制器继续读取区域配置
2. 把 KC030 当前专项验证路径的关键区域配置调为 `1.0f`
3. 把进入新区的 easing 调整为更自然的 `EaseInOut` 或等价更柔和曲线

执行建议：

1. `Region_B_EntryRoom` 的 `TransitionDuration` 调整为 `1.0f`
2. `Region_B_EntryRoom` 的 `TransitionEaseType` 优先调整为 `EaseInOut`

如果后续需要所有区域统一默认 `1s`，再单独整理成全局策略需求，而不是在本次局部调整中直接改变所有区域语义。

### 5. 更新 KC030 Builder 和验证场景

文件：

1. `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Editor/KC030CameraRegionControllerBuilder.cs`
2. `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Scenes/KC030_CameraRegionController.unity`

需要调整：

1. `CreateRegion(...)` 调用链支持写入新的 `enterFromLeftPlayerOffset`
2. `Region_B_EntryRoom` 配置新偏移值
3. `Region_B_EntryRoom` 的过渡时长设置为 `1.0f`
4. `Region_B_EntryRoom` 的 easing 调整为更自然的曲线
5. 重建场景，确保新字段和场景配置落盘

### 6. 验证重点

本次调整完成后，至少验证以下行为：

1. 玩家从 A 进入 B 时，镜头会在 `1s` 内逐渐过渡到新区目标镜头位置。
2. 进入 B 后，玩家不会被强制贴到屏幕最左，而是保留配置好的左侧偏移。
3. 偏移为 `1` 时，镜头完成过渡后，玩家距离新区左边界约为 `1` 个世界单位。
4. 玩家进入 B 后若立刻停下，镜头仍会继续完成剩余过渡。
5. 玩家进入 B 后若立刻向左回退并跨出 `B.LeftBound`，仍会按实际坐标判定为离开 B。
6. 窄区域下若偏移目标不可达，相机会正确 clamp，不出现露边和跳闪。
7. 现有 `RecenterPlayer` 返回路径不应被本次调整破坏。

## 具体执行步骤

### 第一步：扩充区域数据结构

1. 在 `CameraRegion2D` 中新增 `enterFromLeftPlayerOffset`
2. 增加公开只读访问器
3. 在 `OnValidate` 中限制其不为负值

目标：

1. 先把配置入口补齐
2. 保持旧配置兼容，默认值为 `0`

### 第二步：调整进入新区的目标镜头求法

1. 在 `CameraRegionController` 中记录进入新区瞬间的玩家位置
2. 重写 `AlignRegionLeft` 的目标镜头计算逻辑
3. 保持后续 clamp 与状态切换逻辑不变

目标：

1. 让偏移仅作用于镜头目标
2. 不影响区域切换判断和返回逻辑

### 第三步：优化进入新区过渡表现

1. 保持使用现有 `TransitionDuration`
2. 把关键区域配置调整为 `1.0f`
3. 把关键区域 easing 调整为更自然曲线

目标：

1. 达到“1 秒内逐渐过渡”的表现要求
2. 不引入新的全局耦合参数

### 第四步：更新 Builder 和验证场景

1. 修改 KC030 Builder 的 `CreateRegion(...)`
2. 写入新的偏移配置字段
3. 调整 KC030 验证场景中的关键区域参数
4. 重建场景

目标：

1. 确保专项验证场景与新需求一致
2. 避免手改场景带来的配置遗漏

### 第五步：回归验证

1. 验证 `A -> B` 的新入场过渡
2. 验证立即左退时仍能离开新区
3. 验证 `B -> A` 的回中逻辑不回归
4. 验证窄区域和边界 clamp 不出错

## 需要确认的点

当前有两个实现口径需要用户确认：

### 1. `1s` 的作用范围

待确认：

1. 这次只要求 KC030 当前验证路径里的关键区域默认使用 `1.0s`
2. 还是要求未来所有区域的默认过渡时长统一改为 `1.0s`

建议默认口径：

1. 只调整 KC030 当前关键验证区域
2. 保持系统级能力继续按区域独立配置

### 2. 偏移配置的作用方向

待确认：

1. 这次只支持“从左进入且规则为 `AlignRegionLeft`”时的玩家左边距偏移
2. 还是要同步为其他方向也预留对称字段

建议默认口径：

1. 本次只支持“从左进入 + `AlignRegionLeft`”
2. 不提前扩展成左右双向配置，避免把调整面扩大

## 风险与注意事项

1. 如果把偏移含义定义成“玩家相对相机左边界偏移”与“玩家相对区域左边界偏移”混用，后续实现会混乱，因此本次必须统一按文档约定解释。
2. 偏移只应影响镜头目标，不应反向修改区域边界，否则会破坏“向左依旧视为离开新区”的规则。
3. 窄区域与高优先级重叠区域仍需经过 clamp，避免因为偏移目标不可达导致相机抖动。

## 相关文件

1. 调整说明：`./临时需求.md`
2. 当前执行计划：`Docs/ImplementationPlans/KC030_CameraRegionController_ExecutionPlan.md`
3. 运行时区域配置：`Assets/Common/Scripts/Camera/CameraRegion2D.cs`
4. 运行时控制器：`Assets/Common/Scripts/Camera/CameraRegionController.cs`
5. KC030 Builder：`Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Editor/KC030CameraRegionControllerBuilder.cs`
