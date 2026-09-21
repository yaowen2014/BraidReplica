# Issue #220 执行计划：未收集碎片金色脉冲边框（Collected 图垫底）

日期：2026-09-21
状态：**已执行**（2026-09-21）——执行结果与偏差见第八节
关联：GitHub Issue [#220](https://github.com/yaowen2014/BraidReplica/issues/220)

## 一、目标

未收集状态的 `Collectible` 边缘不明显：用碎片对应的 **`Collected` 图**垫一圈**固定金色**边框，并以**一闪一闪**的方式强调；24 个碎片（World2 12 + World3 12）使用**同一颜色与同一套脉冲参数**。

## 二、现状与依据（已核对，与 Issue 一致）

1. 两版图尺寸差 **9~16 px（5~8%）**，`Collected` 稳定更大 → 垫底即可形成边框；但两版 pivot 都是 `(0,0)`（左下角）且尺寸不同，**必须按 `sprite.bounds` 中心对齐**。
2. `Assets/Common/Prefabs/Collectibles/Collectible.prefab` 的 `Visual_Uncollected` 目前只有一个 SpriteRenderer（`scale 0.3`、`sortingOrder 4`），收集后整根节点 `SetActive(false)`。
3. 可复用材质与属性：`Assets/Common/Materials/Sprites/IgnoreTimeRewindGlowSpriteLit.mat`，shader 暴露 `[PerRendererData]` 的 `_GlowTintColor` / `_GlowTintStrength` / `_GlowEmissionColor` / `_GlowEmissionStrength` / `_GlowMaskPower`（可用 `MaterialPropertyBlock` 逐 renderer 覆盖，不必实例化材质）。
4. 脉冲参考 `IgnoreTimeRewindVisual.ApplyPulse()`：`pulse = 0.5 + 0.5 × sin(t × 0.5 × 2π)`（0.5Hz ≈ 2 秒一周期），`Time.unscaledTime` 驱动，用 `MaterialPropertyBlock` 在 min/max 强度间插值；**粒子部分不采用**。
5. 现成金色（与游戏内既有金色一致）：`GoldenHighlightSpriteLit.mat` 的 `_HighlightColor = (1, 0.66, 0.08)`、`_EmissionColor = (1, 0.48, 0.03)`。
6. 实例规模：World2/World3 每关约 20~80 个收集物实例（KC019 两个场景分别 52 / 34 处引用）→ 每个多一个 renderer，需要注意批处理与每帧开销。

## 三、方案（推荐）

### 1. 新增组件 `CollectibleUncollectedBorderVisual`

位置：`Assets/Common/Scripts/Collectibles/CollectibleUncollectedBorderVisual.cs`，挂在边框 renderer 所在节点上。

| 配置 | 默认 | 说明 |
| --- | --- | --- |
| `glowMaterial` | `IgnoreTimeRewindGlowSpriteLit.mat` | 共享材质，逐 renderer 用属性块覆盖颜色 |
| `goldTintColor` | `(1, 0.66, 0.08)` | 固定金色 |
| `goldEmissionColor` | `(1, 0.48, 0.03)`（HDR） | 脉冲发光色 |
| `pulseFrequency` | `0.5` | 0.5Hz ≈ 2 秒一周期 |
| `minTintStrength` / `maxTintStrength` | `0` / `0.15` | 参考实现取值，可按观感调 |
| `minEmissionStrength` / `maxEmissionStrength` | `0.08` / `0.75` | 同上 |
| `sortingOrderOffset` | `-1` | 边框渲染在未收集图之下 |

API 与行为：

1. `SetSprites(Sprite collectedSprite, Sprite uncollectedSprite)`：赋边框 sprite，并按两个 sprite 的 `bounds` 中心差设置本节点局部偏移（对齐），同时按 `sortingOrderOffset` 设置 sortingOrder；
2. `LateUpdate()`：`pulse = 0.5 + 0.5 × sin(Time.unscaledTime × pulseFrequency × 2π)`，把金色 tint / emission 强度写进 `MaterialPropertyBlock`（无粒子）；
3. 只在自身 `isActiveAndEnabled` 时更新（收集后随 `Visual_Uncollected` 一起关闭，自然停更）。

### 2. `Collectible` 接入

`Assets/Common/Scripts/Collectibles/Collectible.cs`：

1. 新增 `[SerializeField] private CollectibleUncollectedBorderVisual uncollectedBorderVisual;`，为空时从 `Visual_Uncollected` 自动解析（兼容没有边框节点的旧实例）；
2. 在 `ApplyFragmentVisualState()` 中，未收集分支调用 `uncollectedBorderVisual.SetSprites(definition.CollectedSprite, definition.UncollectedSprite)`；
3. 收集时不需额外处理（`uncollectedVisualRoot.SetActive(false)` 已覆盖）。

### 3. `Collectible.prefab` 增加边框节点

在 `Visual_Uncollected` 下新增子节点 `Border`：

1. SpriteRenderer：`m_LocalScale = 0.3`（与主体一致）、`sortingOrder = 3`、共享材质 `IgnoreTimeRewindGlowSpriteLit.mat`、sprite 留空（运行时赋值）；
2. 挂 `CollectibleUncollectedBorderVisual` 组件（使用上面的默认值）；
3. 通过幂等 Editor 工具 `Tools/Collectibles/Ensure Uncollected Border` 生成（已存在则跳过；只新增节点与组件，不动既有引用、缩放与排序）。

## 四、执行步骤（确认后）

1. **先截基线**：在 KC019 场景里固定机位截一张"未收集碎片（无边框）"的截图，作为改动前对照。
2. 写 `CollectibleUncollectedBorderVisual` 组件脚本。
3. 改 `Collectible.cs`（字段 + 自动解析 + 调用）。
4. 写并运行 Editor 幂等工具，给 `Collectible.prefab` 补上边框节点。
5. 编译 + Play 验证（第五节）。
6. EditMode 全量对基线（**175 通过 / 3 既有失败**）。
7. 提交：`feat(collectible): 未收集碎片补金色脉冲边框 (#220)`，正文写取舍与验证结论，长文引用本计划；并在 Issue #220 补一条含验证数据的评论。

## 五、验收标准与验证数据

1. **肉眼明显**：KC019 场景同一碎片、同一机位，改动前 / 改动后截图对比，边框清晰可见（金色一圈）。
2. **脉冲正确**：逐帧读取边框 renderer 的属性块，采样 `_GlowTintStrength` / `_GlowEmissionStrength`，记录周期（期望 ≈2.0s）与 min/max 值；并确认 `Time.timeScale = 0`（暂停）时节奏不变（unscaled time）。
3. **24 个碎片一致**：抽样 World2/World3 各若干碎片，边框颜色与脉冲参数完全相同（同一 prefab 默认值 + 运行时只按 bounds 对齐，不按碎片改色）。
4. **收集后消失**：探针确认收集后 `Visual_Uncollected`（含边框）为 inactive；已收集视觉与碎片 UI 不变。
5. **不回归**：收集逻辑（`FragmentStateRepository`）与回溯状态正常；EditMode 结果与基线一致。
6. 收尾自查：`Time.timeScale == 1`、`AudioListener.pause == false`、编辑器不在 Play 模式、场景恢复。

## 六、风险与回退

1. **发光 shader 的适配风险**：`IgnoreTimeRewindGlowSpriteLit` 是为"免疫回溯绿光"设计的，可能带有遮罩/形状约束，出现"发光形状不对或被裁"时按顺序退化为：
   1. 改用 `SpriteColorOverlaySpriteUnlit`（`_OverlayColor` 纯色叠加），实现更简单；
   2. 新增一个极简的纯色/描边 shader（粗细、颜色完全可控）。
2. **性能**：每个碎片多一个 renderer 且每帧写属性块；关卡内 20~80 个实例属可接受范围。若发现开销，可把脉冲更新降频到每 0.1s 一次（视觉上无差别）或只对屏幕内实例更新。
3. **边框粗细由美术图决定**（每侧 4.5~8 px，±3px）：如需完全统一，后续改用"同图副本 + 固定缩放"或 shader 描边。
4. **回滚**：新增组件 + prefab 新增节点 + `Collectible` 两处小改动，`git revert` 单次提交即可。

## 七、待你确认

1. 金色直接取现成的 `_HighlightColor (1, 0.66, 0.08)` + `_EmissionColor (1, 0.48, 0.03)` 可以吗？
2. 脉冲沿用参考实现的 **0.5Hz（2 秒一周期）**，还是更快 / 更慢？
3. 脉冲强弱范围沿用参考实现（tint 0→0.15、emission 0.08→0.75）还是更克制（例如 emission 0.05→0.45）？我倾向先用参考值做一版截图给你看，再按观感调。

## 八、执行记录（2026-09-21）

1. **材质偏差：未采用 `IgnoreTimeRewindGlowSpriteLit`**。该 shader 的 `Universal2D` 通道里发光项是注释掉的（`// litColor.rgb += GetGlowEmission(glowMask);`），2D 渲染器下只有 `_GlowTintStrength` 的染色插值生效，计划里的 emission 脉冲几乎不可见。改为新增 `Assets/Common/Materials/Sprites/CollectibleGoldBorderSpriteLit.mat`（`GoldenHighlightSpriteLit` 系列，发光在 `Universal2D` 通道里生效）：`_HighlightStrength = 1` 把轮廓固定成 `_HighlightColor (1, 0.66, 0.08)`，脉冲改的是 `_EmissionStrength`（0.08→0.75，发光色 `(1, 0.48, 0.03)`）。用户确认的三个取舍不变：金色用现成值且可配、0.5Hz 且可配、强弱先用参考值。
2. **碎片数量修正**：实际 `FragmentCollection` 只有 **22** 个碎片（World2 10 + World3 12），不是计划里按图集推的 24 个；两张图集各 12 组里有 2 组未被任何场景或配置引用。22 组全部满足"Collected 比 Uncollected 宽高各多 6.3~11.6 px"，因此每个碎片都拿得到边框。
3. **对齐方式**：两张图尺寸与 pivot 都可能不同（World2 运行时是居中 pivot），因此边框按"两张图 bounds 中心在世界空间重合"定位，不假设 pivot。
4. **验证数据**（改动前后同机位截图、逐帧属性块采样、冻结态采样、EditMode 结果）记录在 Issue #220 的评论里，本文件不重复维护第二份。

## 九、第二轮调整：黑↔金周期闪烁 + 亮态线宽（2026-09-21）

第一版的"金色发光脉冲"观感太弱，用户要求改成：**周期闪**，暗态边框为**黑色**，亮态线宽 = 暗态线宽 **+1 个游戏画面像素**，亮态颜色用现成的金色（保留 `(1, 0.66, 0.08)` / `(1, 0.48, 0.03)`）。

### 实现

1. **两态闪烁**：`period`（默认 2s）、`brightRatio`（默认 0.5）、`fadeDuration`（默认 0.15s）决定 0/1 之间带平滑过渡的方波；沿用 `Time.unscaledTime`，死亡冻结时仍在闪。
2. **颜色两态**：`dimColor`（默认纯黑）+ `dimEmissionStrength 0` ↔ `brightColor`（默认金色）+ `brightEmissionStrength 0.75`，颜色与发光强度都在组件上可配。
3. **线宽两态**：`dimExtraWidthPixels 0` / `brightExtraWidthPixels 1`，单位是**游戏画面像素**；换算用参考相机（默认 `Camera.main`）的 `orthographicSize * 2 / Screen.height`，没有相机时退化为按碎片图纹理像素换算。实现方式是边框节点按**图形中心等比缩放**：外侧多出来的部分可见，内侧多出来的部分被主体图盖住，因此线宽按"每侧 +1px"生效且不会在主体与边框之间开缝；缩放围绕 pivot，缩放后每帧重新按中心对齐。
4. **编辑器预览不写缩放**：预览只应用亮态颜色/发光，不应用计算出的缩放。第一版曾在预览路径写缩放，导致 `Border` 的 `localScale` 被存成 `1.0113`（已还原为 `1`，当前 prefab 中该值为美术值）。

### 验证结论（数据见 Issue #220）

1. 把换算基准固定为 `ortho = 5 / 屏幕高 1849` 后，请求 `brightExtraWidthPixels = 1` → 实测每侧 **1.000 屏幕像素**；请求 20 → 实测 **19.984**（误差来自 `bounds` 精度），换算线性正确。
2. 逐帧采样：暗态 `(0, 0, 0)`、发光 0；亮态 `(1, 0.660, 0.080)`、发光 0.75；周期 1.999~2.000s，与 `period = 2` 一致；亮态平台占比 0.41（= 0.5 减去两端 0.15s 过渡）。
3. `Time.timeScale = 0` 时闪烁值仍在 0~1 之间变化，收尾 `timeScale` 恢复为 1；收集后边框随 `Visual_Uncollected` 一起隐藏。
4. EditMode 全量 175 条：172 通过 / 3 既有失败，与基线同一组失败。

## 十、第三轮调整（已执行）：移除线宽参数

用户反馈：第九节的"亮态线宽 +1 屏幕像素"实际效果不好，要求把 `Border` 上的线宽参数删掉。

### 一、现状核查（已完成）

1. 线宽相关的内容只有三处：`CollectibleUncollectedBorderVisual.cs`（`dimExtraWidthPixels` / `brightExtraWidthPixels` / `referenceCamera` + `ApplyWidth` / `PixelsToWorld` / `ResolveReferenceCamera` / 基准缩放缓存）、`Collectible.prefab`（Border 组件上对应三个字段）、以及 `World2-Hunt.unity` 里该 Collectible 实例的两条覆盖。
2. `World2-Hunt.unity` 当前有**未提交的场景覆盖**：`fadeDuration = 1`、`dimExtraWidthPixels = 0`、`brightExtraWidthPixels = 0`——即用户已经把线宽差关掉、并把过渡调慢到 1 秒。
3. `Collectible.cs` 与收集/回溯逻辑不依赖线宽，只有 `SetSprites(collected, uncollected)` 一处调用。

### 二、改动范围

1. **代码**：删除 `Header("Line Width (screen pixels)")` 整组字段与公开属性、`OnValidate` 里的对应夹取、`ApplyBlink` 中的 `ApplyWidth(...)` 调用；删除只服务线宽的 `referenceCamera`、`resolvedCamera`、`baseLocalScale` / `baseSpriteWidthWorld` / `baseScaleCaptured`、`ApplyWidth`、`PixelsToWorld`、`ResolveReferenceCamera`，以及 `ApplyVisualState` 里的基准缩放捕获/写回与"缩放后重新对齐"。保留：黑↔金两态闪烁（`period` / `brightRatio` / `fadeDuration` / `dimColor` / `brightColor` / `emissionColor` / `highlightStrength` / `dimEmissionStrength` / `brightEmissionStrength`）、按中心对齐、排序、编辑态预览只上色不改缩放。
2. **结果**：边框线宽恒定等于美术设定值（`Border.localScale = (1,1,1)`，随父节点 0.3 缩放），亮态只换颜色与发光强度，不再变粗。
3. **Prefab**：清掉 Border 组件上的 `referenceCamera` / `dimExtraWidthPixels` / `brightExtraWidthPixels` 三行（Unity 会在下次保存时自行丢弃，这里顺手清干净），其余字段、节点、缩放、排序不动。
4. **场景**：默认**不动** `World2-Hunt.unity`（里面有用户未提交的调参）。两条失效的宽度覆盖在字段删除后会被 Unity 忽略并在下次保存时自动消失。
5. **文档**：在第九节标注线宽部分已被本节取代；`Collectible.cs` 不改。

### 三、验证

1. Play 模式逐帧采样 `Border` 的 `bounds.size` 与 `localScale`：暗态与亮态应完全相同，且 `localScale` 全程等于美术值（不再有 1.0152 之类的因子）。
2. 颜色仍为黑↔金两态，周期 2s；`Time.timeScale = 0` 时仍在闪，收尾恢复 1。
3. 同机位截暗/亮两张图（真实相机 ortho 与屏幕分辨率），确认线宽不随闪烁变化、黑边/金边对比仍在。
4. 收集后边框随 `Visual_Uncollected` 一起隐藏。
5. EditMode 全量对基线（172 通过 / 3 既有失败）。
6. 收尾：退出 Play、当前场景仍是用户原本的 `World2-Hunt`、`timeScale == 1`、音频未暂停。

### 四、提交

一条提交：`refactor(collectible): 移除边框线宽参数，只保留黑金闪烁 (#220)`，正文写取舍与验证结论并引用本文件；Issue #220 补一条评论。不提交用户场景与其他未提交改动。

### 五、确认结果（用户已确认）

1. 线宽彻底去掉：边框宽度恒定等于美术设定值，亮态只变色变亮。
2. 顺手清掉 `World2-Hunt.unity` 里失效的宽度覆盖。
3. prefab 的 `fadeDuration` 默认改为 1s。

### 六、执行结果（2026-09-21）

1. **代码**：`CollectibleUncollectedBorderVisual` 删掉 `Line Width (screen pixels)` 整组字段与公开属性、`OnValidate` 夹取、`ApplyBlink` 里的 `ApplyWidth(...)`，以及 `referenceCamera` / `resolvedCamera` / 基准缩放缓存 / `ApplyWidth` / `PixelsToWorld` / `ResolveReferenceCamera`；组件的序列化字段现在只剩 `borderMaterial`、`borderRenderer`、`targetRenderer`、`dimColor`、`brightColor`、`emissionColor`、`highlightStrength`、`sortingOrderOffset`、`period`、`brightRatio`、`fadeDuration`、`dimEmissionStrength`、`brightEmissionStrength`。`fadeDuration` 默认值 0.15 → **1**。
2. **Prefab**：清掉 Border 组件上的 `referenceCamera` / `dimExtraWidthPixels` / `brightExtraWidthPixels` 三行。用户在确认期间自己调的两项**保持不动**：`dimColor = 0.3585` 灰、`Border.localScale = 1.1`（这就是现在边框更粗的来源）；`fadeDuration` 按确认值从 2 改成 1。
3. **场景**：`World2-Hunt.unity` 清掉 5 条覆盖——两条失效的宽度覆盖，以及会把这个实例钉在旧值上的 `Border.m_LocalScale.x/y = 1` 与 `Border.m_Sprite`（后三条是第二轮编辑态预览写入 + prefab 磁盘变更协调时留下的痕迹，其中 `m_LocalScale = 1` 正好会屏蔽掉 prefab 的 1.1）。该文件里其余属于用户自己的调参未动，也**未提交**。
4. **验证**：Play 模式（`World2-Hunt`，真实相机 ortho 4.68 / 屏高 1849）逐帧采样 8s：`bounds.x` 与 `localScale.x` 的采样最小/最大值完全相同（差 `0.000000`）——线宽在整个闪烁过程中恒定等于美术值 `1.1`；暗态 `(0.358, 0.358, 0.358)` + 发光 0 ↔ 亮态 `(1.000, 0.660, 0.080)` + 发光 0.75；周期 `2.000s`（配置 2s）；`Time.timeScale = 0` 时闪烁值仍在 0~1 之间变化且收尾恢复为 1；收集后边框随 `Visual_Uncollected` 一起隐藏。
5. **回归**：EditMode 全量 175 条：172 通过 / 3 既有失败，与基线同一组失败。
6. **截图**（真实相机 ortho 与屏幕分辨率，220×220）：暗态 `Assets/Screenshots/issue220b-dim-20260921-205332.png`、亮态 `Assets/Screenshots/issue220b-bright-20260921-205333.png`；两态线宽肉眼一致，只有颜色与发光变化。
