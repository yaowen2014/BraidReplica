# Issue #100：时间回溯全屏波纹扭曲与去饱和渲染效果——执行计划

## 目标

在时间回溯期间，对所有由 URP 2D 相机渲染的世界内容施加统一的全屏液态波纹扭曲与去饱和、冷灰色调效果。效果通过相机颜色纹理的全屏后处理实现，因此背景、Tilemap、Sprite、平台、粒子和运行时生成物体均会同步受影响；不替换这些物体各自的材质。

Screen Space Overlay 的回溯速度提示文字必须保持清晰，不被该后处理扭曲。

## 现状与约束

- Unity 版本：`6000.3.12f1`。
- 渲染管线：URP `17.3.0`，默认渲染器为 `Assets/Settings/Renderer2D.asset`。
- 当前 `Renderer2D.asset` 的 `m_RendererFeatures` 为空。
- `TimeRewindManager` 当前仅在运行时创建 Screen Space Overlay Canvas，其中全屏灰色 `Image` 与速度文字一起淡入淡出。
- 回溯速度由 `TimeRewindManager.CurrentTimeSpeed` 提供，当前可用回溯速度为 `-1` 与 `-2`。
- 参考图表现为：横向液态波纹为主、微弱纵向扰动、明显去饱和及略偏冷灰的色调、轻微边缘压暗。

## 渲染流程

```text
2D 世界内容（背景 / Tilemap / Sprite / 粒子 / 运行时对象）
    -> Camera Color Texture
    -> Rewind Fullscreen Render Pass
    -> 最终相机画面

Screen Space Overlay（速度提示）
    -> 相机画面之后绘制，不受扭曲影响
```

## 实施步骤

### 1. 创建回溯全屏 Shader 与材质

新增回溯后处理 Shader 和对应材质，建议置于：

- `Assets/Common/Shaders/Rendering/RewindFullscreenDistortion.shader`
- `Assets/Common/Materials/Rendering/RewindFullscreenDistortion.mat`

Shader 处理逻辑：

1. 读取相机颜色纹理。
2. 以屏幕 UV 的 `V` 坐标和非缩放时间驱动多层横向波形；叠加低频伪随机噪声，避免规则正弦效果。
3. 加入幅度较小的纵向扰动，使效果接近参考图的液态抖动。
4. 对偏移后的 UV 使用 Clamp 采样，防止纹理重复、屏幕边缘黑线或拉伸异常。
5. 将采样结果按效果强度混入以下颜色处理：
   - 去饱和；
   - 灰白/冷色调；
   - 可选的轻微暗角。

基础可调参数：

- 波纹频率、噪声频率；
- 横向及纵向位移幅度；
- 波纹流动速度；
- 去饱和强度、冷色混合强度、暗角强度。

### 2. 将回溯速度映射为可配置的视觉档位

实现两个独立的速度档位，保证 `-1` 与 `-2` 可呈现不同程度的扭曲，而非仅共用同一组效果参数：

| 回溯速度 | 档位 | 可单独配置的参数 |
| --- | --- | --- |
| `-1` | Speed 1 | 横向幅度、纵向幅度、波纹流速、去饱和/冷色强度 |
| `-2` | Speed 2 | 横向幅度、纵向幅度、波纹流速、去饱和/冷色强度 |

默认调校方向：`Speed 2` 的横向扭曲、流动速度与颜色处理强度均高于 `Speed 1`。具体数值以参考图和 Editor 实机预览为准。

从 `-1` 切换到 `-2`（或反向切换）时，对档位参数使用平滑插值，避免效果在单帧内跳变。

### 3. 实现 URP Renderer Feature 与全屏 Pass

新增：

- `Assets/Common/Scripts/Rendering/RewindFullscreenRendererFeature.cs`

职责：

1. 创建并持有全屏 Shader 使用的材质及其配置。
2. 在 2D 世界内容绘制完成后插入 `ScriptableRenderPass`；Screen Space Overlay 在相机渲染后绘制，因此自然不会被影响。
3. 使用 URP 17 的 `RTHandle` 与 `Blitter` API：先将 Camera Color 写入临时 RT，再从临时 RT 经材质写回 Camera Color，避免同一渲染目标同时读写。
4. 当视觉强度为零时不入队 Render Pass；淡出期间持续入队，直至效果完全归零。
5. 将当前视觉状态和速度档位参数写入材质。

注入位置选在 2D 世界内容完成绘制之后。实现时应按 URP 17 的 Renderer Feature 生命周期取得 Camera Color 目标，避免使用已弃用的旧版 Blit 接口。

### 4. 扩展 `TimeRewindManager` 的视觉状态

修改 `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`：

1. 新增独立于 Overlay alpha 的 `rewindVisualIntensity`。
2. 使用 `Time.unscaledDeltaTime` 更新该强度：进入回溯平滑升至 `1`，退出回溯平滑降至 `0`。
3. 将以下运行时状态提供给 `RewindFullscreenRendererFeature`：
   - 是否正在回溯；
   - 视觉淡入淡出强度；
   - `abs(CurrentTimeSpeed)` 对应的速度档位；
   - 非缩放时间。
4. 速度变化时平滑插值目标档位参数；即使游戏时间回退或停止，波纹动画和淡入淡出仍以非缩放时间持续更新。

视觉状态与回溯玩法状态保持解耦：不将全屏 Shader 逻辑放入任一可回溯物体，也不依赖逐 Sprite 替换材质。

### 5. 调整现有 Overlay

继续由 `TimeRewindManager` 创建和维护 Screen Space Overlay Canvas，但调整其视觉职责：

- 保留速度文字 `x -1` / `x -2` 及现有淡入淡出行为；
- 将全屏灰色 `Image` 的 alpha 降低到仅作极轻微辅助，或改为透明；
- 场景去饱和、冷灰色调和主要压暗完全由全屏 Shader 负责，避免 Overlay 与 Shader 双重叠加导致画面过灰。

### 6. 配置 Renderer2D

修改 `Assets/Settings/Renderer2D.asset`：

- 创建并挂载 `RewindFullscreenRendererFeature`；
- 关联步骤 1 的材质；
- 保存 Renderer Feature 的基础参数和 Speed 1 / Speed 2 两组档位参数。

`Assets/Settings/UniversalRP.asset` 已把该 Renderer2D 设为默认渲染器，因此无需为各个场景重复配置相机。

## 受影响文件

| 文件 | 变更 |
| --- | --- |
| `Assets/Common/Shaders/Rendering/RewindFullscreenDistortion.shader` | 新增全屏扭曲、去饱和与冷色调 Shader |
| `Assets/Common/Materials/Rendering/RewindFullscreenDistortion.mat` | 新增 Shader 参数材质 |
| `Assets/Common/Scripts/Rendering/RewindFullscreenRendererFeature.cs` | 新增 URP Renderer Feature 与 Render Pass |
| `Assets/Common/Scripts/Rewind/TimeRewindManager.cs` | 提供并平滑更新回溯视觉状态 |
| `Assets/Settings/Renderer2D.asset` | 挂载并配置 Renderer Feature |
| `Assets/Common/Prefabs/Systems/TimeRewindManager.prefab` | 如新增可序列化的淡入淡出参数，则保存对应默认值 |

## 验收标准

- [ ] 非回溯状态下效果强度为零，世界画面与现有渲染一致。
- [ ] 回溯期间背景、Tilemap、Sprite、平台、粒子和运行时生成物体在相同屏幕坐标产生同步液态波纹。
- [ ] `-2` 的扭曲幅度和/或流动速度明显强于 `-1`，两档均可在 Inspector 独立调校。
- [ ] 在回溯中切换 `-1` 与 `-2` 时，画面效果平滑过渡，无单帧跳变。
- [ ] 进入和退出回溯均平滑，不出现黑边、UV 重复边缘或明显闪帧。
- [ ] 回溯速度 UI 清晰可读，不受扭曲影响。
- [ ] 在 URP Renderer2D 下无 Shader、Renderer Feature 或渲染目标读写错误。
- [ ] 使用现有 `KC002_TimeRewind` 场景进行 Editor Play Mode 验证，并通过 Unity 批处理编译检查。

## 非目标

- 不逐一修改 Sprite、Tilemap、粒子或其他世界对象的材质。
- 不扭曲 Screen Space Overlay UI；若将来需要扭曲 UI，需要单独定义 Canvas 渲染顺序和目标范围。
- 不改变时间线回退、对象快照、物理暂停或回溯速度输入的玩法逻辑。
