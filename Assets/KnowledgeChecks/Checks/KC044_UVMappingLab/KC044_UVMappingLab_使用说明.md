# KC044 UV Mapping Lab 使用说明

## 1. 用途

`KC044_UVMappingLab` 是一个用于观察 **UV 采样坐标变化** 的交互实验场景。它用于验证下面这条 Shader 采样流程：

```text
屏幕当前位置 → 原始 UV → f(UV) → 在纹理 f(UV) 处采样 → 最终颜色
```

重点不是“把纹理像素移动到哪里”，而是：**当前像素应该到原纹理的哪个 UV 坐标取色。**

例如 `f(UV) = 2 × UV` 时，UV 在屏幕范围内从 0 走到 2；在 `Repeat` 模式下，同一张纹理会重复两次，因此视觉上的图案会变小。

## 2. 打开和运行

### 直接打开场景

在 Project 窗口中打开：

```text
Assets/KnowledgeChecks/Checks/KC044_UVMappingLab/Scenes/KC044_UVMappingLab.unity
```

点击 Play 后即可使用。

### 重新生成场景

如果场景、测试纹理或材质被删除，或需要从代码重新生成，在 Unity 菜单执行：

```text
Tools > KC044 > Build Or Rebuild UV Mapping Lab
```

该操作会生成测试纹理、材质、场景，并确保场景在 Build Settings 中启用。

## 3. 四个观察面板

| 面板 | 内容 | 应如何阅读 |
|---|---|---|
| A | 原始纹理 `Sample(UV)` | 对照组。纹理中的角点色块、箭头和中心白点用于判断方向。 |
| B | 变换后纹理 `Sample(f(UV))` | 最终视觉结果；这是实际材质会呈现的图案。 |
| C | 最终采样 UV 颜色 `(Wrap(f(U)), Wrap(f(V)), 0)` | 红色越强表示实际采样 `U` 越大，绿色越强表示实际采样 `V` 越大。它与 B 使用同一套 Clamp / Repeat / Mirror 坐标。 |
| D | 位移编码 `(f(UV) - UV) / 2 + 0.5` | 红通道表示 U 位移、绿通道表示 V 位移。每个通道的 `0.5` 表示该方向没有位移；大于 0.5 为正向，小于 0.5 为负向。 |

建议每次都先看 C、D，再解释 B。这样可以区分“坐标怎么变”与“图案为什么看起来这样”。

对于 C，请注意它显示的是经过当前 Wrap 规则处理后的**最终采样坐标**：在 `Repeat` 下，`f(U)=-0.25` 会变为 `frac(-0.25)=0.75`，因此红通道显示为 `191`，而不是 `0`。D 面板仍显示原始位移 `f(UV)-UV`，不会把 Repeat 的回绕当成变形位移。

### C 面板：UV Color 色值图例

![UV Color 色值图例](Diagrams/KC044_UVColor_Legend.svg)

### D 面板：UV Displacement 色值图例

![UV Displacement 色值图例](Diagrams/KC044_UVDisplacement_Legend.svg)

## 4. 操作面板

运行后，画面底部会出现控制面板。

### 选择实验

第一排按钮选择当前 UV 变换：

```text
Original / Offset / Scale-Tiling / Flip / Rotation / Shear
Polar / Twirl / Spherize / Radial Shear / Noise
```

`Original` 是 `f(UV) = UV` 的对照状态。

### 显示全部参数

默认面板较紧凑，确保四个观察区可同时看到。点击 **Show parameters** 展开全部参数滑杆，点击 **Hide parameters** 收起。

可调整参数：

- `Center U / Center V`：变换中心，通常使用 `(0.5, 0.5)`。
- `Strength`：变形强度，通常应比较 `-1`、`0`、`+1`。
- `Rotation`：旋转角度（度）。
- `Radius`：Twirl 的作用半径。
- `Offset U / Offset V`：UV 平移量。
- `Scale U / Scale V`：以 Center 为基准的缩放比例。
- `Speed (Strength/Time)`：同时控制 Strength 动画和 Shader 时间。启用动画后，Strength 使用 `sin(Time.time × Speed)`；Offset 与 Noise 也用它控制时间变化速度。

底部快捷操作：

- `Clamp / Repeat / Mirror`：选择 UV 超出 `[0,1]` 时的采样行为。
- `Animate strength (uses speed)`：让 Strength 按 `sin(Time.time × Speed)` 循环变化，观察 `-1 → 0 → 1` 的完整过程；Speed 为 0 时动画暂停。
- `-1 / 0 / +1`：直接设置 Strength。
- `Reset`：恢复当前变换的推荐初始参数。

## 5. 各变换的使用要点

| 变换 | 核心公式或规则 | 推荐操作与预期现象 |
|---|---|---|
| Offset | `f(UV) = UV + Offset` | 调整 Offset U/V；在 Repeat 下开启动画，观察纹理滚动。 |
| Scale / Tiling | `f(UV) = (UV - Center) × Scale + Center` | 分别测试 `0.5`、`1`、`2`。Scale 大于 1 时，B 中纹理图案更小、重复更多。负 Scale 可作为镜像实验。 |
| Flip | `f(UV) = (1-U, V)` | 观察箭头和四角色块，确认这是水平方向翻转。当前 Flip 按钮只实现水平翻转；垂直翻转可在 Scale / Tiling 中把 `Scale V` 设为负值。 |
| Rotation | `f(UV) = Center + R(angle) × (UV-Center)` | 测试 `0°`、`45°`、`90°`、`-45°`；中心点保持不动。注意 UV 旋转方向与最终图案视觉旋转方向相反。 |
| Shear | `f(UV) = (U + Strength × (V-CenterV), V)` | 测试 Strength 正负；方格会成为平行四边形。 |
| Polar | `f(UV) = (angle, radius)` | C 面板中红色代表角度、绿色代表半径；中心附近会形成角度接缝。 |
| Twirl | 在 Radius 内，旋转角随距离中心的远近变化 | 先测试 Strength `-1/0/+1`，再改 Radius。它与普通 Rotation 的区别是每个半径使用不同角度。 |
| Spherize | `f(UV) = Center + p × (1 + Strength × 2 × |p|²)` | 观察射线方向基本不变，但同一条射线上点距改变；正负 Strength 给出相反的径向畸变。 |
| Radial Shear | 沿 `p` 的垂直方向施加随半径增强的位移 | 观察 D 面板的红、绿变化，并提高 Strength 检查边缘是否发生折叠或密集采样。 |
| Noise | `f(UV) = UV + (noise(UV,t)-0.5) × Strength × 0.35` | 增加 Strength 后，Noise 作为坐标位移而不是最终颜色；开启动画可模拟水波或热浪。 |

其中 `p = UV - Center`。

## 6. 推荐实验顺序

1. 选择 `Original`，认识测试纹理的角点、箭头和中心点。
2. 选择 `Offset`，切换 Clamp / Repeat / Mirror，并开启动画。
3. 选择 `Scale / Tiling`，依次设置 Scale 为 `0.5`、`1`、`2`，解释 UV 放大和图案缩小的反向关系。
4. 选择 `Rotation` 和 `Shear`，对比线性变换如何改变方格。
5. 选择 `Polar`，先在 C 面板理解半径与角度，再进入 `Twirl`。
6. 依次比较 `Twirl`、`Spherize`、`Radial Shear` 的中心、边缘和方向变化。
7. 最后使用 `Noise`，并比较两种变换的组合顺序（在学习笔记中记录观察）。

## 7. 每次实验应回答的问题

对任意一个变换，建议记录：

- `f(UV)` 的输入和输出分别是什么？
- 变换中心在哪里？Center 处是否不动？
- 哪些区域变化最强？是否随半径增大？
- Strength 为负、零、正时有什么区别？
- C 的 UV 坐标场如何变化？D 的位移方向如何变化？
- B 中图案为什么会得到当前效果？
- UV 超界后，Clamp、Repeat、Mirror 分别会怎样？
- 是否出现折叠、方向翻转或密集采样？

## 8. 技术说明

- 实验使用 URP 兼容的自定义 Unlit Shader：`KC044_UVMappingLab.shader`。
- Wrap 行为在 Shader 内模拟，因此不依赖测试纹理的 Import Settings；B 与 C 都使用同一套 Wrap 后 UV，D 则保留原始变换位移。
- 各面板共用同一材质；控制器用 `MaterialPropertyBlock` 分别传入变换类型、显示类型和参数，因此四个面板可以同时显示不同结果。
- 本实验以可读的 HLSL 公式实现，不包含 Shader Graph 资产；公式可作为在 Shader Graph 中搭建节点网络的参照。
