# 金色高亮材质 PRD

## 需求名称

可配置金色高亮材质

## 背景

项目需要一种可复用的视觉高亮方式，用于表达对象的选中、可交互、任务目标或特殊状态。

`Assets/Images/Maps/World3/World3MapSprite.png` 中的 `World3MapSprite_60` 可作为首个验证对象。参考图 `Assets/Images/HighlightWooden.png` 展示了期望的金色高亮观感：亮部为明亮金黄，阴影保留深金棕层次，原有纹理与钉子等细节仍可辨识。

参考图仅用于定义视觉方向：其包含场景背景，且不是可直接复用的透明 Sprite 资源。本需求不绑定木板、特定图集、特定尺寸或特定 Sprite 名称。

现有 `SpriteRenderer.color` 是原纹理、顶点色与 2D 光照的逐通道相乘。它可实现简单黄色染色，但不能稳定地将不同原图色相统一转换为明亮的金色，也难以提供可控的泛光。因此需要专用且通用的材质实现。

## 目标

提供一套在 Unity URP 2D 中可复用的金色高亮材质，并满足以下目标：

1. 可应用于任意 `SpriteRenderer`，不依赖某一张纹理、图集或木板资源。
2. 保留原 Sprite 的透明轮廓、纹理细节和明暗结构，同时将主体转换为有层次的金色高亮。
3. 所有高亮相关参数可在 Material Inspector 中调整，并支持运行时对单个对象独立覆盖。
4. 可在不启用 Bloom 的情况下呈现清晰金色效果；启用 URP Bloom 后可呈现可控的柔和泛光。
5. 不修改原始贴图、图集、Sprite 导入设置或默认材质，不影响未使用该材质的对象。

## 用户故事

1. 作为关卡设计者，我希望为任意可交互或目标对象应用统一的金色高亮，而无需为每个对象重绘金色贴图。
2. 作为美术或技术美术，我希望可直接在 Inspector 中调节金色、明暗和泛光强度，以适配不同场景和资源。
3. 作为程序实现者，我希望多个对象可共享同一材质，同时为单个对象设置不同强度，不产生大量运行时材质实例。
4. 作为维护者，我希望该效果不依赖 `World3MapSprite_60`，后续可直接用于其他 Sprite 和图集子图。

## 核心规则

1. 材质必须以原 Sprite 纹理作为输入，不使用硬编码的资源路径、Sprite 名称、纹理尺寸、PPU 或 UV 范围。
2. 透明像素必须保持透明；不得出现方形底色、黑边、白边、脏边或透明区域的发光泄漏。
3. 原始纹理的亮度分布、木纹/纹理和局部细节应继续可辨识；效果不是纯色覆盖。
4. 高亮颜色应以金黄—橙黄色为主，阴影应保留较深的金棕色层次。
5. 材质应继续兼容 `SpriteRenderer` 的 Transform 旋转、缩放、Flip X/Y、Sorting Layer、Order in Layer 和 Sprite Mask。
6. `SpriteRenderer.color` 的顶点色应继续参与最终颜色计算，以兼容现有透明度和颜色控制逻辑。
7. 不应通过全屏后处理实现该功能；效果只影响明确使用该材质的 Sprite。

## 功能说明

### 1. 金色化渲染

材质应将原始颜色转换为金色高亮，而不只是乘以黄色。

建议渲染逻辑如下：

1. 采样 Sprite 主纹理及 Alpha。
2. 依据原始 RGB 计算亮度或灰度值，保留纹理的明暗结构。
3. 使用该亮度在“高亮阴影色”和“高亮主色”之间插值，将原图主要色相重映射为金色系。
4. 根据高亮强度，在原始颜色与金色化结果之间混合。
5. 应用亮度、对比度、饱和度和可选的 Emission 增强。
6. 将 SpriteRenderer 顶点色纳入最终颜色与 Alpha 计算。

具体 Shader 实现方式可为手写 URP Shader 或 Shader Graph；需满足本 PRD 的效果、兼容性和性能要求。

### 2. 材质参数

下列参数必须可在 Material Inspector 中配置：

| 参数 | 说明 |
|---|---|
| Highlight Color | 金色高亮主色，默认应为明亮金黄色。 |
| Shadow Color | 金色化后的阴影色，默认应为深金棕色。 |
| Highlight Strength | 金色重映射强度；`0` 接近原图，`1` 为完整金色化。 |
| Brightness / Exposure | 整体亮度或曝光增强。 |
| Contrast | 明暗对比度。 |
| Shadow Strength | 原始阴影保留或压暗程度。 |
| Saturation | 金色饱和度。 |
| Emission Color | 可选的自发光/泛光颜色。 |
| Emission Strength | 自发光强度；`0` 时不产生额外 Emission。 |
| Alpha Multiplier | 整体透明度控制。 |

以下参数可作为本期可选增强项；若实现，则同样需要可调：

| 参数 | 说明 |
|---|---|
| Pulse Strength | 呼吸高亮的亮度或 Emission 变化幅度。 |
| Pulse Speed | 呼吸高亮的变化速度。 |

参数名称可遵循项目既有 Shader 命名规范，但必须保留上述语义与可调能力。

### 3. 运行时控制

1. 多个对象可共享同一个金色高亮材质资源。
2. 单个对象的 `Highlight Strength`、`Emission Strength`、透明度等运行时差异参数，应优先使用 `MaterialPropertyBlock` 覆盖。
3. 不应在每次高亮切换时创建新的 Material 实例。
4. 调用方应能将对象从默认材质切换为高亮材质，并能恢复原材质。
5. 本期不强制规定高亮状态机或交互系统；材质及其参数控制接口应可被后续系统接入。

### 4. URP、2D Light 与 Bloom

1. 实现必须适用于 Universal Render Pipeline 2D。
2. 需明确采用 Lit 或 Unlit Sprite 路线：
   - 若采用 Lit，应兼容 2D Light，并避免光照使金色效果不可控。
   - 若采用 Unlit，应保证基础金色效果不依赖场景光照。
3. `Emission Strength` 应在未启用 Bloom 时带来可见的亮度增强。
4. 当 URP Bloom 已启用时，Emission 应能产生更明显但可控的柔和泛光。
5. 本需求不要求新增全局后处理配置；Bloom 为场景已有配置时的兼容能力。

### 5. 验证样例

首个验证对象使用：

1. 图集：`Assets/Images/Maps/World3/World3MapSprite.png`
2. 子图：`World3MapSprite_60`

验证样例仅用于检查效果：金色亮部、深金阴影、木纹和两端钉子均需保留可读性。实现不得包含任何仅对该资源生效的特殊分支。

## 成功判定标准

1. 任意透明 Sprite 应用材质后，透明背景和轮廓保持正确，无矩形背景或边缘瑕疵。
2. 不同原始颜色的 Sprite 均可被统一转换为有层次的金色高亮，而非简单叠加黄色。
3. 原 Sprite 的主要纹理细节、亮暗关系和局部结构仍可辨识。
4. 可在 Inspector 中实时调整主色、阴影色、强度、亮度、对比度、饱和度、透明度和 Emission。
5. 同一共享材质可同时服务多个对象，并能通过 `MaterialPropertyBlock` 为对象设置不同强度而不创建额外材质实例。
6. 不启用 Bloom 时可见清晰金色高亮；启用现有 Bloom 后可见受 `Emission Strength` 控制的泛光。
7. `World3MapSprite_60` 验证时应呈现金黄亮部与深金阴影，并保留木纹和钉子细节。
8. 原始图集、源 Sprite、其他默认材质和未使用高亮材质的 Sprite 均不受影响。
9. Sprite 的旋转、缩放、Flip X/Y、排序与 Sprite Mask 行为保持正常。

## 实现范围

本次包含：

1. 一套通用金色高亮 Shader。
2. 对应的可配置 Material 资源。
3. Inspector 可调整的核心视觉参数。
4. 支持 `MaterialPropertyBlock` 的单对象运行时参数覆盖方式。
5. 至少一个 `World3MapSprite_60` 的场景或测试验证样例。
6. 对材质使用方式、参数含义和验证步骤的简要说明。

本次不包含：

1. 为每种 Sprite 生成独立的金色 PNG 资源。
2. 修改或替换原始地图图集。
3. 全局屏幕金色滤镜或全屏后处理。
4. 选中、交互、任务目标等具体玩法状态机。
5. 强制为项目中所有 Sprite 批量接入高亮材质。
6. 新增或强制启用 URP Bloom 配置。
7. 木板专用的 Shader 分支、固定旋转逻辑或固定背景合成。

## 非目标

1. 本需求不要求像素级复刻 `HighlightWooden.png` 的完整画面；该图中的背景不属于材质效果范围。
2. 本需求不要求高亮材质自行旋转、摆放 Sprite 或生成背景；这些仍由 SpriteRenderer、Transform 和场景内容负责。
3. 本需求不要求改变对象的碰撞、交互、时间回溯或排序业务逻辑。
4. 本需求不限制未来制作其他颜色的高亮材质，但本期交付目标为金色高亮。

## 建议验证用例

1. 为 `World3MapSprite_60` 应用材质，分别验证 `Highlight Strength` 为 `0`、中间值和 `1` 时的过渡效果。
2. 调整主色、阴影色、亮度、对比度和饱和度，确认材质参数实时生效且纹理细节仍可见。
3. 将材质应用于至少一种与木板颜色、形状不同的透明 Sprite，确认实现未依赖木板资源。
4. 在两个 SpriteRenderer 上共享同一材质，并通过 `MaterialPropertyBlock` 设置不同的高亮和 Emission 强度，确认两者互不串值。
5. 分别在不启用 Bloom 和启用已有 Bloom 的场景中检查效果。
6. 旋转、缩放并 Flip X/Y 验证对象，确认轮廓、透明度与细节正常。
7. 在 Sprite Mask、不同 Sorting Layer 与不同 Order in Layer 下验证渲染顺序和遮罩行为。

## 目录建议

1. PRD：`Docs/PRD/金色高亮材质-PRD.md`
2. Shader：建议存放于 `Assets/Common/Shaders/Sprites/`
3. 默认 Material：建议存放于与通用渲染材质一致的公共资源目录

## 当前默认假设

1. 项目使用 Universal Render Pipeline 2D。
2. 默认高亮状态由后续调用方负责触发；本需求聚焦通用材质能力和参数控制。
3. `HighlightWooden.png` 仅作视觉参考，不作为运行时素材或实现依赖。
4. 运行时参数覆盖以 `MaterialPropertyBlock` 为优先方案。
