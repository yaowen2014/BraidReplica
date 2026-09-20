# 批量丁达尔光束发射器 PRD

## 1. 需求名称

可配置、持续生成的批量丁达尔光束 Prefab（`TyndallLightShaftBatch`）。

## 2. 背景与问题

现有 `TyndallLightShaft` 适合手工摆放单束光：每个对象保存自身的静态渲染参数，并可执行独立的 Sway、缩放呼吸和强度呼吸。它不适合以下需求：在一个指定的“光束上起点范围”中持续产生多束平行光，并用生命周期来控制出现和消散。

本期需要提供一个可复用的批量光束 Prefab。关卡设计者只需配置一个范围和参数，即可让系统持续维护有限数量的光束实例；每一束从范围内随机位置开始，长度按距范围中心的远近分布，并经历“增强至目标强度 → 逐渐消散 → 回收/重生”的循环。

## 3. 目标

1. 提供可直接拖入任意 2D 场景的 `TyndallLightShaftBatch.prefab`。
2. 在可视化矩形范围内随机产生光束上起点；启动时立即填满实例上限，运行期间持续补充已消散的光束。
3. 同时存活的光束数不超过设计者配置的上限。
4. 所有光束使用同一角度，因此视觉上始终平行。
5. 允许设置光束长度最小值/最大值；越接近范围中心，长度越接近最大值，越接近边缘，长度越接近最小值。
6. 允许设置一个目标光强度；生命周期只改变该目标强度的乘数，不改写材质或创建独立材质。
7. 保留现有 `TyndallLightShaft` 的静态外观能力（颜色、宽度、边缘、核心、树冠噪声和排序），并将位置/角度/强度的生命周期运动改由批量控制器统一管理。
8. 预热后不产生每帧 GC Alloc，不在生命周期循环中反复 `Instantiate`/`Destroy`。

## 4. 用户故事

1. 作为关卡设计者，我希望拖入一个 Prefab 后，在 Inspector 中设置光束起点范围、数量、长度、角度和亮度，而不需要手工摆放多个对象。
2. 作为美术或技术美术，我希望范围中心自然出现更长的主光束、边缘出现更短的辅助光束，从而形成可控的集中视觉效果。
3. 作为程序实现者，我希望所有实例共享现有光束材质，生命周期强度通过 `MaterialPropertyBlock` 覆盖，以避免运行时材质实例和 GC。
4. 作为维护者，我希望单束 `TyndallLightShaft.prefab` 的既有用法继续可用，不被批量系统的生命周期逻辑破坏。

## 5. 核心概念与坐标约定

| 名称 | 定义 |
|---|---|
| 发射范围（Emission Area） | `TyndallLightShaftBatch` 本地坐标内的矩形区域；范围内任一点均可成为光束的上起点。使用 `BoxCollider2D` 仅作编辑可视化和范围数据，不参与物理碰撞。 |
| 上起点 | 光束可见形体的顶端。生成时以此点对齐范围内的随机点，而非以 Sprite 中心对齐。 |
| 光束方向 | 所有光束共用 `Beam Angle Z`。沿光束本地 `-Y` 方向延伸；因此无论长度如何，顶部起点始终固定在发射范围中。 |
| 静态强度 | 设计者设置的 `Target Intensity`，即光束生命周期达到峰值时传入 Shader 的 `_Intensity` 值。 |
| 生命周期强度 | `Target Intensity × Lifecycle Multiplier`；乘数在出现阶段由 `0 → 1`，消散阶段由 `1 → 0`。 |

## 6. 功能需求

### 6.1 批量 Prefab

新增公共 Prefab：

`Assets/Common/Prefabs/Effects/TyndallLightShaftBatch.prefab`

Prefab 根节点应包含 `TyndallLightShaftBatch` 控制器和一个 `BoxCollider2D` 范围组件。矩形 `BoxCollider2D` 是本期唯一支持的发射范围。该组件必须为 Trigger，且不应添加 `Rigidbody2D`；它只用于编辑范围和生成计算，不应产生碰撞、触发游戏逻辑或修改物理状态。

批量 Prefab 使用现有的 `TyndallLightShaft.prefab` 作为子实例模板，复用：

- `Assets/Common/Materials/Sprites/TyndallLightShaftSpriteUnlit.mat`
- `Assets/Common/Shaders/Sprites/TyndallLightShaftSpriteUnlit.shader`

### 6.2 光束数量与持续生成

控制器必须提供：

| Inspector 参数 | 类型/约束 | 说明 |
|---|---|---|
| Max Active Beams | 整数，`1–100` | 同一时刻可见或处于生命周期内的最大光束数。设为 `10` 时，任何时刻不得超过 10 束。 |
| Spawn Interval | 秒，`>= 0` | 回收后补充下一束的最小间隔；`0` 表示只要容量可用就于下一帧补齐。 |
| Random Seed | 整数，可选 | 非零时使用确定性随机序列，便于复现构图与自动测试；`0` 使用非确定性随机。 |

规则：

1. 启动后必须立即激活 `Max Active Beams` 束光，并随机化每束的初始生命周期进度，避免所有光束同时明灭。
2. 每束完成生命周期后必须回收到对象池，而非销毁。
3. 池中可用实例满足生成条件时，才激活下一束；活动数量始终不超过上限。
4. 当设计者在运行时降低上限时，不需要强制截断已存活光束；停止补充，待活动数自然回落到新上限即可。
5. 当运行时提高上限时，应立即补齐新增容量，并随机化新束的初始生命周期进度；不得临时创建材质。

### 6.3 发射范围与随机起点

1. 起点必须在 `BoxCollider2D.offset + size` 表示的本地矩形内均匀随机采样，并转换为世界坐标。
2. 场景视图必须用 Gizmo 清晰绘制范围；选中 Prefab 时应能看到边框与中心点。
3. `BoxCollider2D.size.x` 或 `size.y` 为零时，应退化为线段或单点采样，不产生除零错误。
4. 旋转或缩放批量 Prefab 时，范围、起点和光束组应随根节点变换；所有光束间仍保持平行。

### 6.4 长度分布

控制器必须提供：

| Inspector 参数 | 类型/约束 | 说明 |
|---|---|---|
| Min Length | 世界单位，`> 0` | 范围边缘光束的目标长度。 |
| Max Length | 世界单位，`>= Min Length` | 范围中心光束的目标长度。 |
| Center Length Falloff | `0.1–4`，默认 `1` | 中心长光束的聚集程度；值越大，只有更接近中心的位置才接近最大长度。 |
| Length Randomness | `0–1`，默认 `0` | 可选的长度随机扰动，幅度相对 `Max Length - Min Length`；默认关闭以保证规则可预测。 |

长度只受起点相对范围中心的**水平 X 轴位置**影响；Y 轴位置只决定起点高度，不影响长度。对于矩形范围中的局部归一化位置 `p`，边缘距离定义为：

`edge = abs(p.x)`，其中水平中心为 `0`，左右边缘为 `1`。

基础长度计算为：

`length = Lerp(Max Length, Min Length, Pow(edge, Center Length Falloff))`。

随后再应用可选的 `Length Randomness`，最终结果始终 Clamp 至 `[Min Length, Max Length]`。同一 X 坐标上的所有起点必须得到相同的基础长度；若范围宽度退化为零，则所有光束均视为位于中心并取 `Max Length`。

### 6.5 平行角度与尺寸应用

| Inspector 参数 | 说明 |
|---|---|
| Beam Angle Z | 所有光束共享的本地 Z 旋转角度。 |
| Beam Width | 光束统一宽度；映射到实例的 X 尺寸，不替代现有 Shader 的 Top/Bottom Width 锥形参数。 |

规则：

1. 每个实例必须采用同一个 `Beam Angle Z`，不允许单束随机旋转或单束 Sway。
2. 根据生成长度设置实例 Y 尺寸，并根据“上起点”重新计算 Sprite 中心位置，确保长度变化不导致顶部漂移。
3. 现有单束 Motion（Sway 位移、Sway 角度、宽度呼吸、单束强度呼吸）在批量实例上必须关闭或被批量控制器覆盖，避免破坏平行约束和生命周期曲线。

### 6.6 生命周期与强度曲线

控制器必须提供：

| Inspector 参数 | 类型/约束 | 说明 |
|---|---|---|
| Target Intensity | `>= 0` | 单束完整出现时的静态目标强度。 |
| Lifetime Range | 秒，最小值 `> 0`，最大值 `>=` 最小值 | 每束随机抽取的总生命周期。 |
| Fade In Ratio | `0–1` | 生命周期中从 0 增强到 `Target Intensity` 所占比例。 |

每束生命周期状态机为：

`Inactive → Fade In → Fade Out → Inactive/Pool`。

具体规则：

1. Fade In 采用线性插值 `0 → 1`，时长为当前抽取的 `Lifetime × Fade In Ratio`。到达 `Target Intensity` 后必须立刻进入 Fade Out，不允许 Peak Hold。
2. Fade Out 采用线性插值 `1 → 0`，时长为当前抽取的 `Lifetime × (1 - Fade In Ratio)`。本期不需要曲线编辑器、Peak Hold 参数或两段间的等待。
3. 生命周期强度乘数只影响 `_Intensity`，不修改 `Shaft Color` 的 Alpha，以避免与 Shader 的柔边、树冠遮挡计算互相混淆。
4. 单束进入或退出池时应重置位置、旋转、缩放、随机种子、生命周期计时和 `MaterialPropertyBlock`，不得继承上一束的残留状态。

### 6.7 静态外观配置与兼容性

1. `TyndallLightShaft` 的静态渲染配置应继续保留：`Shaft Color`、基础强度、Top/Bottom Width、Edge Softness、Core Sharpness、Noise Scale/Strength/Scroll Speed、Sorting Layer/Order。
2. 批量 Prefab 可以通过内嵌的光束模板统一提供这些静态参数；本期不要求为每束随机颜色、宽度、材质或排序。
3. `TyndallLightShaft` 需新增批量系统可调用的运行时强度乘数接口，或等价的无 GC 内部路径。最终传入 `_Intensity` 的值为 `Target Intensity × Lifecycle Multiplier`。
4. 原有单束 Prefab 与现有 KC060 单束/平行 Sway 场景必须继续可用；批量生命周期不应改变它们的默认行为。
5. 所有实例共享同一 `Material`，每实例差异只通过 `MaterialPropertyBlock` 写入。禁止访问或修改 `renderer.material`。

## 7. 非功能要求

1. 默认上限 10 束、上限 100 束时，预热完成后 `Update` 不产生每帧 GC Alloc。
2. 对象池容量以 `Max Active Beams` 为准；首次启动允许初始化分配，后续循环不允许 `Instantiate`、`Destroy` 或创建 `Material`。
3. 不添加 Collider、Rigidbody、触发事件或任何游戏规则逻辑到单束光对象。
4. 不使用全屏后处理、真实阴影计算或额外 RenderTexture。
5. 在 URP 2D、不同 Sorting Layer、Flip、根节点缩放/旋转下，光束应保持正常渲染和起点对齐。

## 8. 验证场景与交付物

复用现有 KC060 验证场景，路径：

`Assets/KnowledgeChecks/Checks/KC060_TyndallLightShaftLab/Scenes/KC060_ParallelSwayLab.unity`

场景应包含森林背景、一个批量光束 Prefab 实例、参数说明标签及最少三组可切换或并列的配置示例：

1. **中心聚集**：10 束，宽范围，中间明显更长、左右两侧较短；同一 X 坐标的不同高度应等长。
2. **窄范围**：较小范围，验证边缘长度规则在接近中心的区域仍稳定。
3. **低密度慢生成**：较少光束、更长 Spawn Interval，便于观察出现、消散和回收。

建议新增或更新：

| 类型 | 路径 |
|---|---|
| 批量控制器 | `Assets/Common/Scripts/Rendering/TyndallLightShaftBatch.cs` |
| 批量 Prefab | `Assets/Common/Prefabs/Effects/TyndallLightShaftBatch.prefab` |
| KC060 构建器 | `Assets/KnowledgeChecks/Checks/KC060_TyndallLightShaftLab/Editor/` |
| 验证场景 | `Assets/KnowledgeChecks/Checks/KC060_TyndallLightShaftLab/Scenes/KC060_ParallelSwayLab.unity` |
| 自动测试 | `Assets/Common/Tests/Editor/Rendering/` |
| 使用说明 | `Assets/KnowledgeChecks/Checks/KC060_TyndallLightShaftLab/README.md` |

## 9. 验收标准

1. 将 `TyndallLightShaftBatch.prefab` 拖入空场景并配置 `Max Active Beams = 10` 后，任何时刻活动光束不超过 10 束。
2. 每束光的顶部起点位于发射矩形内；改变长度不会移动该顶部起点。
3. 所有活动光束使用完全相同的 Z 角度，且运行期间不会出现单束随机旋转或 Sway。
4. `Min Length = 3`、`Max Length = 10` 时，范围水平中心生成的长度为 10，左右边缘生成的长度为 3；中间位置按本文定义的 X 轴公式连续过渡，Y 坐标不影响长度。
5. 每束光均经历从 0 增强至 `Target Intensity` 后立即消散至 0 并被回收的完整循环；生命周期切换无突跳、峰值停留或残留亮度。
6. 预热后，连续观察至少 60 秒，Profiler 中批量控制器和光束实例不产生每帧 GC Alloc；对象数量和材质数量不随循环持续增长。
7. 所有光束共享 `TyndallLightShaftSpriteUnlit.mat`，并可通过 `MaterialPropertyBlock` 显示不同的强度、长度和噪声种子。
8. 原 `TyndallLightShaft.prefab` 与 `KC060_TyndallLightShaftLab` 行为保持原样；`KC060_ParallelSwayLab` 必须更新为本批量光束验证场景。
9. 验证场景已加入 Build Settings，项目无编译错误，编辑器测试覆盖数量上限、边缘长度公式、强度生命周期、材质共享和对象池重复使用。

## 10. 本期不包含

1. 单束独立 Sway、独立角度、独立移动路径或粒子物理效果。
2. 非矩形发射范围（圆形、多边形、Sprite Alpha 区域）。
3. 光束与场景碰撞、遮挡检测、真实阴影或基于物理的光照。
4. 每束随机颜色、随机材质、随机宽度、随机排序或跨多个材质混用。
5. 运行时保存/加载当前每束光的精确状态。
6. 网络同步、时间回溯兼容或全局昼夜系统联动。

## 11. 当前默认值（待实现时可调整）

| 参数 | 默认值 |
|---|---|
| Max Active Beams | 10 |
| Spawn Interval | 0.25 秒 |
| 发射范围 | `12 × 1` 世界单位 |
| Min / Max Length | `3 / 10` 世界单位 |
| Center Length Falloff | 1 |
| Beam Angle Z | -17° |
| Beam Width | 2.65 世界单位 |
| Target Intensity | 1 |
| Lifetime Range | `5–8` 秒 |
| Fade In / Fade Out | `15% / 85%`（随实际 Lifetime 换算，无 Peak Hold） |

## 12. 已确认的产品决策

以下决策已由产品确认，并已纳入本版 PRD，不再作为实现前的待确认项。

1. **首次出现方式**：场景开始时立即填满至 `Max Active Beams`，并随机化各束生命周期进度。

2. **峰值阶段**：增强到指定 `Target Intensity` 后立即开始消散，不提供峰值停留。

3. **范围形状**：矩形 `BoxCollider2D` 为本期唯一发射范围；圆形和任意形状不在本期范围内。

4. **长度边缘判定**：长度只按水平 X 轴距范围中心的距离计算；同一 X 坐标不论 Y 值都应有相同基础长度。
