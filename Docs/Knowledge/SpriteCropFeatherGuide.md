# SpriteCropFeather 使用说明

## 资源位置

| 资源 | 路径 |
|---|---|
| 通用 Prefab | `Assets/Common/Prefabs/Rendering/SpriteCropFeather.prefab` |
| 裁切组件 | `Assets/Common/Scripts/Rendering/SpriteCropFeather.cs` |
| 共享材质 | `Assets/Common/Materials/Sprites/SpriteCropFeatherSpriteUnlit.mat` |
| URP Shader | `Assets/Common/Shaders/Sprites/SpriteCropFeatherSpriteUnlit.shader` |
| 验证场景 | `Assets/KnowledgeChecks/Checks/KC054_SpriteCropFeatherLab/Scenes/KC054_SpriteCropFeatherLab.unity` |

## 使用方法

1. 将 `SpriteCropFeather.prefab` 放入场景，或为带有 `SpriteRenderer` 的对象添加 `SpriteCropFeather` 组件。
2. 在 `SpriteRenderer` 中指定要显示的 Sprite。
3. 在组件中指定 `Crop Side`、`Crop Pixels`、`Feather Pixels` 和 `Feather Mode`。
4. 保持 `SpriteRenderer.drawMode = Simple`；组件会在编辑器和运行时自动刷新。

`Crop Pixels` 表示从目标边缘开始完全透明的像素长度；`Feather Pixels` 表示紧接该区域、向保留区域延伸的淡入长度。例如 Top / 80 / 32 表示顶部 80px 透明，接下来的 32px 由 0% Alpha 平滑过渡到 100% Alpha。

## 运行时设置

```csharp
var crop = GetComponent<SpriteCropFeather>();
crop.Side = SpriteCropFeather.CropSide.Left;
crop.CropPixels = 64f;
crop.FeatherPixels = 40f;
crop.Mode = SpriteCropFeather.FeatherMode.SmoothStep;
```

每个对象通过 `MaterialPropertyBlock` 写入自己的参数，因此可以共享 `SpriteCropFeatherSpriteUnlit.mat`，不应通过 `renderer.material` 复制材质。

## 支持范围

- `SpriteRenderer` 的 Simple 绘制模式。
- 普通透明 Sprite、Sprite Atlas、`flipX` 与 `flipY`。
- `Linear` 与 `SmoothStep` 两种 Alpha 羽化曲线。

不支持 UI `Image` / `RawImage`、Tiled / Sliced SpriteRenderer、四边同时裁切、噪声边缘或专门的重叠亮度补偿。

## 验证

从 Unity 菜单执行 `Tools/KC054/Build Or Rebuild Sprite Crop Feather Lab`，再打开 `KC054_SpriteCropFeatherLab` 场景。场景包含四方向、硬边与两种羽化曲线、重叠拼接、Flip 及 Sprite Atlas 对比，并提供运行时调参面板。
