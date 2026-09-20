# 自动裁切图片 Prefab（单边裁切与羽化边缘）执行计划

## 对应需求

- GitHub Issue：[ #168 自动裁切图片 Prefab（支持单边裁切与羽化边缘）](https://github.com/yaowen2014/BraidReplica/issues/168)
- 状态：已实施（2026-08-24）。

## 执行目标

提供一套可复用的、面向 `SpriteRenderer` 的自动裁切图片 Prefab。使用者为 Prefab 指定任意 Sprite 后，可按像素配置一个方向的完全裁切范围和羽化范围；羽化区应从裁切边缘向保留区域，将透明度从 0 平滑过渡至 100。

该方案不得修改源 Sprite 或源 Texture，不得在运行时生成裁切后的 Texture，且不同实例的参数不能互相污染。

## 实现决策

采用 **`SpriteRenderer + URP 2D Unlit Shader + MonoBehaviour + MaterialPropertyBlock`** 的方案。

选择理由：

1. Shader 可以在每个像素计算 Alpha，能够同时满足硬裁切和柔滑羽化。
2. `MaterialPropertyBlock` 允许所有实例共享同一材质，同时分别拥有不同的裁切参数，不会为每个实例创建材质副本。
3. 组件只负责将像素值换算为 Sprite 的局部坐标并下发参数，不会读写或复制源图。
4. 基于 Sprite 的局部显示坐标而不是整张纹理 UV 范围计算裁切，因此图集中的 Sprite 也能保持正确的裁切比例和羽化长度。
5. 需求不涉及光照表现，首版采用 Unlit Shader 可以减小 Shader 复杂度，并保证样例中羽化效果易于观察。

## 行为定义

### 裁切参数

| Inspector 字段 | 类型 | 默认值 | 说明 |
|---|---|---:|---|
| `Sprite Renderer` | `SpriteRenderer` | 当前对象上的组件 | 裁切目标。默认自动获取。 |
| `Crop Side` | 枚举 | `Top` | `Top`、`Bottom`、`Left`、`Right` 四选一。 |
| `Crop Pixels` | `float` | `0` | 从选中边缘开始、完全透明的长度。 |
| `Feather Pixels` | `float` | `0` | 紧接完全裁切区、向保留区域延伸的淡入长度。 |
| `Feather Mode` | 枚举 | `SmoothStep` | `Linear` 或 `SmoothStep`。 |

### 计算语义

以高度为 512px 的 Sprite 为例：`Crop Side = Top`、`Crop Pixels = 80`、`Feather Pixels = 32` 时：

1. 顶部 80px 的最终 Alpha 为 0。
2. 接下来的 32px 中，最终 Alpha 由 0 平滑变化至 1。
3. 剩余区域保留 Sprite 原始 Alpha。
4. `Feather Pixels = 0` 时，裁切边缘为硬边。

`Crop Pixels` 与 `Feather Pixels` 将被限制到目标 Sprite 在对应方向上的像素长度内，避免负区间、NaN 或无意义的计算。若二者之和大于边长，组件会压缩有效范围，使 Alpha 计算始终稳定。

### 朝向约定

裁切方向按画面中的可见方向解释：即便目标 `SpriteRenderer` 使用 `flipX` 或 `flipY`，用户选择“上”仍应裁掉画面上方。该规则将通过组件下发的方向参数和验证场景中的翻转样例确认。

## 计划步骤

### 1. 新增通用渲染资源

新增以下资源：

| 路径 | 类型 | 职责 |
|---|---|---|
| `Assets/Common/Shaders/Sprites/SpriteCropFeatherSpriteUnlit.shader` | Shader | 按 Sprite 局部坐标计算裁切 Alpha 与羽化曲线。 |
| `Assets/Common/Materials/Sprites/SpriteCropFeatherSpriteUnlit.mat` | Material | 所有裁切实例共享的默认材质。 |
| `Assets/Common/Scripts/Rendering/SpriteCropFeather.cs` | C# 组件 | Inspector 参数、像素换算、参数限制、Property Block 更新。 |
| `Assets/Common/Prefabs/Rendering/SpriteCropFeather.prefab` | Prefab | 可直接复用的带 `SpriteRenderer` 容器。 |

Prefab 中不绑定业务 Sprite；使用者在 Inspector 中指定 Sprite，或在运行时设置目标 `SpriteRenderer.sprite`。

### 2. 实现 `SpriteCropFeather` 组件

组件实现要求：

1. 标注 `[ExecuteAlways]`，并在 `Awake`、`OnEnable`、`OnValidate`、Sprite 改变后更新渲染参数。
2. 在未显式指定目标时自动取得同一对象上的 `SpriteRenderer`。
3. 从 `sprite.rect` 读取宽高，以对应方向的实际像素边长换算 `Crop Pixels` 与 `Feather Pixels`。
4. 缓存 `MaterialPropertyBlock`，每次更新前清空后重写本组件拥有的属性。
5. 使用稳定的 `Shader.PropertyToID`，不使用 `renderer.material`，以避免生成实例材质。
6. Sprite、裁切方向、像素参数、羽化曲线和 `flipX/flipY` 变化时均能刷新。
7. 组件禁用或销毁时清理自身设置的 Property Block，且不更改 SpriteRenderer 的 Sprite、排序层、颜色或原始资源。

### 3. 实现 URP 2D Unlit Shader

Shader 实现要求：

1. 保留 SpriteRenderer 所需的主纹理采样、顶点色、`unity_SpriteColor`、Flip、透明混合与实例化支持。
2. 在顶点阶段插值 Sprite 局部坐标；片元阶段以局部坐标计算当前像素距目标边缘的距离。
3. 先计算裁切/羽化 Alpha，再与原始贴图 Alpha、SpriteRenderer 颜色 Alpha 相乘。
4. `Linear` 使用线性插值；`SmoothStep` 使用平滑 S 曲线，默认效果应无明显阶梯或硬线。
5. 透明区不得输出可见 RGB 残留，避免黑边、白边或带颜色的透明边缘。
6. 坐标计算不得假定 Sprite 占满整张纹理，必须兼容 Sprite Atlas。

首版支持普通 `SpriteRenderer` 的 `Simple` 绘制模式；`Sliced`、`Tiled`、UI `Image` 不在本次范围内。

### 4. 创建默认材质与 Prefab

1. 创建共享材质，使用新增的 Unlit Shader，并设置透明渲染所需默认参数。
2. 创建 `SpriteCropFeather.prefab`，根对象包含 `SpriteRenderer` 与 `SpriteCropFeather`。
3. Prefab 采用默认无 Sprite 状态，避免把验证资源或项目业务资源硬编码为通用组件依赖。
4. 在组件 Inspector 中显示明确的字段名、像素单位说明与参数约束提示。

### 5. 新建 KnowledgeChecks：`KC054_SpriteCropFeatherLab`

新增验证目录：

```text
Assets/KnowledgeChecks/Checks/KC054_SpriteCropFeatherLab/
  Editor/KC054SpriteCropFeatherLabBuilder.cs
  Scenes/KC054_SpriteCropFeatherLab.unity
  Scripts/KC054SpriteCropFeatherLabController.cs
  TestAssets/
```

验证场景采用项目既有的“Editor Builder 可重复构建场景”模式。Builder 提供菜单项 `Tools/KC054/Build Or Rebuild Sprite Crop Feather Lab`，创建场景并将其加入 Build Settings。

场景必须包含下列验证区域：

1. **原图对照区**：未裁切 Sprite，用于与所有结果比较。
2. **四方向区**：上、下、左、右各一个实例，使用相同的裁切量和羽化量，并以文字标注配置值。
3. **羽化曲线对比区**：硬裁切（0 羽化）、线性羽化和 SmoothStep 羽化并排展示。
4. **拼接区**：两张有羽化的 Sprite 以可控重叠宽度衔接，用于观察边缘自然度及重叠区域亮度变化。
5. **翻转区**：使用 `flipX`、`flipY` 的 Sprite，验证裁切方向遵循画面可见方向。
6. **图集区**：测试 Sprite 被加入专用 `SpriteAtlas` 后的四方向裁切与羽化结果；测试图集可放置在 `TestAssets`，不影响业务资源配置。
7. **运行时调参面板**：可选择演示实例，并实时修改方向、裁切像素、羽化像素和羽化曲线，以便手工验证更新的即时性。

测试图案应具有明显的四边标识与像素网格，方便目测确认裁切位置与羽化宽度；此图仅用于 KnowledgeChecks，不参与运行时裁切逻辑。

### 6. 编写使用说明

新增：

`Docs/Knowledge/SpriteCropFeatherGuide.md`

说明内容：

1. Prefab、组件、材质和 Shader 的路径。
2. 裁切范围与羽化范围的精确定义及示例。
3. 在编辑器、Prefab Variant 和运行时代码中设置参数的方式。
4. 共享材质与 `MaterialPropertyBlock` 的使用约束。
5. 支持范围：`SpriteRenderer`、Simple 模式、Sprite Atlas、Flip。
6. 当前不支持范围：UI、Sliced/Tiled、四边同时裁切、噪声边缘与特殊叠加混合。

### 7. Unity 验证与回归检查

实施完成后执行：

1. 等待 Unity 导入 Shader 与脚本，确认 Console 没有编译错误或新增警告。
2. 运行 KC054，验证上、下、左、右四个方向的裁切位置。
3. 验证 `Crop Pixels = 0`、`Feather Pixels = 0`、中等值、边长附近值及超过边长时的安全行为。
4. 验证线性与 SmoothStep 的透明度过渡符合预期，且边缘没有杂色、黑边、白边或硬跳变。
5. 验证编辑器 Inspector 改参、运行时调参面板和替换 Sprite 后均立即刷新。
6. 验证多个实例使用不同参数时相互独立，并检查 Renderer 没有产生不必要的材质实例。
7. 验证 `flipX`、`flipY` 与图集中的 Sprite 均保持正确方向和羽化宽度。
8. 检查原始 Sprite/Texture 没有被修改，且普通 SpriteRenderer 的渲染不受影响。

## 验收清单

1. 可为任意 Simple `SpriteRenderer` 指定上、下、左或右其中一个裁切方向。
2. 裁切量与羽化量均以 Sprite 像素为单位配置。
3. 完全裁切区域透明；羽化区域从 0 平滑过渡至 100% Alpha；未涉及区域保留原始 Alpha。
4. 支持 `Linear` 和 `SmoothStep` 羽化，默认 `SmoothStep`。
5. 参数在 Inspector 中改动后可即时预览，运行时也可生效。
6. 多实例共享一个材质且参数互不串扰，不产生每实例材质。
7. Sprite Atlas、`flipX` 与 `flipY` 条件下效果正确。
8. `KC054_SpriteCropFeatherLab` 可通过 Builder 可重复生成，覆盖全部关键视觉验证项。
9. 源图、原始 Sprite 资源与其他现有 Prefab 均不被修改。

## 风险与处理策略

| 风险 | 处理策略 |
|---|---|
| 直接使用 Texture UV 导致图集 Sprite 裁切比例错误 | 基于 Sprite 的局部显示坐标计算裁切，不将 Atlas 整图作为裁切坐标范围。 |
| 每个实例创建材质导致内存和批处理问题 | 固定使用共享材质，所有差异参数通过 `MaterialPropertyBlock` 写入。 |
| 羽化边缘出现颜色杂边 | Alpha 与原始 Sprite Alpha 相乘，并在透明区验证预乘/非预乘混合下的边缘表现。 |
| 大于边长的参数导致过渡数学异常 | 在组件中统一钳制有效参数，保证归一化分母始终大于零。 |
| 翻转 Sprite 后用户感知的方向与源坐标相反 | 将裁切方向定义为可见画面方向，并在 KC054 中以翻转样例验收。 |
| 两张带羽化图片重叠后亮度变化 | 在拼接区展示该现象；首版提供可预测的标准 Alpha 混合，不将专用混合策略纳入范围。 |

## 不在本计划内

1. 同一实例四边同时裁切或四角组合羽化。
2. 边缘噪声、破碎边缘、溶解效果等艺术化裁切。
3. UI `Image`、`RawImage`、`SpriteShape`、`Tilemap` 或 `SpriteRenderer` 的 Sliced/Tiled 模式支持。
4. 自动为所有现有关卡 Sprite 替换材质或批量接入该 Prefab。
5. 为两张重叠图自动选择亮度补偿或特殊混合模式。
