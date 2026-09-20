# Fire And Smoke ShaderGraph Panel Guide

## 目的

这份文档把 `Assets/FlexUnit/2DStylizedFireAndSmoke/Shaders/FireAndSmoke.shadergraph` 的实现思路整理成可复用的面板施工说明，方便后续：

1. 阅读现有 `FireAndSmoke.shadergraph`
2. 手工复刻一个同类 2D 火焰 ShaderGraph
3. 调整火焰、烟雾、边缘发光和顶部消散效果

这份文档不是逐行反编译 ShaderGraph JSON，而是基于当前 Graph 结构、材质参数和 prefab 使用方式，总结出能稳定复刻效果的搭建方法。

相关资源：

1. `Assets/FlexUnit/2DStylizedFireAndSmoke/Shaders/FireAndSmoke.shadergraph`
2. `Assets/FlexUnit/2DStylizedFireAndSmoke/Materials/Fire/Fire2.mat`
3. `Assets/FlexUnit/2DStylizedFireAndSmoke/Materials/Smoke/FireSmoke2.mat`
4. `Assets/FlexUnit/2DStylizedFireAndSmoke/Prefabs/Fire2.prefab`

## 核心结论

`Fire2` 的视觉效果不是粒子系统，也不是序列帧动画，核心是：

1. 一张火焰主体贴图 `BaseMap`
2. 一张烟雾主体贴图 `BaseMap`
3. 同一个 `URP Sprite Lit Shader Graph`
4. 基于 UV 的实时扭曲
5. 顶部透明衰减
6. HDR 颜色和边缘叠色
7. 额外的 `Light2D` 提供环境照明和泛光感

其中：

1. 火焰主体和烟雾主体各自是单独的 `SpriteRenderer`
2. 两者都挂到同一个 ShaderGraph 的不同材质实例上
3. 材质实例用不同的 `BaseMap`、`Mask`、`Noise` 和颜色参数区分视觉

## Graph 目标类型

当前 Graph 的目标类型是 `UniversalSpriteLitSubTarget`。

这意味着：

1. 它是给 URP 2D Sprite 用的
2. 它不是普通 Unlit Quad Shader
3. 它可以正常参与 2D Light 光照
4. prefab 里的 `Light2D` 会直接影响最终观感

## 现有 Graph 可以明确识别的关键分组

从当前 ShaderGraph JSON 可以识别出几个重要分组：

1. `Deformation`
2. `Change direction`
3. `Blend textures`
4. `Fade top edge`

这些名字已经基本把作者思路暴露出来了：

1. 先做 UV 变形
2. 再做方向切换
3. 再把贴图和颜色混合
4. 最后处理顶部透明衰减

## 现有 Graph 可以明确识别的关键节点

可以明确识别出的关键节点包括：

1. `UV`
2. `Twirl`
3. `Radial Shear`
4. `Tiling And Offset`
5. `Lerp`
6. `Sample Texture 2D`
7. `Blend`
8. `One Minus`
9. `Split`
10. `Power`
11. `Multiply`
12. `Add`
13. `Negate`
14. `Saturate`

输出块包括：

1. `SurfaceDescription.BaseColor`
2. `SurfaceDescription.Alpha`
3. `SurfaceDescription.SpriteMask`

## 材质层面能确认的关键参数

从 `Fire2.mat` 和 `FireSmoke2.mat` 可以确认 Graph 至少依赖这些输入：

### 贴图

1. `_BaseMap`
2. `_DissolveTexture`
3. `_Mask`
4. `_Noise`
5. `_Texture`

### 标量

1. `_Speed`
2. `_Scale`
3. `_Distortion`
4. `_DistortionSpeed`
5. `_Direction`
6. `_DirectionStrength`
7. `_EdgeOffset`
8. `_EdgeContrast`
9. `_TintContrast`
10. `_Strength`
11. `_Twirl`
12. `_RadialShear`

### 颜色

1. `_Color`
2. `_EdgeColor`
3. `_TintColor`

注意：

1. `Fire2.mat` 中的 `_Color`、`_EdgeColor`、`_TintColor` 是明显的 HDR 值
2. 这类火焰“发亮”的主要来源不是序列帧，而是 HDR 颜色输出加 Bloom

## 按功能理解 Graph 的实现链路

可以把整个 Graph 理解成下面五段：

1. 输入贴图
2. UV 扭曲
3. 顶部衰减和 dissolve
4. 边缘发光与颜色混合
5. 输出到 BaseColor / Alpha

下面按这个顺序展开。

## 一、输入贴图

### 作用

输入贴图负责提供：

1. 火焰或烟雾的静态轮廓
2. 变形时可被扭曲的基础明暗分布
3. 边缘和消散时可参与遮罩计算的纹理信息

### 面板上建议准备的属性

如果你要手工搭一个同类 Graph，先创建这些属性：

1. `BaseMap`，类型 `Texture2D`
2. `NoiseTex`，类型 `Texture2D`
3. `MaskTex`，类型 `Texture2D`
4. `DissolveTex`，类型 `Texture2D`

推荐命名：

```text
_BaseMap
_Noise
_Mask
_DissolveTexture
```

### 这些贴图各自负责什么

建议这样理解：

1. `BaseMap` 负责主体轮廓
2. `NoiseTex` 负责扰动
3. `MaskTex` 负责限制某些区域是否参与扭曲或叠色
4. `DissolveTex` 负责边缘破碎、消散和不规则透明变化

如果只想先做最小版本，可以先只接：

1. `BaseMap`
2. `NoiseTex`

剩余两张后补。

## 二、UV 扭曲

### 作用

UV 扭曲负责把静态火焰贴图做成“在流动”的效果。

你可以把它理解成：

1. 轮廓本身不变
2. 采样贴图的位置随时间变化
3. 因为采样位置一直在偏移、扭转和切变，所以火焰看起来像在翻卷

### 当前 Graph 中能确认的结构

当前 Graph 的 `Deformation` 分组里明确存在：

1. `UV`
2. `Twirl`
3. `Radial Shear`
4. `Tiling And Offset`
5. `Lerp`
6. `Sample Texture 2D`

这说明作者的大致做法是：

```text
原始 UV
-> 扭转
-> 径向切变
-> 加上基于时间的偏移
-> 与原始 UV 混合
-> 用混合后的 UV 去采样主体纹理
```

### 面板施工步骤

#### 1. 先取原始 UV

创建：

1. `UV` 节点

这条 UV 后面会分成两路：

1. 一路保留原始 UV
2. 一路进入变形链

#### 2. 做扭转

创建：

1. `Twirl`
2. `Vector2` 作为中心点，值设为 `(0.5, 0.5)`
3. `Vector1` 属性 `TwirlAmount`

连接：

```text
UV -> Twirl.UV
Center(0.5, 0.5) -> Twirl.Center
TwirlAmount -> Twirl.Strength
```

作用：

1. 让火焰中心附近产生旋转拉拽感
2. 形成“往上卷”的局部变化

#### 3. 做径向切变

创建：

1. `Radial Shear`
2. `Vector1` 属性 `RadialShearAmount`

连接：

```text
Twirl.Out -> RadialShear.UV
Center(0.5, 0.5) -> RadialShear.Center
RadialShearAmount -> RadialShear.Strength
```

作用：

1. 让火焰的变形不是均匀旋转
2. 让中上部更容易被“拉散”

#### 4. 用时间驱动 UV 偏移

创建：

1. `Time`
2. `Multiply`
3. `Tiling And Offset`
4. `Vector2`
5. `Vector1` 属性 `Speed`
6. `Vector1` 属性 `DistortionSpeed`
7. `Vector1` 属性 `Scale`

建议思路：

```text
timeOffset = Time * Speed
distortOffset = Time * DistortionSpeed
```

再用 `Tiling And Offset` 做：

```text
UV -> Tiling And Offset.UV
Scale -> Tiling
timeOffset / distortOffset -> Offset
```

作用：

1. 让 Noise 或扭曲链随时间滚动
2. 让火焰不断向上“爬”

#### 5. 用噪声控制扭曲强度

创建：

1. `Sample Texture 2D` 采样 `NoiseTex`
2. `Multiply`
3. `Add`
4. `Lerp`
5. `Vector1` 属性 `Distortion`
6. `Vector1` 属性 `Strength`

建议连法：

```text
变形后的 UV -> Sample NoiseTex
NoiseTex 输出 -> Multiply(Distortion)
Multiply 结果 -> Add 到 UV
原始 UV 与 变形 UV -> Lerp
Strength 或 Distortion 控制 Lerp T
```

更直白一点：

```text
finalUV = lerp(originalUV, distortedUV, Strength)
```

作用：

1. 避免火焰整体整齐变形
2. 让边缘和内部速度不同
3. 让火焰看起来更“活”

#### 6. 用最终 UV 采样主体纹理

创建：

1. `Sample Texture 2D`

连接：

```text
BaseMap -> Sample Texture.Texture
finalUV -> Sample Texture.UV
```

这一步得到：

1. 扭曲后的主体颜色
2. 扭曲后的主体透明度

## 三、顶部衰减和 dissolve

### 作用

这部分负责两件事：

1. 让火焰顶部不要硬切
2. 让火焰边缘和顶部出现自然的消散感

### 当前 Graph 中能确认的结构

`Fade top edge` 分组里明确存在：

1. `UV`
2. `Split`
3. `One Minus`
4. `Power`
5. `Multiply`

这基本就是一个标准的“按 UV.y 做顶部透明衰减”的链路。

### 面板施工步骤

#### 1. 取 UV.y

创建：

1. `UV`
2. `Split`

连接：

```text
UV -> Split
```

使用：

1. 取 `G` 或 `Y` 通道作为竖直方向

#### 2. 反转顶部方向

创建：

1. `One Minus`

连接：

```text
Split.Y -> One Minus
```

这样得到的值是：

1. 底部接近 `1`
2. 顶部接近 `0`

#### 3. 控制衰减曲线

创建：

1. `Power`
2. `Vector1` 属性 `EdgeOffset`
3. `Multiply`
4. `Vector1` 属性 `EdgeContrast`

连接：

```text
One Minus -> Power.A
EdgeOffset -> Power.B
Power.Out -> Multiply.A
EdgeContrast -> Multiply.B
```

建议理解：

1. `EdgeOffset` 控制顶部衰减曲线的陡峭程度
2. `EdgeContrast` 控制衰减过渡是否更紧

#### 4. 乘到 Alpha

把这条链最终乘到主体 alpha：

```text
finalAlpha = baseAlpha * topFade
```

### 加入 dissolve 的方式

如果你想让火焰顶部和边缘更破碎，再增加：

1. `Sample Texture 2D` 采样 `DissolveTex`
2. `Smoothstep` 或 `Step`
3. `Subtract`
4. `One Minus`

推荐做法：

```text
dissolveNoise = Sample(DissolveTex, animatedUV)
dissolveMask = smoothstep(threshold, threshold + thickness, dissolveNoise)
finalAlpha = baseAlpha * topFade * dissolveMask
```

建议暴露参数：

1. `DissolveAmount`
2. `DissolveThickness`

如果只做第一版，可以先不加 `Smoothstep`，只做：

```text
finalAlpha = baseAlpha * topFade * dissolveNoise
```

## 四、边缘发光与颜色混合

### 作用

这部分决定：

1. 火焰整体的主色调
2. 边缘是否发亮
3. 烟雾是否偏灰偏白
4. Bloom 是否够明显

### 当前 Graph 中能确认的结构

当前 Graph 存在：

1. `Blend textures` 分组
2. `Blend` 节点
3. `Color`
4. `TintColor`
5. `TintContrast`
6. `EdgeContrast`
7. `SurfaceDescription.BaseColor`

材质里也能确认：

1. `_Color`
2. `_EdgeColor`
3. `_TintColor`

都是实际参与视觉的核心项。

### 为什么这个火焰会显得“发亮”

主要原因不是贴图画得亮，而是：

1. `BaseColor` 用了 HDR 颜色
2. 颜色值大于 `1`
3. 项目如果开了 Bloom，会自然出现泛光
4. prefab 里还有 `Light2D` 补环境照明

### 面板施工步骤

#### 1. 主体着色

创建：

1. `Color` 属性 `MainColor`
2. `Multiply`

连接：

```text
BaseMap RGB -> Multiply.A
MainColor -> Multiply.B
```

得到：

```text
mainColored = baseRgb * MainColor
```

#### 2. 额外色调层

创建：

1. `Color` 属性 `TintColor`
2. `Vector1` 属性 `TintContrast`
3. `Multiply` 或 `Lerp`

推荐做法：

```text
tinted = mainColored * TintColor
finalColor = lerp(mainColored, tinted, TintContrast)
```

如果 `TintContrast` 太大，画面会发脏。  
火焰主体建议先控制在：

1. `0.2` 到 `0.6`

烟雾类材质可以更高一点。

#### 3. 边缘发光层

创建：

1. `Color` 属性 `EdgeColor`
2. `Vector1` 属性 `EdgeContrast`
3. 一条边缘遮罩链

边缘遮罩最简单的做法是：

```text
edgeMask = saturate((1 - baseAlpha) * EdgeContrast)
```

或更实用一点：

```text
edgeMask = saturate((dissolveNoise - threshold) * EdgeContrast)
```

然后：

```text
edgeColorResult = edgeMask * EdgeColor
finalColor = mainColorResult + edgeColorResult
```

#### 4. 用 Blend 或 Lerp 整理最终颜色

如果想更接近现有 Graph 的结构，可以增加一个 `Blend` 节点，把：

1. 主体颜色层
2. 边缘颜色层
3. 额外 tint 层

做一次统一混合。

如果只是自己搭第一版，不必执着于 `Blend` 节点本身，`Add + Lerp + Saturate` 已经足够。

## 五、输出

### BaseColor

把最终颜色接到：

1. `SurfaceDescription.BaseColor`

### Alpha

把最终透明度接到：

1. `SurfaceDescription.Alpha`

建议结构：

```text
finalAlpha = baseAlpha * topFade * dissolveMask
```

### SpriteMask

如果项目里没有特殊 Sprite Mask 需求，可以先：

1. 不额外复杂处理
2. 直接按当前项目需要决定是否接入

## 推荐的第一版最小可行 Graph

如果你不是在完全复刻现有 Graph，而是想先手工做出同类效果，最小可行版本建议只做这四块：

1. `BaseMap` 主体采样
2. `NoiseTex` 驱动的 UV 扭曲
3. 顶部 `UV.y` 衰减
4. HDR `MainColor`

它的结构可以简化成：

```text
UV
-> Noise 扭曲
-> Sample BaseMap

UV.y
-> One Minus
-> Power
-> 乘进 Alpha

BaseMap RGB
-> Multiply HDR MainColor
-> BaseColor

BaseMap A * TopFade
-> Alpha
```

做完这版以后，再逐步补：

1. `Twirl`
2. `Radial Shear`
3. `DissolveTex`
4. `EdgeColor`
5. `TintColor`

## 建议的参数起点

下面给一组适合第一版调试的起点值：

### 火焰主体

1. `TwirlAmount = 1.5`
2. `RadialShearAmount = 2.0`
3. `Speed = 0.8`
4. `DistortionSpeed = 1.0`
5. `Distortion = 0.03`
6. `Strength = 1.0`
7. `Scale = 1.0`
8. `EdgeOffset = 3.0`
9. `EdgeContrast = 4.0`
10. `TintContrast = 0.4`

### 颜色

1. `MainColor = HDR(10, 4, 0.5)`
2. `EdgeColor = HDR(6, 2, 1)`
3. `TintColor = HDR(2, 1.2, 0.6)`

### 烟雾主体

1. `Scale = 0.8`
2. `Speed = 0.5`
3. `EdgeContrast = 3.0`
4. `TintContrast = 1.2`
5. `MainColor = HDR(1.3, 1.3, 1.3)`

## 火焰和烟雾为什么共用一个 Graph

共用一个 Graph 的好处是：

1. 维护成本低
2. 变形逻辑一致
3. 只靠材质参数就能切出火焰版和烟雾版

做法就是：

1. 火焰材质用暖色 HDR、较强边缘亮度、较快速度
2. 烟雾材质用灰白色、较弱边缘、较慢速度、较高 tint 对比

## 与 prefab 的关系

`Fire2.prefab` 里：

1. `Fire` 子物体使用 `Fire2.mat`
2. `Smoke` 子物体使用 `FireSmoke2.mat`
3. `Light` 子物体使用 `Light2D`

这意味着：

1. ShaderGraph 负责图形本体的流动和发光感
2. `Light2D` 负责照亮周围环境
3. 最终观感是图形和灯光叠加，不是单纯材质单独完成

## 常见误区

### 1. 只改贴图，不改 HDR 颜色

结果通常是：

1. 火焰能动
2. 但看起来不亮
3. 没有“燃烧”的感觉

### 2. 只有噪声平移，没有顶部 fade

结果通常是：

1. 火焰像一张在抖动的卡片
2. 顶部边缘太硬
3. 没有自然消散感

### 3. 扭曲强度太大

结果通常是：

1. 贴图轮廓被扯烂
2. 看起来像液体果冻
3. 不像火焰

### 4. 没有 Light2D 只靠材质硬发亮

结果通常是：

1. 图形本体很亮
2. 但周围环境没有被照亮
3. 整体不如 prefab 中完整效果自然

## 推荐的搭建顺序

实际施工时，建议按下面顺序做，不要一次把所有节点都堆上去：

1. 先做 `URP Sprite Lit Graph`
2. 接 `BaseMap`
3. 把 `BaseMap RGB` 直接接 `BaseColor`
4. 把 `BaseMap A` 直接接 `Alpha`
5. 加 `Top Fade`
6. 加 `Noise UV Distortion`
7. 加 `HDR MainColor`
8. 加 `Twirl + Radial Shear`
9. 加 `Dissolve`
10. 加 `EdgeColor`
11. 最后再调火焰和烟雾两套材质实例

## 一句总结

如果只记一句，可以记成：

```text
用一张静态火焰贴图作为轮廓，
用 Noise + Twirl + Radial Shear 去扭 UV，
用 UV.y 做顶部透明衰减，
再用 HDR 颜色和 2D Light 把它点亮。
```
