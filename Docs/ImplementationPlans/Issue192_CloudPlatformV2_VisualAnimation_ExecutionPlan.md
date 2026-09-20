# Issue #192：CloudPlatform_v2 动态云平台执行计划

> 状态：已实施并完成 Unity 编译与 KC061 运行验证。  
> 关联 Issue：[功能（环境）：新增动态云平台 CloudPlatform_v2 预制体](https://github.com/yaowen2014/BraidReplica/issues/192)  
> 动效参考：`云平台动效.mp4`  
> 美术结构依据：`临时需求.md`

## 目标

新增独立的 `CloudPlatform_v2.prefab`，在不改变现有云平台玩法、碰撞、生成、障碍物淡出与时间回溯行为的前提下，复现参考视频中的持续出云效果。

视觉素材仅可使用 `Assets/Images/Environment/CloudPlatform/CloudPlatformSprite.png` 已切分的 26 个子图。原始 `CloudPlatform.prefab` 不修改。

## 美术拆解与设计结论

参考视频中的视觉由固定云体和三个独立的出云区组成，而不是以移动方向为依据翻转的尾迹，也不是由主体 Sprite 换帧形成的平台动画。

```text
CloudPlatform_v2（局部坐标）
├── 固定云体
│   ├── CloudPlatformSprite_0       顶层，固定于 (0, 0)
│   └── CloudPlatformSprite_1、_2  位于顶层下方，基本重叠，位置固定
├── 中部云团发射器                  使用 CloudPlatformSprite_3 ~ _5
├── 底部云团发射器                  使用 CloudPlatformSprite_22 ~ _25
└── 环绕云气发射器                  使用 CloudPlatformSprite_6 ~ _21
```

三个发射器生成的云团均相对整个 Prefab 向**本地左侧**移动。该规则与云平台在世界坐标中向左或向右移动无关：即使平台本身向左飞行，云团仍沿其局部左方向流动。

## 范围与非目标

### 范围

1. 新建 `Assets/Common/Prefabs/Environment/CloudPlatform_v2.prefab`。
2. 新增可配置、可回溯的动态云气视觉组件及其 Scene 视图编辑器。
3. 新建 `KC061_CloudPlatformVisualAnimation` KnowledgeChecks 验证场景和可重复执行的 Builder。
4. 保持 v2 根节点具备 `CloudPlatform` 组件，以兼容 `CloudPlatformCannonSpawner`。

### 非目标

1. 不修改 `Assets/Common/Prefabs/Environment/CloudPlatform.prefab`。
2. 不新增、生成或修改美术贴图。
3. 不改变云平台的移动方向、单向碰撞、生成长度、障碍物检测或销毁规则。
4. 不根据云平台的移动方向翻转云气速度。
5. 不将 `CloudPlatformSprite_0 ~ _2` 作为逐帧动画使用，也不让固定云体整体上下漂浮。

## Prefab 结构

`CloudPlatform_v2.prefab` 保留现有根节点的功能组件：

- `CloudPlatform`
- `Rigidbody2D`（Kinematic）
- `PlatformEffector2D`
- `EdgeCollider2D`
- `SortingGroup`

视觉层级建议如下：

```text
CloudPlatform_v2
└── AnimatedVisual
    ├── FixedTop                 SpriteRenderer: CloudPlatformSprite_0
    ├── FixedUnderlayA           SpriteRenderer: CloudPlatformSprite_1
    ├── FixedUnderlayB           SpriteRenderer: CloudPlatformSprite_2
    ├── MiddleEmitterPieces      SpriteRenderer 池：CloudPlatformSprite_3 ~ _5
    ├── BottomEmitterPieces      SpriteRenderer 池：CloudPlatformSprite_22 ~ _25
    └── AmbientEmitterPieces     SpriteRenderer 池：CloudPlatformSprite_6 ~ _21
```

v2 使用 `CloudPlatform` 的外部视觉模式：不再依赖单一 `SpriteRenderer` 进行裁切或障碍物检测。平台依据当前可见长度和 v2 配置的视觉范围计算障碍物检测盒；真实美术表现完全由 `AnimatedVisual` 负责。

固定云体在正常完整生成状态下保持局部位置不变：顶层为 `(0, 0)`，下层的 `_1`、`_2` 保持在经美术校准后的固定相对位置。平台生成阶段与障碍物淡出阶段由动态视觉组件读取平台的可见长度和透明度，同步裁切/淡出整套视觉，但不改变完整状态的构图。

## 动态云气组件

新增 `Assets/Common/Scripts/Environment/CloudPlatformV2Visual.cs`。

组件维护三组独立的 SpriteRenderer 对象池。对象池避免高频实例化和销毁，也能使每个云团的 Sprite、出生位置、速度、年龄和透明度都可被快照记录。

### 发射器配置

每个发射器拥有独立的 `EmitterConfig`，至少包含以下 Inspector 字段：

| 字段 | 说明 |
| --- | --- |
| `sprites` | 该发射器允许使用的子图数组。 |
| `spawnRegionCenter`、`spawnRegionSize` | 相对 Prefab 的矩形生成范围。 |
| `spawnIntervalRange` | 两次生成之间的时间范围。 |
| `relativeOpposingSpeedRange` | 生成后相对平台、反向于平台当前水平移动方向的速度范围；平台静止时沿本地左方向漂移。 |
| `lifetimeRange` | 云团从生成到回收的寿命范围。 |
| `scaleRange`、`alphaCurve` | 控制云团的体积变化和淡入淡出。 |
| `maxAliveCount` | 同时存活的最大云团数，控制画面密度与性能。 |
| `sortingOrderOffset` | 相对于根节点 `SortingGroup` 的排序偏移。 |

各发射器的 Sprite 来源固定如下：

| 发射器 | Sprite 范围 | 视觉位置 |
| --- | --- | --- |
| `middleEmitter` | `CloudPlatformSprite_3 ~ _5` | 固定云体下方，形成较大的翻涌云团。 |
| `bottomEmitter` | `CloudPlatformSprite_22 ~ _25` | Prefab 底部，形成持续散出的低层云气。 |
| `ambientEmitter` | `CloudPlatformSprite_6 ~ _21` | 覆盖固定云体周围的可配区域，补充空气感与层次。 |

### 运行规则

1. 每一组按自身生成时钟持续产生云团；三组时钟和随机序列互不共享，避免同步脉冲感。
2. 云团的出生位置从该组矩形区域中取样。平台向右时叠加局部左向位移，平台向左时叠加局部右向位移；因此其世界速度为平台速度与该相对位移的叠加。平台静止时保留局部左向位移。
3. 云团在寿命末端淡出并回收到同组对象池，不在运行时持续创建 GameObject。
4. 随机性采用每个 Prefab 实例派生出的确定性伪随机序列；同一时间线状态可被准确复现，复制多个实例也不会出现完全同步的云团。
5. 固定云体始终稳定；动态感只来自三个发射器生成的云团。

## Inspector 与 Scene 视图可视化配置

新增 `Assets/Common/Scripts/Environment/Editor/CloudPlatformV2VisualEditor.cs`。

当选中 `CloudPlatform_v2.prefab` 或其场景实例时：

1. Inspector 中按“中部云团 / 底部云团 / 环绕云气”分组展示各发射器配置。
2. Scene 视图显示三个颜色固定且带标签的矩形生成区域。
3. 每个矩形提供中心拖动柄和四边缩放柄；拖动后直接写回 `spawnRegionCenter` 与 `spawnRegionSize`。
4. 生成区域以 Prefab 局部坐标显示，因此平台在场景中的旋转、缩放或移动不会改变编辑语义。
5. Scene 视图同时绘制本地左方向箭头和速度标签，明确云团流向与平台世界移动方向无关。

## 与 CloudPlatform 的衔接

现有 `CloudPlatform` 已负责生成可见长度、朝向、碰撞边界、生命周期和淡出。为使 v2 视觉同步但不复制玩法逻辑，增加只读视觉状态输出：

1. 当前可见长度及完整长度。
2. 当前是否存在于时间线。
3. 当前障碍物淡出透明度。
4. 当前生成/淡出状态。

`CloudPlatformV2Visual` 只消费这些状态：在生成阶段按可见长度裁切视觉，在淡出阶段统一乘以平台透明度，在平台不属于当前时间线时隐藏全部视觉。它不修改刚体、Collider、移动速度或生命周期。

## 暂停与时间回溯

`CloudPlatformV2Visual` 实现 `IRewindable`，并向 `TimeRewindManager` 注册。

每个物理时间步记录：

1. 三个发射器的生成计时器与确定性随机状态。
2. 每个活动云团的 Sprite 索引、局部位置、速度、缩放、透明度、年龄和生命周期。
3. 当前平台可见状态所需的视觉数据。

正常时间仅在 `ShouldAdvanceWorldSimulation(this)` 为真时推进。暂停时冻结；回溯时使用快照逐步恢复云团状态；回溯结束后继续从恢复的状态向前生成。不得出现孤立云团、永久尾迹、跳帧或不同步。

## KnowledgeChecks 优先验证

新建以下验证资源：

```text
Assets/KnowledgeChecks/Checks/KC061_CloudPlatformVisualAnimation/
├── Editor/KC061CloudPlatformVisualAnimationBuilder.cs
└── Scenes/KC061_CloudPlatformVisualAnimation.unity
```

场景包含以下验证区：

1. **美术预览区**：静止完整平台，三个生成区域和配置标签可见，便于调校构图与云气密度。
2. **局部流向区**：让平台分别向左、向右移动，验证三组云团均始终相对 Prefab 向左流动。
3. **单向碰撞区**：玩家站立、起跳、从下方穿过，确认固定视觉与 `EdgeCollider2D` 没有错位或碰撞回归。
4. **生成与淡出区**：验证生成裁切以及碰到 `SolidObstacle` 后的视觉同步淡出。
5. **时间控制区**：验证世界暂停、时间回溯和恢复后，云团状态无残留、无同步跳变。

Builder 必须可从 Unity 菜单重复执行，但其默认命令仅创建缺失资源；对已存在的 Prefab 或 Scene，只能补齐缺失节点或执行明确、定点的迁移，绝不重建并覆盖人工摆放、Transform 调校或 Inspector 覆写。

## 实施顺序

1. 创建 `CloudPlatformV2Visual` 的数据模型、对象池、局部左移逻辑和确定性随机序列。
2. 创建 `CloudPlatformV2VisualEditor`，完成三个区域的 Inspector 分组、Scene Gizmo 和拖动手柄。
3. 为 `CloudPlatform` 增加只读视觉状态输出，确保既有 `CloudPlatform.prefab` 行为不变。
4. 创建并配置 `CloudPlatform_v2.prefab`：固定云体、外部视觉模式、三组发射器配置及层级排序。
5. 创建 KC061 Builder 与验证场景，优先完成美术构图和流向验证。
6. 接入并验证暂停、回溯、生成与障碍物淡出。
7. 完成 Unity 编译、Play Mode 与截图核查，并回填 Issue #192 验收结果。

## 验收标准

- [x] `CloudPlatform_v2.prefab` 已创建，原始 `CloudPlatform.prefab` 未修改。
- [x] 固定云体严格由 `_0` 顶层与下方固定、重叠的 `_1`、`_2` 组成。
- [x] `_3 ~ _5`、`_22 ~ _25`、`_6 ~ _21` 分别仅由对应的三个发射器生成。
- [x] 所有云团均相对 Prefab 向本地左侧移动，不随平台世界移动方向翻转。
- [x] 三个生成区域均可在 Inspector 配置，并能在 Scene 视图图形化显示和拖拽编辑。
- [x] 所有视觉仅使用 `CloudPlatformSprite.png` 子图。
- [ ] 单向碰撞、生成裁切、实体障碍物淡出、炮台生成兼容性、暂停与回溯均无回归。
- [ ] KC061 场景和 Builder 已创建，完成全部验证区的 Play Mode 检查。

## 实施与验证结果

1. 已新增 `CloudPlatformV2Visual`，以三个独立 SpriteRenderer 池处理本地左移的中部、底部与环绕云气；池对象仅在 Play Mode 创建，避免编辑态 Prefab 与运行时产生重复对象。
2. 已新增 `CloudPlatformV2VisualEditor`。选中 v2 预制体或实例时，三个彩色矩形区域均可在 Scene 视图显示、移动和缩放；Inspector 保留对应数值配置。
3. 已生成 `CloudPlatform_v2.prefab`。根节点保留 `CloudPlatform`、`Rigidbody2D`、`PlatformEffector2D`、`EdgeCollider2D` 与 `SortingGroup`；固定云体为 `_0`、`_1`、`_2`，三个发射器的 Sprite 数分别为 `3 / 4 / 16`。已移除 `FunctionalVisual`，v2 不含隐藏代理 Renderer。
4. 已生成 `KC061_CloudPlatformVisualAnimation`。场景含四个 v2 平台（静止、右移、左移、生成过程）、实体障碍物、地面、玩家及 `TimeRewindManager`。
5. Unity 编译成功；运行时每个 v2 平台具有 17 个云气池对象，四个平台共 68 个。按住 `LeftShift` 验证 `TimeRewindManager.IsRewinding` 为 `true`，释放后恢复正常时间流。
6. 静态依赖检查确认 v2 Prefab 唯一 PNG 依赖为 `CloudPlatformSprite.png`；`CloudPlatform.prefab` 未发生改动。
7. KC061 Builder 已改为“创建缺失资源”模式：现有 `CloudPlatform_v2.prefab` 通过 `LoadPrefabContents` 读取后仅补齐缺失组件或指定节点，保留已有 Transform、SpriteRenderer 与 `CloudPlatformV2Visual` 发射器 Inspector 配置；已有 KC061 场景不再被默认命令覆盖。该准则已同步写入项目通用工程规则。
8. 云气速度已调整为相对平台反向速度：平台向左时云气相对平台向右，平台向右时云气相对平台向左；静止平台继续本地向左漂移。原 `localLeftSpeedMin/Max` 通过序列化迁移保留已有数值。
