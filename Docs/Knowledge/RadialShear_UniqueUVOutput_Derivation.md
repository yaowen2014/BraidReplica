# Radial Shear：不同 UV 不会折叠为相同输出的推导

本文讨论 `FireAndSmoke.shadergraph` 中的 `Radial Shear`：在 `Strength = (3, 3)` 时，为什么两个不同的输入 UV 不会计算出完全相同的输出 UV。

对应实现见 `Assets/FlexUnit/2DStylizedFireAndSmoke/Shaders/FireAndSmokeHandwritten.shader` 中的 `RadialShear` 函数。

## 前提与结论

设两个输入 UV 为 `UA`、`UB`，对应输出为 `OutA`、`OutB`。

本文要说明的结论是：

```text
UA != UB
=>
OutA != OutB
```

其中 `UA != UB` 表示：

```text
UA.x != UB.x，或 UA.y != UB.y
```

数学上更容易证明它的逆否命题：

```text
OutA = OutB
=>
UA = UB
```

此结论只适用于本 Graph 当前的等向强度 `Strength = (3, 3)`。若 X/Y strength 差异很大或包含某些负值，映射可能折叠，不能直接沿用本文结论。

## 原始公式

Shader Graph 的 `Radial Shear` 核心运算为：

```hlsl
delta = uv - center;
distanceSquared = dot(delta, delta);
shear = distanceSquared * strength;

out.x = uv.x + delta.y * shear.x + offset.x;
out.y = uv.y - delta.x * shear.y + offset.y;
```

`Center` 与 `Offset` 对所有输入点都是相同的统一平移。它们不会改变两个点是否相等，因此可先转为“相对 Center 的坐标”，并暂时忽略统一 Offset。

令：

```text
P  = (x, y) = uv - center
r² = x² + y²
```

当前 `Strength = (3, 3)`，所以变形后的相对坐标为：

```text
F(P).x = x + 3r²y
F(P).y = y - 3r²x
```

最终实际输出只是：

```text
Out = F(P) + center + offset
```

## 第一步：相同输出必然有相同半径

计算 `F(P)` 到中心的距离平方：

```text
|F(P)|²
= (x + 3r²y)² + (y - 3r²x)²
= x² + 6r²xy + 9r⁴y²
  + y² - 6r²xy + 9r⁴x²
= x² + y² + 9r⁴(x² + y²)
= r² + 9r⁶
= r²(1 + 9r⁴)
```

令：

```text
G(r) = r² + 9r⁶
```

当 `r >= 0` 时，`G(r)` 严格递增：

```text
rA != rB
=> G(rA) != G(rB)
=> |OutA|² != |OutB|²
=> OutA != OutB
```

反过来，若：

```text
OutA = OutB
```

则两个输出距中心的距离必然相同，因此：

```text
rA = rB = r
```

这排除了“一个离中心近、一个离中心远，却被映射到同一点”的情况。

## 第二步：相同半径上的变换可逆

既然 `rA = rB = r`，令：

```text
a = 3r²
```

对于该半径圈上的任意一点，变换可写为固定矩阵：

```text
[ out.x ]   [  1  a ] [ x ]
[ out.y ] = [ -a  1 ] [ y ]
```

即：

```text
Out = M × P

M = [  1  a ]
    [ -a  1 ]
```

矩阵行列式为：

```text
det(M) = 1 × 1 - a × (-a)
       = 1 + a²
       > 0
```

行列式不为零，说明 `M` 可逆。因此：

```text
M × PA = M × PB
=> PA = PB
```

也就是说，在同一个半径圈上，它等价于一个可逆的“缩放加旋转”；不会把两个不同点压到同一个点。

## 合并结论

假设：

```text
OutA = OutB
```

根据第一步：

```text
rA = rB
```

根据第二步：

```text
PA = PB
```

再加回相同的 `Center`：

```text
UA = UB
```

因此逆否命题成立：

```text
OutA = OutB
=> UA = UB
```

原命题随之成立：

```text
UA != UB
=> OutA != OutB
```

## 与纹理采样结果相同是两回事

本文证明的是不同 UV 不会算出相同的 `Radial Shear Out`。它不代表不同输出 UV 一定采到不同颜色。

例如纹理使用 `Repeat` Wrap Mode 时：

```text
OutA = (0.2, 0.5)
OutB = (1.2, 0.5)
```

两个输出 UV 数值不同，但会采到重复纹理中的相同位置。纯色区域、有限纹理分辨率和过滤方式也都可能让不同 UV 得到相同或近似的颜色。

