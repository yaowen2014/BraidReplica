# KC060 · Tyndall Light Shaft Lab

## 目的

验证可复用的 2D 丁达尔光束 `TyndallLightShaft`。效果模拟暖色阳光穿过森林树冠后的高亮斜向光束：中心更亮、边缘柔和，并带有不规则的枝叶遮挡和极缓慢的晃动。

## 打开与重建

1. 在 Unity 菜单选择 `Tools > KC060 > Build Or Rebuild Tyndall Light Shaft Lab`。
2. 打开 `Scenes/KC060_TyndallLightShaftLab.unity`。
3. 进入 Play Mode，静止观察至少 10 秒。

Builder 会创建或更新以下通用资源：

- `Assets/Common/Prefabs/Effects/TyndallLightShaft.prefab`
- `Assets/Common/Materials/Sprites/TyndallLightShaftSpriteUnlit.mat`
- `Assets/Common/Shaders/Sprites/TyndallLightShaftSpriteUnlit.shader`

## 用法

将 `TyndallLightShaft.prefab` 放入森林或户外场景，并通过其 `SpriteRenderer` 设置 Sorting Layer / Order。推荐把光束放在背景之后、主要环境和角色之前；实际层级可由关卡构图决定。

每个实例可独立配置：

- `Shaft Color` 与 `Intensity`：暖白至淡金色的亮度和透明度。
- `Top/Bottom Width`、对象缩放与旋转：控制光柱的锥形、长度和落光方向。
- `Noise Scale/Strength/Scroll Speed`：控制树冠遮挡的颗粒度、断续幅度和极慢变化。
- `Random Seed`、`Sway Distance/Angle/Speed`、呼吸幅度：控制独立且不同步的摆动。

所有实例复用同一个材质；脚本用 `MaterialPropertyBlock` 设置每束光的参数，不会为实例创建材质副本。

## 验证步骤

1. 确认三束光均为柔边、中心高亮的斜向暖色光柱，而不是边缘硬、亮度均匀的矩形。
2. 确认主光束具有不规则的明暗断续，模拟枝叶遮挡；不要求真实阴影计算。
3. 观察 10 秒，确认三束光横向摆动、角度、亮度呼吸和遮罩变化彼此不同步，没有突跳或显眼的统一循环。
4. 改变任一光束的 Sorting Order，确认它可按需处于背景、环境与角色之间。
5. 在 Profiler 中持续观察该场景；预热后 `TyndallLightShaft` 不应产生每帧 GC Alloc。
6. 确认 Prefab 不含 `Collider` 或 `Collider2D`，且运行效果不改变任何游戏逻辑。

## 批量光束验证场景

`Scenes/KC060_ParallelSwayLab.unity` 现用于验证 `TyndallLightShaftBatch`。可通过 Unity 菜单 `Tools > KC060 > Build Or Rebuild Batch Light Shaft Lab` 重建；场景路径沿用旧名称，以保留现有 Build Settings 条目。

构建器会创建或更新通用 Prefab：

- `Assets/Common/Prefabs/Effects/TyndallLightShaftBatch.prefab`

批量 Prefab 根节点的 `BoxCollider2D` 仅表示矩形发射范围：它是 Trigger、没有 `Rigidbody2D`，不会参与游戏物理或触发逻辑。启动时，控制器会立即填满 `Max Active Beams` 并随机化生命周期进度；单束结束后会被回收并按 `Spawn Interval` 复用。

每束光的可见顶部在范围内随机采样。长度只由局部 X 轴距范围中心的距离计算：中心最长、左右边缘最短，同一 X 坐标不论 Y 值都具有相同基础长度。所有束共用一个角度，且批量实例关闭单束 Motion；强度只按 `Fade In → 立即 Fade Out` 生命周期变化，不包含 Peak Hold。

验证场景并列展示窄范围、10 束中心聚集、低密度慢回收三种配置。进入 Play Mode 后确认：起点均落在各自矩形范围中、中心束长于两侧、同一批次内光束平行、生命周期不齐步、实例会回收复用且共享同一材质。

## 性能说明

此效果只使用一个 `SpriteRenderer` 和共享 Unlit 材质。树冠断续由 Shader 内的程序化噪声生成，不依赖全屏后处理或真实光照。高密度场景应优先复用材质、控制同时可见的光束数量，并用 Sorting Layer 管理遮挡关系。
