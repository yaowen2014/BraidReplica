# KC053 · Golden Highlight Material Lab

## 目的

这是一个独立的 KnowledgeChecks 场景，用于理解 `GoldenHighlightSpriteLit` 的全部核心参数，以及共享材质与 `MaterialPropertyBlock` 的关系。

## 打开与重建

1. 在 Unity 菜单中选择 `Tools > KC053 > Build Or Rebuild Golden Highlight Material Lab`。
2. 打开 `Scenes/KC053_GoldenHighlightMaterialLab.unity`。
3. 进入 Play Mode。

Builder 会将该场景加入 Build Settings，并复用：

- `Assets/Common/Materials/Sprites/GoldenHighlightSpriteLit.mat`
- `Assets/Images/Maps/World3/World3MapSprite.png` 中的 `World3MapSprite_60`（木质 Sprite）
- `Assets/Images/Maps/World3/World3MapSprite.png` 中的 `World3MapSprite_66`（非木质 Sprite）

> Builder 是整场景重建：任何在场景里的手动改动（换 Sprite、挪位置、加对象）都会在下一次重建时被覆盖。需要长期保留的改动要写进 `Editor/KC053GoldenHighlightMaterialLabBuilder.cs`，场景只是它的产物。

## 场景分区

1. 上方三列（Original / Primary Preview / Shared Material）：由运行时面板驱动，用于逐项调参。
2. 中部 `Non-wood transparent Sprite`：非木质 Sprite 的通用性检查。
3. 下方 `Production Component & Sprite Mask Cases`：两个静态用例，不参与运行时面板。
   1. `55%` 与 `100% + Emission`：直接使用生产组件 `GoldenHighlightSpriteRenderer` 的两个预设（`0.55 / 0.05` 与 `1 / 1.6`），可在 Inspector 里对照组件字段，也是原 Validation 场景固定样例的延续。
   2. `Mask Clipping`：`MaskCase_SpriteMask` 是 `SpriteMask`（非木质 Sprite 轮廓、`alphaCutoff 0.2`、`frontSortingOrder 21`），`MaskCase_HighlightedWood` 是 `maskInteraction = VisibleInsideMask` 的高亮木纹，木纹只在遮罩轮廓内可见。

## 操作方式

运行时底部面板分为四页：

1. **色彩映射**：调整 Highlight Color、Shadow Color 与 Highlight Strength。
2. **细节层次**：调整 Brightness、Contrast、Shadow Strength 与 Saturation。
3. **发光与透明**：调整 Emission Color、Emission Strength、Alpha Multiplier，并开关 Bloom。
4. **共享材质**：比较主预览与右侧对照对象，完成三个小练习。

左侧木板始终使用默认材质；中间、右侧木板和下方星形 Sprite 共享同一个金色材质。它们的差异只通过 `MaterialPropertyBlock` 设置，运行时不会创建额外 Material。

## 验证重点

- 将 `Highlight Strength` 降至接近 `0`，确认主预览接近原图。
- 调整 Brightness、Contrast、Shadow Strength 与 Saturation，观察木纹和钉子细节如何变化。
- 关闭 Bloom 并保持 Emission，确认本体仍然发亮；再开启 Bloom，观察外扩泛光。
- 调低 Alpha Multiplier，观察棋盘背景中的透明度变化。
- 对比中间和右侧木板，确认共享材质不意味着所有对象必须拥有同一组参数。
- 对照下方 `55%` 与 `100% + Emission`，确认生产组件 `GoldenHighlightSpriteRenderer` 的预设与运行时面板调出的效果一致。
- 观察 `Mask Clipping`，确认高亮材质在 `SpriteMask` 下按遮罩轮廓裁剪；把 `maskInteraction` 改回 `None` 或把遮罩挪开，木纹应恢复完整显示。
