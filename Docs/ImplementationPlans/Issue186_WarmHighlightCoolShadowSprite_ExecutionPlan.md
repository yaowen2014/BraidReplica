# Issue #186：Warm Highlight Cool Shadow Sprite 执行方案

## 1. 目标与范围

将 `DecorationsSprite_55` 实现为**静态的暖色亮部 / 冷色暗部 Sprite 效果**，接近参考图 `屏幕截图 2026-09-01 131039.png` 的黄暖高光、青蓝阴影视觉关系。

本方案不再使用按 Sprite 上下位置分色的方式。配色改为根据原始像素明暗进行色板重映射：原图亮部趋向暖黄白，原图暗部趋向青蓝绿。

### 必须满足

- 保持 `DecorationsSprite_55` 的原始形状、像素位置、透明边缘和 alpha。
- 效果完全静态：不使用 `_Time`、噪声、UV 位移、模糊、拖影或逐帧颜色变化。
- 高亮和阴影由原始 RGB 的亮度决定，而不是由 Sprite 的上下位置决定。
- 保持为 KC044 的独立 Unlit Shader 与材质，不修改既有 UV Mapping 教学 Shader、材质或场景。

### 不在本次范围内

- 不复用完整的 `GoldenHighlightSpriteLit` Shader。
- 不引入 2D Light、Normal Map、Mask、实时光照或时间动画。
- 不修改全局 Build Settings。

## 2. 命名方案

### 命名原则

本效果的本质是“暖色高光、冷色阴影”的静态色彩分级，而不是某一个 Knowledge Check、某张图集或某个特定 Sprite 的专属行为。因此 Shader 与材质应以**视觉效果语义**命名。

采用名称：`WarmHighlightCoolShadow`。

- `WarmHighlight`：原图亮部被映射到暖黄 / 白色高光。
- `CoolShadow`：原图暗部被映射到青蓝 / 蓝绿色阴影。
- 名称描述稳定的视觉语言；未来调整具体黄、绿、青色数值时仍然成立。

### 目标资产名

| 资产 | 当前名 | 目标名 |
|---|---|---|
| Shader 源文件 | `KC044_DecorationSpriteWatercolor.shader` | `WarmHighlightCoolShadowSprite.shader` |
| Shader 内部名 | `KnowledgeChecks/KC044/Decoration Sprite Static Color` | `KnowledgeChecks/KC044/WarmHighlightCoolShadowSprite` |
| Material | `KC044_DecorationSpriteWatercolor.mat` | `WarmHighlightCoolShadowSprite.mat` |

Scene、Builder 与 Controller 仍以 `KC044` 命名，因为它们是该教学检查的装配代码；本次命名调整只针对可复用的视觉资产。

实施时通过 Unity `AssetDatabase.MoveAsset` 重命名现有 Shader 与 Material，保留 GUID，避免场景和材质引用断裂。

## 3. 技术决策：提取 GoldenHighlight 的色阶算法，而非直接复用其 Shader

参考实现为：

`Assets/Common/Shaders/Sprites/GoldenHighlightSpriteLit.shader`

其可复用的核心是：亮度计算、对比度重映射、暗色到亮色的插值、饱和度与亮度调节。

不直接复用完整 Shader 的原因：

- 它包含 Universal 2D 光照、Mask、Normal Map、Emission 等本效果不需要的依赖。
- 本需求要求静态 Unlit 结果，额外渲染路径会增加调试与复用成本。
- 当前 KC044 Shader 已具备最适合的基础：Sprite atlas 单次采样、预乘透明输出、独立材质。

因此，新的 `WarmHighlightCoolShadowSprite` 将是轻量的 URP Unlit Sprite Shader，只复用 GoldenHighlight 的色阶思路。

## 4. Shader 设计

### 4.1 单次原始 UV 采样与 alpha 保真

Shader 从 SpriteRenderer 提供的 atlas UV 直接采样：

```hlsl
half4 sampled = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.atlasUv);
half alpha = sampled.a * input.color.a * _Color.a;
```

不进行 UV 偏移、钳制重映射、邻域采样或 alpha 模糊。因此 alpha 与原图完全一致，图像轮廓不会发生变化，也不存在本 Shader 引入的图集串样。

`_SpriteUVRect` 与现有轻量控制器可以保留，用于 Sprite atlas 元数据传递和后续复用；它不再参与最终纹理采样。

### 4.2 亮度到双色色板映射

先计算感知亮度：

```hlsl
half luminance = dot(saturate(sourceRgb), half3(0.2126h, 0.7152h, 0.0722h));
```

用 `Contrast` 拉开亮暗分布：

```hlsl
half tone = saturate((luminance - 0.5h) * max(_Contrast, 0.0h) + 0.5h);
```

使用 `ShadowStrength` 保留暗部层次，语义与 GoldenHighlight 一致：

```hlsl
tone = lerp(1.0h, tone, saturate(_ShadowStrength));
```

再在冷暗色和暖亮色之间插值：

```hlsl
half3 paletteRgb = lerp(_ShadowColor.rgb, _HighlightColor.rgb, tone);
```

最后用 `ColorizeAmount` 将原图 RGB 与新色板混合：

```hlsl
half3 resultRgb = lerp(sourceRgb, paletteRgb, saturate(_ColorizeAmount));
```

此参数能避免完全抹除原图中绿色植被和橙色花朵的可识别细节。

### 4.3 静态亮度与饱和度调整

在色板混合后应用静态参数：

```hlsl
resultRgb = ApplySaturation(resultRgb, _Saturation);
resultRgb *= max(_Brightness, 0.0h);
return half4(resultRgb * alpha, alpha);
```

不使用 `_Time` 或任何动画输入。第一版不加入 Emission；如果调色后仍不足以表达参考图的高亮感，再单独评估一个仅作用于高亮像素、且不改变 alpha/轮廓的静态 `HighlightBoost` 参数。

## 5. 材质参数与建议初始值

| 参数 | 作用 | 建议初值 |
|---|---|---|
| `HighlightColor` | 高亮色板端点，暖黄白 | `(1.00, 0.84, 0.35, 1)` |
| `ShadowColor` | 阴影色板端点，青蓝绿 | `(0.04, 0.66, 0.82, 1)` |
| `Contrast` | 提高亮暗分离度 | `1.55` |
| `ShadowStrength` | 保留暗部色阶；`1` 为完整分级 | `1.00` |
| `Brightness` | 整体亮度 | `1.12` |
| `Saturation` | 色板混合后的饱和度 | `1.10` |
| `ColorizeAmount` | 原始颜色到双色色板的混合程度 | `0.12` |

`DecorationsSprite_55` 的绿色中间调本身偏暗；经实机对照，较低的 `ColorizeAmount` 能让冷色主要落在深草丛和阴影，并保留参考图中的绿色主体。当前 `0.12` 为推荐起点。

调参顺序：先确定 `ShadowColor` 与 `HighlightColor`，再调 `Contrast`，随后调 `ColorizeAmount`，最后微调 `Brightness` 和 `Saturation`。

## 6. 代码与资产改动步骤

### 阶段 A：重命名可复用视觉资产

1. 使用 `AssetDatabase.MoveAsset` 重命名 Shader 与 Material，保留现有 GUID。
2. 更新 Builder 中的 ShaderPath、MaterialPath 与 Shader 名称校验。
3. 确认场景中的 SpriteRenderer 仍引用重命名后的 Material。

### 阶段 B：实现明暗色板 Shader

1. 删除当前 `_WarmTint`、`_CoolTint`、`_WarmStart`、`_CoolEnd` 的空间分区计算。
2. 新增 `HighlightColor`、`ShadowColor`、`Contrast`、`ShadowStrength`、`Brightness`、`Saturation`、`ColorizeAmount`。
3. 实现 GoldenHighlight 风格的亮度、对比度、双色插值与颜色混合。
4. 保持单次 atlas UV 采样及原图 alpha 的预乘输出。
5. 确认源码中不包含 `_Time`、UV 位移、噪声、模糊或多 tap 采样。

### 阶段 C：更新控制器与生成器

1. Controller 继续仅传递 `_SpriteUVRect`，不增加 `Update` 或任何时间参数。
2. Builder 写入新的默认色板和调色参数。
3. 重新生成 `WarmHighlightCoolShadowSprite.mat` 与 KC044 演示场景。
4. 保持既有 `KC044_DecorationSpriteWatercolorDemo.unity` 场景路径不变，避免扩大场景资产改动；若后续希望，也可单独规划场景更名。

## 7. 验证方案

### 编译与引用

1. Unity 编译无 C# 和 Shader 错误。
2. 新 Shader 在 URP 下 `isSupported = true`，材质存在有效 Pass。
3. 演示场景中的对象仍使用 `DecorationsSprite_55` 与 `WarmHighlightCoolShadowSprite.mat`。
4. 原 KC044 UV Mapping 教学材质与 Shader 不发生修改。

### 静态性与轮廓

1. Play Mode 间隔两秒捕获两张 Game View 截图，哈希必须一致。
2. 与原图对照，Sprite 的边缘、透明区域、轮廓尺寸与像素位置保持一致。
3. 不出现图集相邻子图内容、黑边、UV 拉伸或色彩流动。

### 视觉验收

1. 花朵、橙黄叶片等原图亮部趋向暖黄白。
2. 草丛、深绿缝隙和暗部趋向青蓝绿。
3. 中间亮度区域平滑过渡，不产生按 Y 坐标切断的明显水平色带。
4. 原图主体仍能识别为绿色植被与暖色花簇，避免因 `ColorizeAmount` 过高而变成平面双色剪影。

## 8. 回退方式

若视觉结果不符合参考图，可仅调整材质参数，不需要回滚 Shader 结构：

- 青色过强：降低 `ColorizeAmount`，或提高 `ShadowColor` 的绿色分量。
- 黄白覆盖过多：降低 `Contrast` 或降低 `HighlightColor` 的亮度。
- 明暗层次不足：提高 `Contrast`，并保持 `ShadowStrength` 接近 `1`。
- 主体原色不足：降低 `ColorizeAmount` 至 `0.55–0.70`。

若整个“按亮度分色”的艺术方向被否定，再回退至当前静态分区版本；该回退不涉及场景、图集或原始教学资产。
