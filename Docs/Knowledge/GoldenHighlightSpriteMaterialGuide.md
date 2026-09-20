# 金色高亮 Sprite 材质使用指南

## 资源位置

| 资源 | 路径 | 用途 |
|---|---|---|
| Shader | `Assets/Common/Shaders/Sprites/GoldenHighlightSpriteLit.shader` | 通用 URP 2D Lit 金色高亮渲染。 |
| 默认材质 | `Assets/Common/Materials/Sprites/GoldenHighlightSpriteLit.mat` | 多个对象共享的默认金色高亮材质。 |
| 控制组件 | `Assets/Common/Scripts/Rendering/GoldenHighlightSpriteRenderer.cs` | 原材质切换、恢复和单对象参数覆盖。 |
| 验证与教学场景 | `Assets/KnowledgeChecks/Checks/KC053_GoldenHighlightMaterialLab/Scenes/KC053_GoldenHighlightMaterialLab.unity` | 运行时逐项调参、小练习，以及固定预设与 Sprite Mask 回归样例。 |

原先的 `Assets/Scenes/Validation/GoldenHighlightMaterialValidation.unity` 已于 2026-09-21 退役：它没有 builder、只能手改，和 KC053 的实验场景反复漂移。它独有的两个用例（生产组件 `GoldenHighlightSpriteRenderer` 的固定预设对照、`SpriteMask` + `VisibleInsideMask` 的裁剪用例）已经并入 KC053 场景，由 `Tools > KC053 > Build Or Rebuild Golden Highlight Material Lab` 一并重建。

## 适用对象

材质用于任意 `SpriteRenderer`，包括单图 Sprite 和图集子图。它不依赖资源路径、Sprite 名称、纹理尺寸或 PPU。

它适合表达选中、可交互、任务目标等局部视觉状态；不应用于全屏滤镜、固定背景合成或需要重绘独立美术资源的场景。

## 参数原理

该 Shader 并不是给 Sprite 直接叠一层纯金色。它先读取原图的亮度，再将亮度映射到 `Shadow Color` 与 `Highlight Color` 之间，因此原图的木纹、钉子、边缘和阴影可以继续作为金色效果的细节来源。

流程可以概括为：

```text
原图亮度
  → Contrast 调整亮暗差异
  → Shadow Strength 决定保留多少原图暗部
  → Shadow Color / Highlight Color 形成金色层次
  → Saturation 与 Brightness 调整结果
  → Highlight Strength 与原图混合
  → 可选 Emission 额外加光
```

`Highlight Strength = 0` 时会显示原图，同时 Emission 也会归零；`Highlight Strength = 1` 时显示完整的金色化结果。

## 材质参数与调参建议

| Inspector 参数 | 实际作用 | 调整建议 |
|---|---|---|
| Highlight Color | 金色的亮部颜色。原图中较亮的区域会更接近此颜色。 | 暖金可从 `(1, 0.67, 0.08)` 开始；偏白可得到白金质感。支持 HDR。 |
| Shadow Color | 金色的暗部颜色。原图中的缝隙和阴影会更接近此颜色。 | 选择深金棕，不建议直接使用纯黑。 |
| Highlight Strength | 原图与完整金色化结果的混合比例。 | `0` 为原图，`1` 为完整金色化；是选中渐显、渐隐最常用的参数。 |
| Brightness | 金色化结果的整体亮度倍率。 | `1` 为基准；过高会压缩纹理可读性。 |
| Contrast | 围绕中灰值拉开或压缩原图亮暗差异。 | 提高后木纹、钉子和边缘的层次更明显；降低后金色更均匀。 |
| Shadow Strength | 原图亮度参与暗部映射的程度。 | `0` 时几乎趋向亮金；`1` 时完整保留原图亮暗结构。 |
| Saturation | 金色结果的饱和度。 | `0` 接近灰阶金属；`1` 为正常；大于 `1` 更鲜艳、更偏橙黄。 |
| Emission Color | 后续额外叠加的自发光颜色。 | 常用更亮的黄白或橙黄；支持 HDR。 |
| Emission Strength | 自发光强度。它在 2D 灯光计算之后叠加。 | 关闭 Bloom 也会增亮本体；开启 Bloom 后会形成外扩光晕。 |
| Alpha Multiplier | 最终 Alpha 的整体倍率。 | `0` 完全透明，`1` 保持原图 Alpha；降低它也会削弱 Emission。 |

### 容易混淆的关系

- `Brightness`：提亮金色化后的 Sprite 本体。
- `Emission Strength`：在本体颜色之外再加一层光，不依赖 Bloom 才可见。
- `Bloom`：相机后处理；它让高 Emission 的区域向外产生柔和光晕，并不负责金色化。
- `Contrast`：决定亮暗分布差异；`Shadow Strength`：决定是否让这种差异保留到暗金区域。

推荐先从以下基准值开始，再逐步调整：

```text
Highlight Strength = 1.00
Brightness         = 1.25
Contrast           = 1.20
Shadow Strength    = 0.75
Saturation         = 1.15
Emission Strength  = 0.00 ~ 0.50
Alpha Multiplier   = 1.00
```

默认材质适合作为通用起点。若某一类资源需要长期固定的视觉风格，应复制默认材质后单独调参，而不是改动共享默认材质。

## 运行时接入

将 `GoldenHighlightSpriteRenderer` 添加到目标 `SpriteRenderer` 所在对象，并在 Inspector 指定共享的 `GoldenHighlightSpriteLit.mat`。

组件会：

1. 在首次启用时记录对象原来的共享材质。
2. 启用高亮时应用指定的共享金色材质。
3. 关闭高亮时恢复记录的原材质。
4. 在对象级别使用 `MaterialPropertyBlock` 覆盖强度、Emission 与透明度，不创建新的 Material 实例。
5. 在编辑模式下也会响应 Inspector 的材质和参数变更，立即在 Scene View 预览效果；不需要进入 Play Mode。

可由业务代码调用：

```csharp
highlight.SetHighlighted(true);
highlight.SetHighlightStrength(0.75f);
highlight.SetEmissionStrength(1.2f);

// 不再需要高亮时恢复原材质。
highlight.SetHighlighted(false);
```

## 使用原则

1. 多个对象应共享 `GoldenHighlightSpriteLit.mat`。
2. 单对象的高亮强度、Emission 和透明度通过组件公开方法设置，不要在运行时访问 `renderer.material`。
3. 需要更改主色、阴影色、对比度或饱和度时，优先创建新的共享材质变体；这些是材质级视觉风格，不是单对象动画参数。
4. `SpriteRenderer.color` 仍会参与渲染，可继续用于对象既有的透明度或顶点色控制。
5. 材质仅处理 Sprite 自身；旋转、缩放、翻转、排序和 Sprite Mask 仍由 SpriteRenderer 与 Transform 控制。

## Bloom 说明

材质不要求 Bloom 才能显示金色效果。`Emission Strength` 在 Bloom 关闭时仍会提高亮度；当场景已有 URP Bloom 时，HDR Emission 会产生额外的柔和泛光。

不需要为了使用本材质修改全局 Volume 配置。若某场景未启用 Bloom，高亮仍应以可读的金色形式显示，只是不具备明显外扩光晕。

## 验证

打开 `Assets/KnowledgeChecks/Checks/KC053_GoldenHighlightMaterialLab/Scenes/KC053_GoldenHighlightMaterialLab.unity`，可检查：

1. 上方三列：原始木板、运行时高亮的木板、共享材质的对照木板。
2. 下方 `55%` 与 `100% + Emission`：生产组件 `GoldenHighlightSpriteRenderer` 的固定预设，与运行时面板调出的效果应一致。
3. `Non-wood transparent Sprite`：非木质 Sprite 的通用性。
4. 多个对象共享材质，但每个对象通过 `MaterialPropertyBlock` 使用不同高亮强度与 Emission。
5. 下方 `Mask Clipping`：`SpriteMask` + `VisibleInsideMask` 时高亮材质按遮罩轮廓裁剪；把 `maskInteraction` 改回 `None` 应恢复完整显示。
6. Bloom 有无时的 Emission 表现。
