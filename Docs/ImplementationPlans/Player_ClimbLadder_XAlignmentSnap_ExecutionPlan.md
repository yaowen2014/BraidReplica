# Player Climb Ladder X Alignment Snap Execution Plan

## 目标

基于 issue [#53](https://github.com/yaowen2014/BraidReplica/issues/53)，修正玩家进入梯子攀爬状态时的水平对齐行为。

本次目标为：

1. 保持现有爬梯触发条件不变
2. 玩家一旦成功触发梯子攀爬，立即自动吸附到当前梯子的 `X` 对齐位置
3. 吸附只修正水平位置，不改动进入攀爬时的 `Y` 轴行为
4. 不影响现有上下爬梯、跳出攀爬、水平脱离攀爬等既有流程
5. 只改梯子，不改篱笆或其他 `ClimbableZone` 使用方
6. 避免在相邻或重叠梯子触发区内吸附到错误的梯子

## 当前问题判断

当前代码已经存在“进入攀爬时做一次水平吸附”的逻辑：

1. `Assets/Common/Scripts/Characters/PlayerController.cs` 中的 `BeginClimbing(...)` 会调用 `SnapHorizontallyIntoClimbZone(...)`
2. `Assets/Common/Scripts/Environment/ClimbableZone.cs` 中的 `GetHorizontalSnapX(...)` 会返回当前吸附目标

但当前吸附目标并不是“梯子的中心线”，而是“玩家身体仍然处于 `ClimbableZone` 触发区内时允许的 `X` 范围”。

这会带来以下结果：

1. 只要触发区宽度大于玩家碰撞体宽度，玩家就可能在“已开始攀爬”的情况下仍然偏左或偏右
2. 视觉上会表现为玩家没有和梯子的中心线对齐
3. 与 issue 53 要求的“触发攀爬后自动吸附到梯子 `X` 坐标”不一致

## 实现原则

1. 触发条件和吸附目标分离处理
2. 不通过收紧触发条件来间接制造“看起来更居中”的效果
3. 不直接把 `ClimbableZone` 的通用水平吸附语义改成中心线，避免波及篱笆
4. 梯子和篱笆在同一套攀爬系统下，必须通过显式配置区分对齐策略
5. 对齐目标在逻辑上应表达为“当前已命中梯子的中心 `X`”
6. 地面辅助对齐与真正进入攀爬后的吸附目标必须保持一致，避免手感分裂

## 计划改动范围

### 1. 明确 `ClimbableZone` 的“触发资格”和“吸附目标”职责分离

修改：

1. `Assets/Common/Scripts/Environment/ClimbableZone.cs`

处理方式：

1. 保留现有 `ShouldAutoAttach(...)`
2. 保留现有 `MeetsAutoAttachCoverage(...)`
3. 保留现有重叠面积和水平覆盖率判断逻辑
4. 新增一个专门返回“攀爬对齐目标 `X`”的方法
5. 新增一个可序列化的水平对齐模式，用于区分梯子和篱笆

目标：

1. 现有触发条件继续决定“能不能开始爬”
2. 新接口只决定“开始爬后应该吸到哪里”
3. 梯子和篱笆共享同一套攀爬入口逻辑，但可使用不同的水平对齐目标

### 2. 将梯子的攀爬对齐目标改为当前梯子的中心 `X`

修改：

1. `Assets/Common/Scripts/Environment/ClimbableZone.cs`

处理方式：

1. 在 `ClimbableZone` 中新增如 `HorizontalAlignmentMode` 之类的配置枚举
2. 默认模式保持当前行为，即“把玩家 `center.x` 钳制在触发区可接受范围内”
3. 仅当对象被显式配置为梯子中心对齐模式时，才返回当前 `ClimbableZone` 触发框的 `bounds.center.x`
4. 梯子 prefab 使用中心对齐模式
5. 篱笆 prefab 保持默认模式，不改动当前水平吸附行为

原因：

1. issue 53 的预期是“玩家与梯子的 `X` 坐标对齐”
2. 直接修改通用吸附语义会让篱笆也一起变成“吸到中心线”
3. 对梯子使用中心线、对篱笆保持范围钳制，更符合当前需求边界
4. 当前 `VariableHeightLadder` 的触发区本身就是梯子的攀爬承载区，用其中心线作为对齐目标更稳妥

说明：

1. 这里推荐使用触发框中心 `X`，而不是硬编码 `transform.position.x`
2. 如果后续梯子使用了 `climbZoneOffset.x`，触发框中心仍然能反映真实攀爬中心线
3. 当前旧逻辑保留给篱笆等非梯子攀爬对象复用

### 3. 修改进入攀爬时的即时吸附逻辑

修改：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`

处理方式：

1. 在 `BeginClimbing(...)` 中继续保留 `SnapHorizontallyIntoClimbZone(...)`
2. 让该方法改为使用新的“攀爬对齐目标 `X`”
3. 只修正玩家 `x` 轴位置
4. 同步 `transform.position` 与 `Rigidbody2D.position`
5. 保留 `Physics2D.SyncTransforms()`，避免当前帧表现和下一帧物理状态不一致

目标：

1. 玩家触发梯子攀爬后立即对齐到目标梯子中心线
2. 玩家触发篱笆攀附时保持当前行为
3. 不引入垂直瞬移

### 4. 同步修改地面阶段的自动对齐辅助逻辑

修改：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`

重点位置：

1. `FindBestPartialClimbZone(...)`
2. `UpdateClimbAlignmentAssist(...)`
3. 相关 `climbAlignmentAssistTargetX` 计算逻辑

处理方式：

1. 将地面自动辅助对齐使用的目标 `X` 也切换到新的“按对象配置决定的目标 `X`”
2. 梯子走中心线，篱笆走当前旧逻辑
3. 保持“未满足直接附着时，允许玩家在地面上向目标梯子轻微自动修正”的现有思路
4. 避免出现“地面辅助朝一个 `X` 移动，但真正开始爬时又被吸到另一个 `X`”的问题

### 5. 只调整梯子 prefab 配置，不改篱笆 prefab 行为

修改：

1. `Assets/Common/Prefabs/Environment/Ladder.prefab`
2. `Assets/Common/Prefabs/Environment/VariableHeightLadder.prefab`

处理方式：

1. 将梯子挂载的 `ClimbableZone` 水平对齐模式切换为中心线
2. 不修改 `Assets/Common/Prefabs/Environment/Fence.prefab`

目标：

1. 梯子立即采用新行为
2. 篱笆继续沿用旧行为

### 6. 保持候选梯子选择逻辑不变

修改：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`

处理方式：

1. `FindBestCurrentClimbZone(...)` 继续使用现有覆盖率优先和距离兜底逻辑
2. `FindBestPartialClimbZone(...)` 继续以现有改善分数作为候选选择依据
3. 本次不扩大为新的多梯子选择系统

原因：

1. issue 53 的核心问题是“吸附目标不正确”，不是“候选区选择完全错误”
2. 优先把问题收敛在最小修改面内

### 7. 增加必要调试日志

修改：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`
2. `Assets/Common/Scripts/Environment/ClimbableZone.cs`

处理方式：

1. 在吸附发生时记录命中的梯子名
2. 记录吸附前 `playerX`
3. 记录目标 `targetX`
4. 记录吸附后 `playerX`

目标：

1. 若后续出现“吸到错误梯子”或“没有吸附”的反馈，可快速定位

## 不包含内容

本次不包含：

1. 修改梯子 prefab 的 `climbZoneWidth`
2. 修改 `VariableHeightLadder` 的生成逻辑
3. 修改玩家 `Y` 轴进入攀爬时的自动吸附
4. 新增爬梯专用动画、Tween 或过渡曲线
5. 改写现有水平脱离攀爬和跳跃脱离攀爬规则
6. 把相邻多梯子选择逻辑升级为全新系统
7. 把篱笆的水平吸附行为改成中心线

## 验证计划

### 1. 基础对齐验证

1. 玩家从梯子左侧触发攀爬时，会被吸到梯子中心线
2. 玩家从梯子右侧触发攀爬时，会被吸到梯子中心线
3. 玩家站在接近中心的位置触发攀爬时，不会产生异常抖动

### 2. 触发条件不回归验证

1. 当前可以触发爬梯的位置仍然可以触发
2. 当前无法触发爬梯的位置不会因为这次修改被误放宽
3. 垂直输入触发逻辑保持不变

### 3. 篱笆不回归验证

1. 篱笆攀附后的水平位置行为与当前一致
2. 篱笆横向和纵向移动规则保持一致
3. 篱笆不会因为这次改动被强制吸到中线

### 4. 攀爬流程验证

1. 对齐后可以持续正常上爬
2. 对齐后可以持续正常下爬
3. 水平输入脱离攀爬行为保持一致
4. 跳跃脱离攀爬行为保持一致
5. 顶部或底部边界相关逻辑不回归

### 5. 多梯子和重叠区域验证

1. 相邻梯子情况下，玩家应吸附到当前实际命中的候选梯子
2. 若存在重叠触发区，不应出现明显吸到错误梯子的行为
3. 如果发现候选梯子选择仍有问题，单独记录为后续问题，不在本次执行中扩大改造范围

## 风险点

1. 如果当前某些场景里的梯子触发框中心线与美术视觉中心线不一致，吸附到触发框中心后仍可能出现轻微视觉偏差
2. 如果后续存在新的 `ClimbableZone` 复用对象，需要明确其默认水平对齐模式
3. 地面自动辅助对齐逻辑和进入攀爬吸附逻辑共用目标 `X` 后，部分边缘场景的手感会发生轻微变化
4. 如果某些场景中的梯子实例没有继承 prefab 的新配置，可能需要补做场景级核对

## 完成判定

完成本计划后，应满足：

1. 玩家攀爬触发条件与当前逻辑保持一致
2. 玩家成功触发攀爬后，会自动吸附到当前梯子的目标 `X`
3. 玩家攀爬时的视觉位置与梯子中心线一致
4. 篱笆攀附行为与当前保持一致
5. 现有上下爬梯、跳跃脱离、水平脱离流程不回归
6. 相关行为可以通过日志和场景实测进行验证
