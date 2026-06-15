# IgnoreTimeRewind 材质发光最小实现方案

## 背景

当前 `IgnoreTimeRewindVisual` 通过修改 `SpriteRenderer.color` 做脉冲高亮。

这条路径有两个根本限制：

1. `SpriteRenderer.color` 本质上是乘色，无法把纯黑像素提亮。
2. 纯白 sprite 已经到亮度上限，只改 `color` 也很难做出稳定可见的“变亮”效果。

因此，如果要支持：

1. 黑色像素也能明显变亮
2. 后续可以扩展成真正的发光效果

就需要把 `IgnoreTimeRewindVisual` 从“改 `SpriteRenderer.color`”切换为“驱动材质参数”。

## 目标

在尽量小的改动范围内实现下面能力：

1. `IgnoreTimeRewindVisual` 不再直接写 `SpriteRenderer.color`
2. 黑色或深色 sprite 在脉冲时也能被提亮
3. 当前项目仍保持 `URP 2D Lit` 渲染链路
4. 每个对象都可以独立脉冲，不污染共享材质资产
5. 后续如果场景开启 Bloom，可以自然升级为外发光

## 项目约束

当前项目环境：

1. Unity `6000.3.12f1`
2. URP `17.3.0`
3. 敌人等 2D 角色当前使用 `Sprite Lit` 默认材质链路

因此最小实现应优先选择：

1. 自定义 `URP 2D Sprite Lit` shader
2. `MaterialPropertyBlock`

而不是：

1. 继续依赖 `SpriteRenderer.color`
2. 运行时为每个对象复制一份材质实例
3. 全项目替换默认 Sprite Lit 材质

## 最小实现方案

### 方案总览

新增一个专用于 IgnoreTimeRewind 的 `Sprite Lit` shader 和一份共享材质：

1. `Assets/Common/Shaders/Sprites/IgnoreTimeRewindGlowSpriteLit.shader`
2. `Assets/Common/Materials/Sprites/IgnoreTimeRewindGlowSpriteLit.mat`

运行时由 `IgnoreTimeRewindVisual`：

1. 临时把受控 `SpriteRenderer` 切到这份 glow 材质
2. 通过 `MaterialPropertyBlock` 每帧更新 glow 参数
3. 停用时恢复原始材质

这样影响范围只限于挂了 `IgnoreTimeRewindVisual` 的对象。

### 为什么必须改 shader

如果原图像素是纯黑：

```text
final.rgb = texture.rgb * vertexColor.rgb
          = 0 * anything
          = 0
```

所以单靠 `SpriteRenderer.color`，黑色不可能变亮。

必须改成 shader 内部做以下任一种计算：

1. 往目标亮色插值
2. 额外叠加 emission

本方案同时使用这两层：

1. `BaseColor` 负责“本体变亮”
2. `Emission` 负责“后续可扩展成真正发光”

## Shader 设计

### Shader 类型

使用自定义手写 `URP 2D Sprite Lit` shader。

原因：

1. 保留当前 2D 光照兼容性
2. 可以直接基于 `Sprite-Lit-Default` 做最小偏移
3. 比手写 `.shadergraph` 资产 YAML 更稳定，也更容易在版本库里维护

### 暴露属性

建议最少暴露以下属性：

1. `_GlowTintColor`
   说明：本体被提亮时插值到的目标颜色
   建议默认值：`(0.78, 0.78, 0.78, 1)` 或偏绿色

2. `_GlowTintStrength`
   说明：本体提亮强度
   范围：`0 ~ 1`

3. `_GlowEmissionColor`
   说明：额外发光颜色
   建议设为 HDR Color

4. `_GlowEmissionStrength`
   说明：额外发光强度
   范围可先用 `0 ~ 4`

5. `_GlowMaskPower`
   说明：alpha 遮罩的软硬控制
   建议默认值：`1`

### Shader 核心逻辑

输入：

1. Sprite 贴图颜色 `baseTex`
2. Vertex Color
3. 上述 glow 属性

核心流程：

1. `baseColor = SampleSpriteTexture * VertexColor`
2. `mask = pow(baseAlpha, _GlowMaskPower)`
3. `litBase = lerp(baseColor.rgb, _GlowTintColor.rgb, _GlowTintStrength * mask)`
4. `emission = _GlowEmissionColor.rgb * _GlowEmissionStrength * mask`

输出：

1. `BaseColor = litBase`
2. `Alpha = baseAlpha`
3. `Emission = emission`

可等价理解为：

```text
baseColor = spriteTex * vertexColor
mask = pow(baseColor.a, _GlowMaskPower)
finalBase = lerp(baseColor.rgb, _GlowTintColor.rgb, _GlowTintStrength * mask)
finalEmission = _GlowEmissionColor.rgb * _GlowEmissionStrength * mask
```

### 这套逻辑能解决什么

1. 纯黑像素也可以朝灰色、绿色、白色插值，所以能够被提亮
2. 纯白像素不会因为“乘色上限”导致完全没变化
3. 即使场景不开 Bloom，本体亮化依然可见
4. 场景以后开启 Bloom 时，`Emission` 会自然转成外发光表现

## `IgnoreTimeRewindVisual` 改造方案

### 改造目标

把当前逻辑：

1. 缓存 `SpriteRenderer`
2. 记录原始 `color`
3. 每帧写 `renderer.color`

改成：

1. 缓存 `SpriteRenderer`
2. 记录原始 `sharedMaterial`
3. 每帧写 `MaterialPropertyBlock`
4. 停止时恢复原材质和 property block

### 建议数据结构

当前 `RendererState` 建议扩成：

1. `SpriteRenderer Renderer`
2. `Material OriginalSharedMaterial`
3. `bool UsesGlowMaterial`

如果后面仍想兼容旧逻辑，也可以保留 `OriginalColor`，但这不是本方案必需项。

### 生命周期处理

#### `Awake` / `OnEnable`

1. 缓存所有子级 `SpriteRenderer`
2. 保存每个 renderer 的原始 `sharedMaterial`
3. 把 renderer 的 `sharedMaterial` 切到 `IgnoreTimeRewindGlowSpriteLit.mat`
4. 创建并复用一个 `MaterialPropertyBlock`
5. 立即应用一次初始 glow 参数

#### `Update`

1. 计算当前 pulse 值
2. 把 pulse 映射到 `_GlowTintStrength`
3. 把 pulse 映射到 `_GlowEmissionStrength`
4. 对每个 renderer 调用 `SetPropertyBlock`

#### `OnDisable` / `OnDestroy`

1. 清空或重置 property block
2. 恢复每个 renderer 的原始 `sharedMaterial`

### PropertyBlock 驱动建议

推荐保留现有脉冲频率参数：

1. `PulseFrequency`
2. `PulseMinStrength`
3. `PulseMaxStrength`

但把输出映射改成材质参数，例如：

1. `_GlowTintStrength = strength`
2. `_GlowEmissionStrength = Mathf.Lerp(0f, 2f, normalizedPulse)`
3. `_GlowTintColor = 绿色或灰绿色`
4. `_GlowEmissionColor = HDR 绿色或白绿色`

这样做的好处：

1. 没有 Bloom 时，本体亮化仍然明显
2. 有 Bloom 时，emission 可以直接提供外发光

## 材质切换策略

### 推荐策略

只对被 `IgnoreTimeRewindVisual` 管理到的 `SpriteRenderer` 临时替换材质。

不要一上来：

1. 修改全项目默认 Sprite Lit 材质
2. 直接改敌人 prefab 上原始材质资源
3. 在没有挂 `IgnoreTimeRewindVisual` 的对象上启用 glow shader

### 原因

这样可以把风险压到最小：

1. 影响面局限在 IgnoreTimeRewind 场景需求
2. 不会意外改变其他角色、机关、道具的显示效果
3. 便于回退和单独验证

## Bloom 相关说明

### 本方案的最低保证

即使不启用 Bloom，也应能看到：

1. sprite 本体明显变亮
2. 黑色区域从黑变灰或偏绿

### 如果要“真正发光”

需要场景满足：

1. 相机启用后处理
2. 场景中存在 Volume
3. Volume 开启 Bloom
4. `GlowEmissionColor` 使用 HDR 颜色或足够高的发光强度

如果这些条件没开，`Emission` 通常只会表现为更亮，不会出现明显外扩光晕。

因此：

1. “本体变亮”是本方案自带能力
2. “外发光”是本方案可扩展能力

## 验证计划

### 基础验证

在 `KC002_TimeRewind` 中验证：

1. `Enemy_IgnoreTimeRewind` 进入运行时后，`Visual` 能稳定脉冲
2. 白色或浅色 sprite 仍然能看出明显变化
3. 黑色或深色 sprite 在相同 shader 下也能被提亮
4. 停用或销毁对象后，原材质能正确恢复

### 回归验证

重点确认：

1. 未挂 `IgnoreTimeRewindVisual` 的对象显示不变
2. 多个带该组件的对象能独立脉冲
3. 切场景、禁用对象、回溯开始和结束时没有材质残留
4. 不出现运行时材质实例失控增长

### Bloom 验证

如果后续场景开 Bloom，再补充验证：

1. 发光边缘是否外扩
2. 发光强度是否过曝
3. 2D 光照下角色是否仍可读

## 实施顺序

建议按下面顺序落地：

1. 新建自定义 `URP 2D Sprite Lit` shader
2. 新建共享 glow 材质
3. 改造 `IgnoreTimeRewindVisual` 为材质驱动
4. 在 `KC002_TimeRewind` 中验证敌人对象
5. 确认表现后，再考虑是否推广到其他 IgnoreTimeRewind 使用点

## 涉及文件

预计涉及：

1. `Assets/Common/Scripts/Rewind/IgnoreTimeRewindVisual.cs`
2. `Assets/Common/Shaders/Sprites/IgnoreTimeRewindGlowSpriteLit.shader`
3. `Assets/Common/Materials/Sprites/IgnoreTimeRewindGlowSpriteLit.mat`
4. 如需 Bloom 验证，可能还会涉及 `KC002_TimeRewind` 场景内的相机或 Volume 配置

## 结论

对这个项目来说，最小且正确的做法不是继续调 `SpriteRenderer.color`，而是：

1. 保持 `URP 2D Sprite Lit`
2. 新增一份专用 glow shader
3. 由 `IgnoreTimeRewindVisual` 通过 `MaterialPropertyBlock` 驱动 glow 参数

这样既能解决黑色像素无法提亮的问题，也给后续真实发光效果保留了扩展空间。
