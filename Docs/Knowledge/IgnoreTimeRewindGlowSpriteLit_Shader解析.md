# `IgnoreTimeRewindGlowSpriteLit` Shader 解析

源码：[`Assets/Common/Shaders/Sprites/IgnoreTimeRewindGlowSpriteLit.shader`](../../Assets/Common/Shaders/Sprites/IgnoreTimeRewindGlowSpriteLit.shader)

本文面向第一次接触 Unity Shader 的读者，解释该文件的标准 ShaderLab 结构、每个 Pass 的职责，以及代码按顺序的含义。

## 这个 Shader 做了什么

这是一个支持 **URP 2D Light** 的 Sprite Shader。它会：

1. 正常绘制 `SpriteRenderer` 的图片；
2. 根据 Sprite 的不透明区域生成发光遮罩；
3. 将原色向指定颜色混合；
4. 叠加一层不依赖场景灯光的自发光；
5. 让结果仍能接受 Unity URP 的 2D Light 照明。

项目中，`IgnoreTimeRewindVisual` 会通过 `MaterialPropertyBlock` 为每个免疫回溯的 `SpriteRenderer` 写入发光参数。因此多个物体可以共享一个 Material，却拥有各自不同的脉冲发光强度。

可以把它的流程理解为：

```text
Sprite 图片 + SpriteRenderer 颜色
              ↓
      根据 Alpha 得到发光区域
              ↓
   向绿色染色 + 叠加绿色自发光
              ↓
    可选：接受 URP 2D Light 的照明
              ↓
          输出到屏幕
```

## Shader 的标准结构科普

Unity 的 `.shader` 文件通常用 **ShaderLab** 作为外层结构，内层 GPU 代码通常使用 **HLSL**。

```shader
Shader "Shader 的名字"
{
    Properties
    {
        // Material 面板中可配置的参数
    }

    SubShader
    {
        // 渲染队列、透明规则、适用渲染管线等

        Pass
        {
            // 一次具体的绘制任务

            HLSLPROGRAM
            // 顶点函数和像素函数
            ENDHLSL
        }
    }
}
```

各个部分的职责：

| 结构 | 职责 |
| --- | --- |
| `Shader` | Shader 的全局名称。Material 通过它找到 Shader。 |
| `Properties` | 可由 Material、C# 或 `MaterialPropertyBlock` 传入的参数。 |
| `SubShader` | 一套适用特定渲染管线和硬件的完整绘制方案。 |
| `Pass` | 一次绘制任务；一个物体可能需要多个 Pass。 |
| 顶点函数（Vertex） | 决定 Sprite 的顶点放在屏幕何处，并传递 UV、颜色等数据。 |
| 像素函数（Fragment） | 决定 Sprite 覆盖区域内每个像素最终显示什么颜色。 |

此 Shader 有三个 Pass：

| `LightMode` | 用途 |
| --- | --- |
| `Universal2D` | 游戏中主要的 URP 2D 光照绘制。 |
| `NormalsRendering` | 输出法线信息，供 2D Light 计算使用。 |
| `UniversalForward` | 通用前向备用绘制；不计算完整 2D Shape Light，但保留发光。 |

## 1–21 行：Shader 名称与 Material 参数

```shader
Shader "Custom/2D/IgnoreTimeRewindGlowSpriteLit"
```

第 1 行是 Shader 名称。`Custom/2D/` 只是项目自定义的 Shader 菜单路径，并不要求文件也位于同名目录。

```shader
Properties
{
```

第 3–4 行开始声明参数。它们会显示在 Material Inspector 中，或由 C# 写入。

```shader
_MainTex("Diffuse", 2D) = "white" {}
_MaskTex("Mask", 2D) = "white" {}
_NormalMap("Normal Map", 2D) = "bump" {}
```

- `_MainTex`：Sprite 原本显示的主图片。
- `_MaskTex`：URP 2D Light 使用的遮罩贴图。
- `_NormalMap`：法线贴图，用于告诉 2D 灯光像素表面朝向。
- `2D` 表示二维纹理；`"white"` 和 `"bump"` 是未赋值时的默认纹理。

```shader
[MaterialToggle] _ZWrite("ZWrite", Float) = 0
```

控制是否写入深度缓冲，默认关闭。透明 Sprite 通常不写深度，避免透明排序和遮挡出现异常。`[MaterialToggle]` 会让它在 Material 面板中显示为勾选框。

```shader
[PerRendererData] _GlowTintColor("Glow Tint Color", Color) = (0.65, 1, 0.7, 1)
[PerRendererData] _GlowTintStrength("Glow Tint Strength", Range(0, 1)) = 0
[PerRendererData][HDR] _GlowEmissionColor("Glow Emission Color", Color) = (0, 0, 0, 1)
[PerRendererData] _GlowEmissionStrength("Glow Emission Strength", Float) = 0
[PerRendererData] _GlowMaskPower("Glow Mask Power", Float) = 1
```

这是项目新增的回溯免疫视觉参数。

- `[PerRendererData]`：参数可由每个 `SpriteRenderer` 单独传入，不必为每个物体复制一份 Material。
- `_GlowTintColor`：向什么颜色染色，默认是淡绿色。
- `_GlowTintStrength`：染色程度，`0` 为原色，`1` 为完全使用发光染色。
- `[HDR]`：允许颜色亮度超过普通 0–1 范围；配合 Bloom 可形成外溢光晕。
- `_GlowEmissionColor`：自发光颜色。
- `_GlowEmissionStrength`：自发光强度。
- `_GlowMaskPower`：控制发光区域靠近实心部分，还是扩散到透明边缘。

```shader
// Legacy properties. They're here so that materials using this shader can gracefully fallback to the legacy sprite shader.
[HideInInspector] _Color("Tint", Color) = (1,1,1,1)
[HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
[HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
[HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
```

这些是兼容旧 Sprite Shader 的参数。`[HideInInspector]` 表示它们不显示在 Material 面板，但仍保留数据定义，以降低旧材质切换 Shader 时丢失信息的风险。

## 23–30 行：SubShader 与全局渲染状态

```shader
SubShader
{
    Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
```

- `Queue = Transparent`：按透明物体的绘制队列处理。
- `RenderType = Transparent`：声明它属于透明渲染类型。
- `RenderPipeline = UniversalPipeline`：表示此方案服务于 URP。

```shader
Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
```

这是普通半透明混合规则。颜色可以近似理解为：

```text
最终颜色 = 当前 Sprite 颜色 × 当前透明度
         + 背景已有颜色 × (1 - 当前透明度)
```

```shader
Cull Off
ZWrite [_ZWrite]
```

- `Cull Off`：关闭背面剔除，Sprite 正反两面都可绘制。
- `ZWrite [_ZWrite]`：是否写入深度，由前面的 `_ZWrite` 控制。

## 31–150 行：主 Pass——`Universal2D`

```shader
Pass
{
    Tags { "LightMode" = "Universal2D" }
```

这是最主要的 Pass。`Universal2D` 表示 URP 的 2D Renderer 会使用此 Pass 计算普通的 2D 光照画面。

```hlsl
HLSLPROGRAM
#include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

#pragma vertex LitVertex
#pragma fragment LitFragment
```

- `HLSLPROGRAM` 开始 GPU HLSL 代码。
- `Core2D.hlsl` 提供 URP 2D 的基础函数和宏。
- `#pragma vertex LitVertex` 指定顶点函数入口。
- `#pragma fragment LitFragment` 指定像素函数入口。

```hlsl
#include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

#pragma multi_compile_instancing
#pragma multi_compile _ DEBUG_DISPLAY
#pragma multi_compile _ SKINNED_SPRITE
```

- `ShapeLightShared.hlsl`：URP 2D Light 的共享代码。
- `multi_compile_instancing`：编译 GPU Instancing 版本。
- `DEBUG_DISPLAY`：编译 Unity 调试显示版本。
- `SKINNED_SPRITE`：编译骨骼 Sprite 版本。

这些不是运行时 `if`，而是让 Unity 预先编译多个 Shader 变体，在合适的渲染情况选择对应版本。

### 顶点输入与输出结构

```hlsl
struct Attributes
{
    COMMON_2D_INPUTS
    half4 color : COLOR;
    UNITY_SKINNED_VERTEX_INPUTS
};
```

`Attributes` 表示一个 Sprite 顶点传进 GPU 的原始数据。

- `COMMON_2D_INPUTS`：URP 宏，包含顶点位置、UV、法线等常用 2D 输入。
- `half4 color : COLOR`：顶点颜色，`SpriteRenderer.color` 会参与其中。
- `UNITY_SKINNED_VERTEX_INPUTS`：骨骼 Sprite 所需的额外数据。

`half4` 是四个较低精度浮点数，常用于 RGBA 颜色；在很多 GPU 上比 `float4` 更节省资源。

```hlsl
struct Varyings
{
    COMMON_2D_LIT_OUTPUTS
    half4 color : COLOR;
};
```

`Varyings` 是顶点函数交给像素函数的数据。GPU 会自动在 Sprite 的四个顶点之间插值。

- `COMMON_2D_LIT_OUTPUTS`：包含裁剪空间位置、UV、2D 光照所需坐标等。
- `color`：把计算出的颜色传给像素阶段。

```hlsl
#include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"
```

引入稍后用于合并 2D Light 结果的 `CombinedShapeLightShared(...)` 函数。

### 贴图与 Material 常量

```hlsl
TEXTURE2D(_MainTex);
SAMPLER(sampler_MainTex);
UNITY_TEXTURE_STREAMING_DEBUG_VARS_FOR_TEX(_MainTex);

TEXTURE2D(_MaskTex);
SAMPLER(sampler_MaskTex);

TEXTURE2D(_NormalMap);
SAMPLER(sampler_NormalMap);
```

- `TEXTURE2D`：声明图片数据。
- `SAMPLER`：声明如何按 UV 从图片取样。
- 主贴图、Mask 与法线贴图都要分别声明。
- `UNITY_TEXTURE_STREAMING_DEBUG_VARS_FOR_TEX` 用于 Unity 的纹理流送调试。

```hlsl
CBUFFER_START(UnityPerMaterial)
    half4 _Color;
    half4 _GlowTintColor;
    half4 _GlowEmissionColor;
    half _GlowTintStrength;
    half _GlowEmissionStrength;
    half _GlowMaskPower;
CBUFFER_END
```

`CBUFFER` 是 CPU 传给 GPU 的常量缓冲区。这里存放 Material 与每 Renderer 发光参数；这种布局也有利于 Unity 的 SRP Batcher。

### `LitVertex`：顶点函数（81–100 行）

```hlsl
Varyings LitVertex(Attributes input)
{
    UNITY_SKINNED_VERTEX_COMPUTE(input);
    SetUpSpriteInstanceProperties();
    input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
```

- `UNITY_SKINNED_VERTEX_COMPUTE`：若是骨骼 Sprite，先求出动画后的顶点位置。
- `SetUpSpriteInstanceProperties`：准备当前 `SpriteRenderer` 的实例数据。
- `UnityFlipSprite`：处理 `SpriteRenderer.flipX` 和 `flipY`。
- `positionOS` 是 Object Space，也就是物体本地坐标。

```hlsl
Varyings o = (Varyings)0;
UNITY_SETUP_INSTANCE_ID(input);
UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
```

- 创建输出变量并清零，避免未初始化数据。
- 初始化 GPU Instancing 标识。
- 初始化立体渲染兼容数据。

```hlsl
o.positionCS = TransformObjectToHClip(input.positionOS);
```

把本地坐标转为裁剪空间坐标（Clip Space）。这是 GPU 决定顶点最终位于屏幕哪里所需的坐标。

```hlsl
#if defined(DEBUG_DISPLAY)
    o.positionWS = TransformObjectToWorld(input.positionOS);
    o.normalWS = TransformObjectToWorldDir(input.normal);
#endif
```

仅在 Unity 调试显示模式下执行：记录世界坐标与世界空间法线。

```hlsl
o.uv = input.uv;
o.lightingUV = half2(ComputeScreenPos(o.positionCS / o.positionCS.w).xy);
o.color = input.color * _Color * unity_SpriteColor;
return o;
```

- `uv`：图片取样坐标；通常左下角为 `(0,0)`，右上角为 `(1,1)`。
- `lightingUV`：给 URP 2D Light 使用的屏幕坐标。
- `color`：顶点颜色 × Material Tint × `SpriteRenderer` 的颜色。
- `return o`：把数据交给像素阶段。

### 发光辅助函数（102–116 行）

```hlsl
half GetGlowMask(half alpha)
{
    return pow(saturate(alpha), max(_GlowMaskPower, half(0.001)));
}
```

根据透明度生成发光遮罩：

- `saturate(alpha)`：将 Alpha 限制为 `0–1`。
- `pow(a, b)`：计算 `a` 的 `b` 次方。
- `max(..., 0.001)`：防止指数为 0 或负值。

完全透明的区域不会发光；越不透明的区域越容易发光。`_GlowMaskPower` 越大，发光越收缩到实心部分。

```hlsl
half3 ApplyGlowTint(half3 baseColor, half mask)
{
    half strength = saturate(_GlowTintStrength) * mask;
    return lerp(baseColor, _GlowTintColor.rgb, strength);
}
```

将原始 RGB 向发光染色靠近：

- `strength = 0` 时保留原色。
- `strength = 1` 时完全使用 `_GlowTintColor`。
- `lerp(A, B, t)` 就是在 A 和 B 之间按 `t` 混合。

```hlsl
half3 GetGlowEmission(half mask)
{
    return _GlowEmissionColor.rgb * max(_GlowEmissionStrength, half(0.0)) * mask;
}
```

计算自发光颜色。自发光会直接加到最终颜色上，不依赖场景中的 2D Light。

### `LitFragment`：主像素函数（118–148 行）

```hlsl
half4 LitFragment(Varyings input) : SV_Target
{
    const half4 main = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
```

这是每个像素都会执行的函数。

- `SAMPLE_TEXTURE2D`：按 UV 从 `_MainTex` 取一个像素。
- 再乘以顶点/Renderer 颜色。
- `main.rgb` 是 RGB，`main.a` 是透明度。
- `SV_Target` 表示返回值写进当前屏幕或中间渲染纹理。

```hlsl
const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));
```

- 采样 Mask 贴图。
- 采样法线贴图，并使用 `UnpackNormal` 把图片颜色转换为法线方向。
- `normalTS` 的 `TS` 是 Tangent Space（切线空间）。

```hlsl
SurfaceData2D surfaceData;
InputData2D inputData;
```

创建 URP 2D 光照所需的数据结构：

- `SurfaceData2D`：表面颜色、透明度、法线、Mask 等。
- `InputData2D`：UV、屏幕光照坐标等。

```hlsl
const half glowMask = GetGlowMask(main.a);
const half3 glowTinted = ApplyGlowTint(main.rgb, glowMask);

InitializeSurfaceData(glowTinted, main.a, mask, normalTS, surfaceData);
InitializeInputData(input.uv, input.lightingUV, inputData);
```

这里先得到发光区域，再把原图颜色染色，最后将染色后的结果送入 URP 的 2D 光照数据。

```hlsl
#if defined(DEBUG_DISPLAY)
    // 设置调试数据；普通游戏运行时不会执行。
#endif
```

实际源码第 133–142 行是 Unity 调试显示支持，可用于检查贴图、法线和光照中间数据。

```hlsl
half4 litColor = CombinedShapeLightShared(surfaceData, inputData);
litColor.rgb += GetGlowEmission(glowMask);
litColor.a = main.a;
return litColor;
```

- `CombinedShapeLightShared`：让 URP 2D Light 对 Sprite 进行照明。
- 再把自发光直接加到 RGB。
- 最终 Alpha 保持原 Sprite 的透明度。
- 返回最终像素颜色。

## 152–205 行：法线 Pass——`NormalsRendering`

```shader
Pass
{
    Tags { "LightMode" = "NormalsRendering" }
```

这个 Pass 不负责画最终颜色，而是为 URP 2D Light 输出法线信息。2D Light 若要对带法线贴图的 Sprite 表现出方向感，需要这一步。

```hlsl
#include ".../Core2D.hlsl"
#pragma vertex NormalsRenderingVertex
#pragma fragment NormalsRenderingFragment
#pragma multi_compile_instancing
#pragma multi_compile _ SKINNED_SPRITE
```

声明法线 Pass 的顶点/像素入口，并继续支持 Instancing 与骨骼 Sprite。

```hlsl
struct Attributes
{
    COMMON_2D_NORMALS_INPUTS
    float4 color : COLOR;
    UNITY_SKINNED_VERTEX_INPUTS
};

struct Varyings
{
    COMMON_2D_NORMALS_OUTPUTS
    half4 color : COLOR;
};
```

法线 Pass 使用 `COMMON_2D_NORMALS_INPUTS` 与 `COMMON_2D_NORMALS_OUTPUTS`，以传递法线绘制需要的数据。

```hlsl
#include ".../Normals2DCommon.hlsl"
```

引入 URP 官方的法线绘制帮助函数。

```hlsl
CBUFFER_START(UnityPerMaterial)
    // 与主 Pass 相同的 Material 参数声明
CBUFFER_END
```

每个 Pass 都是独立编译的 GPU 程序，因此都要重复声明自身读取的参数。

```hlsl
Varyings NormalsRenderingVertex(Attributes input)
{
    UNITY_SKINNED_VERTEX_COMPUTE(input);
    SetUpSpriteInstanceProperties();
    input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

    Varyings o = CommonNormalsVertex(input);
    o.color = input.color * _Color * unity_SpriteColor;
    return o;
}
```

这段处理骨骼、实例数据、翻转与颜色；核心的法线顶点计算交给 `CommonNormalsVertex`。

```hlsl
half4 NormalsRenderingFragment(Varyings input) : SV_Target
{
    return CommonNormalsFragment(input, input.color);
}
```

像素阶段也直接调用 URP 官方函数输出法线信息。

这里不叠加绿色发光是正确的，因为本 Pass 的目标不是最终画面，而是“提供给灯光使用的几何方向数据”。

## 207–311 行：通用前向备用 Pass——`UniversalForward`

```shader
Pass
{
    Tags { "LightMode" = "UniversalForward" "Queue" = "Transparent" "RenderType" = "Transparent" }
```

这是通用前向绘制路径。它仍会显示原图、染色与自发光，但不会调用完整的 `CombinedShapeLightShared` 2D Shape Light 计算。

```hlsl
#include ".../Core2D.hlsl"
#pragma vertex UnlitVertex
#pragma fragment UnlitFragment
```

声明备用 Pass 的顶点和像素函数；`Unlit` 可以理解为“不做完整 2D Light 计算”。

```hlsl
struct Attributes
{
    COMMON_2D_INPUTS
    half4 color : COLOR;
    UNITY_SKINNED_VERTEX_INPUTS
};

struct Varyings
{
    COMMON_2D_OUTPUTS
    half4 color : COLOR;
};
```

结构与主 Pass 相似，但输出宏换成不含完整光照数据的 `COMMON_2D_OUTPUTS`。

```hlsl
#include ".../SurfaceData2D.hlsl"
#include ".../InputData2D.hlsl"
#if defined(DEBUG_DISPLAY)
#include ".../Debugging2D.hlsl"
#endif
```

引入数据结构及调试支持。

```hlsl
TEXTURE2D(_MainTex);
SAMPLER(sampler_MainTex);
UNITY_TEXTURE_STREAMING_DEBUG_VARS_FOR_TEX(_MainTex);
```

声明主贴图与采样器。

```hlsl
#pragma multi_compile_instancing
#pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE
```

编译 Instancing、调试显示和骨骼 Sprite 的变体。

### `UnlitVertex`（252–269 行）

```hlsl
Varyings UnlitVertex(Attributes input)
{
    UNITY_SKINNED_VERTEX_COMPUTE(input);
    SetUpSpriteInstanceProperties();
    input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

    Varyings o = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

    o.positionCS = TransformObjectToHClip(input.positionOS);
    o.uv = input.uv;
    o.color = input.color * _Color * unity_SpriteColor;
    return o;
}
```

功能和主 Pass 顶点函数相同：处理骨骼、实例化、翻转、位置、UV 与颜色；但不再计算完整的 2D Light 坐标。

### 重复的发光函数（271–285 行）

```hlsl
half GetGlowMask(half alpha) { ... }
half3 ApplyGlowTint(half3 baseColor, half mask) { ... }
half3 GetGlowEmission(half mask) { ... }
```

这三组函数与主 Pass 的第 102–116 行相同。不同 Pass 是独立的 HLSL 编译单元，因此需要重新定义。

### `UnlitFragment`（287–309 行）

```hlsl
half4 UnlitFragment(Varyings input) : SV_Target
{
    half4 mainTex = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
    half glowMask = GetGlowMask(mainTex.a);
    mainTex.rgb = ApplyGlowTint(mainTex.rgb, glowMask) + GetGlowEmission(glowMask);
```

这里就是免疫发光视觉的最小核心：

1. 从 Sprite 图片取原始像素；
2. 根据该像素 Alpha 计算发光范围；
3. 将颜色向绿色混合；
4. 加上额外自发光。

```hlsl
#if defined(DEBUG_DISPLAY)
    // 构造调试数据；普通游戏运行时不会执行。
#endif

return mainTex;
```

最后直接输出结果，不经过完整的 URP 2D Shape Light 合并。

## 参数速查表

| 参数 | 直白含义 |
| --- | --- |
| `_MainTex` | 这张 Sprite 原本长什么样。 |
| `_GlowTintColor` | 要向什么颜色染色。 |
| `_GlowTintStrength` | 染色有多明显。 |
| `_GlowEmissionColor` | 自发光是什么颜色。 |
| `_GlowEmissionStrength` | 自发光有多亮。 |
| `_GlowMaskPower` | 发光区域更贴近实心部分，还是更容易覆盖半透明边缘。 |

## 与 C# 的关系

该 Shader 只负责“根据参数画出结果”。它不会自行决定什么时候发光、发光强度如何变化。

项目中的 `IgnoreTimeRewindVisual` 会：

1. 找到带 `IgnoreTimeRewind` 的对象及其子级 `SpriteRenderer`；
2. 为这些 Renderer 设置本 Shader；
3. 通过 `MaterialPropertyBlock` 每帧设置 `_GlowTintStrength`、`_GlowEmissionStrength` 等参数；
4. 用正弦波使参数随时间变化，从而形成呼吸式脉冲高亮。

因此可以这样划分职责：

```text
C# 脚本：决定何时发光、参数数值如何随时间变化
Material：选择使用这个 Shader，并提供默认参数
Shader：读取参数，决定每个像素最终画成什么颜色
```
