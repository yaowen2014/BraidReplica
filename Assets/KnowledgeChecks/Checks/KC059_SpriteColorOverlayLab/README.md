# KC059 · Sprite Color Overlay Lab

## 目的

验证 `SpriteColorOverlaySpriteUnlit`：它在原 Sprite 图像内按 `_OverlayColor.a` 混合指定颜色，且保留原图透明区域与半透明边缘。

## 打开与重建

1. 在 Unity 菜单选择 `Tools > KC059 > Build Or Rebuild Sprite Color Overlay Lab`。
2. 打开 `Scenes/KC059_SpriteColorOverlayLab.unity`。
3. 进入 Play Mode，并在底部面板切换颜色和透明度。

Builder 会创建或复用共享材质 `Assets/Common/Materials/Sprites/SpriteColorOverlaySpriteUnlit.mat`。

## 用法

将该材质赋给 `SpriteRenderer`，在材质面板直接编辑 `_OverlayColor` 可统一改变所有共用该材质的对象：

```csharp
material.SetColor("_OverlayColor", new Color(1f, 0f, 0f, 0.45f));
```

对单个 Sprite 的运行时效果，添加 `SpriteColorOverlay` 并配置相同材质。组件通过 `MaterialPropertyBlock` 写入参数，不生成材质副本：

```csharp
overlay.SetOverlay(new Color(0.1f, 0.55f, 1f, 0.45f));
overlay.ClearOverlay();
```

## 验证步骤

1. 对比 `Original` 和 `Red 45%` / `Blue 45%`，确认原始纹理细节仍可辨识。
2. 将 Interactive 的 opacity 调至 `0`，确认与 Original 一致。
3. 在 Interactive 中切换颜色，确认其他三个 Sprite 不发生变化，证明各对象共享材质但拥有独立的 Property Block 参数。
4. 观察圆形 Sprite 的半透明边缘，确认遮罩没有渲染到轮廓外。
