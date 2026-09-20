# Fence RightEdge 动态定位校准执行计划

## 背景

当前 `Fence.prefab` 已支持以下能力：

- `Fence_Full` 主体在运行时按 `widthUnits` 动态裁切生成
- `RightEdge` 作为单独子物体补到主体右侧
- `widthUnits` 仅支持整数档位 `6~13`
- `13` 表示完整宽度

为了让 `RightEdge` 与 `Fence_Full_Runtime` 的边界完全契合，已临时关闭 `RightEdge` 的自动定位逻辑，改为手动校准。用户随后在 `Fence.prefab` 中重新调整了 `RightEdge` 的位置。

## 当前校准结果

从当前 `Assets/Common/Prefabs/Environment/Fence.prefab` 读取到的校准基准如下：

- `cropWidthPerUnitPixels = 25`
- `fixedCropBorderWidth = 10`
- `widthUnits = 6` 时，`RightEdge.localPosition = (3.17, 5, 0)`
- `widthUnits = 12` 时，`RightEdge.localPosition = (6.789, 5, 0)`

这两组位置分别视为 `6` 档和 `12` 档下与 `Fence_Full_Runtime` 边界契合的正确位置。

## 目标

将当前手工校准出的 `RightEdge` 位置收敛为正式动态逻辑，使其满足以下要求：

- `widthUnits = 13` 时，不显示 `RightEdge`
- `widthUnits = 12` 时，`RightEdge` 严格复现当前校准位置
- `widthUnits = 6` 时，`RightEdge` 严格复现当前校准位置
- `widthUnits = 7~11` 时，`RightEdge` 根据 `6` 和 `12` 两个校准点插值推算
- `Fence_Full` 的右侧裁切量由“单步裁切值 + 固定边界裁切值”共同决定
- 不再使用之前那套直接按顶边/边界公式推导绝对位置的逻辑
- `RightEdge` 的 `y` 与 `z` 保持校准值不变

## 实现方案

### 1. 增加校准基准字段

在 `VariableWidthFence.cs` 中新增两个序列化字段，例如：

```csharp
[SerializeField] private Vector3 width6RightEdgePosition;
[SerializeField] private Vector3 width12RightEdgePosition;
```

这两个字段分别用于记录：

- `widthUnits = 6` 时 `RightEdge` 的标准位置
- `widthUnits = 12` 时 `RightEdge` 的标准位置

默认值应写入当前校准结果：

- `width6RightEdgePosition = (3.17, 5, 0)`
- `width12RightEdgePosition = (6.789, 5, 0)`

### 2. 恢复 RightEdge 自动定位

`Rebuild()` 重新接管 `RightEdge` 的位置计算，但显示规则需要调整为：

- `widthUnits = 13` 时，隐藏 `RightEdge`
- `widthUnits = 6~12` 时，显示 `RightEdge`

### 3. 增加可配置的裁切参数

不再把 `widthUnits = 6~12` 的裁切宽度写死为某个固定比例或固定公式，而是在 `VariableWidthFence.cs` 中新增一个 Inspector 可编辑的配置，例如：

```csharp
[SerializeField, Min(0)] private int cropWidthPerUnitPixels = 62;
[SerializeField, Min(0)] private int fixedCropBorderWidth = 0;
```

语义定义如下：

- `cropWidthPerUnitPixels` 表示每下降 1 个宽度单位，`Fence_Full` 右侧需要额外裁掉多少像素
- `fixedCropBorderWidth` 表示无论当前 `widthUnits` 是多少，只要进入裁切逻辑，就额外再裁掉的一段固定右边界宽度
- `widthUnits = 13` 时，不裁切，裁切量为 `0`
- `widthUnits = 12` 时，总裁切量为 `1 * cropWidthPerUnitPixels`
- `widthUnits = 11` 时，总裁切量为 `2 * cropWidthPerUnitPixels`
- 一直到 `widthUnits = 6` 时，总裁切量为 `7 * cropWidthPerUnitPixels`

正式公式应为：

```csharp
cropWidthPixels = widthDelta * cropWidthPerUnitPixels + fixedCropBorderWidth;
```

当前校准值为：

- `cropWidthPerUnitPixels = 25`
- `fixedCropBorderWidth = 10`

### 4. 改造主体裁切逻辑

主体宽度计算改为：

- 先根据当前 `widthUnits` 计算它相对于 `13` 缩短了多少个单位
- 再把这个单位差乘以 `cropWidthPerUnitPixels`
- 再加上 `fixedCropBorderWidth`
- 再用 `fullBodyWidthPixels - cropWidthPixels` 计算当前主体实际宽度

伪代码如下：

```csharp
var widthDelta = MaxWidthUnits - widthUnits;
var cropWidthPixels = widthDelta * cropWidthPerUnitPixels + fixedCropBorderWidth;
var currentBodyWidthPixels = fullBodyWidthPixels - cropWidthPixels;
```

同时需要做边界保护：

- 不允许裁切后宽度小于最小主体宽度
- 如果 `cropWidthPerUnitPixels` 或 `fixedCropBorderWidth` 过大导致低宽度档位越界，则在 `OnValidate()` 或 `Rebuild()` 中做 clamp

### 5. 改造 RightEdge 的位置计算方式

不再使用此前的“按顶边公式直接推导绝对位置”的方案，而改为：

- 以 `widthUnits = 6` 和 `widthUnits = 12` 的两个校准位置作为端点
- `widthUnits = 13` 时不显示 `RightEdge`
- `widthUnits = 7~11` 时，在两个端点之间按宽度单位线性插值

伪代码如下：

```csharp
if (widthUnits == 13)
{
    rightEdgeVisible = false;
}
else
{
    rightEdgeVisible = true;
    var t = (widthUnits - 6) / 6f;
    rightEdgePosition = Vector3.Lerp(width6RightEdgePosition, width12RightEdgePosition, t);
}
```

其中：

- `widthUnits = 12` 时，`RightEdge` 直接使用当前手调位置 `(6.789, 5, 0)`
- `widthUnits = 6` 时，`RightEdge` 直接使用当前手调位置 `(3.17, 5, 0)`
- `widthUnits = 7~11` 时，位置由插值自动推算
- 由于你给的两端 `y` 都是 `5`、`z` 都是 `0`，因此中间档位的 `y/z` 也会稳定落在同一条线上

### 6. 恢复 RightEdge 自动定位并写回 prefab

同时把以下校准数据写入 prefab：

- `cropWidthPerUnitPixels = 25`
- `fixedCropBorderWidth = 10`
- `width6RightEdgePosition = (3.17, 5, 0)`
- `width12RightEdgePosition = (6.789, 5, 0)`

### 7. 保持其余逻辑不变

以下逻辑继续保留：

- `widthUnits` 整数档位限制 `6~13`
- `Fence_Full` 运行时裁切
- `RightEdge` sprite、scale、sorting 同步
- `BoxCollider2D` 宽度同步

## 预期结果

调整完成后，应满足：

1. `widthUnits = 13` 时，不显示 `RightEdge`
2. `widthUnits = 12` 时，`RightEdge` 精确落在 `(6.789, 5, 0)`
3. `widthUnits = 6` 时，`RightEdge` 精确落在 `(3.17, 5, 0)`
4. `widthUnits = 7~11` 时，`RightEdge` 在这两个校准点之间按宽度单位线性插值
4. `fixedCropBorderWidth` 可以独立控制所有裁切档位共享的一段固定右侧裁切
5. `RightEdge` 与 `Fence_Full_Runtime` 的边界在 `6` 档和 `12` 档基准下保持当前手调出来的贴合效果
6. 后续如果要整体调整每降 1 档缩短多少，统一增加固定右裁切，或重新校准 6/12 两端位置，只需修改 Inspector，不需要改代码

## 验证点

实现后需要验证以下内容：

1. `widthUnits = 13` 时，`RightEdge` 不显示
2. `widthUnits = 12` 时，`RightEdge` 位置与当前 prefab 手工校准结果 `(6.789, 5, 0)` 一致
3. `widthUnits = 6` 时，`RightEdge` 位置与当前 prefab 手工校准结果 `(3.17, 5, 0)` 一致
4. `widthUnits = 7~11` 时，`x` 在两端之间单调递增，`y = 5`，`z = 0`
5. 修改 `fixedCropBorderWidth` 后，各宽度档位的主体裁切宽度会整体增加固定裁切量
6. 修改 `cropWidthPerUnitPixels` 后，各宽度档位的主体裁切宽度会按累计规则同步变化
7. `RightEdge` 的 `y` 不再因为重建逻辑漂移
8. 保存 `Fence.prefab` 后，自动逻辑计算结果稳定，不再出现重置到错误位置的情况
