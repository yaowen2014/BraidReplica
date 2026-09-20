# 水平移动平台 MetalStrip 填缝（Issue #214）执行计划

日期：2026-09-20
状态：**已执行完成**
关联：GitHub Issue [#214](https://github.com/yaowen2014/BraidReplica/issues/214)

## 一、需求（含 4 点确认结论）

水平 `SolidMovingPlatform` 的 `TopRow` 与 `BottomRow` 之间有可见缝隙，参考竖直平台 `SolidMovingPlatform_Vertical` 的 `MetalStrip` 实现补一条金属带填缝：

1. 几何用 **方案 A**：由两个重叠量推导条带上下沿（不是固定高度）。
2. 基准用**不透明美术边缘**，单位为世界单位。
3. shader 参数**仅按高度传入**（不新增方向开关，沿用竖平台沿 X 轴的处理）。
4. 范围只改水平 `SolidMovingPlatform`；18 个场景实例不主动刷新（改 prefab 后由实例自身运行时重建跟进）。

## 二、阶段 0：美术边缘口径（先实测）

| 探针结果 | 说明 |
| --- | --- |
| `Sprite.vertices` 只有 **4 个点**（= 整块矩形） | 这些 sprite 的网格并未沿 alpha 收边，**不能**用 vertices 当美术边缘 |
| 改为扫描源 PNG 的 alpha（`sprite.textureRect` + `pivot`） | TopRow 美术 Y ∈ `[-0.05, 0.21]`；BottomRow 美术 Y ∈ `[-0.21, -0.07]` |
| 结论 | 两行渲染包围盒相接于 −0.06，但**美术之间的真实缝隙只有 0.02**（−0.07 … −0.05）；sprite 各自还有约 0.01 的透明留白 |

因为运行期不能读贴图（`isReadable: 0`），测量放在编辑器侧（`MeasureHorizontalRowArtOffsets()`，重建时自动跑），把结果以"**相对行中心的偏移**"序列化，运行期重建直接用这两个数。

## 三、实现

`Assets/Common/Scripts/Environment/SolidMovingPlatform.cs`：

1. 新增 Inspector 字段（Header `Horizontal Metal Strip`）：
   - `horizontalMetalStripTopOverlap`（默认 **0.05**，`[Min(0)]`）
   - `horizontalMetalStripBottomOverlap`（默认 **0.05**，`[Min(0)]`）
   - `horizontalTopRowArtBottomOffset`（自动测量，实测 **−0.13**）
   - `horizontalBottomRowArtTopOffset`（自动测量，实测 **0.07**）
   - 后两项带 Tooltip：由 Rebuild Visuals 按贴图 alpha 自动测量，换美术后可手动修正。
2. `RebuildHorizontalVisuals()`：先建两行 → 更新碰撞体（不含条带，保证碰撞体不被视觉影响）→ 测量美术偏移 → 按"**刚建好的两行**"的 X 范围生成条带。
3. `CreateHorizontalMetalStrip(minX, maxX)`：
   - `stripTop = horizontalTopRowY + topArtBottomOffset + topOverlap`；`stripBottom = horizontalBottomRowY + bottomArtTopOffset − bottomOverlap`
   - `height = max(0.01, stripTop − stripBottom)`；`centerY = (stripTop + stripBottom) / 2`；X 居中于两行并集
   - `sprite = verticalMetalMaskSprite`、材质 = `verticalMetalMaterial`（prefab 上即 **VerticalPlatformAgedMetal**）、`drawMode = Tiled`
   - `ApplySorting(renderer, VerticalMetalSortingOffset)` → 平台基准 **−1**（画在两行之下）
   - `MaterialPropertyBlock`：`_WearSeed = verticalAppearanceSeed`、`_StripHalfWidth = height × 0.5`（按高度传入）、`_WearTiling = (0.35, 0.35, 0, 0)`
4. `OnValidate()` 夹取两个重叠量 ≥ 0。
5. `BuildHorizontalRow(...)` 改为返回行 Transform（供上面第 2 步取范围）。

`Assets/Common/Prefabs/Environment/SolidMovingPlatform.prefab`：走编辑器重建路径重新生成，新增 `HorizontalVisualRoot/MetalStrip`。`SolidMovingPlatform_Vertical.prefab` 完全未动。

## 四、实测验证

prefab 侧（探针 Verdict）：

```
topRowArtBottomY=-0.0500 bottomRowArtTopY=-0.0700
stripSpan=[-0.1200, 0.0000] height=0.1200 (overlap top=0.0500 bottom=0.0500)
coversSeam=True topEndHidden=True bottomEndHidden=True stripWidthMatchesCollider=True
strip material=VerticalPlatformAgedMetal sprite=VerticalPlatformMetalMask drawMode=Tiled sorting=Default/-1
verdict=PASS
```

- 条带 `[-0.12, 0.00]` 完全覆盖 0.02 的缝隙；顶端 0.00 落在顶行美术 `[-0.05, 0.21]` 内、底端 −0.12 落在底行美术 `[-0.21, -0.07]` 内 → **两端都藏在不透明美术之下**。
- 尺寸 = 缝隙 0.02 + 上重叠 0.05 + 下重叠 0.05 = **0.12**，与方案 A 一致。

实例侧（`World3-IReservable` 的实例把 `horizontalMiddleWidth` 覆盖为 3）：

| 项 | 修复前 | 修复后 |
| --- | --- | --- |
| 实例行宽 | — | `[-1.745, 1.735]`（3.48） |
| MetalStrip | — | **(3.48, 0.12) @ y −0.06**（跟随实例宽度，Y 几何不变） |
| 渲染器数 | — | 9（两行各 4 段 + 条带） |

回归：EditMode 全量 **157 通过 / 3 既有失败**（同基线）；`SolidMovingPlatform_Vertical.prefab` 无 diff；碰撞体序列化值与本改动前**逐字段一致**（size 7.48 × 0.35、offset −0.005/0.0157）。

## 五、执行中发现的两件事

1. **运行时重建会取到旧宽度（已修）**：`ClearHorizontalVisuals()` 在 Play 模式用 `Destroy()`（延迟到帧末），因此重建当帧做"场景范围"查询会把**旧（prefab 宽度）的视觉**一起算进来。条带最初因此得到 7.48 宽（而非实例的 3.48）。现改为只用"刚建好的两行"取 X 范围。
2. **同一路径上的既有碰撞体问题（未改，建议单独处理）**：`UpdateHorizontalColliderFromVisualBounds()` 仍走场景范围查询，所以对覆盖了宽度的实例，运行时重建后**碰撞体保持 prefab 宽度**。实测 `World3-IReservable` 实例：可视宽 3.48、碰撞体 7.48。这是本改动之前就存在的行为，本次按"纯视觉、不动碰撞体"的约定没有修改；如需修复，可与本次相同的方式（用刚建好的两行算包围盒）单独提 Issue+提交。

## 六、风险与回退

- shader 的边缘压暗仍沿 X 轴，故条带**左右两端**会有压暗；按确认项 3 保持现状，若观感不佳后续再加方向开关。
- prefab 重建由该组件的生成器全量重排视觉子物体（行/段的 fileID 会变化，这是该组件"Rebuild Visuals"的既有行为）；**根对象与其组件 fileID 未变**，场景里 `moveSpeed` / `horizontalMiddleWidth` 等覆盖仍然有效。
- 回退：删除 `CreateHorizontalMetalStrip` 与相关字段，重建 prefab 即可（两行、碰撞体、竖直平台均不受影响）。

## 七、后续修正：条带左右收进量（同日晚追加）

### 7.1 问题

在 prefab 宽度下，条带左右**各多出约 0.01**：第一版用的是两行**渲染包围盒**并集（7.48），而每条边的 sprite 矩形内还有约 0.01 的透明留白（美术不含），于是两端露在美术之外。

实测对照（MiddleWidth = 7）：

| 口径 | X 范围 | 宽度 | 中心 |
| --- | --- | --- | --- |
| 渲染包围盒并集 | `[-3.745, 3.735]` | 7.4800 | −0.0050 |
| 条带 Y 带内的美术轮廓 | `[-3.735, 3.725]` | 7.4600 | −0.0050 |
| 手调后的 prefab 条带 | `[-3.7052, 3.6704]` | 7.3757 | −0.0174 |

结论：手调值 = **并集左右各收进 0.0398 / 0.0646**，且完全落在美术轮廓内（因此不再突出）。

### 7.2 修正

新增两个序列化字段（Header `Horizontal Metal Strip`，均 `[Min(0f)]`，带 Tooltip 说明"相对两行渲染包围盒并集收进"）：

```csharp
horizontalMetalStripLeftInset  = 0.0398f;   // 默认值按当前美术标定
horizontalMetalStripRightInset = 0.0646f;
```

`CreateHorizontalMetalStrip(rowMinX, rowMaxX)` 改为先收进再生成：

```csharp
var minX = rowMinX + horizontalMetalStripLeftInset;
var maxX = rowMaxX - horizontalMetalStripRightInset;
```

并集仍取"刚建好的两行"（规避 Play 模式延迟 `Destroy` 的旧宽度问题），因此运行期重建同样正确。按确认**未**实现"超出美术轮廓的警告"。

### 7.3 验证

| 项 | 结果 |
| --- | --- |
| prefab 重建复现手调值 | `size=7.3756`、`centerX=-0.0174`、`y=-0.0600`、`height=0.1200`（与手调 7.3757 差 1e-4，浮点舍入 ≈ 0.01px；跨度 `[-3.7052, 3.6704]` 与手调逐位一致） |
| MiddleWidth 扫描（内存重建，不保存） | 3 → rows 3.48 / strip **3.3756**；5 → 5.48 / **5.3756**；7 → 7.48 / **7.3756**；10 → 10.48 / **10.3756**；四次均 `insideRows=True` |
| 运行期实例（`World3-IReservable`，覆盖 middleWidth 3） | rows `[-1.745, 1.735]` → strip **3.3756**，span `[-1.7052, 1.6704]`，与期望一致 |
| 不变项 | 条带 Y 几何（0.12 @ y −0.06）不变；`BoxCollider2D` 序列化值（7.48 × 0.35、offset −0.005/0.0157）不变；`SolidMovingPlatform_Vertical.prefab` 无 diff |
| 回归 | EditMode 全量 **157 通过 / 3 既有失败**（同基线） |

### 7.4 备注

两个收进量属"美术口径"参数：换美术或改帽段尺寸后需要重标（本次按确认未加自动校验/警告）。上一节提到的"实例碰撞体仍取 prefab 宽度"仍是既有问题，本次依旧未动。
