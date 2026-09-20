# Issue #186：Warm Highlight Cool Shadow 明暗遮罩独立调色执行方案

## 1. 背景与问题结论

演示场景 `KC044_DecorationSpriteWatercolorDemo` 中的对象 `DecorationSprite_55_WarmHighlightCoolShadow` 已正确引用：

- `WarmHighlightCoolShadowSprite.mat`
- `KnowledgeChecks/KC044/WarmHighlightCoolShadowSprite`

控制器的 `MaterialPropertyBlock` 只传递 `_SpriteUVRect`，不会覆盖 `HighlightColor`、`ShadowColor` 或其他颜色参数。因此问题不是材质引用或 PropertyBlock 覆盖。

当前材质还将 `DecorationsSprite.png` 显式保存为 `_MainTex`。这使其只适合使用同一张图集的 Sprite；若另一个 SpriteRenderer 使用 `Enemy.png` 等不同纹理，当前材质仍会从 `DecorationsSprite.png` 采样，造成错误图像或图集区域。

当前 Shader 的颜色混合为：

```hlsl
half3 resultRgb = lerp(sourceRgb, paletteRgb, saturate(_ColorizeAmount));
```

排查时材质实际参数为 `ColorizeAmount = 0.019`。这意味着 Highlight / Shadow 色板最多只贡献 1.9%，因此即使在 Inspector 中改变两种颜色，黄花和绿叶也几乎维持原色。

此前为保留绿色主体而降低 `ColorizeAmount` 的做法，暴露出当前算法的结构性矛盾：

1. 增大 `ColorizeAmount` 时，整张素材的绿色中间调会被青色—黄色双色色板过度覆盖。
2. 降低 `ColorizeAmount` 时，`HighlightColor` 与 `ShadowColor` 又失去可感知的调色作用。

## 2. 修复目标

将“全局双色色板混合”替换为“按亮度遮罩的独立亮部 / 暗部染色”。

- 原图亮部明确响应 `HighlightColor`。
- 原图暗部明确响应 `ShadowColor`。
- 原图绿色中间调以保留原 RGB 为主。
- Highlight / Shadow 的参数调整在 Inspector 中应立即可见。
- 继续保持静态单采样、原始 alpha、原始轮廓与无时间动画。
- 与 `GoldenHighlightSpriteLit` 一样，一个共享材质可用于任意 SpriteRenderer，不要求材质预先指定某一张 Sprite Atlas。

## 3. 技术设计

### 3.1 保持不变的部分

```hlsl
half4 sampled = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.atlasUv);
half3 sourceRgb = sampled.rgb * input.color.rgb * _Color.rgb;
half alpha = sampled.a * input.color.a * _Color.a;
```

- 只采样一次 SpriteRenderer 提供的原始 UV。
- 不引入 `_Time`、噪声、UV 位移、模糊或多 tap 采样。
- 最终输出 alpha 继续来自原始贴图 alpha。

### 3.2 通用 SpriteRenderer 纹理绑定

将 Shader 的主纹理属性从当前的材质主纹理：

```hlsl
[MainTexture] _MainTex("Sprite Atlas", 2D) = "white" {}
```

改为与 `GoldenHighlightSpriteLit` 相同的逐渲染器数据：

```hlsl
[PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
```

`[MainTexture]` 仅表示该属性是材质主纹理；材质会保存一张固定图片。`[PerRendererData]` 则由 SpriteRenderer 在每次渲染时把其当前 Sprite 所属纹理写入 `_MainTex`。

结果如下：

| SpriteRenderer 当前 Sprite | Shader 实际采样纹理 |
|---|---|
| `DecorationsSprite_55` | `DecorationsSprite.png` |
| 同一图集的任意 Decorations 子图 | `DecorationsSprite.png` |
| `Enemy.png` 的任意子图 | `Enemy.png` |
| 其他任意 Sprite 纹理 | 该 Sprite 所属纹理 |

材质本身不再保存 `DecorationsSprite.png`。这使 `WarmHighlightCoolShadowSprite.mat` 成为通用的调色材质，而非特定图集材质。

### 3.3 移除无效的 Sprite UV Rect 依赖

当前静态 Shader 不做局部 UV 计算、位移、模糊或边缘钳制；它也没有读取 `_SpriteUVRect`。因此该属性和控制器传递逻辑是遗留实现，不对输出产生任何影响。

本次移除：

- Shader Properties 与 CBUFFER 中的 `_SpriteUVRect`。
- `KC044DecorationSpriteWatercolorController` 组件及其 `MaterialPropertyBlock` 写入。
- Builder 中添加和序列化该控制器的代码。

移除后，SpriteRenderer 的原生 UV 与 `[PerRendererData] _MainTex` 负责完整的纹理选择，不会改变任何 Sprite 的轮廓、alpha 或像素位置。

### 3.4 亮度与对比度

延续 `GoldenHighlightSpriteLit` 的亮度与 Contrast 思路：

```hlsl
half tone = dot(saturate(sourceRgb), half3(0.2126h, 0.7152h, 0.0722h));
tone = saturate((tone - _TonePivot) * max(_Contrast, 0.0h) + _TonePivot);
```

`tone` 仅用于生成遮罩，不再直接决定整张 Sprite 向双色色板的全局替换比例。

### 3.5 独立亮部与暗部遮罩

```hlsl
half highlightMask = smoothstep(_TonePivot - _ToneFeather, _TonePivot + _ToneFeather, tone);
half shadowMask = 1.0h - highlightMask;
```

为保留中间调，遮罩需改为只在亮暗两端达到最大强度：

```hlsl
half highlightEdgeMask = smoothstep(_HighlightStart, 1.0h, tone);
half shadowEdgeMask = 1.0h - smoothstep(0.0h, _ShadowEnd, tone);
```

默认设定应使黄花与高光叶片主要落在 `highlightEdgeMask`，深草丛与暗部缝隙主要落在 `shadowEdgeMask`；绿色中间调在两个遮罩中均较弱。

### 3.6 独立染色合成

```hlsl
half3 resultRgb = sourceRgb;
resultRgb = lerp(resultRgb, _HighlightColor.rgb,
    highlightEdgeMask * saturate(_HighlightStrength) * saturate(_EffectStrength));
resultRgb = lerp(resultRgb, _ShadowColor.rgb,
    shadowEdgeMask * saturate(_ShadowColorStrength) * saturate(_EffectStrength));
resultRgb = ApplySaturation(resultRgb, _Saturation);
resultRgb *= max(_Brightness, 0.0h);
return half4(resultRgb * alpha, alpha);
```

亮暗遮罩不会依赖 Sprite 的 Y 坐标，所以同一高度的黄花与绿叶仍会根据各自亮度得到不同效果。

## 4. 参数调整

### 移除或废弃

- `_ColorizeAmount`
- 当前将 `_ShadowStrength` 用于修改整条 tone 曲线的语义

它们会让效果强度与亮暗分级耦合，无法直接回答“改 Highlight / Shadow 是否影响对应区域”。

### 新参数

| 参数 | 范围 | 职责 | 建议初值 |
|---|---:|---|---:|
| `_HighlightColor` | HDR Color | 高亮目标色，暖黄白 | `(1.00, 0.84, 0.35, 1)` |
| `_HighlightStrength` | 0–1 | 高亮染色强度 | `0.75` |
| `_ShadowColor` | HDR Color | 阴影目标色，青蓝绿 | `(0.04, 0.66, 0.82, 1)` |
| `_ShadowColorStrength` | 0–1 | 阴影染色强度 | `0.60` |
| `_Contrast` | 0–3 | 拉开原图亮暗分离 | `1.45` |
| `_TonePivot` | 0–1 | 色阶分界中心 | `0.50` |
| `_ToneFeather` | 0.01–0.5 | 色阶过渡宽度 | `0.22` |
| `_HighlightStart` | 0–1 | 高亮染色开始阈值 | `0.60` |
| `_ShadowEnd` | 0–1 | 阴影染色结束阈值 | `0.38` |
| `_EffectStrength` | 0–1 | 全局效果强度 | `1.00` |
| `_Brightness` | 0–4 | 整体亮度 | `1.12` |
| `_Saturation` | 0–2 | 整体饱和度 | `1.10` |

`_EffectStrength` 默认保持 `1`。若需要保留更多原色，应优先降低 `_HighlightStrength` 或 `_ShadowColorStrength`，而不是把全局强度调到接近零。

## 5. 实施步骤

### 阶段 A：重构 Shader 参数与颜色函数

1. 将 `_MainTex` 改为 `[PerRendererData]` 的 `Sprite Texture` 属性。
2. 删除 Shader Properties 与 CBUFFER 中的 `_SpriteUVRect`。
3. 删除 `_ColorizeAmount` 与旧 `_ShadowStrength` 曲线调整。
4. 新增独立的亮部 / 暗部强度和阈值参数。
5. 从原始亮度与 Contrast 生成端点遮罩。
6. 使用两次 `lerp` 对亮部、暗部分别染色。
7. 保持单次原始 UV 采样、预乘 alpha 和 Unlit 透明混合不变。

### 阶段 B：更新材质与 Builder

1. 更新 `WarmHighlightCoolShadowSprite.mat`：移除旧参数、写入新默认值，并清除其 `_MainTex` 固定纹理引用。
2. 更新 `KC044DecorationSpriteWatercolorBuilder.cs`：不再对材质调用 `SetTexture("_MainTex", sprite.texture)`。
3. 从 Builder 和演示场景移除 `KC044DecorationSpriteWatercolorController`。
4. 确认该控制器没有其他引用后，删除其脚本资产与 `.meta`。
5. 重新生成 KC044 演示场景。
6. 不修改原 KC044 UV Mapping 教学 Shader、材质、场景和 Build Settings。

### 阶段 C：Inspector 可调性验证

1. 临时将 `HighlightColor` 设为纯红，确认仅高亮区域显著变红。
2. 临时将 `ShadowColor` 设为纯蓝，确认仅阴影区域显著变蓝。
3. 恢复目标暖黄 / 青蓝色板。
4. 确认绿色中间调不因任一端点颜色而整体变色。
5. 将同一个 `WarmHighlightCoolShadowSprite.mat` 临时赋给一个使用不同纹理（非 `DecorationsSprite.png`）的 SpriteRenderer，确认它显示自身图片而非 Decorations 图集区域。

## 6. 验收标准

1. 黄花与亮叶对 `HighlightColor`、`HighlightStrength` 有直接且明显的响应。
2. 深草、深绿缝隙和阴影对 `ShadowColor`、`ShadowColorStrength` 有直接且明显的响应。
3. 绿色中间调仍保留原始植被辨识度。
4. `Contrast` 只影响亮暗分离与遮罩边界，不会令颜色控制失效。
5. 图像轮廓、透明边缘、alpha 和 Sprite 尺寸与原图一致。
6. Play Mode 间隔两秒截图哈希一致；不存在流动或时间变化。
7. Shader 在 URP 下正常编译，场景对象继续使用 `WarmHighlightCoolShadowSprite.mat`。
8. 同一材质在 `DecorationsSprite_55` 与来自不同纹理的测试 Sprite 上均采样各自的图片，不存在固定图集或串图问题。

## 7. 风险与回退

- 若亮暗边界过硬，增大 `_ToneFeather`，或提高 `_HighlightStart` / 降低 `_ShadowEnd` 来扩大中间调保留范围。
- 若主体整体偏冷，优先降低 `_ShadowColorStrength`，不要降低 `_EffectStrength` 至接近零。
- 若高亮覆盖不足，降低 `_HighlightStart` 或提高 `_HighlightStrength`。
- 若新遮罩方案不符合艺术方向，可回退至当前全局色板插值版本；该回退只涉及 Shader 与 Material，不影响原图或场景结构。
