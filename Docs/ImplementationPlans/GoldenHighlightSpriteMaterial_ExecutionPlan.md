# 金色高亮 Sprite 材质执行计划

## 对应需求

- GitHub Issue：[ #167 feat: 可配置金色高亮材质](https://github.com/yaowen2014/BraidReplica/issues/167)
- PRD：`Docs/PRD/金色高亮材质-PRD.md`

## 执行目标

实现一套通用、可配置、可运行时单对象覆盖参数的 URP 2D 金色高亮材质。该材质可用于任意 `SpriteRenderer`，不依赖木板、特定图集或固定纹理；`World3MapSprite_60` 仅作为首个视觉验证样例。

## 实现决策

采用 **URP 2D Lit Sprite Shader** 路线。

理由：

1. 项目中的 World3 环境 Sprite 当前使用 `Universal Render Pipeline/2D/Sprite-Lit-Default`。
2. Lit 路线可继续兼容 2D Light、Sprite Mask、SpriteRenderer 顶点色、渲染排序和透明混合。
3. 项目已有 `Assets/Common/Shaders/Sprites/IgnoreTimeRewindGlowSpriteLit.shader`，可作为 URP 2D 多 Pass 结构参考。
4. `Assets/DefaultVolumeProfile.asset` 已启用 Bloom；新材质只需输出正确的 HDR Emission，无需新增全局后处理配置。

不复用 `IgnoreTimeRewindGlowSpriteLit.shader` 本身，以避免“时间回溯”专用名称、参数和行为进入通用金色高亮功能。

## 计划步骤

### 1. 定义材质属性与运行时属性 ID

在开始实现前确定以下统一属性，并为运行时访问建立稳定的 Shader Property ID：

| 属性语义 | 建议属性名 | 用途 |
|---|---|---|
| 高亮主色 | `_HighlightColor` | 明亮金黄色亮部。 |
| 阴影色 | `_ShadowColor` | 深金棕色阴影。 |
| 金色化强度 | `_HighlightStrength` | 原图与金色化结果的混合强度。 |
| 亮度 | `_Brightness` | 整体亮度/曝光增强。 |
| 对比度 | `_Contrast` | 明暗层次控制。 |
| 阴影强度 | `_ShadowStrength` | 阴影保留或压暗程度。 |
| 饱和度 | `_Saturation` | 金色饱和度。 |
| Emission 色 | `_EmissionColor` | HDR 自发光颜色。 |
| Emission 强度 | `_EmissionStrength` | 泛光与额外亮度强度。 |
| Alpha 系数 | `_AlphaMultiplier` | 整体透明度控制。 |

要求：

1. 材质参数必须能在 Material Inspector 中编辑。
2. 可按单个 SpriteRenderer 覆盖的参数使用 `[PerRendererData]`。
3. Renderer 覆盖逻辑不得依赖资源路径、Sprite 名称或纹理尺寸。

### 2. 实现通用 URP 2D Lit Shader

新增：

`Assets/Common/Shaders/Sprites/GoldenHighlightSpriteLit.shader`

实现内容：

1. 以现有 URP 2D Lit Sprite Shader 的 Pass 结构为基础，提供：
   - `Universal2D` Pass；
   - `NormalsRendering` Pass；
   - `UniversalForward` Pass。
2. 保留 `_MainTex`、外部 Alpha、SpriteRenderer 顶点色、`unity_SpriteColor`、Flip X/Y、实例化与透明混合支持。
3. 在主纹理采样后，以原 RGB 的亮度作为层次依据：
   - 根据亮度在 `_ShadowColor` 与 `_HighlightColor` 之间插值；
   - 通过 `_ShadowStrength` 调整阴影保留程度；
   - 通过 `_Brightness`、`_Contrast`、`_Saturation` 调整最终金色结果；
   - 通过 `_HighlightStrength` 在原始颜色与金色化结果之间混合。
4. 仅将颜色处理和 Emission 应用于有效 Alpha 像素；最终 Alpha 保持由原纹理和 SpriteRenderer Alpha 控制。
5. 在 Shape Light 合成后添加 HDR Emission，确保：
   - 未启用 Bloom 时仍有可见亮度增强；
   - 启用既有 Bloom 时出现可调且柔和的泛光。
6. 保持 Sprite Mask、Sorting Layer、Order in Layer 与透明边缘行为正常。

### 3. 创建默认共享材质

新增：

`Assets/Common/Materials/Sprites/GoldenHighlightSpriteLit.mat`

配置要求：

1. 使用 `GoldenHighlightSpriteLit` Shader。
2. 配置一组视觉上接近参考方向的默认参数：明亮金黄亮部、深金棕阴影、中高金色化强度，以及默认关闭或较低的 Emission。
3. 不绑定木板纹理、`World3MapSprite_60` 或任何特定 Sprite。
4. 该材质应作为多个对象可共享的默认资源，而非每个对象创建一份材质。

### 4. 提供最小化运行时控制组件

新增：

`Assets/Common/Scripts/Rendering/GoldenHighlightSpriteRenderer.cs`

组件职责：

1. 持有目标 `SpriteRenderer` 和共享金色高亮材质引用。
2. 缓存目标 Renderer 的原始材质，并在高亮关闭时恢复。
3. 提供启用/关闭高亮的公共接口。
4. 通过 `MaterialPropertyBlock` 写入单对象的高亮强度、Emission 强度、Alpha 等可覆写参数。
5. 在关闭、禁用或销毁时清理 Property Block，并避免污染其他 Renderer。
6. 不实现选中、交互、任务目标或其他业务状态机；调用方决定何时切换高亮。

性能要求：

1. 多个对象共享 `GoldenHighlightSpriteLit.mat`。
2. 运行时切换和参数变化不创建新的 Material 实例。
3. 参数覆盖不会串到同材质的其他 SpriteRenderer。

### 5. 建立验证样例

新增一个独立验证场景或等价的专用验证对象，内容包括：

1. `World3MapSprite_60` 的原始、弱高亮和完整高亮三组对比。
2. 至少一个不同颜色或形状的透明 Sprite，用于验证实现没有依赖木板资源。
3. 两个共用同一金色材质、但通过 `MaterialPropertyBlock` 设置不同高亮与 Emission 强度的 SpriteRenderer。
4. 可检查旋转、缩放、Flip X/Y、Sorting Layer、Order in Layer 以及 Sprite Mask 的对象组合。
5. 可分别检查无 Bloom 与现有 Bloom 生效时的视觉结果。

验证样例不应修改 `World3MapSprite.png`、原始 Sprite 或默认关卡材质。

### 6. 编写使用说明

新增：

`Docs/Knowledge/GoldenHighlightSpriteMaterialGuide.md`

说明内容：

1. 默认共享材质与运行时控制组件的路径。
2. 各材质参数的含义、有效范围与视觉影响。
3. 使用组件启用/关闭高亮及覆盖参数的方式。
4. 使用 `MaterialPropertyBlock` 的原则：共享材质、单对象覆盖、关闭后清理。
5. Bloom 与 Emission 的关系，以及未启用 Bloom 时的预期表现。
6. 不应使用该材质处理的场景：全屏效果、固定背景合成、需要独立美术贴图的对象等。

### 7. Unity 编译、视觉与回归验证

完成实现后执行：

1. 等待 Unity 导入 Shader 和 Material，检查 Console 中是否存在编译错误或警告。
2. 在验证样例中检查各参数是否可在 Inspector 中实时调整。
3. 分别检查 `Highlight Strength` 为 `0`、中间值与 `1` 时的结果。
4. 检查透明边缘：无矩形底色、黑边、白边、脏边或透明区域光晕泄漏。
5. 检查原始纹理的纹理细节、亮暗关系和局部结构是否保留。
6. 检查 2D Light、Sprite Mask、旋转、缩放、Flip、排序与原材质恢复行为。
7. 检查两个共享材质对象的参数不会互相影响，也不会产生运行时材质实例。
8. 分别在 Bloom 关闭和开启时验证 Emission 表现。
9. 对 `World3MapSprite_60` 确认金黄亮部、深金阴影、木纹及两端钉子仍可辨识。

## 预期文件清单

| 路径 | 类型 | 说明 |
|---|---|---|
| `Assets/Common/Shaders/Sprites/GoldenHighlightSpriteLit.shader` | Shader | 通用 URP 2D Lit 金色高亮渲染。 |
| `Assets/Common/Materials/Sprites/GoldenHighlightSpriteLit.mat` | Material | 可共享的默认金色高亮材质。 |
| `Assets/Common/Scripts/Rendering/GoldenHighlightSpriteRenderer.cs` | C# 组件 | 原材质切换、恢复及 MaterialPropertyBlock 参数覆盖。 |
| 验证场景或验证对象资源 | Unity 资源 | 木板与非木板 Sprite 的视觉和运行时验证。 |
| `Docs/Knowledge/GoldenHighlightSpriteMaterialGuide.md` | 文档 | 参数与运行时使用说明。 |

## 验收清单

1. 任意透明 Sprite 可被金色化，且透明背景和轮廓正确。
2. 效果是基于亮度保留细节的金色重映射，不是简单黄色乘色。
3. Inspector 可调整主色、阴影色、强度、亮度、对比度、阴影、饱和度、透明度和 Emission。
4. 同一个共享材质可用于多个对象，单对象参数通过 `MaterialPropertyBlock` 独立覆盖。
5. 不会因参数变化创建新的 Material 实例。
6. 不启用 Bloom 时存在清晰金色高亮；启用既有 Bloom 后存在可控泛光。
7. `World3MapSprite_60` 与至少一种非木板 Sprite 均通过验证。
8. 原图集、原始 Sprite、默认材质及未使用高亮材质的对象不受影响。
9. 不实现 PRD 明确排除的全屏后处理、业务状态机、固定背景合成或资源批量替换。

## 风险与处理策略

| 风险 | 处理策略 |
|---|---|
| 2D 光照压暗金色效果 | 在 Shape Light 合成前完成金色化，合成后叠加可控 Emission；在有/无 2D Light 场景均验证。 |
| HDR Emission 造成 Bloom 过曝 | 以较低默认值交付，并将 Emission 强度暴露为可调参数。 |
| 透明边缘出现杂边或泛光泄漏 | 颜色和 Emission 使用主纹理 Alpha 遮罩，最终 Alpha 直接继承 Sprite Alpha。 |
| 多对象参数相互污染 | 共享材质仅存默认值，所有对象差异通过 MaterialPropertyBlock 写入。 |
| Shader 破坏 Sprite 兼容性 | 继承 URP 2D Lit 所需 Pass 与实例化、Flip、Mask、顶点色处理，并在验证场景逐项检查。 |

## 不在本计划内

1. 将金色高亮批量接入所有现有关卡对象。
2. 增加全局 Bloom 或变更全局 Volume 配置。
3. 制作木板专用纹理、背景合成图或像素级复刻参考图。
4. 实现对象选择、任务追踪、交互提示等触发高亮的业务逻辑。
