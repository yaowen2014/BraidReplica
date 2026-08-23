# KC053 · Golden Highlight Material Lab

## 目的

这是一个独立的 KnowledgeChecks 场景，用于理解 `GoldenHighlightSpriteLit` 的全部核心参数，以及共享材质与 `MaterialPropertyBlock` 的关系。

## 打开与重建

1. 在 Unity 菜单中选择 `Tools > KC053 > Build Or Rebuild Golden Highlight Material Lab`。
2. 打开 `Scenes/KC053_GoldenHighlightMaterialLab.unity`。
3. 进入 Play Mode。

Builder 会将该场景加入 Build Settings，并复用：

- `Assets/Common/Materials/Sprites/GoldenHighlightSpriteLit.mat`
- `Assets/Images/Maps/World3/World3MapSprite.png` 中的 `World3MapSprite_60`
- `Assets/Images/Star_Transparent.png`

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
