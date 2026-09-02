# KC054 · Figma-Style Image Adjustment Shader

## 目的

此 KnowledgeCheck 验证 `FigmaStyleImageAdjustmentSpriteUnlit`。它让同一张 Sprite 通过材质参数或 `MaterialPropertyBlock` 呈现不同的调色效果，不需要为每个效果导出新的贴图副本。

## 打开与重建

1. 在 Unity 菜单中选择 `Tools > KC054 > Build Or Rebuild Figma-Style Image Adjustment Shader`。
2. 打开 `Scenes/KC054_FigmaStyleImageAdjustmentShader.unity`。
3. 进入 Play Mode。

Builder 会创建或复用 `Assets/Common/Materials/Sprites/FigmaStyleImageAdjustmentSpriteUnlit.mat`，并使用 World3 木板与星形 Sprite 作为测试图。

## 参数与处理顺序

全部参数的默认值为 `0`，即不改变原图。

```text
Exposure → Temperature / Tint → Contrast → Shadows → Highlights → Saturation
```

- **Exposure**：EV 曝光值，范围 `-3` 到 `3`，以指数方式调整亮度。
- **Contrast**：围绕显示空间中灰调整对比度。
- **Saturation**：围绕感知亮度增加或降低颜色强度。
- **Temperature**：负值偏冷、正值偏暖。
- **Temperature Strength（高级校准）**：Temperature 的响应幅度，默认 `0.16`。值为 `0` 时 Temperature 不生效；提高该值会放大同一 Temperature 数值的冷暖偏移。通常应保持默认值，仅在一类素材整体需要更强或更弱冷暖响应时调整。
- **Tint**：负值偏绿、正值偏洋红。
- **Highlights**：主要改变亮部；负值压低、正值抬升。
- **Shadows**：主要改变暗部；负值压暗、正值抬升。

Linear 色彩空间项目会在 sRGB 显示空间计算调色，再转换回 Linear 输出，使滑杆的视觉响应更接近常见的设计工具。该 Shader 的目标是稳定、直观的游戏内调色，并非逐像素复刻 Figma。

## 验证步骤

1. 选择 `Neutral`，确认中间预览接近左侧原图。
2. 单独拖动每个滑杆，确认只有对应的视觉属性显著变化。
3. 将 `Temperature Strength` 设为 `0`，拖动 Temperature，确认冷暖不再变化；再提高该值，确认同一 Temperature 产生更强的冷暖偏移。
4. 使用 `Lift Shadows` 预设，确认暗部被抬升、高亮区域被压低。
5. 对比中、右预览：二者共享同一个 Material，但右侧通过不同的 `MaterialPropertyBlock` 保持独立效果，包含不同的 Temperature Strength。
6. 观察下方星形，确认半透明边缘在调色后正常混合。

## 性能边界

- 多个 SpriteRenderer 可共享一个 Material，并以 `MaterialPropertyBlock` 覆盖参数；不要为每个效果访问 `renderer.material` 或创建运行时材质副本。
- `MaterialPropertyBlock` 适合场景 SpriteRenderer 的按对象差异。大量 UGUI `Image` 要逐图独立参数且保持 Canvas 合批时，应另行采用自定义 `Graphic` 与额外顶点通道传参。
