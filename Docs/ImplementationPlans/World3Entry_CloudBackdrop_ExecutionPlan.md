# World3 Entry 云层选关背景执行计划

## 目标

使用 `Assets/Images/Maps/LevelEntry/LevelEntrySprite.png` 的 Line 1–9 子图，为 `Assets/Scenes/Main/World3/World3-Entry.unity` 复现 `关卡选择.mp4` 中的选关背景：固定镜头下的绘制天空、左右云墙和底部云海，以及持续涌现、扩张、轻微扰动并淡出的成片云团。

本方案只处理背景视觉。录屏中的 Bandicam 水印和系统通知不属于游戏内容；门、玩家、标题和关卡交互沿用场景现有实现。

## 结论与设计取舍

录屏中的动态不来自相机移动，因此不接入 `ParallaxBackgroundSystem`。镜头下的静态构图应保持不动；真正需要动画的是覆盖大面积区域、按不同节奏显隐的云团。

首版使用三个原生 `Particle System` 的方案不满足该目标：其总上限为 48，单个云块独立随机生成，寿命、位移、尺寸变化和透明度都偏弱。它会形成稀疏散点，无法组织成录屏中的一整片云团。修复后改用“云团事件池”：每个事件由多个 `SpriteRenderer` 云块组成，同步完成淡入、扩张、轻微扰动和淡出。

该方案仍是粒子化的环境效果，但由项目脚本确定性地调度“云团事件”，而非让 Shuriken 随机发射单个 Sprite；这样可稳定控制构图、密度和节奏。

## 资源与命名

图集路径：`Assets/Images/Maps/LevelEntry/LevelEntrySprite.png`

云块 Sprite：

1. `Cloud_Row02_01` 至 `Cloud_Row02_11`
2. `Cloud_Row03_01` 至 `Cloud_Row03_08`
3. `Cloud_Row04_01` 至 `Cloud_Row04_04`
4. `Cloud_Row05_01` 至 `Cloud_Row05_09`
5. `Cloud_Row06_01` 至 `Cloud_Row06_12`
6. `Cloud_Row07_01` 至 `Cloud_Row07_12`
7. `Cloud_Row08_01` 至 `Cloud_Row08_11`
8. `Cloud_Row09_01` 至 `Cloud_Row09_13`

Line 1 用于天空底图。所有云块共享同一张图集，SpriteRenderer 可使用 Unity 默认 Sprite 材质，无需单独粒子材质。

## 场景层级

```text
BackgroundRoot                         # Main Camera 的子物体，固定镜头空间
├── StaticBackground                   # Line 1 天空底图
├── CloudSideDecorations               # 静态左右云墙
└── CloudBottomDecorations             # 静态底部云海

CloudAmbientRoot
└── CloudBackdropAnimator              # 云团事件池，仅在 Awake 创建一次渲染对象
    ├── CenterMist_Event_XX
    │   └── Piece_XX                   # 3–6 个 SpriteRenderer
    ├── EdgeBank_Event_XX
    └── BottomBank_Event_XX
```

静态节点内部只放预先摆好的 SpriteRenderer。动态对象仅在 `Awake` 预分配；之后只修改 Transform、SpriteRenderer 的颜色与启用状态，不在 Update 中 `Instantiate`、`Destroy` 或分配集合。

## 云团事件设计

每个事件是一组彼此错位的云块。事件整体经历：

`淡入（0.6–1.0 秒） → 保持并缓慢扩张（2–4 秒） → 淡出（0.8–1.2 秒）`

同时对父节点与子块施加低幅 Perlin 扰动，表现云层笔触的呼吸感，而不是可察觉的平移。随机种子固定，事件启动年龄错开，首屏立即存在动态层且不会出现全体同步。

| 云团带 | 事件数 / 每事件云块 | 初始区域 | 初始时长 | 表现 |
| --- | --- | --- | --- | --- |
| `CenterMist` | 4 / 5 | 中央与上半画面 | 4.5–6.5 秒 | 最大面积、低至中透明度的云雾涌现。任意时刻保持 2–3 组可见变化。 |
| `EdgeBank` | 3 / 4 | 左右内侧云墙 | 3.5–5.0 秒 | 加强云墙明暗和体积变化，不侵入标题区域。 |
| `BottomBank` | 3 / 3 | 底部云海上方 | 4.0–5.5 秒 | 宽扁云团的轻微横向涌动，始终在门与玩家后方。 |

初始总数为 41 个 SpriteRenderer；它们共享图集和材质，可批处理，成本不高于原来的静态云块加粒子配置。

## 动画参数

1. 透明度包络：`0 → 峰值 → 0`；中心峰值约 `0.35–0.58`，边缘和底部约 `0.28–0.52`。每个子块有小幅透明度差。
2. 尺寸包络：事件整体从 `0.65–0.82` 放大至 `1.08–1.28`，不在淡出期缩小，以保持“云团消散”而非“缩回”的观感。
3. 运动：事件总位移不超过约 `0.35` 世界单位；子块 Perlin 扰动约 `0.03–0.10` 世界单位。
4. 选图：中心优先 Line 2、6、8；边缘优先 Line 3、4、5、7、9；底部优先 Line 6、8、9。每次事件重置时重新选择并布局子块。
5. 排序：天空底图 `-100`；动态中心/边缘在静态背景前方并在门、玩家、标题和 UI 后方；底部动态在地面视觉前、玩家（Order `2`）后。

## 实施步骤

1. 保留 `StaticBackground`、`CloudSideDecorations` 和 `CloudBottomDecorations` 的固定镜头构图。
2. 新增 `CloudBackdropAnimator` 组件，定义三类可配置云团带，并在 Awake 预分配事件根节点与所有子块 SpriteRenderer。
3. 在事件重置时以固定随机种子选择 Sprite、相对布局、位置、目标透明度、周期、缩放和微扰相位；在 Update 仅更新现有对象状态。
4. 在 `World3-Entry` 的 `CloudAmbientRoot` 上配置中心、边缘与底部三类事件带，填入对应的云块 Sprite 列表、活动范围、排序和参数。
5. 移除现有三个 Shuriken 粒子系统，并删除不再使用的 `LevelEntryCloudParticles.mat`，避免两套动态层叠加或保留无用资源。
6. 在固定镜头、玩家静止的运行态连续观察 10 秒；按 0、2、4、6、8 秒帧确认画面中持续出现大面积云团变化。
7. 确认不遮挡标题、门、玩家、关卡图标和 UI，不出现粉色材质、黑边、全体同步或逐帧 GC 后保存场景。

## 验收标准

1. 相机和玩家不移动时，画面每 1–2 秒仍可明确看到至少一处大面积云团的显现、扩张、轻微扰动或淡出。
2. 中央、边缘和底部不会同时进入静止期；云团以错峰节奏循环。
3. 动态层读作连续云雾，而不是零散 Sprite 粒子或明显平移。
4. 首屏构图完整：中央天空、左右云墙、底部云海无黑白露底和明显拼接缝。
5. 标题、门、玩家、关卡图标、UI 和既有交互保持正常；不新增碰撞体或回溯状态副作用。
6. 运行期无 Update 分配、无重复创建/销毁对象，且使用同一图集与材质。

## 交付物

1. 更新后的 `Assets/Scenes/Main/World3/World3-Entry.unity`。
2. `Assets/Common/Scripts/Background/CloudBackdropAnimator.cs` 及其 `.meta`。
3. 更新后的本执行计划；其中记录三类云团事件的数量、时长、排序和验收方式。
